using UnityEngine;
using System.Collections.Generic;

// MaoCapsulas3D: mao 3D usada no modo "Aprenda os sinais" no lugar do desenho
// de referencia.
//
// Nao ha modelo de terceiros nem esqueleto animado. A mao e uma superficie
// unica e lisa, calculada no shader MaoCapsula a partir das 21 articulacoes
// do MediaPipe: este script converte os pontos do banco (MeuAlfabeto.asset)
// em pose, da a ela proporcoes de mao cheinha (palma larga, dedos grossos e
// um pouco mais curtos) e envia as articulacoes ao shader. Sao os mesmos
// pontos que o reconhecedor usa como padrao de cada letra. Assim o que o
// aluno estuda e o que o jogo espera dele.
//
// A mao fica longe do cenario, numa camada propria, e uma camera so dela
// desenha numa RenderTexture (Textura), exibida pela interface.
//
// Uso:
//   CalibrarComBanco(banco)   uma vez: tamanho dos ossos e pose de mao aberta
//   TocarSinal(quadros)       anima de mao aberta ate a letra, em laco
//   MostrarPontos(pontos)     mostra uma pose avulsa (ex.: pontos ao vivo)
public class MaoCapsulas3D : MonoBehaviour
{
    [Header("Pontos do banco para o espaco 3D")]
    [Tooltip("O eixo X do banco e fracao da LARGURA do quadro 4:3 e o Y, da ALTURA: este fator devolve a proporcao real da mao")]
    public float escalaHorizontal = 4f / 3f;
    [Tooltip("A profundidade do MediaPipe vem achatada. 2,6 foi o valor que deixou o comprimento dos ossos mais constante entre as amostras do banco")]
    public float escalaProfundidade = 2.6f;
    [Tooltip("Mostra a mao como o usuario se ve na tela do jogo (imagem espelhada)")]
    public bool espelhar = true;
    [Tooltip("Reconstroi cada dedo com o tamanho medio dos ossos no banco, usando so a DIRECAO de cada osso gravado. Tira o efeito do ruido de profundidade")]
    public bool comprimentosFixos = true;

    [Header("Formato da mao")]
    [Tooltip("Grossura dos dedos e da palma")]
    [Range(0.6f, 1.4f)] public float grossura = 1.18f;
    [Tooltip("Afasta os dedos na palma para caberem mais grossos (1 = como no banco)")]
    [Range(1f, 1.6f)] public float larguraDaPalma = 1.38f;
    [Tooltip("Tamanho dos dedos (1 = como no banco)")]
    [Range(0.7f, 1.1f)] public float tamanhoDosDedos = 0.86f;

    [Header("Animacao (segundos)")]
    public float esperaNaMaoAberta = 0.4f;
    public float duracaoAteALetra  = 1.0f;
    public float pausaNaLetra      = 1.8f;
    public float duracaoDaVolta    = 0.6f;
    public float quadrosPorSegundo = 15f;

    [Header("Camera")]
    [Tooltip("Giro em torno do eixo vertical (graus). Um pouco de lado ajuda a ler a profundidade")]
    public float giroHorizontal = -14f;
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
    // osso; o osso liga i-1 a i). Valores medidos no banco do projeto, usados
    // ate CalibrarComBanco medir de novo.
    readonly float[] comprimento =
    {
        0f, 0f, 0.396f, 0.326f, 0.299f,
        0f, 0.486f, 0.321f, 0.246f,
        0f, 0.565f, 0.352f, 0.253f,
        0f, 0.544f, 0.313f, 0.243f,
        0f, 0.414f, 0.227f, 0.202f
    };

    // Letra B mais central do banco, ja corrigida: base da mao aberta caso o
    // banco nao tenha amostras de B
    static readonly Vector3[] B_RESERVA =
    {
        new Vector3( 0.000f, 0.000f,  0.000f), new Vector3(-0.290f, 0.100f, -0.274f),
        new Vector3(-0.530f, 0.363f, -0.383f), new Vector3(-0.428f, 0.640f, -0.469f),
        new Vector3(-0.228f, 0.781f, -0.558f), new Vector3(-0.508f, 0.857f, -0.178f),
        new Vector3(-0.596f, 1.207f, -0.350f), new Vector3(-0.632f, 1.424f, -0.506f),
        new Vector3(-0.658f, 1.613f, -0.624f), new Vector3(-0.331f, 0.921f, -0.207f),
        new Vector3(-0.432f, 1.321f, -0.351f), new Vector3(-0.486f, 1.578f, -0.508f),
        new Vector3(-0.523f, 1.790f, -0.625f), new Vector3(-0.149f, 0.895f, -0.274f),
        new Vector3(-0.230f, 1.279f, -0.437f), new Vector3(-0.285f, 1.525f, -0.593f),
        new Vector3(-0.330f, 1.734f, -0.702f), new Vector3( 0.067f, 0.803f, -0.367f),
        new Vector3( 0.016f, 1.105f, -0.532f), new Vector3(-0.027f, 1.297f, -0.620f),
        new Vector3(-0.066f, 1.478f, -0.680f)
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
    Vector3[] poseAberta;                                  // ja corrigida
    readonly List<Vector3[]> sequencia = new List<Vector3[]>(); // ja corrigidas
    bool  tocando = false;
    float inicioDoCiclo = 0f;
    float sinalDaPalma = 1f; // +1 se Cross(lado, cima) aponta para o lado da palma

    // ── Enquadramento e giro da camera ──────────────────────────────────────
    // Um enquadramento para a mao aberta e outro para a letra: a camera
    // passa de um ao outro junto com a mao, entao uma letra que aponta para
    // baixo (Q, M, N) nao fica pequena so porque a mao aberta aponta para cima
    struct Enquadramento
    {
        public Vector3 centro;
        public float distancia, meiaProfundidade;
    }
    Enquadramento enqAberto, enqLetra;
    float pesoDaLetra = 0f; // 0 = enquadra a mao aberta, 1 = a letra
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
        DefinirMaoAberta(B_RESERVA);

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

        enqAberto = enqLetra = CalcularEnquadramento(new List<Vector3[]> { poseAberta });
        AplicarPose(poseAberta);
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
        float sx = espelhar ? -escalaHorizontal : escalaHorizontal;
        for (int i = 0; i < 21; i++)
        {
            Vector3 r = pontos[i] - pulso;
            p[i] = new Vector3(r.x * sx, r.y, r.z * escalaProfundidade);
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
        if (!comprimentosFixos) return p;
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

    // Interpola duas poses girando a palma de verdade (Slerp) e misturando a
    // forma da mao no referencial da palma. Uma mistura direta dos pontos
    // encolheria a mao no meio de um giro grande (ex.: de B para Q).
    static Vector3[] Interpolar(Vector3[] a, Vector3[] b, float t)
    {
        if (t <= 0f) return a;
        if (t >= 1f) return b;
        Quaternion ga = GiroDaPalma(a), gb = GiroDaPalma(b);
        Quaternion g  = Quaternion.Slerp(ga, gb, t);
        Quaternion ia = Quaternion.Inverse(ga), ib = Quaternion.Inverse(gb);
        var r = new Vector3[21];
        for (int i = 0; i < 21; i++)
            r[i] = g * Vector3.Lerp(ia * a[i], ib * b[i], t);
        return r;
    }

    // Mao aberta: parte de uma letra B (dedos juntos e esticados) e afasta o
    // polegar, que no B fica dobrado sobre a palma
    Vector3[] MontarMaoAberta(Vector3[] b)
    {
        Quaternion giro = GiroDaPalma(b);
        Quaternion inverso = Quaternion.Inverse(giro);

        // Lado da palma no referencial local (Z). Na letra B a palma fica
        // voltada para a camera, e a camera olha para +Z.
        Vector3 frenteLocal = Vector3.forward * sinalDaPalma;

        var p = (Vector3[])b.Clone();
        Vector3 local = inverso * p[1];
        Vector3[] direcoes =
        {
            new Vector3(0.80f, 0.50f, 0f) + frenteLocal * 0.28f,
            new Vector3(0.62f, 0.72f, 0f) + frenteLocal * 0.26f,
            new Vector3(0.45f, 0.86f, 0f) + frenteLocal * 0.20f
        };
        for (int k = 0; k < 3; k++)
        {
            local += direcoes[k].normalized * comprimento[2 + k];
            p[2 + k] = giro * local;
        }
        return p;
    }

    // Mede no banco o tamanho medio dos ossos e monta a mao aberta a partir
    // da amostra de B mais central
    public void CalibrarComBanco(AlfabetoData banco)
    {
        if (banco == null || banco.letrasGravadas == null) return;

        var todas = new List<Vector3[]>();
        var bs    = new List<Vector3[]>();
        foreach (var l in banco.letrasGravadas)
        {
            if (l.pontosNormalizados == null || l.pontosNormalizados.Length < 21) continue;
            var c = Corrigir(l.pontosNormalizados);
            todas.Add(c);
            if (l.nome == "B") bs.Add(c);
        }

        if (todas.Count >= 5)
        {
            var valores = new List<float>(todas.Count);
            for (int i = 2; i < 21; i++)
            {
                if (i % 4 == 1) continue;
                valores.Clear();
                foreach (var p in todas) valores.Add((p[i] - p[i - 1]).magnitude);
                valores.Sort();
                comprimento[i] = valores[valores.Count / 2]; // mediana
            }
        }

        DefinirMaoAberta((bs.Count > 0) ? bs[IndiceMaisCentral(bs)] : B_RESERVA);
    }

    void DefinirMaoAberta(Vector3[] b)
    {
        // Para que lado fica a palma: na letra B ela esta voltada para a
        // camera, que olha para +Z. Com a imagem espelhada a mao vira a outra
        // (direita <-> esquerda), por isso o lado e medido e nao suposto.
        Quaternion giro = GiroDaPalma(b);
        sinalDaPalma = (Vector3.Dot(giro * Vector3.forward, Vector3.back) >= 0f) ? 1f : -1f;
        poseAberta = MontarMaoAberta(b);
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Escolha das amostras
    // ════════════════════════════════════════════════════════════════════════

    // Amostra mais "no meio" das demais (menor soma de distancias): e uma pose
    // que alguem realmente fez, ao contrario de uma media, que pode misturar
    // duas maneiras diferentes de fazer a mesma letra
    static int IndiceMaisCentral(List<Vector3[]> poses)
    {
        int melhor = 0;
        float menor = float.MaxValue;
        for (int i = 0; i < poses.Count; i++)
        {
            float soma = 0f;
            for (int j = 0; j < poses.Count; j++)
                if (i != j)
                    for (int k = 0; k < 21; k++)
                        soma += (poses[i][k] - poses[j][k]).magnitude;
            if (soma < menor) { menor = soma; melhor = i; }
        }
        return melhor;
    }

    // Letra parada: devolve a amostra mais central (pontos no formato do banco)
    public Vector3[] AmostraCentral(List<Vector3[]> amostras)
    {
        if (amostras == null || amostras.Count == 0) return null;
        var corrigidas = new List<Vector3[]>(amostras.Count);
        foreach (var a in amostras) corrigidas.Add(Corrigir(a));
        return amostras[IndiceMaisCentral(corrigidas)];
    }

    // Letra com movimento: devolve a gravacao mais central, comparando as
    // gravacoes reamostradas no mesmo numero de quadros
    public List<Vector3[]> GravacaoCentral(List<List<Vector3[]>> gravacoes)
    {
        if (gravacoes == null || gravacoes.Count == 0) return null;
        const int N = 16;
        var resumos = new List<Vector3[]>(gravacoes.Count);
        foreach (var g in gravacoes)
        {
            // Os N quadros reamostrados viram um vetor so, de 21 x N pontos
            var r = new Vector3[21 * N];
            for (int f = 0; f < N; f++)
            {
                float pos = (g.Count - 1) * f / (float)(N - 1);
                int i0 = Mathf.FloorToInt(pos), i1 = Mathf.Min(i0 + 1, g.Count - 1);
                var a = Corrigir(g[i0]); var b = Corrigir(g[i1]);
                for (int k = 0; k < 21; k++)
                    r[f * 21 + k] = Vector3.Lerp(a[k], b[k], pos - i0);
            }
            resumos.Add(r);
        }

        int melhor = 0;
        float menor = float.MaxValue;
        for (int i = 0; i < resumos.Count; i++)
        {
            float soma = 0f;
            for (int j = 0; j < resumos.Count; j++)
                if (i != j)
                    for (int k = 0; k < resumos[i].Length; k++)
                        soma += (resumos[i][k] - resumos[j][k]).magnitude;
            if (soma < menor) { menor = soma; melhor = i; }
        }
        return gravacoes[melhor];
    }

    // ════════════════════════════════════════════════════════════════════════
    //  Reproducao
    // ════════════════════════════════════════════════════════════════════════

    // Anima a mao: abre, vai ate a letra, pausa, volta e repete. Com um
    // quadro so e uma letra parada; com varios, o movimento gravado e
    // reproduzido a 'quadrosPorSegundo'. Pontos no formato do banco.
    public void TocarSinal(List<Vector3[]> quadros)
    {
        sequencia.Clear();
        if (quadros != null)
            foreach (var q in quadros)
                if (q != null && q.Length >= 21) sequencia.Add(Corrigir(q));

        if (sequencia.Count == 0) { tocando = false; return; }

        // Suaviza o tremor da gravacao (media com os vizinhos, peso 1-2-1)
        if (sequencia.Count > 2)
        {
            var original = new List<Vector3[]>(sequencia);
            for (int f = 1; f < original.Count - 1; f++)
            {
                var s = new Vector3[21];
                for (int k = 0; k < 21; k++)
                    s[k] = (original[f - 1][k] + 2f * original[f][k] + original[f + 1][k]) * 0.25f;
                sequencia[f] = s;
            }
        }

        enqAberto = CalcularEnquadramento(new List<Vector3[]> { poseAberta });
        enqLetra  = CalcularEnquadramento(sequencia);

        tocando = true;
        inicioDoCiclo = Time.unscaledTime;
        AplicarPose(PoseNoInstante(0f, out pesoDaLetra));
        PosicionarCamera();
    }

    // Mostra uma pose avulsa (para um futuro modo ao vivo, por exemplo).
    // Pontos no formato do banco: os 21 pontos da mao, de preferencia ja
    // relativos ao pulso (se nao estiverem, o pulso e descontado aqui).
    // No celular, converta antes para o formato do banco (quadro 4:3), como
    // faz o ReconhecedorLibras.
    public void MostrarPontos(Vector3[] pontos)
    {
        if (pontos == null || pontos.Length < 21) return;
        tocando = false;
        pesoDaLetra = 0f; // enquadramento do tamanho de uma mao aberta
        AplicarPose(Corrigir(pontos));
    }

    // Mostra a pose do ciclo de animacao no instante dado (em segundos)
    public void MostrarInstante(float segundos)
    {
        if (sequencia.Count == 0) return;
        tocando = false;
        AplicarPose(PoseNoInstante(segundos, out pesoDaLetra));
        PosicionarCamera();
    }

    public float DuracaoDoCiclo
    {
        get
        {
            float base_ = esperaNaMaoAberta + duracaoAteALetra + duracaoDaVolta;
            if (sequencia.Count <= 1) return base_ + pausaNaLetra;
            return base_ + DuracaoDoMovimento + pausaNaLetra * 0.4f;
        }
    }

    float DuracaoDoMovimento
    {
        get { return (sequencia.Count - 1) / Mathf.Max(1f, quadrosPorSegundo); }
    }

    // Pose do ciclo no instante t. 'peso' diz o quanto a camera deve
    // enquadrar a letra (1) ou a mao aberta (0).
    Vector3[] PoseNoInstante(float t, out float peso)
    {
        float ciclo = DuracaoDoCiclo;
        if (ciclo > 0f) t = Mathf.Repeat(t, ciclo);

        Vector3[] primeira = sequencia[0];
        Vector3[] ultima   = sequencia[sequencia.Count - 1];

        peso = 0f;
        if (t < esperaNaMaoAberta) return poseAberta;
        t -= esperaNaMaoAberta;

        if (t < duracaoAteALetra)
        {
            peso = Suave(t / duracaoAteALetra);
            return Interpolar(poseAberta, primeira, peso);
        }
        t -= duracaoAteALetra;

        peso = 1f;
        if (sequencia.Count > 1)
        {
            float mov = DuracaoDoMovimento;
            if (t < mov)
            {
                float pos = t * quadrosPorSegundo;
                int i0 = Mathf.Clamp(Mathf.FloorToInt(pos), 0, sequencia.Count - 1);
                int i1 = Mathf.Min(i0 + 1, sequencia.Count - 1);
                return Interpolar(sequencia[i0], sequencia[i1], pos - i0);
            }
            t -= mov;
            float pausaCurta = pausaNaLetra * 0.4f;
            if (t < pausaCurta) return ultima;
            t -= pausaCurta;
        }
        else
        {
            if (t < pausaNaLetra) return primeira;
            t -= pausaNaLetra;
        }

        float volta = Suave(Mathf.Clamp01(t / duracaoDaVolta));
        peso = 1f - volta;
        return Interpolar(ultima, poseAberta, volta);
    }

    static float Suave(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    void Update()
    {
        if (tocando && sequencia.Count > 0)
            AplicarPose(PoseNoInstante(Time.unscaledTime - inicioDoCiclo, out pesoDaLetra));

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
        giroExtraH += deltaEmPixels.x * 0.35f;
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

    Quaternion GiroDaCamera(bool comArraste)
    {
        float h = giroHorizontal + (comArraste ? giroExtraH : 0f);
        float v = giroVertical   + (comArraste ? giroExtraV : 0f);
        return Quaternion.Euler(v, h, 0f);
    }

    // Escolhe centro e distancia da camera para que TODAS as poses dadas
    // caibam na imagem: assim a mao nao muda de tamanho durante o movimento
    Enquadramento CalcularEnquadramento(List<Vector3[]> poses)
    {
        Quaternion g = GiroDaCamera(false);
        Vector3 dir = g * Vector3.right, cima = g * Vector3.up, frente = g * Vector3.forward;

        float minU = float.MaxValue, maxU = float.MinValue;
        float minV = float.MaxValue, maxV = float.MinValue;
        float minW = float.MaxValue, maxW = float.MinValue;
        foreach (var bruta in poses)
        {
            var p = DarForma(bruta);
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

        float meiaAbertura = Mathf.Max(maxU - minU, maxV - minV) * 0.5f * 1.06f;
        e.meiaProfundidade = Mathf.Max(0.5f, (maxW - minW) * 0.5f);
        e.distancia = meiaAbertura / Mathf.Tan(campoDeVisao * 0.5f * Mathf.Deg2Rad)
                    + e.meiaProfundidade;
        return e;
    }

    void PosicionarCamera()
    {
        if (camera3D == null) return;
        float k = pesoDaLetra;
        Vector3 centro = Vector3.Lerp(enqAberto.centro, enqLetra.centro, k);
        float distancia = Mathf.Lerp(enqAberto.distancia, enqLetra.distancia, k);

        camera3D.fieldOfView = campoDeVisao;
        Quaternion g = GiroDaCamera(true);
        Vector3 alvo = raizDaMao.TransformPoint(centro);
        camera3D.transform.position = alvo - g * Vector3.forward * distancia;
        camera3D.transform.rotation = g;

        // O painel cobre exatamente o que a camera ve
        float meia = Mathf.Tan(campoDeVisao * 0.5f * Mathf.Deg2Rad);
        painel.localScale = new Vector3(meia * 2f, meia * 2f, 1f);

        material.SetVector("_Olho",  centro - g * Vector3.forward * distancia);
        material.SetVector("_EixoX", g * Vector3.right * meia);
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
    }

    Vector4 Ponto(Vector3 posicao, float raio)
    {
        return new Vector4(posicao.x, posicao.y, posicao.z, raio * grossura);
    }

    void AplicarPose(Vector3[] corrigida)
    {
        if (corrigida == null || corrigida.Length < 21) return;
        Vector3[] p = DarForma(corrigida);

        Quaternion giro = GiroDaPalma(p);
        Vector3 cima   = giro * Vector3.up;
        Vector3 lado   = giro * Vector3.right;                  // para o indicador
        Vector3 frente = giro * Vector3.forward * sinalDaPalma; // para fora da palma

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

            // Unha: do lado de fora da ultima falange. Os dedos dobram em
            // torno do eixo que atravessa a mao; o polegar, em torno de um
            // eixo que sai da palma, inclinado para os dedos.
            Vector3 eixo = (p[b + 3] - p[b + 2]).normalized;
            Vector3 dorso = (d == 0)
                ? 0.8f * (Vector3.Dot(eixo, cima) * lado - Vector3.Dot(eixo, lado) * cima)
                + 0.6f * (Vector3.Dot(eixo, frente) * lado - Vector3.Dot(eixo, lado) * frente)
                : Vector3.Dot(eixo, frente) * cima - Vector3.Dot(eixo, cima) * frente;
            if (dorso.sqrMagnitude < 1e-6f) dorso = -frente;
            float r = RAIO[b + 3];
            unhaPos[d]  = Ponto(p[b + 3] + eixo * (r * grossura * 0.10f), r);
            unhaCima[d] = dorso.normalized;
            unhaEixo[d] = eixo;
        }

        // Esfera que envolve tudo: limita ate onde o shader procura a mao
        Vector3 meio = Vector3.zero;
        for (int i = 0; i < 21; i++) meio += p[i];
        meio /= 21f;
        float maior = 0f;
        for (int i = 0; i < 21; i++) maior = Mathf.Max(maior, (p[i] - meio).magnitude);
        voltaDaMao = new Vector4(meio.x, meio.y, meio.z, maior + 1.2f);

        material.SetVectorArray("_Palma",    trechosDaPalma);
        material.SetVectorArray("_Dedo",     dedos);
        material.SetVectorArray("_Limite",   limites);
        material.SetVectorArray("_UnhaPos",  unhaPos);
        material.SetVectorArray("_UnhaCima", unhaCima);
        material.SetVectorArray("_UnhaEixo", unhaEixo);
        material.SetVector("_Pulso", Ponto(p[0], RAIO[0]));
        material.SetVector("_Braco", -cima);
        material.SetVector("_Volta", voltaDaMao);
    }
}
