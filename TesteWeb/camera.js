// Camera e rastreamento da mao no navegador (MediaPipe Hand Landmarker, o mesmo
// modelo e a mesma versao usados no jogo). Nenhuma imagem sai do aparelho.
import { FilesetResolver, HandLandmarker }
  from "https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@0.10.35/vision_bundle.mjs";

const WASM   = "https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@0.10.35/wasm";
const MODELO = "dados/hand_landmarker.task";
const OSSOS  = [[0,1],[1,2],[2,3],[3,4],[0,5],[5,6],[6,7],[7,8],[5,9],[9,10],[10,11],[11,12],
  [9,13],[13,14],[14,15],[15,16],[13,17],[0,17],[17,18],[18,19],[19,20]];

// Valores de Assets/ControladorCamera.cs
const PARA_ACHAR = 0.6, PARA_MANTER = 0.45, TOLERANCIA = 250;
const JANELA = 1400, PASSO_DA_JANELA = 1000 / 15;

export class Camera {
  constructor(tela) {
    this.tela = tela;
    this.video = Object.assign(document.createElement("video"), { muted: true, playsInline: true });
    this.maoVista = false;
    this.pontos = null;          // ultima mao lida (63 numeros, Y para cima)
    this.janela = [];            // movimento recente
    this.tempos = [];
    this.quadros = 0;            // quadros processados desde o inicio
    this.quadrosComMao = 0;
    this.ultimoQuadro = 0;
    this.instantes = [];
    this.luz = 255;
  }

  async abrir() {
    if (!navigator.mediaDevices?.getUserMedia) throw new Error("sem-camera");
    this.arquivos ??= await FilesetResolver.forVisionTasks(WASM);
    this.detector ??= await this.#criar();
    await this.#ligar();
    if (!this.rodando) { this.rodando = true; this.#laco(); }
  }

  async #ligar() {
    this.fluxo = await navigator.mediaDevices.getUserMedia({
      audio: false,
      video: { facingMode: "user", width: { ideal: 640 }, height: { ideal: 480 }, frameRate: { ideal: 30 } }
    });
    this.video.srcObject = this.fluxo;
    await this.video.play();
  }

  fechar() {
    this.rodando = false;
    this.fluxo?.getTracks().forEach(t => t.stop());
  }

  // Sempre no processador: ali os pontos saem iguais aos do jogo. Na placa de
  // video eles mudam ate 10 pixels, o bastante para trocar a letra lida.
  #criar() {
    return HandLandmarker.createFromOptions(this.arquivos, {
      baseOptions: { modelAssetPath: MODELO, delegate: "CPU" },
      runningMode: "VIDEO", numHands: 1,
      minHandDetectionConfidence: 0.5, minHandPresenceConfidence: 0.5, minTrackingConfidence: 0.5
    });
  }

  get fps() {
    const t = this.instantes;
    return t.length < 2 ? 0 : 1000 * (t.length - 1) / (t.at(-1) - t[0]);
  }
  get aspecto() { return this.tela.width / this.tela.height; }

  esquecerMovimento() { this.janela = []; this.tempos = []; }

  // Um passo por quadro NOVO da camera
  #laco() {
    if (!this.rodando) return;
    const v = this.video, passo = () => { if (v.readyState >= 2) this.#processar(); this.#laco(); };
    if (v.requestVideoFrameCallback) v.requestVideoFrameCallback(passo);
    else setTimeout(() => requestAnimationFrame(passo), 20);
  }

  #processar() {
    const v = this.video, tela = this.tela, agora = performance.now();
    // Quadro mais largo que 4:3 perde as laterais: o detector de palma encolhe
    // a imagem, e a mao chegaria la pequena demais
    const larg = Math.min(v.videoWidth, Math.round(v.videoHeight * 4 / 3)), alt = v.videoHeight;
    const escala = Math.min(1, 640 / Math.max(larg, alt));
    const w = Math.round(larg * escala), h = Math.round(alt * escala);
    if (tela.width !== w || tela.height !== h) { tela.width = w; tela.height = h; }
    const c = tela.getContext("2d", { willReadFrequently: true });
    c.drawImage(v, (v.videoWidth - larg) / 2, 0, larg, alt, 0, 0, w, h);

    const r = this.detector.detectForVideo(tela, agora);
    this.instantes.push(agora);
    if (this.instantes.length > 30) this.instantes.shift();
    this.quadros++;
    this.ultimoQuadro = agora;
    if (this.quadros % 30 === 1) this.#medirLuz(c, w, h);

    const nota = r.landmarks.length ? r.handedness[0][0].score : 0;
    const vista = nota >= (this.maoVista ? PARA_MANTER : PARA_ACHAR);
    if (vista) this.vistaEm = agora;
    else if (this.maoVista && agora - this.vistaEm < TOLERANCIA) return;  // falha passageira
    this.maoVista = vista;
    if (!vista) { this.pontos = null; this.esquecerMovimento(); return; }

    this.quadrosComMao++;
    const p = new Float64Array(63);
    r.landmarks[0].forEach((m, i) => { p[3*i] = m.x; p[3*i+1] = 1 - m.y; p[3*i+2] = m.z; });
    this.pontos = p;
    if (agora - (this.tempos.at(-1) ?? -Infinity) >= PASSO_DA_JANELA) {
      this.janela.push(p); this.tempos.push(agora);
      while (this.tempos[0] < agora - JANELA) { this.tempos.shift(); this.janela.shift(); }
    }
    this.#desenhar(c, r.landmarks[0], w, h);
  }

  #medirLuz(c, w, h) {
    const d = c.getImageData(0, 0, w, h).data;
    let soma = 0, n = 0;
    for (let i = 0; i < d.length; i += 4 * 97) { soma += (d[i] + d[i+1] + d[i+2]) / 3; n++; }
    this.luz = soma / n;
  }

  #desenhar(c, m, w, h) {
    c.lineWidth = Math.max(2, w / 210); c.strokeStyle = "#22d3c5"; c.fillStyle = "#fff";
    c.beginPath();
    for (const [a, b] of OSSOS) { c.moveTo(m[a].x * w, m[a].y * h); c.lineTo(m[b].x * w, m[b].y * h); }
    c.stroke();
    for (const q of m) { c.beginPath(); c.arc(q.x * w, q.y * h, w / 180, 0, 7); c.fill(); }
  }
}
