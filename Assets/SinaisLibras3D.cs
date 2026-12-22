using UnityEngine;
using System.Collections.Generic;

// SinaisLibras3D: a pose e o movimento de cada letra do alfabeto manual da
// Libras, para a mao 3D do modo "Aprenda os sinais".
//
// Cada letra e descrita como se descreve um sinal: a configuracao da mao
// (Formas, em graus por junta), para onde a mao aponta, para onde a palma olha
// e o movimento. Referencias consultadas: videos do dicionario do INES e do
// professor do Sing Libras, e os desenhos em Resources/SinaisLibras.
//
// Eixos das poses: -X e o lado do corpo de quem sinaliza (e do polegar, com a
// palma de frente), +Y e para cima, -Z e para quem olha. Na tela, a
// MaoCapsulas3D poe o -X a DIREITA.
//
// A orientacao segue o cartaz do alfabeto manual do Toda Materia: mao direita,
// vista de frente na maioria das letras. C, C-cedilha, D, F, J, O, P, T, X e Z sao
// vistas por quem faz o sinal, como cada um ve a propria mao.
public static class SinaisLibras3D
{
    public class Sinal
    {
        public PoseDaMao pose;                                 // letra parada
        public System.Func<float, PoseDaMao> movimento;        // de 0 a 1; null = parada
        public float duracao = 1f;                             // do movimento, em segundos
        public int   pontoDoRastro = 0;                        // articulacao que desenha no ar
        public bool  polegarPrimeiro = false;                  // o polegar fica por baixo dos dedos

        public PoseDaMao Pose(float m)
        {
            return (movimento != null) ? movimento(Mathf.Clamp01(m)) : pose;
        }
    }

    // ── Configuracoes de mao ────────────────────────────────────────────────
    // D(base, meio, ponta, abertura): dobras de um dedo, na ordem indicador,
    // medio, anelar e minimo.
    // P(afasta, avanca, gira, meio, ponta): polegar
    static readonly Dictionary<string, PoseDaMao> Formas = new Dictionary<string, PoseDaMao>
    {
        // <formas>
        // Mao aberta, ponto de partida de todas as letras
        { "ABERTA", Forma(D(0, 4, 2, 9), D(0, 4, 2, 1), D(0, 4, 2, -7), D(0, 4, 2, -15),
                      P(48, 12, -70, 3, 3)) },
        // Punho fechado, polegar em pe ao lado do indicador
        { "A", Forma(D(82, 100, 60, 0), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(35, -4, -64, 22, 11)) },
        // Quatro dedos juntos e retos, polegar dobrado sobre a palma
        { "B", Forma(D(0, 2, 2, 0), D(0, 2, 2, 0), D(0, 2, 2, 0), D(0, 2, 2, 2),
                      P(30, 35, -97, 54, 82)) },
        // Dedos juntos em curva, polegar oposto (o C-cedilha usa a mesma forma)
        { "C", Forma(D(28, 42, 28, 0), D(28, 44, 28, 0), D(28, 44, 28, 0), D(30, 42, 26, 2),
                      P(0, 61, -90, 5, 4)) },
        // Indicador reto; os outros fecham um circulo com o polegar
        { "D", Forma(D(0, 3, 2, 0), D(62, 58, 38, 2), D(66, 62, 38, 1), D(70, 62, 38, 2),
                      P(22, 64, -90, 6, 55)) },
        // Dedos encolhidos em garra, com o polegar dobrado por baixo das pontas
        { "E", Forma(D(14, 84, 56, 0), D(14, 84, 56, 0), D(14, 84, 56, 0), D(14, 82, 54, 0),
                      P(21, 43, -104, 51, 53)) },
        // Indicador esticado para a frente com o polegar do lado de FORA dele
        { "F", Forma(D(86, 8, 5, 0), D(4, 4, 2, 1), D(-6, 5, 3, -5), D(-13, 6, 3, -10),
                      P(31, 13, -86, 10, 19)) },
        // Como o F, mas com o polegar por TRAS do indicador
        { "T", Forma(D(86, 8, 5, 3), D(4, 4, 2, 1), D(-6, 5, 3, -5), D(-13, 6, 3, -10),
                      P(1, 32, -115, 36, -13)) },
        // Indicador reto e polegar em pe, encostado nele
        { "G", Forma(D(0, 3, 2, 2), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(28, 13, -105, 19, 10)) },
        // A mao do G virada para baixo
        { "Q", Forma(D(36, 5, 3, 0), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(23, 22, -115, 18, 0)) },
        // Indicador reto, medio para a frente e polegar entre os dois
        { "H", Forma(D(0, 3, 2, 9), D(34, 6, 4, -14), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(18, 26, -115, 32, 3)) },
        // Indicador e medio em V, com o polegar entre os dois
        { "K", Forma(D(0, 3, 2, 13), D(14, 5, 3, -15), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(18, 26, -115, 34, 6)) },
        // A mao do H com o medio mais aberto
        { "P", Forma(D(0, 3, 2, 6), D(50, 6, 4, -4), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(24, 27, -105, 31, 15)) },
        // So o minimo levantado, polegar por cima dos dedos (tambem J)
        { "I", Forma(D(82, 100, 60, 0), D(84, 102, 62, 0), D(84, 102, 62, 0), D(0, 3, 2, -6),
                      P(3, 62, -115, 27, 36)) },
        // Indicador reto e polegar aberto, em angulo reto
        { "L", Forma(D(0, 3, 2, 2), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(62, 8, -60, 0, -6)) },
        // Tres dedos juntos, caindo; o polegar prende o minimo
        { "M", Forma(D(62, 8, 5, -3), D(62, 8, 5, 0), D(62, 8, 5, 3), D(84, 102, 60, 0),
                      P(8, 49, -95, 42, 79)) },
        // Dois dedos juntos, caindo; o polegar prende os outros
        { "N", Forma(D(62, 8, 5, -3), D(62, 8, 5, 1), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(5, 60, -95, 30, 64)) },
        // Todas as pontas encontram o polegar
        { "O", Forma(D(42, 56, 36, 0), D(45, 56, 34, 0), D(34, 62, 40, 0), D(22, 66, 44, 2),
                      P(1, 48, -90, 6, 3)) },
        // Indicador e medio cruzados
        { "R", Forma(D(14, 8, 5, -21), D(-12, 26, 14, 6), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(-8, 54, -115, 28, 18)) },
        // Punho fechado com o polegar na frente dos dedos
        { "S", Forma(D(82, 100, 60, 0), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(3, 62, -115, 27, 36)) },
        // Indicador e medio retos e juntos
        { "U", Forma(D(0, 3, 2, -2), D(0, 3, 2, 1), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(-8, 54, -115, 28, 18)) },
        // Indicador e medio retos e separados
        { "V", Forma(D(0, 3, 2, 14), D(0, 3, 2, -12), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(-8, 54, -115, 28, 18)) },
        // Tres dedos retos e separados; o polegar prende o minimo
        { "W", Forma(D(0, 3, 2, 15), D(0, 3, 2, 0), D(0, 3, 2, -14), D(80, 98, 58, 0),
                      P(-1, 42, -99, 34, 40)) },
        // Indicador em gancho
        { "X", Forma(D(8, 88, 48, 2), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(3, 62, -115, 27, 36)) },
        // Polegar e minimo abertos
        { "Y", Forma(D(82, 100, 60, 0), D(84, 102, 62, 0), D(84, 102, 62, 0), D(0, 3, 2, -20),
                      P(60, 8, -60, 0, -8)) },
        // Indicador reto, os outros fechados sob o polegar
        { "Z", Forma(D(0, 3, 2, 2), D(84, 102, 62, 0), D(84, 102, 62, 0), D(82, 100, 60, 0),
                      P(3, 62, -115, 27, 36)) },
        // </formas>
    };

    static Vector4 D(float baseDoDedo, float meio, float ponta, float abertura)
    {
        return new Vector4(baseDoDedo, meio, ponta, abertura);
    }

    struct Polegar { public Vector3 raiz; public Vector2 dobras; }

    static Polegar P(float afasta, float avanca, float gira, float meio, float ponta)
    {
        return new Polegar { raiz = new Vector3(afasta, avanca, gira), dobras = new Vector2(meio, ponta) };
    }

    static PoseDaMao Forma(Vector4 indicador, Vector4 medio, Vector4 anelar, Vector4 minimo, Polegar polegar)
    {
        return new PoseDaMao
        {
            indicador = indicador, medio = medio, anelar = anelar, minimo = minimo,
            polegarRaiz = polegar.raiz, polegarDobras = polegar.dobras,
            antebraco = Quaternion.identity
        };
    }

    // ── Orientacao ──────────────────────────────────────────────────────────

    static Vector3 V(float x, float y, float z) { return new Vector3(x, y, z); }

    // Orienta a mao: para onde apontam os dedos retos, para onde olha a palma
    // e para onde aponta o antebraco. O punho dobra o que faltar entre os dois.
    static PoseDaMao Orientar(PoseDaMao p, Vector3 dedos, Vector3 palma, Vector3 braco)
    {
        Quaternion mao = PoseDaMao.Antebraco(dedos, palma);
        Vector3 b = Quaternion.Inverse(mao) * braco.normalized;
        p.punho = new Vector2(Mathf.Atan2(-b.z, b.y) * Mathf.Rad2Deg,
                              Mathf.Asin(Mathf.Clamp(b.x, -1f, 1f)) * Mathf.Rad2Deg);
        p.antebraco = mao * Quaternion.Inverse(
            Quaternion.AngleAxis(p.punho.y, Vector3.forward) *
            Quaternion.AngleAxis(p.punho.x, Vector3.right));
        return p;
    }

    static PoseDaMao Mao(string forma, Vector3 dedos, Vector3 palma, Vector3 braco)
    {
        return Orientar(Formas[forma], dedos, palma, braco);
    }

    static Sinal Parada(string forma, Vector3 dedos, Vector3 palma, Vector3 braco)
    {
        return new Sinal { pose = Mao(forma, dedos, palma, braco) };
    }

    // Direcoes mais usadas
    static readonly Vector3 CIMA      = new Vector3(-0.08f, 0.98f, -0.14f);
    static readonly Vector3 BRACO     = new Vector3(-0.16f, 0.98f, -0.08f);
    static readonly Vector3 DE_FRENTE = new Vector3(-0.22f, -0.10f, -0.97f);
    static readonly Vector3 MEIO_LADO = new Vector3(-0.55f, -0.10f, -0.83f);
    // A palma para a esquerda da tela: quem olha ve o lado do polegar
    static readonly Vector3 DE_LADO   = new Vector3( 0.97f, -0.08f, -0.18f);
    static readonly Vector3 CIMA_DE_LADO  = new Vector3(0.05f, 0.99f, -0.10f);
    static readonly Vector3 BRACO_DE_LADO = new Vector3(0.20f, 0.97f, -0.12f);

    public static readonly PoseDaMao Aberta = Mao("ABERTA", CIMA, DE_FRENTE, BRACO);

    // ── Letras ──────────────────────────────────────────────────────────────

    static readonly Dictionary<string, Sinal> tabela = Montar();

    public static Sinal Obter(string letra)
    {
        Sinal s;
        return tabela.TryGetValue(letra, out s) ? s : null;
    }

    static Dictionary<string, Sinal> Montar()
    {
        var t = new Dictionary<string, Sinal>();

        // De frente para quem olha
        foreach (var l in new[] { "A", "B", "E", "F", "G", "I", "L", "S" })
            t[l] = Parada(l, CIMA, DE_FRENTE, BRACO);
        // Um pouco de lado, para mostrar o que os dedos fazem entre si
        foreach (var l in new[] { "U", "V" })
            t[l] = Parada(l, CIMA, MEIO_LADO, BRACO);
        // R: de frente, para os dedos cruzarem para o lado do minimo. De lado
        // eles pareciam tombar para o polegar, como numa mao invertida
        t["R"] = Parada("R", V(0.06f, 0.99f, -0.10f), DE_FRENTE, BRACO);
        // De lado: de frente nao se ve a curva da mao nem o que o indicador e o
        // polegar fazem entre si
        foreach (var l in new[] { "C", "D", "F", "O", "T" })
            t[l] = Parada(l, CIMA_DE_LADO, DE_LADO, BRACO_DE_LADO);

        // Dedos para baixo: o antebraco vem de tras, o punho dobra e os dedos
        // caem a partir da base. Assim o punho nao precisa ir ao limite
        t["M"] = Parada("M", V(-0.22f, -0.10f, -0.97f), V(0.00f, -0.99f, 0.10f), V(-0.64f, 0.34f, -0.69f));
        t["N"] = Parada("N", V(-0.22f, -0.10f, -0.97f), V(0.00f, -0.99f, 0.10f), V(-0.64f, 0.34f, -0.69f));
        t["Q"] = Parada("Q", V(-0.14f, -0.45f, -0.88f), V(0.12f, -0.87f, 0.48f), V(-0.62f, 0.26f, -0.74f));

        // P: a mao do H deitada, com a palma para baixo, apontando para a esquerda
        t["P"] = Parada("P", V(0.94f, 0.26f, -0.22f), V(0.18f, -0.90f, -0.40f), V(0.97f, 0.05f, -0.22f));

        // Letras em que o polegar fica por baixo dos dedos
        foreach (var l in new[] { "B", "E", "T", "M", "O" }) t[l].polegarPrimeiro = true;

        t["H"] = new Sinal { movimento = MoverH, duracao = 1.1f };
        t["K"] = new Sinal { movimento = MoverK, duracao = 0.8f };
        t["W"] = new Sinal { movimento = MoverW, duracao = 0.8f };
        t["X"] = new Sinal { movimento = MoverX, duracao = 1.0f };
        t["Ç"] = new Sinal { movimento = MoverCedilha, duracao = 1.3f };
        t["J"] = new Sinal { movimento = MoverJ, duracao = 1.7f, pontoDoRastro = 20 };
        t["Z"] = new Sinal { movimento = MoverZ, duracao = 2.0f, pontoDoRastro = 8 };
        t["Y"] = new Sinal { movimento = MoverY, duracao = 1.0f };
        return t;
    }

    // ── Movimentos (m vai de 0 a 1) ─────────────────────────────────────────

    static float Suave(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    // H: o antebraco gira e a palma passa de frente para quem sinaliza
    static PoseDaMao MoverH(float m)
    {
        float giro = Mathf.Lerp(25f, 160f, Suave(m)) * Mathf.Deg2Rad;
        Vector3 palma = V(-Mathf.Sin(giro), 0f, -Mathf.Cos(giro));
        return Mao("H", V(-0.03f, 1f, -0.05f), palma, V(-0.10f, 1f, -0.06f));
    }

    // K: de frente, a mao inteira sobe
    static PoseDaMao MoverK(float m)
    {
        var baixo = Mao("K", V(-0.04f, 0.93f, -0.36f), V(-0.22f, -0.36f, -0.91f), V(-0.10f, 0.98f, -0.15f));
        var alto  = Mao("K", V(-0.04f, 1.00f, -0.06f), V(-0.22f, -0.06f, -0.97f), V(-0.12f, 0.99f, -0.06f));
        baixo.lugar = V(0f, -0.85f, 0f);
        return PoseDaMao.Interpolar(baixo, alto, Suave(m));
    }

    // W: o punho levanta a mao
    static PoseDaMao MoverW(float m)
    {
        var baixo = Mao("W", V(-0.16f, 0.62f, -0.77f), V(-0.20f, -0.78f, -0.59f), V(-0.14f, 0.97f, -0.18f));
        var alto  = Mao("W", V(-0.06f, 1.00f, -0.06f), V(-0.22f, -0.05f, -0.97f), V(-0.14f, 0.99f, -0.06f));
        baixo.lugar = V(0f, -0.55f, 0f);
        return PoseDaMao.Interpolar(baixo, alto, Suave(m));
    }

    // X: a mao aponta para fora, com o indicador por cima, e o gancho e puxado
    // para o lado do corpo
    static PoseDaMao MoverX(float m)
    {
        var p = Mao("X", V(0.95f, 0.20f, -0.24f), V(0.15f, -0.80f, -0.58f), V(0.97f, 0.08f, -0.22f));
        float s = Suave(m);
        p.indicador.y = Mathf.Lerp(58f, 88f, s);
        p.indicador.z = Mathf.Lerp(32f, 48f, s);
        p.lugar = V(-0.85f, -0.05f, 0.10f) * s;
        return p;
    }

    // C-cedilha: a mao do C treme de leve, descendo um pouco
    static PoseDaMao MoverCedilha(float m)
    {
        float onda  = Mathf.Sin(m * 3f * 2f * Mathf.PI);
        float forca = Mathf.Sin(Mathf.Clamp01(m * 1.02f) * Mathf.PI);
        var p = Mao("C", CIMA_DE_LADO, DE_LADO, BRACO_DE_LADO);
        p.punho.x += 9f * onda * forca;
        p.punho.y += 7f * onda * forca;
        p.lugar = V(0f, -0.22f * Suave(m) + 0.05f * onda * forca, 0f);
        return p;
    }

    // J: o minimo desenha a letra no ar enquanto o antebraco gira. Como no Z, a
    // mao e vista por quem escreve, e o J sai legivel
    static PoseDaMao MoverJ(float m)
    {
        var a = Mao("I", V(0.22f, 0.95f, -0.22f), V(-0.20f, -0.15f, -0.96f), V(0.14f, 0.98f, -0.14f));
        var b = Mao("I", V(-0.35f, 0.50f, -0.80f), V(-0.72f, -0.68f, -0.10f), V(-0.20f, 0.90f, -0.38f));
        var c = Mao("I", V(-0.45f, 0.88f, -0.10f), V(-0.30f, -0.05f,  0.95f), V(-0.22f, 0.97f, -0.08f));
        float s = Mathf.Lerp(m, Suave(m), 0.6f);
        var p = (s < 0.55f) ? PoseDaMao.Interpolar(a, b, Suave(s / 0.55f))
                            : PoseDaMao.Interpolar(b, c, Suave((s - 0.55f) / 0.45f));

        // As poses acima estao de frente: meia volta para ver de costas
        p.antebraco = Quaternion.AngleAxis(180f, Vector3.up) * p.antebraco;

        // Haste de cima para baixo e o gancho para o lado do corpo, que nesta
        // vista fica a esquerda da tela (+X)
        const float RAIO = 0.46f, HASTE = 1.05f;
        float curva = Mathf.PI * RAIO, total = HASTE + curva, d = s * total;
        Vector3 ponta;
        if (d < HASTE) ponta = V(-RAIO, HASTE - d, 0f);
        else
        {
            float ang = (d - HASTE) / RAIO;
            ponta = V(-RAIO * Mathf.Cos(ang), -RAIO * Mathf.Sin(ang), 0f);
        }
        return LevarPonta(p, 20, ponta);
    }

    // Y: a mao comeca tombada para o lado do minimo e sobe em arco
    static PoseDaMao MoverY(float m)
    {
        var baixo = Mao("Y", V( 0.66f, 0.74f, -0.12f), V(-0.10f, -0.08f, -0.99f), V( 0.22f, 0.97f, -0.10f));
        var alto  = Mao("Y", V(-0.06f, 0.99f, -0.12f), DE_FRENTE, BRACO);
        float s = Suave(m);
        var p = PoseDaMao.Interpolar(baixo, alto, s);
        p.lugar = V(0.55f * (1f - s), -0.75f * (1f - Mathf.Sin(s * Mathf.PI * 0.5f)), 0f);
        return p;
    }

    // Z: o indicador desenha a letra no ar. A mao aparece de costas, do ponto de
    // vista de quem escreve, e o Z sai legivel
    static PoseDaMao MoverZ(float m)
    {
        var p = Mao("Z", V(0.10f, 0.93f, 0.35f), V(0.22f, -0.35f, 0.91f), V(0.14f, 0.97f, 0.20f));
        const float L = 0.72f, H = 0.62f;
        Vector3 ponta; // +X fica a esquerda da tela
        if      (m < 0.30f) ponta = Vector3.Lerp(V( L,  H, 0f), V(-L,  H, 0f), Suave(m / 0.30f));
        else if (m < 0.70f) ponta = Vector3.Lerp(V(-L,  H, 0f), V( L, -H, 0f), Suave((m - 0.30f) / 0.40f));
        else                ponta = Vector3.Lerp(V( L, -H, 0f), V(-L, -H, 0f), Suave((m - 0.70f) / 0.30f));

        // O antebraco acompanha: inclina para o lado do traco
        p.antebraco = Quaternion.AngleAxis(-ponta.x * 14f, Vector3.forward) * p.antebraco;
        return LevarPonta(p, 8, ponta);
    }

    static readonly Vector3[] auxPontos = new Vector3[21];
    static readonly Vector3[] auxDorsos = new Vector3[5];

    // Desloca a mao inteira para a articulacao dada ficar exatamente no alvo
    static PoseDaMao LevarPonta(PoseDaMao p, int articulacao, Vector3 alvo)
    {
        p.lugar = Vector3.zero;
        p.Montar(auxPontos, auxDorsos);
        p.lugar = alvo - auxPontos[articulacao];
        return p;
    }
}
