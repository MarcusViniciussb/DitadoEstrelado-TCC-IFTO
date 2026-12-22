using UnityEngine;
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

// RastreadorExterno: recebe os pontos da mão (UDP) e o vídeo (TCP) enviados
// pelo script Python (RastreadorPython/rastreador_maos.py) em 127.0.0.1.
// É comunicação interna do próprio PC - funciona 100% offline.
//
// O vídeo vai por TCP porque um quadro em alta definição não cabe num pacote
// UDP. Ele chega sem compressão: a imagem não perde nitidez e o jogo não gasta
// tempo descomprimindo JPEG.
//
// O ControladorCamera consulta este componente: se o Python estiver rodando,
// usa ele (MediaPipe completo); senão, usa o rastreador interno antigo.
public class RastreadorExterno : MonoBehaviour
{
    [Header("Portas (iguais as do script Python)")]
    public int portaLandmarks = 5052;
    public int portaVideo    = 5053;

    [Header("Sem pacotes por este tempo = rastreador desligado")]
    public float tempoMaximoSemSinal = 1.5f;

    // ── O que o resto do jogo lê ─────────────────────────────────────────────
    public bool      Ativo  => Time.realtimeSinceStartup - tempoUltimoPacote < tempoMaximoSemSinal;
    public float     Score  { get; private set; }
    public Vector3[] Pontos { get; private set; } = new Vector3[21];
    public Texture2D Video  { get; private set; }

    // ── Recepção em segundo plano ────────────────────────────────────────────
    private UdpClient udpLandmarks;
    private TcpListener escutaVideo;
    private TcpClient   conexaoVideo;
    private Thread    threadLandmarks;
    private Thread    threadVideo;
    private readonly object trava = new object();
    private byte[] pacoteLandmarks;
    private bool   novoLandmarks;

    // Três quadros se revezam: um sendo recebido, o mais novo já completo e um
    // em uso pela textura. Assim ninguém espera por ninguém.
    private class Quadro { public int largura, altura; public byte[] pixels; }
    private Quadro quadroPronto = new Quadro();
    private Quadro quadroEmUso  = new Quadro();
    private bool   novoVideo;
    const int LADO_MAXIMO = 4096; // cabeçalho com mais que isto está corrompido

    private volatile bool rodando;
    private float tempoUltimoPacote = -999f;

    void Awake()
    {
        rodando = true;
        try
        {
            udpLandmarks = new UdpClient(portaLandmarks);
            escutaVideo  = new TcpListener(IPAddress.Loopback, portaVideo);
            escutaVideo.Start();
        }
        catch (Exception e)
        {
            Debug.LogWarning("RastreadorExterno: nao consegui abrir as portas (" + e.Message + ")");
            enabled = false;
            return;
        }

        // Threads de fundo: ficam bloqueadas esperando pacotes, sem travar o jogo
        threadLandmarks = new Thread(LacoDosPontos) { IsBackground = true };
        threadVideo     = new Thread(LacoDoVideo)   { IsBackground = true };
        threadLandmarks.Start();
        threadVideo.Start();
    }

    void LacoDosPontos()
    {
        IPEndPoint origem = new IPEndPoint(IPAddress.Any, 0);
        while (rodando)
        {
            try
            {
                byte[] dados = udpLandmarks.Receive(ref origem);
                lock (trava) { pacoteLandmarks = dados; novoLandmarks = true; }
            }
            catch { /* socket fechado ao sair - normal */ }
        }
    }

    // Quadro: "DEV1" + largura + altura (int32) + pixels RGB de baixo para cima
    void LacoDoVideo()
    {
        var cabecalho  = new byte[12];
        var recebendo  = new Quadro();
        while (rodando)
        {
            try
            {
                using (var conexao = escutaVideo.AcceptTcpClient())
                {
                    conexaoVideo = conexao;
                    conexao.ReceiveBufferSize = 4 * 1024 * 1024;
                    var fluxo = conexao.GetStream();
                    while (rodando && LerTudo(fluxo, cabecalho, cabecalho.Length))
                    {
                        int largura = BitConverter.ToInt32(cabecalho, 4);
                        int altura  = BitConverter.ToInt32(cabecalho, 8);
                        if (cabecalho[0] != 'D' || cabecalho[1] != 'E' ||
                            cabecalho[2] != 'V' || cabecalho[3] != '1' ||
                            largura < 16 || largura > LADO_MAXIMO ||
                            altura  < 16 || altura  > LADO_MAXIMO)
                            break; // não é o nosso rastreador: derruba a conexão

                        int bytes = largura * altura * 3;
                        if (recebendo.pixels == null || recebendo.pixels.Length != bytes)
                            recebendo.pixels = new byte[bytes];
                        recebendo.largura = largura;
                        recebendo.altura  = altura;
                        if (!LerTudo(fluxo, recebendo.pixels, bytes)) break;

                        lock (trava)
                        {
                            var anterior = quadroPronto;
                            quadroPronto = recebendo;
                            recebendo    = anterior;
                            novoVideo    = true;
                        }
                    }
                }
            }
            catch
            {
                // Rastreador fechou ou o jogo esta saindo. A pausa evita girar
                // em falso caso a escuta tenha sido encerrada.
                if (rodando) Thread.Sleep(100);
            }
        }
    }

    static bool LerTudo(NetworkStream fluxo, byte[] destino, int quantos)
    {
        int lidos = 0;
        while (lidos < quantos)
        {
            int n = fluxo.Read(destino, lidos, quantos - lidos);
            if (n <= 0) return false; // conexão encerrada
            lidos += n;
        }
        return true;
    }

    void Update()
    {
        // Copia os pacotes mais recentes (com trava, pois vêm de outra thread)
        byte[] lm = null;
        bool chegouVideo;
        lock (trava)
        {
            if (novoLandmarks) { lm = pacoteLandmarks; novoLandmarks = false; }
            chegouVideo = novoVideo;
            if (novoVideo)
            {
                var anterior = quadroEmUso;
                quadroEmUso  = quadroPronto;
                quadroPronto = anterior;
                novoVideo    = false;
            }
        }

        // Pacote de pontos: byte 'M' (0x4D) + confiança + 21 × (x,y,z) float32
        if (lm != null && lm.Length >= 1 + 4 + 21 * 12 && lm[0] == 0x4D)
        {
            Score = BitConverter.ToSingle(lm, 1);
            for (int i = 0; i < 21; i++)
            {
                int b = 5 + i * 12;
                Pontos[i] = new Vector3(
                    BitConverter.ToSingle(lm, b),
                    BitConverter.ToSingle(lm, b + 4),
                    BitConverter.ToSingle(lm, b + 8));
            }
            tempoUltimoPacote = Time.realtimeSinceStartup;
        }

        if (chegouVideo)
        {
            if (Video == null || Video.width != quadroEmUso.largura ||
                                 Video.height != quadroEmUso.altura)
            {
                if (Video != null) Destroy(Video);
                Video = new Texture2D(quadroEmUso.largura, quadroEmUso.altura,
                                      TextureFormat.RGB24, false)
                {
                    wrapMode   = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
            }
            Video.LoadRawTextureData(quadroEmUso.pixels);
            Video.Apply(false);
        }
    }

    void OnDestroy()
    {
        rodando = false;
        udpLandmarks?.Close();
        escutaVideo?.Stop();
        conexaoVideo?.Close();
        if (Video != null) Destroy(Video);
    }
}
