# -*- coding: utf-8 -*-
"""
Rastreador de maos com MediaPipe (Google) para o DitadoEstrelado.

Roda 100% OFFLINE: captura a webcam, detecta os 21 pontos da mao com o
pipeline completo do MediaPipe (deteccao de palma + landmarks + rastreamento
temporal) e envia tudo para o Unity dentro do proprio PC (127.0.0.1):
os pontos por UDP e a imagem, sem compressao, por TCP.

Como usar: o jogo abre este script sozinho. Para abrir na mao, execute
EXECUTAR_RASTREADOR.bat (na pasta do projeto) ANTES de dar Play no Unity.

Pacotes: py -m pip install mediapipe opencv-python
Modelo:  hand_landmarker.task (nesta pasta, ja baixado)
"""

import os
import socket
import struct
import threading
import time

# Sem isto o Media Foundation do Windows pode levar varios segundos para
# abrir a webcam. Precisa vir ANTES do import do OpenCV.
os.environ.setdefault("OPENCV_VIDEOIO_MSMF_ENABLE_HW_TRANSFORMS", "0")

import cv2
import numpy as np
import mediapipe as mp
from mediapipe.tasks import python as mp_tasks
from mediapipe.tasks.python import vision

# ── Configuracao ─────────────────────────────────────────────────────────────
IP_UNITY        = "127.0.0.1"  # localhost: mesmo PC, sem internet
PORTA_LANDMARKS = 5052         # pontos da mao (UDP)
PORTA_VIDEO     = 5053         # imagem da camera (TCP)
LARGURA_CAPTURA = 1280         # resolucao pedida a webcam
ALTURA_CAPTURA  = 720

PASTA   = os.path.dirname(os.path.abspath(__file__))
MODELO  = os.path.join(PASTA, "hand_landmarker.task")


# ── Deteccao ─────────────────────────────────────────────────────────────────

class FiltroDeRosto:
    """Descarta a "mao" que o MediaPipe as vezes enxerga na boca ou na barba.

    Quem esta na frente do rosto esta mais perto da camera do que ele. Entao
    uma palma de verdade nunca aparece ali muito menor do que o rosto. As
    falsas medem ate 0,32 da largura do rosto; as reais, em geral, mais de 0,5.
    O limite fica rente as falsas porque em C, I, L e V a palma aparece curta.
    """

    PALMA_MINIMA = 0.33     # tamanho da palma / largura do rosto
    INTERVALO    = 10       # procura o rosto a cada tantos quadros
    VALIDADE     = 90       # quadros em que um rosto visto ainda vale (a
                            # propria mao pode estar cobrindo o rosto)
    OSSOS = ((0, 5), (0, 9), (0, 17), (5, 17))   # comprimento e largura da palma

    def __init__(self):
        self.rostos, self.idade, self.espera = [], 0, 0
        self.cascata = None
        try:
            cascata = cv2.CascadeClassifier(os.path.join(
                cv2.data.haarcascades, "haarcascade_frontalface_default.xml"))
            if not cascata.empty():
                self.cascata = cascata
        except (AttributeError, cv2.error):
            pass
        if self.cascata is None:
            print("Aviso: detector de rosto indisponivel neste OpenCV; "
                  "o filtro de maos falsas no rosto fica desligado.")

    def atualizar(self, quadro):
        """Chamar uma vez por quadro."""
        self.idade  += 1
        self.espera -= 1
        if self.idade > self.VALIDADE:
            self.rostos = []
        if self.espera <= 0:
            self._procurar(quadro)

    def _procurar(self, quadro):
        self.espera = self.INTERVALO
        if self.cascata is None:
            return
        escala = quadro.shape[1] / 480.0
        cinza = cv2.equalizeHist(cv2.cvtColor(cv2.resize(
            quadro, (480, round(quadro.shape[0] / escala))), cv2.COLOR_BGR2GRAY))
        rostos = self.cascata.detectMultiScale(cinza, 1.1, 5, minSize=(45, 45))
        if len(rostos):
            self.rostos, self.idade = np.asarray(rostos) * escala, 0

    def falsa(self, quadro, pontos):
        """pontos: 21x3 em pixels. True se for pequena demais para ser mao."""
        if len(self.rostos) == 0 and self.espera < self.INTERVALO:
            self._procurar(quadro)      # mao nova e nenhum rosto conhecido
        x, y = (pontos[:, :2].min(axis=0) + pontos[:, :2].max(axis=0)) / 2
        palma = max(np.linalg.norm(pontos[a] - pontos[b]) for a, b in self.OSSOS)
        for rx, ry, rl, ra in self.rostos:
            # A caixa do rosto termina perto da boca: desce mais para o queixo
            sobre_o_rosto = (abs(x - rx - rl / 2) < 0.6 * rl and
                             -0.1 * ra < y - ry < 1.25 * ra)
            if sobre_o_rosto and palma < self.PALMA_MINIMA * rl:
                return True
        return False


class RastreadorDeMao:
    """Encontra a mao no quadro inteiro e depois a acompanha.

    O detector de palma do MediaPipe encolhe a imagem que recebe para uma
    entrada pequena. Num quadro 16:9 inteiro a mao chega la minuscula e se
    perde. Por isso o MediaPipe recebe uma JANELA recortada do quadro.

    A janela onde a mao foi encontrada e mantida, e so desliza junto com ela:
    o MediaPipe guarda onde a mao estava DENTRO da imagem, e uma troca brusca
    de janela faria ele perder a mao. A nitidez nao depende do tamanho da
    janela, porque os 21 pontos sao lidos num recorte da imagem original.
    """

    BUSCAS_POR_QUADRO = 3   # janelas testadas por quadro enquanto procura

    def __init__(self, modelo=MODELO):
        self.detector = vision.HandLandmarker.create_from_options(
            vision.HandLandmarkerOptions(
                base_options=mp_tasks.BaseOptions(model_asset_path=modelo),
                running_mode=vision.RunningMode.VIDEO,
                num_hands=1,
                min_hand_detection_confidence=0.5,
                min_hand_presence_confidence=0.5,
                min_tracking_confidence=0.5))
        self.carimbo    = -1
        self.janela     = None          # (x, y, largura, altura) em pixels
        self.centro     = None          # ultimo centro da mao, em pixels
        self.tamanho    = 0.0           # ultimo tamanho da mao, em pixels
        self.velocidade = np.zeros(2)   # quanto ela andou no ultimo quadro
        self.vez        = 0
        self.filtro     = FiltroDeRosto()

    def processar(self, quadro, carimbo_ms):
        """Devolve (confianca, pontos 21x3 em 0..1 do quadro inteiro) ou None."""
        alt, larg = quadro.shape[:2]
        # O MediaPipe exige carimbos de tempo sempre crescentes
        self.carimbo = max(self.carimbo, carimbo_ms - 1)

        self.filtro.atualizar(quadro)
        seguindo = self.janela is not None
        for janela in self._candidatas(larg, alt):
            achado = self._detectar(quadro, janela)
            if achado is None:
                seguindo = False
                continue
            if not seguindo:
                # Acabou de (re)encontrar a mao: a primeira leitura parte so da
                # palma e sai grosseira. A segunda ja parte dos 21 pontos.
                achado = self._detectar(quadro, janela) or achado
            pontos = achado[1] * (larg, alt, larg)
            if self.filtro.falsa(quadro, pontos):
                # Tapa a mao falsa e segue procurando a verdadeira. A leitura
                # extra faz o MediaPipe esquecer o que estava seguindo.
                quadro = self._tapar(quadro, pontos)
                self._detectar(quadro, janela)
                seguindo = False
                continue
            pontos = pontos[:, :2]
            menor, maior = pontos.min(axis=0), pontos.max(axis=0)
            centro = (menor + maior) / 2
            self.velocidade = (centro - self.centro if self.centro is not None
                               else np.zeros(2))
            self.centro  = centro
            self.tamanho = float((maior - menor).max())
            self.janela  = janela
            return achado

        self.janela = self.centro = None
        return None

    def _candidatas(self, larg, alt):
        """Janelas a testar neste quadro, da mais provavel para a menos."""
        if self.janela is not None:
            janela = self._deslizar(larg, alt)
            yield janela
            # Falhou: o MediaPipe esqueceu a mao e agora procura do zero.
            # A palma pode aparecer melhor numa escala do que em outra.
            cx, cy = self.centro + self.velocidade
            yield janela
            yield self._quadrado(cx, cy, max(320, self.tamanho * 2.4), larg, alt)
            yield self._quadrado(cx, cy, max(480, self.tamanho * 4.0), larg, alt)

        # Procura geral: a area central sempre, e o resto do quadro em rodizio
        buscas = self._janelas_de_busca(larg, alt)
        yield buscas[0]
        for _ in range(self.BUSCAS_POR_QUADRO - 1):
            self.vez = (self.vez + 1) % (len(buscas) - 1)
            yield buscas[1 + self.vez]

    def _deslizar(self, larg, alt):
        """Leva a janela atras da mao sem que ela salte dentro da imagem."""
        x, y, l, a = self.janela
        previsto = self.centro + self.velocidade
        falta = previsto - (x + l / 2, y + a / 2)
        # Enquanto a mao cabe com folga, janela parada e o melhor
        folga = 0.8 * self.tamanho
        if (abs(falta[0]) < max(l / 2 - folga, 0.1 * l) and
                abs(falta[1]) < max(a / 2 - folga, 0.1 * a)):
            return self.janela
        # Anda o mesmo que a mao, mais um pouco para voltar a centraliza-la
        passo = 0.2 * self.tamanho
        anda = self.velocidade + np.clip(falta - self.velocidade, -passo, passo)
        return (int(min(max(x + anda[0], 0), larg - l)),
                int(min(max(y + anda[1], 0), alt - a)), l, a)

    def _detectar(self, quadro, janela):
        x, y, l, a = janela
        alt, larg = quadro.shape[:2]
        rgb = cv2.cvtColor(quadro[y:y + a, x:x + l], cv2.COLOR_BGR2RGB)
        self.carimbo += 1
        r = self.detector.detect_for_video(
            mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb), self.carimbo)
        if not r.hand_landmarks:
            return None
        pontos = np.array([(p.x, p.y, p.z) for p in r.hand_landmarks[0]])
        # Da janela de volta para o quadro inteiro. A profundidade usa a mesma
        # unidade do eixo X, entao acompanha a largura.
        pontos[:, 0] = (x + pontos[:, 0] * l) / larg
        pontos[:, 1] = (y + pontos[:, 1] * a) / alt
        pontos[:, 2] *= l / larg
        confianca = r.handedness[0][0].score if r.handedness else 1.0
        return confianca, pontos

    @staticmethod
    def _tapar(quadro, pontos):
        """Copia do quadro com a regiao desses pontos coberta de cor lisa."""
        alt, larg = quadro.shape[:2]
        menor, maior = pontos[:, :2].min(axis=0), pontos[:, :2].max(axis=0)
        folga = 0.3 * (maior - menor).max()
        x0, y0 = np.clip(menor - folga, 0, (larg - 1, alt - 1)).astype(int)
        x1, y1 = np.clip(maior + folga, 1, (larg, alt)).astype(int)
        copia = quadro.copy()
        copia[y0:y1, x0:x1] = quadro[y0:y1, x0:x1].mean(axis=(0, 1))
        return copia

    @staticmethod
    def _quadrado(cx, cy, lado, larg, alt):
        """Janela quadrada centrada em (cx, cy), sem sair do quadro."""
        lado = int(min(lado, larg, alt))
        return (int(min(max(cx - lado / 2, 0), larg - lado)),
                int(min(max(cy - lado / 2, 0), alt - lado)), lado, lado)

    @staticmethod
    def _janelas_de_busca(larg, alt):
        """A area central 4:3 primeiro; depois quadrados que cobrem o resto."""
        l43   = min(larg, int(alt * 4 / 3))
        lado  = min(larg, alt)
        menor = max(1, int(lado * 2 / 3))
        janelas = [((larg - l43) // 2, 0, l43, alt)]
        janelas += [(x, (alt - lado) // 2, lado, lado)
                    for x in sorted({0, (larg - lado) // 2, larg - lado})]
        janelas += [(x, y, menor, menor)
                    for y in sorted({0, alt - menor})
                    for x in sorted({0, (larg - menor) // 2, larg - menor})]
        return janelas


# ── Camera ───────────────────────────────────────────────────────────────────

def abrir_camera():
    """Media Foundation primeiro; DirectShow se ele nao entregar imagem."""
    def msmf():
        return cv2.VideoCapture(0, cv2.CAP_MSMF, [
            cv2.CAP_PROP_FRAME_WIDTH,  LARGURA_CAPTURA,
            cv2.CAP_PROP_FRAME_HEIGHT, ALTURA_CAPTURA,
            cv2.CAP_PROP_FPS, 30])

    def dshow():
        c = cv2.VideoCapture(0, cv2.CAP_DSHOW)
        c.set(cv2.CAP_PROP_FRAME_WIDTH,  LARGURA_CAPTURA)
        c.set(cv2.CAP_PROP_FRAME_HEIGHT, ALTURA_CAPTURA)
        c.set(cv2.CAP_PROP_FPS, 30)
        # Por ULTIMO: mudar o tamanho depois desfaz o MJPG, e sem ele a webcam
        # cai para 10 quadros por segundo em 720p
        c.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*"MJPG"))
        return c

    for nome, abrir in (("Media Foundation", msmf), ("DirectShow", dshow)):
        try:
            camera = abrir()
        except cv2.error:
            continue
        if camera.isOpened():
            for _ in range(20):
                ok, quadro = camera.read()
                if ok and quadro is not None:
                    return camera, quadro, nome
        camera.release()
    return None, None, None


class Captura(threading.Thread):
    """Le a webcam sem parar e guarda so o quadro mais novo: se a deteccao
    atrasar, ela pula quadros em vez de acumular atraso."""

    def __init__(self, camera):
        super().__init__(daemon=True)
        self.camera = camera
        self.aviso  = threading.Condition()
        self.quadro = None

    def run(self):
        ultima = None
        while True:
            ok, quadro = self.camera.read()
            if not ok:
                time.sleep(0.01)
                continue
            # Com pouca luz o driver REPETE quadros para completar 30 por
            # segundo. Repetido nao traz informacao: nao vale detectar de novo.
            amostra = quadro[::16, ::16].copy()
            if ultima is not None and np.array_equal(amostra, ultima):
                continue
            ultima = amostra
            with self.aviso:
                self.quadro = quadro
                self.aviso.notify()

    def proximo(self, espera=1.0):
        with self.aviso:
            if self.quadro is None:
                self.aviso.wait(espera)
            quadro, self.quadro = self.quadro, None
            return quadro


# ── Video para o Unity ───────────────────────────────────────────────────────

class EnvioDeVideo(threading.Thread):
    """Manda a imagem inteira por TCP, sem JPEG. Roda a parte para que um jogo
    lento ou fechado nunca segure o rastreamento.

    Pacote: b'DEV1' + largura + altura (int32) + pixels RGB, de baixo para
    cima, que e a ordem das texturas do Unity."""

    def __init__(self):
        super().__init__(daemon=True)
        self.aviso  = threading.Condition()
        self.quadro = None

    def enviar(self, quadro):
        with self.aviso:
            self.quadro = quadro
            self.aviso.notify()

    def run(self):
        while True:
            try:
                conexao = socket.create_connection((IP_UNITY, PORTA_VIDEO), 2.0)
            except OSError:
                time.sleep(0.3)      # jogo ainda nao abriu: tenta de novo
                continue
            try:
                with conexao:
                    conexao.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
                    while True:
                        with self.aviso:
                            while self.quadro is None:
                                self.aviso.wait()
                            quadro, self.quadro = self.quadro, None
                        rgb = cv2.cvtColor(cv2.flip(quadro, 0), cv2.COLOR_BGR2RGB)
                        alt, larg = rgb.shape[:2]
                        conexao.sendall(struct.pack("<4sii", b"DEV1", larg, alt))
                        conexao.sendall(rgb.data)
            except OSError:
                pass                 # jogo fechou: volta a esperar por ele


# ── Programa ─────────────────────────────────────────────────────────────────

def principal():
    print("=" * 60)
    print("  RASTREADOR DE MAOS - DitadoEstrelado (MediaPipe/Google)")
    print("=" * 60)

    if not os.path.exists(MODELO):
        print("ERRO: modelo 'hand_landmarker.task' nao encontrado em:", PASTA)
        return

    rastreador = RastreadorDeMao()
    print("[OK] Detector MediaPipe carregado (modelo local, offline)")

    camera, quadro, via = abrir_camera()
    if camera is None:
        print("ERRO: nao consegui abrir a webcam.")
        print("Dica: feche o Unity (se estiver em Play) e outros apps de camera.")
        return
    print(f"[OK] Webcam aberta: {quadro.shape[1]}x{quadro.shape[0]} ({via})")

    captura = Captura(camera)
    video   = EnvioDeVideo()
    captura.start()
    video.start()

    soquete = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    print(f"[OK] Enviando para o Unity em {IP_UNITY}:{PORTA_LANDMARKS} (pontos) e :{PORTA_VIDEO} (video)")
    print()
    print(">>> Deixe esta janela ABERTA e de Play no Unity. (Ctrl+C encerra) <<<")
    print()

    inicio = time.perf_counter()
    quadros = detecoes = 0
    gasto = 0.0
    ultimo_relatorio = inicio
    avisou_luz = False

    while True:
        quadro = captura.proximo()
        if quadro is None:
            continue

        antes = time.perf_counter()
        achado = rastreador.processar(quadro, int((antes - inicio) * 1000))
        gasto += time.perf_counter() - antes

        confianca = 0.0
        pontos = np.zeros((21, 3))
        if achado is not None:
            confianca, pontos = achado
            pontos[:, 1] = 1.0 - pontos[:, 1]  # Unity usa Y para CIMA
            detecoes += 1

        # Pacote binario: byte magico 'M' + confianca + 63 floats
        soquete.sendto(struct.pack("<Bf63f", 0x4D, confianca, *pontos.ravel()),
                       (IP_UNITY, PORTA_LANDMARKS))
        video.enviar(quadro)

        # ── Relatorio no console a cada 5s ──────────────────────────────
        quadros += 1
        agora = time.perf_counter()
        if agora - ultimo_relatorio >= 5.0:
            fps = quadros / (agora - ultimo_relatorio)
            print(f"  {fps:5.1f} fps | deteccao {1000 * gasto / quadros:4.1f} ms | "
                  f"mao detectada em {100.0 * detecoes / quadros:4.1f}% dos quadros")
            if fps < 20 and not avisou_luz:
                avisou_luz = True
                print("  Dica: pouca luz deixa a webcam lenta. Ilumine o rosto e "
                      "as maos para o rastreamento ficar mais agil.")
            quadros = detecoes = 0
            gasto = 0.0
            ultimo_relatorio = agora


if __name__ == "__main__":
    try:
        principal()
    except KeyboardInterrupt:
        print("\nEncerrado pelo usuario. Ate mais!")
