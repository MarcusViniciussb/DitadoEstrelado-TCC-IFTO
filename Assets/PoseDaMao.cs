using UnityEngine;

// PoseDaMao: uma pose da mao descrita pelas ARTICULACOES, como numa mao de
// verdade, e nao por pontos soltos no espaco.
//
// Cada dedo tem tres dobras (base, meio e ponta) e uma abertura lateral; o
// polegar gira na raiz e dobra em duas juntas; o punho liga a mao ao antebraco.
// Os ossos tem tamanho fixo e cada junta so vai ate onde uma mao vai (ver
// Limitar). A passagem de uma pose a outra e feita nos ANGULOS: qualquer
// instante da animacao e, por construcao, uma mao possivel.
//
// Eixos da palma: X para o lado do polegar, Y para os dedos, Z para fora da
// palma. Tamanhos na unidade "punho ate a base do dedo medio = 1".
[System.Serializable]
public struct PoseDaMao
{
    // Dobras em graus: x = base, y = meio, z = ponta. w = abertura lateral
    // (positivo = para o lado do polegar)
    public Vector4 indicador, medio, anelar, minimo;

    // Polegar. raiz: x = afasta para o lado, y = avanca para a frente da
    // palma, z = gira em torno de si (oposicao). dobras: x = meio, y = ponta
    public Vector3 polegarRaiz;
    public Vector2 polegarDobras;

    // Antebraco: orientacao no espaco (Y do cotovelo para o punho, Z para
    // onde a palma olha com o punho reto)
    public Quaternion antebraco;
    // Punho: x = dobra (positivo = para o lado da palma), y = desvio lateral
    // (positivo = para o lado do dedo minimo)
    public Vector2 punho;
    // Onde esta o punho
    public Vector3 lugar;

    // ── Esqueleto ───────────────────────────────────────────────────────────

    // Base de cada dedo na palma: indicador, medio, anelar e minimo. As
    // cabecas dos metacarpos formam um arco, com o minimo mais baixo
    static readonly Vector3[] BASE =
    {
        new Vector3( 0.265f, 0.965f, 0.015f), new Vector3( 0.000f, 1.000f, 0.000f),
        new Vector3(-0.255f, 0.935f, 0.012f), new Vector3(-0.490f, 0.810f, 0.050f)
    };
    static readonly Vector3 BASE_DO_POLEGAR = new Vector3(0.200f, 0.200f, 0.090f);

    // Falanges (da base para a ponta)
    static readonly Vector3[] FALANGES =
    {
        new Vector3(0.430f, 0.285f, 0.215f), new Vector3(0.485f, 0.315f, 0.222f),
        new Vector3(0.450f, 0.295f, 0.218f), new Vector3(0.350f, 0.215f, 0.190f)
    };
    static readonly Vector3 OSSOS_DO_POLEGAR = new Vector3(0.400f, 0.335f, 0.275f);

    // Os dedos fechados nao dobram paralelos: convergem para a raiz do
    // polegar. Giro, em graus, do eixo de dobra de cada dedo
    static readonly float[] CONVERGENCIA = { -3f, 2f, 7f, 13f };

    // ── Limites das juntas (graus) ──────────────────────────────────────────
    // Amplitude normal de uma mao adulta, em numeros arredondados: base dos
    // dedos ate 90, meio ate 110, ponta ate 80; punho 80 para a palma, 70 para
    // o dorso, 20 para o lado do polegar e 35 para o lado do minimo
    static Vector4 LimitarDedo(Vector4 d)
    {
        d.x = Mathf.Clamp(d.x, -20f, 90f);
        d.y = Mathf.Clamp(d.y,   0f, 110f);
        d.z = Mathf.Clamp(d.z,  -5f, 80f);
        // Com a base dobrada os ligamentos travam a abertura lateral
        float folga = Mathf.Lerp(25f, 6f, Mathf.Clamp01(d.x / 80f));
        d.w = Mathf.Clamp(d.w, -folga, folga);
        return d;
    }

    public PoseDaMao Limitar()
    {
        var p = this;
        p.indicador = LimitarDedo(indicador);
        p.medio     = LimitarDedo(medio);
        p.anelar    = LimitarDedo(anelar);
        p.minimo    = LimitarDedo(minimo);
        p.polegarRaiz = new Vector3(Mathf.Clamp(polegarRaiz.x, -15f, 65f),
                                    Mathf.Clamp(polegarRaiz.y, -10f, 65f),
                                    Mathf.Clamp(polegarRaiz.z, -115f, -20f));
        p.polegarDobras = new Vector2(Mathf.Clamp(polegarDobras.x, -5f, 60f),
                                      Mathf.Clamp(polegarDobras.y, -15f, 85f));
        p.punho = new Vector2(Mathf.Clamp(punho.x, -70f, 80f),
                              Mathf.Clamp(punho.y, -20f, 35f));
        return p;
    }

    // ── Montagem ────────────────────────────────────────────────────────────

    // Orientacao do antebraco a partir de para onde ele aponta e para onde a
    // palma olha
    public static Quaternion Antebraco(Vector3 aponta, Vector3 palma)
    {
        aponta.Normalize();
        palma -= aponta * Vector3.Dot(palma, aponta);
        return Quaternion.LookRotation(palma, aponta);
    }

    public Quaternion GiroDaMao
    {
        get
        {
            return antebraco * Quaternion.AngleAxis(punho.y, Vector3.forward)
                             * Quaternion.AngleAxis(punho.x, Vector3.right);
        }
    }

    Vector4 Dedo(int d)
    {
        return d == 0 ? indicador : d == 1 ? medio : d == 2 ? anelar : minimo;
    }

    // Calcula as 21 articulacoes (mesma numeracao do MediaPipe) e, para cada
    // dedo, a direcao do dorso da ponta, onde fica a unha
    public void Montar(Vector3[] pontos, Vector3[] dorsos,
                       float largura = 1f, float tamanho = 1f)
    {
        var p = Limitar();
        Quaternion mao = p.GiroDaMao;

        pontos[0] = Vector3.zero;

        // Polegar
        Quaternion g = Quaternion.AngleAxis(-p.polegarRaiz.x, Vector3.forward)
                     * Quaternion.AngleAxis( p.polegarRaiz.y, Vector3.right)
                     * Quaternion.AngleAxis( p.polegarRaiz.z, Vector3.up);
        pontos[1] = new Vector3(BASE_DO_POLEGAR.x * largura, BASE_DO_POLEGAR.y, BASE_DO_POLEGAR.z);
        pontos[2] = pontos[1] + g * Vector3.up * (OSSOS_DO_POLEGAR.x * tamanho);
        g *= Quaternion.AngleAxis(p.polegarDobras.x, Vector3.right);
        pontos[3] = pontos[2] + g * Vector3.up * (OSSOS_DO_POLEGAR.y * tamanho);
        g *= Quaternion.AngleAxis(p.polegarDobras.y, Vector3.right);
        pontos[4] = pontos[3] + g * Vector3.up * (OSSOS_DO_POLEGAR.z * tamanho);
        dorsos[0] = g * Vector3.back;

        // Demais dedos
        for (int d = 0; d < 4; d++)
        {
            Vector4 a = p.Dedo(d);
            int b = 5 + d * 4;
            pontos[b] = new Vector3(BASE[d].x * largura, BASE[d].y, BASE[d].z);
            g = Quaternion.AngleAxis(-a.w, Vector3.forward)
              * Quaternion.AngleAxis(CONVERGENCIA[d], Vector3.up);
            for (int k = 0; k < 3; k++)
            {
                g *= Quaternion.AngleAxis(a[k], Vector3.right);
                pontos[b + 1 + k] = pontos[b + k] + g * Vector3.up * (FALANGES[d][k] * tamanho);
            }
            dorsos[d + 1] = g * Vector3.back;
        }

        for (int i = 0; i < 21; i++) pontos[i] = p.lugar + mao * pontos[i];
        for (int i = 0; i < 5;  i++) dorsos[i] = mao * dorsos[i];
    }

    // Passa de uma pose a outra. Dedos e polegar tem andamentos proprios,
    // para um nao atravessar o outro no caminho
    public static PoseDaMao Interpolar(PoseDaMao a, PoseDaMao b,
                                       float dedos, float polegar, float braco)
    {
        PoseDaMao r;
        r.indicador     = Vector4.Lerp(a.indicador, b.indicador, dedos);
        r.medio         = Vector4.Lerp(a.medio,     b.medio,     dedos);
        r.anelar        = Vector4.Lerp(a.anelar,    b.anelar,    dedos);
        r.minimo        = Vector4.Lerp(a.minimo,    b.minimo,    dedos);
        r.polegarRaiz   = Vector3.Lerp(a.polegarRaiz,   b.polegarRaiz,   polegar);
        r.polegarDobras = Vector2.Lerp(a.polegarDobras, b.polegarDobras, polegar);
        r.antebraco     = Quaternion.Slerp(a.antebraco, b.antebraco, braco);
        r.punho         = Vector2.Lerp(a.punho, b.punho, braco);
        r.lugar         = Vector3.Lerp(a.lugar, b.lugar, braco);
        return r;
    }

    public static PoseDaMao Interpolar(PoseDaMao a, PoseDaMao b, float t)
    {
        return Interpolar(a, b, t, t, t);
    }
}
