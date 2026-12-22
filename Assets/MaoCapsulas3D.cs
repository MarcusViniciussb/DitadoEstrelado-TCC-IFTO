using UnityEngine;
using System.Collections.Generic;

// MaoCapsulas3D: mao 3D usada no modo "Aprenda os sinais" no lugar do desenho
// de referencia.
//
// Nao ha modelo de terceiros nem malha. A mao e uma superficie unica e lisa,
// calculada no shader MaoCapsula a partir de 21 articulacoes. Quem diz onde
// elas estao e a PoseDaMao: ossos de tamanho fixo e juntas que so dobram ate
// onde uma mao dobra. As poses e os movimentos de cada letra ficam em
// SinaisLibras3D.
//
// A mao aparece SEM espelho: e a mao direita de uma pessoa de frente para quem
// olha, como nos desenhos de Resources/SinaisLibras.
//
// Ela fica longe do cenario, numa camada propria, e uma camera so dela
// desenha numa RenderTexture (Textura), exibida pela interface.
//
// Uso:
//   TocarLetra(letra)         anima de mao aberta ate a letra, em laco
//   MostrarPontos(pontos)     mostra 21 pontos avulsos (ex.: pontos ao vivo)
public class MaoCapsulas3D : MonoBehaviour
{
    [Header("Pontos do banco para o espaco 3D (so em MostrarPontos)")]
    [Tooltip("O eixo X do banco e fracao da LARGURA do quadro 4:3 e o Y, da ALTURA: este fator devolve a proporcao real da mao")]
    public float escalaHorizontal = 4f / 3f;
    [Tooltip("A profundidade do MediaPipe vem achatada. 2,6 foi o valor que deixou o comprimento dos ossos mais constante entre as amostras do banco")]
    public float escalaProfundidade = 2.6f;
    [Tooltip("Desligado: a mao direita de uma pessoa de frente, como nos desenhos. Ligado: como num espelho")]
    public bool espelhar = false;

    [Header("Formato da mao")]
    [Tooltip("Grossura dos dedos e da palma")]
    [Range(0.6f, 1.4f)] public float grossura = 1.18f;
    [Tooltip("Afasta os dedos na palma para caberem mais grossos (1 = como no banco)")]
    [Range(1f, 1.6f)] public float larguraDaPalma = 1.38f;
    [Tooltip("Tamanho dos dedos (1 = como no banco)")]
    [Range(0.7f, 1.1f)] public float tamanhoDosDedos = 0.86f;

    [Header("Animacao (segundos)")]
    public float esperaNaMaoAberta = 0.4f;
    public float duracaoAteALetra  = 1.1f;
    public float pausaNaLetra      = 2.0f;
    [Tooltip("Letras com movimento: parada na posicao inicial, antes de mover")]
    public float pausaAntesDoMovimento = 0.45f;
    [Tooltip("Letras com movimento: parada na posicao final")]
    public float pausaDepoisDoMovimento = 1.1f;
    public float duracaoDaVolta    = 0.8f;

    [Header("Camera")]
    [Tooltip("Giro em torno do eixo vertical (graus). Um pouco do lado do polegar, para ele nunca sumir atras dos dedos")]
    public float giroHorizontal = 8f;
    [Tooltip("Inclinacao da camera, de cima para baixo (graus)")]
    public float giroVertical   = 8f;
    public float campoDeVisao   = 22f;

    [Header("Cores")]
    public Color corPele     = new Color(1.00f, 0.80f, 0.64f, 1f);
    public Color corSombra   = new Color(0.86f, 0.50f, 0.38f, 1f);
    public Color corRubor    = new Color(1.00f, 0.56f, 0.48f, 1f);
    public Color corUnha     = new Color(1.00f, 0.88f, 0.84f, 1f);
    public Color corManga    = new Color(0.20f, 0.45f, 0.92f, 1f);
    public Color corPunho    = new Color(0.96f, 0.97f, 1.00f, 1f);
    public Color corContorno = new Color(0.36f, 0.17f, 0.13f, 1f);
    [Tooltip("Traco que a ponta do dedo deixa no Z, letra desenhada no ar")]
    public Color corRastro   = new Color(1.00f, 0.85f, 0.25f, 1f);

    public RenderTexture Textura { get; private set; }

    // Camada exclusiva da mao (as outras cameras deixam de ve-la)
    const int CAMADA = 31;
    // Longe do cenario do jogo, para nenhuma outra camera enxergar a mao
    static readonly Vector3 POSICAO_DO_ESTUDIO = new Vector3(0f, -1000f, 0f);

    // Raio em cada articulacao, na unidade "pulso ate a base do dedo medio = 1"
    static readonly float[] RAIO =
    {
        0.185f,                              // 0 pulso
        0.170f, 0.150f, 0.132f, 0.112f,      // polegar
        0.128f, 0.122f, 0.114f, 0.102f,      // indicador
        0.130f, 0.124f, 0.116f, 0.103f,      // medio
        0.126f, 0.119f, 0.111f, 0.099f,      // anelar
        0.116f, 0.107f, 0.099f, 0.089f       // minimo
    };

    // Tamanho medio de cada osso dos dedos (indice = articulacao da ponta do
    // osso; o osso liga i-1 a i). Medianas medidas no banco do projeto.
    static readonly float[] comprimento =
    {
        0f, 0f, 0.396f, 0.326f, 0.299f,
        0f, 0.486f, 0.321f, 0.246f,
        0f, 0.565f, 0.352f, 0.253f,
        0f, 0.544f, 0.313f, 0.243f,
        0f, 0.414f, 0.227f, 0.202f
    };

    // ── Desenho ─────────────────────────────────────────────────────────────
    Transform raizDaMao;
    Transform painel;          // retangulo que cobre a imagem da camera
    Camera    camera3D;
    Material  material;
    Vector4   voltaDaMao;      // esfera que envolve a mao (centro e raio)
    readonly Vector4[] trechosDaPalma = new Vector4[12];
    readonly Vector4[] dedos     = new Vector4[20];
    readonly Vector4[] limites   = new Vector4[5];
    readonly Vector4[] unhaPos   = new Vector4[5];
    readonly Vector4[] unhaCima  = new Vector4[5];
    readonly Vector4[] unhaEixo  = new Vector4[5];

    // ── Estado da animacao ──────────────────────────────────────────────────
    readonly Vector3[] pontosDaPose = new Vector3[21];
    readonly Vector3[] dorsosDaPose = new Vector3[5];
    SinaisLibras3D.Sinal sinal;    // letra em exibicao
    bool  tocando = false;
    float inicioDoCiclo = 0f;

    // Caminho da ponta do dedo nas letras desenhadas no ar (J e Z)
    const int PONTOS_DO_RASTRO = 24;
    readonly Vector3[] caminhoDoRastro = new Vector3[PONTOS_DO_RASTRO];
    readonly Vector4[] rastroNaImagem  = new Vector4[PONTOS_DO_RASTRO];
    float quantoDoRastro = 0f;     // 0 = nada desenhado, 1 = caminho inteiro
    float forcaDoRastro  = 0f;     // some aos poucos no fim do ciclo

    // ── Enquadramento e giro da camera ──────────────────────────────────────
    // Um enquadramento para a mao aberta e outro para a letra: a camera
    // passa de um ao outro junto com a mao, entao uma letra que aponta para
    // baixo (Q, M, N) nao fica pequena so porque a mao aberta aponta para cima
    struct Enquadramento
    {
        public Vector3 centro;
        public float distancia, meiaAbertura;
    }
    Enquadramento enqAberto, enqLetra;
    float pesoDaLetra = 0f; // 0 = enquadra a mao aberta, 1 = a letra
    float recuoNoCaminho = 0f; // quanto a camera recua entre uma e outra
    float   giroExtraH = 0f, giroExtraV = 0f; // vindo do arraste do usuario
    bool    arrastando = false;
    float   tempoDoUltimoArraste = -100f;

    // ════════════════════════════════════════════════════════════════════════
    //  Criacao
    // ════════════════════════════════════════════════════════════════════════

    // O aparelho consegue desenhar a mao? Se nao, a tela usa o desenho 2D
    public static bool Disponivel
    {
        get
        {
            var shader = Shader.Find("DitadoEstrelado/MaoCapsula");
            return shader != null && shader.isSupported;
        }
    }

    public static MaoCapsulas3D Criar(int tamanhoDaTextura)
    {
        var go = new GameObject("MaoCapsulas3D");
        go.transform.position = POSICAO_DO_ESTUDIO;
        var mao = go.AddComponent<MaoCapsulas3D>();
        mao.Construir(tamanhoDaTextura);
        return mao;
    }

    void Construir(int tamanhoDaTextura)
    {
        var go = new GameObject("Mao");
        go.layer = CAMADA;
        raizDaMao = go.transform;
        raizDaMao.SetParent(transform, false);

        material = new Material(Shader.Find("DitadoEstrelado/MaoCapsula"));

        // Camera exclusiva, com fundo transparente
        Textura = new RenderTexture(tamanhoDaTextura, tamanhoDaTextura, 0,
                                    RenderTextureFormat.ARGB32);
        Textura.name = "MaoCapsulas3D";
        Textura.Create();

        var cgo = new GameObject("CameraDaMao");
        cgo.transform.SetParent(transform, false);
        camera3D = cgo.AddComponent<Camera>();
        camera3D.clearFlags      = CameraClearFlags.SolidColor;
        camera3D.backgroundColor = new Color(0f, 0f, 0f, 0f);
        camera3D.cullingMask     = 1 << CAMADA;
        camera3D.fieldOfView     = campoDeVisao;
        camera3D.nearClipPlane   = 0.05f;
        camera3D.farClipPlane    = 60f;
        camera3D.depth           = -50f;
        camera3D.allowHDR        = false;
        camera3D.targetTexture   = Textura;

        // Retangulo preso a camera, onde o shader desenha a mao
        var quadro = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Descartar(quadro.GetComponent<Collider>());
        quadro.name  = "Painel";
        quadro.layer = CAMADA;
        painel = quadro.transform;
        painel.SetParent(cgo.transform, false);
        painel.localPosition = Vector3.forward;
        var r = quadro.GetComponent<MeshRenderer>();
        r.sharedMaterial    = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows    = false;

        // As demais cameras deixam de ver a camada da mao
        foreach (var outra in Camera.allCameras)
            if (outra != camera3D) outra.cullingMask &= ~(1 << CAMADA);

        enqAberto = enqLetra = Enquadrar(new List<PoseDaMao> { SinaisLibras3D.Aberta });
        AplicarPose(SinaisLibras3D.Aberta);
        PosicionarCamera();
    }

    void OnDestroy()
    {
        if (camera3D != null) camera3D.targetTexture = null;
        if (Textura != null) { Textura.Release(); Descartar(Textura); }
        Descartar(material);
    }

    static void Descartar(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o);
        else                       DestroyImmediate(o);
    }

    // Liga e desliga a camera junto com a tela que exibe a mao
    public void Exibir(bool visivel)
    {
        gameObject.SetActive(visivel);
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Pontos do banco -> pose 3D
    // ════════════════════════════════════════════════════════════════════════

    // Converte pontos no formato do banco (relativos ao pulso, X e Y
    // normalizados no quadro 4:3, Z do MediaPipe) para o espaco da mao:
    // pulso na origem, proporcao real dos eixos e tamanho "pulso ate a base
    // do dedo medio = 1", como NormalizarEscala do ReconhecedorLibras.
    public Vector3[] Corrigir(Vector3[] pontos)
    {
        var p = new Vector3[21];
        Vector3 pulso = pontos[0];
        for (int i = 0; i < 21; i++)
        {
            Vector3 r = pontos[i] - pulso;
            p[i] = new Vector3(-r.x * escalaHorizontal, r.y, r.z * escalaProfundidade);
        }
        float tamanho = p[9].magnitude;
        if (tamanho < 0.0001f) tamanho = 1f;
        for (int i = 0; i < 21; i++) p[i] /= tamanho;
        return p;
    }

    // Refaz cada dedo a partir da base com o tamanho medio de cada osso,
    // aproveitando so a direcao gravada. A pose continua a mesma, mas os
    // dedos deixam de "esticar e encolher" com o ruido da profundidade.
    Vector3[] FixarComprimentos(Vector3[] p)
    {
        var q = (Vector3[])p.Clone();
        for (int i = 2; i < 21; i++)
        {
            if (i % 4 == 1) continue; // 5, 9, 13 e 17 sao da palma
            Vector3 dir = p[i] - p[i - 1];
            if (dir.sqrMagnitude < 1e-8f) dir = q[i - 1] - q[0];
            q[i] = q[i - 1] + dir.normalized * comprimento[i];
        }
        return q;
    }

    // Proporcoes de mao cheinha: alarga a palma e encurta um pouco os dedos.
    // Cada dedo se desloca inteiro com a sua base, e o polegar acompanha o
    // indicador, para as pontas que se tocam (F, D, O) continuarem se tocando.
    Vector3[] DarForma(Vector3[] corrigida)
    {
        Vector3[] p = FixarComprimentos(corrigida);
        Vector3 lado = GiroDaPalma(p) * Vector3.right;
        var q = new Vector3[21];
        q[0] = p[0];
        for (int b = 1; b < 21; b += 4)
        {
            float x = Vector3.Dot(p[b == 1 ? 5 : b] - p[0], lado);
            q[b] = p[b] + lado * (x * (larguraDaPalma - 1f));
            for (int i = b + 1; i < b + 4; i++)
                q[i] = q[i - 1] + (p[i] - p[i - 1]) * tamanhoDosDedos;
        }
        return q;
    }

    // Orientacao da palma: Y do pulso para a base do dedo medio, X para o
    // lado do indicador, Z para fora do plano da palma
    static Quaternion GiroDaPalma(Vector3[] p)
    {
        Vector3 cima = p[9] - p[0];
        Vector3 lado = p[5] - p[17];
        if (cima.sqrMagnitude < 1e-8f) cima = Vector3.up;
        cima.Normalize();
        lado -= cima * Vector3.Dot(lado, cima);
        if (lado.sqrMagnitude < 1e-8f) lado = Vector3.right;
        Vector3 frente = Vector3.Cross(lado.normalized, cima);
        return Quaternion.LookRotation(frente, cima);
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Reproducao
    // ════════════════════════════════════════════════════════════════════════

    // Anima a mao: aberta, vai ate a letra, faz o movimento (se houver), pausa,
    // volta e repete. Devolve false se a letra nao tiver sinal cadastrado.
    public bool TocarLetra(string letra)
    {
        sinal = SinaisLibras3D.Obter(letra);
        if (sinal == null) { tocando = false; return false; }

        enqAberto = Enquadrar(new List<PoseDaMao> { SinaisLibras3D.Aberta });

        // A camera enquadra o movimento inteiro: a mao anda dentro da imagem
        var poses = new List<PoseDaMao>();
        int n = (sinal.movimento != null) ? PONTOS_DO_RASTRO : 1;
        for (int i = 0; i < n; i++)
        {
            var pose = sinal.Pose(i / Mathf.Max(1f, n - 1f));
            poses.Add(pose);
            if (sinal.pontoDoRastro > 0)
            {
                Montar(pose);
                caminhoDoRastro[i] = pontosDaPose[sinal.pontoDoRastro];
            }
        }
        enqLetra = Enquadrar(poses);
        recuoNoCaminho = CalcularRecuo();

        tocando = true;
        inicioDoCiclo = Time.unscaledTime;
        MostrarNoInstante(0f);
        PosicionarCamera();
        return true;
    }

    // Mostra 21 pontos avulsos (para um futuro modo ao vivo, por exemplo).
    // Pontos no formato do banco: os 21 pontos da mao, de preferencia ja
    // relativos ao pulso (se nao estiverem, o pulso e descontado aqui).
    // No celular, converta antes para o formato do banco (quadro 4:3), como
    // faz o ReconhecedorLibras.
    public void MostrarPontos(Vector3[] pontos)
    {
        if (pontos == null || pontos.Length < 21) return;
        tocando = false;
        pesoDaLetra = 0f; // enquadramento do tamanho de uma mao aberta
        forcaDoRastro = 0f;

        Vector3[] p = DarForma(Corrigir(pontos));
        Quaternion giro = GiroDaPalma(p);
        for (int d = 0; d < 5; d++)
        {
            // Sem as juntas, o dorso da ponta e deduzido do eixo de dobra: o
            // que atravessa a mao nos dedos e, no polegar, um inclinado
            Vector3 lado = giro * Vector3.right, cima = giro * Vector3.up, frente = giro * Vector3.forward;
            Vector3 eixo = (p[d * 4 + 4] - p[d * 4 + 3]).normalized;
            dorsosDaPose[d] = (d == 0)
                ? 0.8f * (Vector3.Dot(eixo, cima) * lado - Vector3.Dot(eixo, lado) * cima)
                + 0.6f * (Vector3.Dot(eixo, frente) * lado - Vector3.Dot(eixo, lado) * frente)
                : Vector3.Dot(eixo, frente) * cima - Vector3.Dot(eixo, cima) * frente;
            if (dorsosDaPose[d].sqrMagnitude < 1e-6f) dorsosDaPose[d] = -frente;
            dorsosDaPose[d].Normalize();
        }
        EnviarAoShader(p, dorsosDaPose, giro, giro * Vector3.down);
    }

    // Mostra a letra atual no instante dado do ciclo (em segundos)
    public void MostrarInstante(float segundos)
    {
        if (sinal == null) return;
        tocando = false;
        MostrarNoInstante(segundos);
        PosicionarCamera();
    }

    public float DuracaoDoCiclo
    {
        get
        {
            float soma = esperaNaMaoAberta + duracaoAteALetra + duracaoDaVolta;
            if (sinal == null || sinal.movimento == null) return soma + pausaNaLetra;
            return soma + pausaAntesDoMovimento + sinal.duracao + pausaDepoisDoMovimento;
        }
    }

    void MostrarNoInstante(float t)
    {
        float ciclo = DuracaoDoCiclo;
        if (ciclo > 0f) t = Mathf.Repeat(t, ciclo);

        PoseDaMao aberta = SinaisLibras3D.Aberta;
        quantoDoRastro = 0f;
        forcaDoRastro  = 0f;
        pesoDaLetra    = 0f;

        // 1. Mao aberta
        if (t < esperaNaMaoAberta) { AplicarPose(aberta); return; }
        t -= esperaNaMaoAberta;

        // 2. Vai ate a letra
        if (t < duracaoAteALetra)
        {
            pesoDaLetra = Suave(t / duracaoAteALetra);
            AplicarPose(Passar(aberta, sinal.Pose(0f), t / duracaoAteALetra));
            return;
        }
        t -= duracaoAteALetra;
        pesoDaLetra = 1f;

        // 3. Letra parada, ou o movimento entre duas pausas curtas
        float m = 0f;
        if (sinal.movimento == null)
        {
            if (t < pausaNaLetra) { AplicarPose(sinal.Pose(0f)); return; }
            t -= pausaNaLetra;
        }
        else
        {
            float total = pausaAntesDoMovimento + sinal.duracao + pausaDepoisDoMovimento;
            m = Mathf.Clamp01((t - pausaAntesDoMovimento) / sinal.duracao);
            quantoDoRastro = m;
            forcaDoRastro  = (sinal.pontoDoRastro > 0) ? 1f : 0f;
            if (t < total) { AplicarPose(sinal.Pose(m)); return; }
            t -= total;
            m = 1f;
        }

        // 4. Volta a abrir (o caminho de ida, de tras para a frente)
        float volta = Mathf.Clamp01(t / duracaoDaVolta);
        pesoDaLetra    = 1f - Suave(volta);
        forcaDoRastro *= Mathf.Clamp01(1f - volta * 2.5f);
        AplicarPose(Passar(aberta, sinal.Pose(m), 1f - volta));
    }

    // Da mao aberta (0) ate a letra (1). O polegar que fecha por cima dos
    // dedos espera por eles; o que fica por baixo vai na frente
    PoseDaMao Passar(PoseDaMao aberta, PoseDaMao letra, float t)
    {
        float dedos   = Suave(t / 0.72f);
        float polegar = Suave((t - 0.40f) / 0.60f);
        if (sinal.polegarPrimeiro)
        {
            dedos   = Suave((t - 0.28f) / 0.72f);
            polegar = Suave(t / 0.60f);
        }
        var pose = PoseDaMao.Interpolar(aberta, letra, dedos, polegar, Suave(t));
        // Contorna os dedos ja fechados: primeiro sai para a frente da palma
        if (!sinal.polegarPrimeiro)
            pose.polegarRaiz.y = Mathf.Min(65f, pose.polegarRaiz.y + 24f * Mathf.Sin(polegar * Mathf.PI));
        return pose;
    }

    static float Suave(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    void Update()
    {
        if (tocando && sinal != null) MostrarNoInstante(Time.unscaledTime - inicioDoCiclo);

        // Depois de soltar o arraste, a camera volta sozinha ao angulo padrao
        if (!arrastando && Time.unscaledTime - tempoDoUltimoArraste > 2.5f)
        {
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3f);
            giroExtraH = Mathf.Lerp(giroExtraH, 0f, k);
            giroExtraV = Mathf.Lerp(giroExtraV, 0f, k);
        }
        PosicionarCamera();

        // No tablet a imagem da mao e refeita quadro sim, quadro nao: poupa
        // bateria e nao se percebe numa animacao lenta
        if (Application.isMobilePlatform)
            camera3D.enabled = (Time.frameCount % 2) == 0;
    }

    // ── Giro pelo usuario (arrastar sobre a imagem da mao) ──────────────────

    public void ComecarArraste() { arrastando = true; }

    public void Arrastar(Vector2 deltaEmPixels)
    {
        giroExtraH += deltaEmPixels.x * 0.35f * LadoDaImagem;
        giroExtraV  = Mathf.Clamp(giroExtraV - deltaEmPixels.y * 0.35f, -70f, 70f);
        tempoDoUltimoArraste = Time.unscaledTime;
    }

    public void TerminarArraste()
    {
        arrastando = false;
        tempoDoUltimoArraste = Time.unscaledTime;
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Montagem da pose na cena
    // ════════════════════════════════════════════════════════════════════════

    // As poses sao descritas com o polegar em -X (ver SinaisLibras3D). Sem
    // espelho, a imagem inverte a horizontal e o polegar da mao de frente vai
    // para a direita, como numa mao direita de verdade.
    float LadoDaImagem { get { return espelhar ? 1f : -1f; } }

    Quaternion GiroDaCamera(bool comArraste)
    {
        float h = giroHorizontal + (comArraste ? giroExtraH : 0f);
        float v = giroVertical   + (comArraste ? giroExtraV : 0f);
        return Quaternion.Euler(v, h, 0f);
    }

    // Escolhe centro e distancia da camera para que TODAS as poses dadas
    // caibam na imagem: assim a mao nao muda de tamanho durante o movimento
    Enquadramento Enquadrar(List<PoseDaMao> poses)
    {
        Quaternion g = GiroDaCamera(false);
        Vector3 dir = g * Vector3.right, cima = g * Vector3.up, frente = g * Vector3.forward;

        float minU = float.MaxValue, maxU = float.MinValue;
        float minV = float.MaxValue, maxV = float.MinValue;
        float minW = float.MaxValue, maxW = float.MinValue;
        foreach (var pose in poses)
        {
            Montar(pose);
            var p = pontosDaPose;
            for (int i = 0; i < 21; i++)
            {
                float u = Vector3.Dot(p[i], dir), v = Vector3.Dot(p[i], cima);
                float w = Vector3.Dot(p[i], frente), r = RAIO[i] * grossura + 0.04f;
                minU = Mathf.Min(minU, u - r); maxU = Mathf.Max(maxU, u + r);
                minV = Mathf.Min(minV, v - r); maxV = Mathf.Max(maxV, v + r);
                minW = Mathf.Min(minW, w - r); maxW = Mathf.Max(maxW, w + r);
            }
        }

        var e = new Enquadramento();
        e.centro = dir    * ((minU + maxU) * 0.5f)
                 + cima   * ((minV + maxV) * 0.5f)
                 + frente * ((minW + maxW) * 0.5f);

        e.meiaAbertura = Mathf.Max(maxU - minU, maxV - minV) * 0.5f * 1.06f;
        e.distancia = e.meiaAbertura / Mathf.Tan(campoDeVisao * 0.5f * Mathf.Deg2Rad)
                    + Mathf.Max(0.5f, (maxW - minW) * 0.5f);
        return e;
    }

    // No caminho entre a mao aberta e a letra os dedos podem passar da borda
    // da imagem (ex.: M, que vira a mao inteira). Mede quanto a camera precisa
    // recuar para a mao caber em todo o trajeto.
    float CalcularRecuo()
    {
        Quaternion g = GiroDaCamera(false);
        Vector3 dir = g * Vector3.right, cima = g * Vector3.up;
        float recuo = 0f;
        for (int i = 1; i < 12; i++)
        {
            float t = i / 12f, k = Suave(t);
            Montar(Passar(SinaisLibras3D.Aberta, sinal.Pose(0f), t));
            Vector3 centro = Vector3.Lerp(enqAberto.centro, enqLetra.centro, k);
            float cabe = Mathf.Lerp(enqAberto.meiaAbertura, enqLetra.meiaAbertura, k);
            float precisa = 0f;
            for (int j = 0; j < 21; j++)
            {
                Vector3 v = pontosDaPose[j] - centro;
                float r = RAIO[j] * grossura + 0.04f;
                precisa = Mathf.Max(precisa, Mathf.Abs(Vector3.Dot(v, dir)) + r,
                                             Mathf.Abs(Vector3.Dot(v, cima)) + r);
            }
            // O recuo segue um arco: zero nas pontas do trajeto e 1 no meio
            float falta = precisa * 1.04f / cabe - 1f;
            recuo = Mathf.Max(recuo, falta / (4f * k * (1f - k) + 0.05f));
        }
        return Mathf.Clamp(recuo, 0f, 0.6f);
    }

    void PosicionarCamera()
    {
        if (camera3D == null) return;
        float k = pesoDaLetra;
        Vector3 centro = Vector3.Lerp(enqAberto.centro, enqLetra.centro, k);
        float distancia = Mathf.Lerp(enqAberto.distancia, enqLetra.distancia, k)
                        * (1f + recuoNoCaminho * 4f * k * (1f - k));

        camera3D.fieldOfView = campoDeVisao;
        Quaternion g = GiroDaCamera(true);
        Vector3 alvo = raizDaMao.TransformPoint(centro);
        camera3D.transform.position = alvo - g * Vector3.forward * distancia;
        camera3D.transform.rotation = g;

        // O painel cobre exatamente o que a camera ve
        float meia = Mathf.Tan(campoDeVisao * 0.5f * Mathf.Deg2Rad);
        painel.localScale = new Vector3(meia * 2f, meia * 2f, 1f);

        material.SetVector("_Olho",  centro - g * Vector3.forward * distancia);
        material.SetVector("_EixoX", g * Vector3.right * (meia * LadoDaImagem));
        material.SetVector("_EixoY", g * Vector3.up * meia);
        material.SetVector("_EixoZ", g * Vector3.forward);
        material.SetFloat("_Pixel",  2f * meia / Textura.width);

        material.SetColor("_Cor", corPele);
        material.SetColor("_CorSombra", corSombra);
        material.SetColor("_CorRubor", corRubor);
        material.SetColor("_CorUnha", corUnha);
        material.SetColor("_CorManga", corManga);
        material.SetColor("_CorPunho", corPunho);
        material.SetColor("_CorContorno", corContorno);
        material.SetColor("_CorRastro", corRastro);

        // Rastro: o caminho ja percorrido, em coordenadas da imagem
        if (forcaDoRastro > 0f)
        {
            Vector3 olho = centro - g * Vector3.forward * distancia;
            Quaternion inverso = Quaternion.Inverse(g);
            for (int i = 0; i < PONTOS_DO_RASTRO; i++)
            {
                float pos = quantoDoRastro * i;
                int   i0  = Mathf.Min((int)pos, PONTOS_DO_RASTRO - 2);
                Vector3 v = inverso * (Vector3.Lerp(caminhoDoRastro[i0], caminhoDoRastro[i0 + 1], pos - i0) - olho);
                rastroNaImagem[i] = new Vector4(LadoDaImagem * v.x / (v.z * meia), v.y / (v.z * meia), 0f, 0f);
            }
            material.SetVectorArray("_Rastro", rastroNaImagem);
        }
        material.SetFloat("_ForcaRastro", (quantoDoRastro > 0.01f) ? forcaDoRastro : 0f);
    }

    Vector4 Ponto(Vector3 posicao, float raio)
    {
        return new Vector4(posicao.x, posicao.y, posicao.z, raio * grossura);
    }

    void Montar(PoseDaMao pose)
    {
        // As poses foram montadas com as proporcoes padrao desta mao
        pose.Montar(pontosDaPose, dorsosDaPose, larguraDaPalma / 1.38f, tamanhoDosDedos / 0.86f);
    }

    void AplicarPose(PoseDaMao pose)
    {
        Montar(pose);
        EnviarAoShader(pontosDaPose, dorsosDaPose, pose.Limitar().GiroDaMao,
                       pose.antebraco * Vector3.down);
    }

    // p = 21 articulacoes; dorsos = lado da unha em cada dedo; giro =
    // orientacao da palma; braco = do punho para o cotovelo
    void EnviarAoShader(Vector3[] p, Vector3[] dorsos, Quaternion giro, Vector3 braco)
    {
        Vector3 lado   = giro * Vector3.right;   // para o indicador
        Vector3 frente = giro * Vector3.forward; // para fora da palma

        // Palma: um trecho do pulso ate a base de cada dedo...
        for (int d = 0; d < 4; d++)
        {
            int b = 5 + d * 4;
            trechosDaPalma[d * 2]     = Ponto(p[0] + (p[b] - p[0]) * 0.18f, 0.150f);
            trechosDaPalma[d * 2 + 1] = Ponto(p[b], RAIO[b] * 1.04f);
        }
        // ...a almofada do polegar e a lateral do dedo minimo
        trechosDaPalma[8]  = Ponto(Vector3.Lerp(p[0], p[1], 0.55f), 0.150f);
        trechosDaPalma[9]  = Ponto(p[2], RAIO[2] * 1.02f);
        Vector3 fora = -lado * 0.03f + frente * 0.03f;
        trechosDaPalma[10] = Ponto(Vector3.Lerp(p[0], p[17], 0.25f) + fora, 0.160f);
        trechosDaPalma[11] = Ponto(Vector3.Lerp(p[0], p[17], 0.70f) + fora, 0.145f);

        for (int d = 0; d < 5; d++)
        {
            int b = 1 + d * 4;
            if (d == 0)
            {
                // O polegar tem uma falange a menos: a ultima e dividida em duas
                dedos[0] = Ponto(p[2], RAIO[2]);
                dedos[1] = Ponto(p[3], RAIO[3]);
                dedos[2] = Ponto(Vector3.Lerp(p[3], p[4], 0.5f), RAIO[3] * 0.98f);
                dedos[3] = Ponto(p[4], RAIO[4]);
            }
            else
                for (int i = 0; i < 4; i++) dedos[d * 4 + i] = Ponto(p[b + i], RAIO[b + i]);

            // Esfera que envolve o dedo, com folga para a fusao com a palma
            Vector3 centro = Vector3.zero;
            for (int i = 0; i < 4; i++) centro += (Vector3)dedos[d * 4 + i];
            centro *= 0.25f;
            float raio = 0f;
            for (int i = 0; i < 4; i++)
                raio = Mathf.Max(raio, ((Vector3)dedos[d * 4 + i] - centro).magnitude
                                       + dedos[d * 4 + i].w);
            limites[d] = new Vector4(centro.x, centro.y, centro.z, raio + 0.05f);

            // Unha: no dorso da ultima falange
            Vector3 eixo = (p[b + 3] - p[b + 2]).normalized;
            float r = RAIO[b + 3];
            unhaPos[d]  = Ponto(p[b + 3] + eixo * (r * grossura * 0.10f), r);
            unhaCima[d] = dorsos[d];
            unhaEixo[d] = eixo;
        }

        // Esfera que envolve tudo: limita ate onde o shader procura a mao
        Vector3 meio = Vector3.zero;
        for (int i = 0; i < 21; i++) meio += p[i];
        meio /= 21f;
        float maior = 0f;
        for (int i = 0; i < 21; i++) maior = Mathf.Max(maior, (p[i] - meio).magnitude);
        // (com folga para a manga alcancar a borda da imagem)
        float aberto = Mathf.Lerp(enqAberto.meiaAbertura, enqLetra.meiaAbertura, pesoDaLetra);
        voltaDaMao = new Vector4(meio.x, meio.y, meio.z, maior + Mathf.Max(6f, aberto * 4.5f));

        material.SetVectorArray("_Palma",    trechosDaPalma);
        material.SetVectorArray("_Dedo",     dedos);
        material.SetVectorArray("_Limite",   limites);
        material.SetVectorArray("_UnhaPos",  unhaPos);
        material.SetVectorArray("_UnhaCima", unhaCima);
        material.SetVectorArray("_UnhaEixo", unhaEixo);
        material.SetVector("_Pulso", Ponto(p[0], RAIO[0]));
        material.SetVector("_Braco", braco);
        material.SetVector("_Volta", voltaDaMao);
    }
}
