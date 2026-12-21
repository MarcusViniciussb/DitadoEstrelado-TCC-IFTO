using UnityEngine;
using System.Collections.Generic;

// MaoCapsulas3D: mao 3D montada com esferas e troncos de cone, usada no modo
// "Aprenda os sinais" no lugar do desenho de referencia.
//
// Nao ha modelo de terceiros nem esqueleto animado: cada uma das 21
// articulacoes do MediaPipe vira uma esfera, cada ligacao do esqueleto da mao
// vira um tronco de cone entre duas esferas, e a palma e uma placa fechada
// sobre os pontos da base dos dedos. Tudo e posicionado diretamente pelos
// pontos do banco (MeuAlfabeto.asset), os mesmos que o reconhecedor usa como
// padrao de cada letra. Assim o que o aluno estuda e exatamente o que o jogo
// espera dele.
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
    public bool mostrarAntebraco = true;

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
    public Color corPele     = new Color(0.99f, 0.82f, 0.66f, 1f);
    public Color corSombra   = new Color(0.82f, 0.56f, 0.43f, 1f);
    public Color corContorno = new Color(0.24f, 0.13f, 0.09f, 1f);
    public Color corUnha     = new Color(1.00f, 0.90f, 0.86f, 1f);
    public Color corManga    = new Color(0.20f, 0.38f, 0.80f, 1f);

    public RenderTexture Textura { get; private set; }

    // Camada exclusiva da mao (as outras cameras deixam de ve-la)
    const int CAMADA = 31;
    // Longe do cenario do jogo, para nenhuma outra camera enxergar a mao
    static readonly Vector3 POSICAO_DO_ESTUDIO = new Vector3(0f, -1000f, 0f);

    // Ligacoes do esqueleto da mao no MediaPipe (HAND_CONNECTIONS)
    static readonly int[,] OSSOS =
    {
        {0,1},{1,2},{2,3},{3,4},
        {0,5},{5,6},{6,7},{7,8},
        {5,9},{9,10},{10,11},{11,12},
        {9,13},{13,14},{14,15},{15,16},
        {13,17},{17,18},{18,19},{19,20},
        {0,17}
    };

    // Raio de cada articulacao, na unidade "pulso ate a base do dedo medio = 1"
    static readonly float[] RAIO =
    {
        0.170f,                              // 0 pulso
        0.140f, 0.118f, 0.104f, 0.090f,      // polegar
        0.100f, 0.092f, 0.084f, 0.076f,      // indicador
        0.102f, 0.094f, 0.086f, 0.077f,      // medio
        0.096f, 0.088f, 0.080f, 0.072f,      // anelar
        0.086f, 0.078f, 0.071f, 0.065f       // minimo
    };

    // Contorno da palma, na ordem em volta da mao
    static readonly int[] ANEL_DA_PALMA = { 0, 1, 5, 9, 13, 17 };
    // Ponta e articulacao anterior de cada dedo que recebe unha
    static readonly int[,] UNHAS = { {7,8}, {11,12}, {15,16}, {19,20} };

    const float MEIA_ESPESSURA_PALMA = 0.085f;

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

    // ── Pecas da cena ───────────────────────────────────────────────────────
    Transform raizDaMao;
    Camera    camera3D;
    readonly Transform[] juntas = new Transform[21];
    readonly Transform[] ossos  = new Transform[OSSOS.GetLength(0)];
    readonly Transform[] unhas  = new Transform[UNHAS.GetLength(0)];
    Transform antebraco;
    Mesh      malhaDaPalma;
    readonly List<Material> materiais = new List<Material>();
    readonly List<Mesh>     malhasCriadas = new List<Mesh>();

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

        // Malhas basicas: a esfera vem de uma primitiva do proprio Unity
        var temporaria = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh esfera = temporaria.GetComponent<MeshFilter>().sharedMesh;
        Material reserva = temporaria.GetComponent<MeshRenderer>().sharedMaterial;
        DestroyImmediate(temporaria);

        Material pele  = CriarMaterial(reserva, corPele, corSombra, 0.020f);
        Material unha  = CriarMaterial(reserva, corUnha,
                                       Color.Lerp(corUnha, corSombra, 0.55f), 0.010f);
        Material manga = CriarMaterial(reserva, corManga,
                                       corManga * 0.62f, 0.020f);

        var go = new GameObject("Mao");
        go.layer = CAMADA;
        raizDaMao = go.transform;
        raizDaMao.SetParent(transform, false);

        for (int i = 0; i < 21; i++)
        {
            juntas[i] = CriarPeca("Junta" + i, esfera, pele);
            juntas[i].localScale = Vector3.one * (RAIO[i] * 2f);
        }

        for (int i = 0; i < ossos.Length; i++)
        {
            int a = OSSOS[i, 0], b = OSSOS[i, 1];
            ossos[i] = CriarPeca("Osso" + a + "_" + b,
                                 Tronco(RAIO[a] * 0.9f, RAIO[b] * 0.9f, false), pele);
        }

        for (int i = 0; i < unhas.Length; i++)
            unhas[i] = CriarPeca("Unha" + i, esfera, unha);

        malhaDaPalma = new Mesh { name = "Palma" };
        malhaDaPalma.MarkDynamic();
        malhasCriadas.Add(malhaDaPalma);
        CriarPeca("Palma", malhaDaPalma, pele);

        antebraco = CriarPeca("Antebraco", Tronco(0.20f, 0.23f, true), manga);

        // Camera exclusiva, com fundo transparente
        Textura = new RenderTexture(tamanhoDaTextura, tamanhoDaTextura, 24,
                                    RenderTextureFormat.ARGB32);
        Textura.name = "MaoCapsulas3D";
        Textura.antiAliasing = 4;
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

        // As demais cameras deixam de ver a camada da mao
        foreach (var outra in Camera.allCameras)
            if (outra != camera3D) outra.cullingMask &= ~(1 << CAMADA);

        enqAberto = enqLetra = CalcularEnquadramento(new List<Vector3[]> { poseAberta });
        AplicarPose(poseAberta);
        PosicionarCamera();
    }

    Material CriarMaterial(Material reserva, Color cor, Color sombra, float contorno)
    {
        Material m;
        var shader = Shader.Find("DitadoEstrelado/MaoCapsula");
        if (shader != null)
        {
            m = new Material(shader);
            m.SetColor("_Cor", cor);
            m.SetColor("_CorSombra", sombra);
            m.SetColor("_CorContorno", corContorno);
            m.SetFloat("_Contorno", contorno);
        }
        else
        {
            // Sem o shader proprio: material padrao do pipeline, sem contorno
            m = new Material(reserva);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", cor);
            if (m.HasProperty("_Color"))     m.SetColor("_Color", cor);
        }
        materiais.Add(m);
        return m;
    }

    Transform CriarPeca(string nome, Mesh malha, Material material)
    {
        var go = new GameObject(nome);
        go.layer = CAMADA;
        go.transform.SetParent(raizDaMao, false);
        go.AddComponent<MeshFilter>().sharedMesh = malha;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    // Tronco de cone de altura 1 ao longo do eixo Y, raio r0 em y=0 e r1 em
    // y=1. Na cena ele e esticado so no Y (o comprimento do osso), entao os
    // raios continuam valendo em unidades reais.
    Mesh Tronco(float r0, float r1, bool comTampas)
    {
        const int LADOS = 20;
        var vertices = new List<Vector3>();
        var normais  = new List<Vector3>();
        var tri      = new List<int>();

        for (int i = 0; i <= LADOS; i++)
        {
            float ang = i * Mathf.PI * 2f / LADOS;
            float c = Mathf.Cos(ang), s = Mathf.Sin(ang);
            Vector3 n = new Vector3(c, r0 - r1, s).normalized;
            vertices.Add(new Vector3(c * r0, 0f, s * r0)); normais.Add(n);
            vertices.Add(new Vector3(c * r1, 1f, s * r1)); normais.Add(n);
        }
        for (int i = 0; i < LADOS; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            tri.Add(a); tri.Add(b); tri.Add(c);
            tri.Add(c); tri.Add(b); tri.Add(d);
        }

        if (comTampas)
            for (int lado = 0; lado < 2; lado++)
            {
                float y = lado, r = (lado == 0) ? r0 : r1;
                Vector3 n = (lado == 0) ? Vector3.down : Vector3.up;
                int centro = vertices.Count;
                vertices.Add(new Vector3(0f, y, 0f)); normais.Add(n);
                for (int i = 0; i <= LADOS; i++)
                {
                    float ang = i * Mathf.PI * 2f / LADOS;
                    vertices.Add(new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r));
                    normais.Add(n);
                }
                for (int i = 0; i < LADOS; i++)
                {
                    int a = centro + 1 + i, b = a + 1;
                    if (lado == 0) { tri.Add(centro); tri.Add(a); tri.Add(b); }
                    else           { tri.Add(centro); tri.Add(b); tri.Add(a); }
                }
            }

        var malha = new Mesh { name = "Tronco" };
        malha.SetVertices(vertices);
        malha.SetNormals(normais);
        malha.SetTriangles(tri, 0);
        malha.RecalculateBounds();
        // A peca muda de tamanho a cada quadro: limites folgados evitam que
        // ela suma por engano no recorte da camera
        malha.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(2f, 2f, 2f));
        malhasCriadas.Add(malha);
        return malha;
    }

    void OnDestroy()
    {
        if (camera3D != null) camera3D.targetTexture = null;
        if (Textura != null) { Textura.Release(); Descartar(Textura); }
        foreach (var m in materiais)     Descartar(m);
        foreach (var m in malhasCriadas) Descartar(m);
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
            var p = FixarComprimentos(bruta);
            for (int i = 0; i < 21; i++)
            {
                float u = Vector3.Dot(p[i], dir), v = Vector3.Dot(p[i], cima);
                float w = Vector3.Dot(p[i], frente), r = RAIO[i] + 0.03f;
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
        float meiaProf  = Mathf.Lerp(enqAberto.meiaProfundidade, enqLetra.meiaProfundidade, k);

        foreach (var m in materiais)
        {
            m.SetFloat("_ProfCentro", distancia);
            m.SetFloat("_ProfFaixa",  meiaProf);
        }

        camera3D.fieldOfView = campoDeVisao;
        Quaternion g = GiroDaCamera(true);
        Vector3 alvo = raizDaMao.TransformPoint(centro);
        camera3D.transform.position = alvo - g * Vector3.forward * distancia;
        camera3D.transform.rotation = g;
    }

    void AplicarPose(Vector3[] corrigida)
    {
        if (corrigida == null || corrigida.Length < 21) return;
        Vector3[] p = FixarComprimentos(corrigida);

        for (int i = 0; i < 21; i++) juntas[i].localPosition = p[i];

        for (int i = 0; i < ossos.Length; i++)
        {
            Vector3 a = p[OSSOS[i, 0]], b = p[OSSOS[i, 1]];
            Vector3 d = b - a;
            float len = d.magnitude;
            ossos[i].localPosition = a;
            ossos[i].localRotation = (len > 1e-5f)
                ? Quaternion.FromToRotation(Vector3.up, d) : Quaternion.identity;
            ossos[i].localScale = new Vector3(1f, Mathf.Max(len, 1e-4f), 1f);
        }

        Quaternion giro = GiroDaPalma(p);
        Vector3 cimaDaMao = giro * Vector3.up;
        Vector3 ladoDaMao = giro * Vector3.right;
        Vector3 dorso     = giro * Vector3.back * sinalDaPalma;

        // Unhas: no lado de fora da ultima falange. Os dedos dobram em torno
        // do eixo que atravessa a mao (lado), entao o "lado de fora" de cada
        // falange e perpendicular a ela e a esse eixo.
        for (int u = 0; u < unhas.Length; u++)
        {
            int ant = UNHAS[u, 0], ponta = UNHAS[u, 1];
            Vector3 ao = p[ponta] - p[ant];
            if (ao.sqrMagnitude < 1e-8f) { unhas[u].gameObject.SetActive(false); continue; }
            ao.Normalize();
            Vector3 fora = Vector3.Cross(ao, ladoDaMao);
            if (Vector3.Dot(Vector3.Cross(cimaDaMao, ladoDaMao), dorso) < 0f) fora = -fora;
            if (fora.sqrMagnitude < 1e-6f) fora = dorso;
            fora.Normalize();

            float r = RAIO[ponta];
            unhas[u].gameObject.SetActive(true);
            unhas[u].localPosition = Vector3.Lerp(p[ant], p[ponta], 0.62f) + fora * (r * 0.80f);
            unhas[u].localRotation = Quaternion.LookRotation(fora, ao);
            unhas[u].localScale    = new Vector3(r * 1.30f, r * 1.75f, r * 0.42f);
        }

        // Antebraco (manga), continuando o eixo da palma para baixo
        antebraco.gameObject.SetActive(mostrarAntebraco);
        if (mostrarAntebraco)
        {
            Vector3 inicio = p[0] - cimaDaMao * 0.85f;
            antebraco.localPosition = inicio;
            antebraco.localRotation = Quaternion.FromToRotation(Vector3.up, cimaDaMao);
            antebraco.localScale    = new Vector3(1f, 0.70f, 1f);
        }

        MontarPalma(p);
    }

    // Placa fechada sobre o contorno da palma, levemente abaulada no meio
    readonly List<Vector3> vPalma = new List<Vector3>();
    readonly List<int>     tPalma = new List<int>();

    void MontarPalma(Vector3[] p)
    {
        int n = ANEL_DA_PALMA.Length;
        Vector3 centro = Vector3.zero;
        for (int i = 0; i < n; i++) centro += p[ANEL_DA_PALMA[i]];
        centro /= n;

        // Normal do plano da palma (metodo de Newell, estavel para poligonos
        // que nao sao perfeitamente planos)
        Vector3 normal = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            Vector3 a = p[ANEL_DA_PALMA[i]], b = p[ANEL_DA_PALMA[(i + 1) % n]];
            normal.x += (a.y - b.y) * (a.z + b.z);
            normal.y += (a.z - b.z) * (a.x + b.x);
            normal.z += (a.x - b.x) * (a.y + b.y);
        }
        if (normal.sqrMagnitude < 1e-10f) normal = Vector3.forward;
        normal.Normalize();

        float h = MEIA_ESPESSURA_PALMA, bojo = 0.045f;
        vPalma.Clear(); tPalma.Clear();

        // Faces da frente e de tras: leque a partir do centro
        for (int face = 0; face < 2; face++)
        {
            float s = (face == 0) ? 1f : -1f;
            int c = vPalma.Count;
            vPalma.Add(centro + normal * (s * (h + bojo)));
            for (int i = 0; i < n; i++) vPalma.Add(p[ANEL_DA_PALMA[i]] + normal * (s * h));
            for (int i = 0; i < n; i++)
                Triangulo(c, c + 1 + i, c + 1 + (i + 1) % n, normal * s);
        }

        // Laterais
        for (int i = 0; i < n; i++)
        {
            Vector3 a = p[ANEL_DA_PALMA[i]], b = p[ANEL_DA_PALMA[(i + 1) % n]];
            Vector3 fora = ((a + b) * 0.5f - centro);
            int v = vPalma.Count;
            vPalma.Add(a + normal * h); vPalma.Add(b + normal * h);
            vPalma.Add(b - normal * h); vPalma.Add(a - normal * h);
            Triangulo(v, v + 1, v + 2, fora);
            Triangulo(v, v + 2, v + 3, fora);
        }

        malhaDaPalma.Clear();
        malhaDaPalma.SetVertices(vPalma);
        malhaDaPalma.SetTriangles(tPalma, 0);
        malhaDaPalma.RecalculateNormals();
        malhaDaPalma.RecalculateBounds();
    }

    // Acrescenta um triangulo com a face voltada para 'normalDesejada'
    // (no Unity a face visivel e a do produto vetorial (b-a) x (c-a))
    void Triangulo(int a, int b, int c, Vector3 normalDesejada)
    {
        Vector3 n = Vector3.Cross(vPalma[b] - vPalma[a], vPalma[c] - vPalma[a]);
        tPalma.Add(a);
        if (Vector3.Dot(n, normalDesejada) >= 0f) { tPalma.Add(b); tPalma.Add(c); }
        else                                       { tPalma.Add(c); tPalma.Add(b); }
    }
}
