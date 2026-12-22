// Mao 3D do modo "Aprenda os sinais" (MaoCapsulas3D.cs).
//
// A mao nao e uma malha: e uma superficie continua definida por uma funcao de
// distancia, calculada a partir das articulacoes que o script envia. Cada
// pixel lanca um raio e caminha ate encostar nessa superficie. Por isso os
// dedos se fundem na palma sem emendas, em qualquer pose, e nao ha modelo de
// terceiros nem malha para deformar.
//
//  - palma: metacarpos, base do polegar e lateral da mao, fundidos
//  - dedos: fundidos na palma so pela primeira falange. As outras apenas
//    encostam, senao um dedo dobrado derreteria dentro da mao
//  - contorno: raios que passam raspando na mao ganham a cor do contorno,
//    inclusive quando um dedo passa na frente de outra parte
//
// Fica em Resources para entrar no executavel mesmo sem material salvo.
Shader "DitadoEstrelado/MaoCapsula"
{
    Properties
    {
        _Cor        ("Pele",           Color) = (1.00, 0.80, 0.64, 1)
        _CorSombra  ("Pele na sombra", Color) = (0.86, 0.50, 0.38, 1)
        _CorRubor   ("Rubor",          Color) = (1.00, 0.56, 0.48, 1)
        _CorUnha    ("Unha",           Color) = (1.00, 0.88, 0.84, 1)
        _CorManga   ("Manga",          Color) = (0.20, 0.45, 0.92, 1)
        _CorPunho   ("Punho da manga", Color) = (0.96, 0.97, 1.00, 1)
        _CorContorno("Contorno",       Color) = (0.36, 0.17, 0.13, 1)
        _CorRastro  ("Rastro do dedo", Color) = (1.00, 0.85, 0.25, 1)
        _Contorno   ("Espessura do contorno", Float) = 0.022
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            ZTest Always
            Blend Off

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            #define PASSOS 72

            float4 _Cor, _CorSombra, _CorRubor, _CorUnha, _CorManga, _CorPunho, _CorContorno;
            float  _Contorno;

            // Tudo no espaco da mao. xyz = posicao, w = raio
            float4 _Palma[12];  // 6 trechos (inicio, fim)
            float4 _Dedo[20];   // 5 dedos x 4 pontos (base, meio, meio, ponta)
            float4 _Limite[5];  // esfera que envolve cada dedo
            float4 _UnhaPos[5], _UnhaCima[5], _UnhaEixo[5];
            float4 _Pulso;      // inicio do antebraco
            float4 _Braco;      // xyz = direcao do antebraco
            float4 _Olho, _EixoX, _EixoY, _EixoZ; // camera
            float4 _Volta;      // esfera que envolve a mao (centro, raio)
            float  _Pixel;      // tamanho de um pixel a distancia 1
            float4 _Rastro[24]; // caminho da ponta do dedo na imagem (J e Z)
            float4 _CorRastro;
            float  _ForcaRastro; // 0 = sem rastro

            struct saida { float4 pos : SV_POSITION; float2 xy : TEXCOORD0; };

            saida vert (appdata_base v)
            {
                saida o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.xy  = v.vertex.xy * 2.0; // -1 a 1 na imagem
                return o;
            }

            // Distancia a um trecho rolico que afina de a.w ate b.w
            float trecho (float3 p, float4 a, float4 b)
            {
                float3 pa = p - a.xyz, ba = b.xyz - a.xyz;
                float h = saturate(dot(pa, ba) / max(dot(ba, ba), 1e-6));
                return length(pa - ba * h) - lerp(a.w, b.w, h);
            }

            // Uniao com transicao arredondada
            float fundir (float a, float b, float k)
            {
                float h = max(k - abs(a - b), 0.0) / k;
                return min(a, b) - h * h * k * 0.25;
            }

            float distPalma (float3 p)
            {
                float d = trecho(p, _Palma[0], _Palma[1]);
                [unroll] for (int i = 1; i < 6; i++)
                    d = fundir(d, trecho(p, _Palma[i * 2], _Palma[i * 2 + 1]), (i == 4) ? 0.20 : 0.10);
                // Pulso: continua a palma ate entrar na manga
                float4 fim = float4(_Pulso.xyz + _Braco.xyz * 0.5, _Pulso.w);
                return fundir(d, trecho(p, _Pulso, fim), 0.14);
            }

            // x = manga, y = punho
            float2 distManga (float3 p)
            {
                float3 q = p - _Pulso.xyz;
                float  y = dot(q, _Braco.xyz);
                float  r = length(q - _Braco.xyz * y);
                float2 m = float2(r - 0.235 - 0.03 * saturate(y - 0.4), abs(y - 5.2) - 4.78);
                float2 c = float2(r - 0.250, abs(y - 0.36) - 0.055);
                return float2(min(max(m.x, m.y), 0.0) + length(max(m, 0.0)) - 0.03,
                              min(max(c.x, c.y), 0.0) + length(max(c, 0.0)) - 0.045);
            }

            // Falanges que se dobram (sem a primeira, que pertence a palma)
            float distPonta (float3 p, int f)
            {
                return fundir(trecho(p, _Dedo[f * 4 + 1], _Dedo[f * 4 + 2]),
                              trecho(p, _Dedo[f * 4 + 2], _Dedo[f * 4 + 3]), 0.035);
            }

            float mapa (float3 p)
            {
                float palma = distPalma(p);
                float2 roupa = distManga(p);
                float d = min(palma, min(roupa.x, roupa.y));
                [loop] for (int f = 0; f < 5; f++)
                {
                    // Longe deste dedo? Nem calcula
                    if (length(p - _Limite[f].xyz) - _Limite[f].w > d) continue;
                    float base  = trecho(p, _Dedo[f * 4], _Dedo[f * 4 + 1]);
                    float ponta = distPonta(p, f);
                    d = min(d, min(fundir(palma, base, 0.07), fundir(base, ponta, 0.035)));
                }
                return d;
            }

            float3 normalEm (float3 p)
            {
                const float2 e = float2(1, -1) * 0.004;
                return normalize(e.xyy * mapa(p + e.xyy) + e.yyx * mapa(p + e.yyx) +
                                 e.yxy * mapa(p + e.yxy) + e.xxx * mapa(p + e.xxx));
            }

            float3 pintar (float3 p, float3 dir, float larguraPixel)
            {
                float3 n = normalEm(p);
                float palma = distPalma(p);
                float2 roupa = distManga(p);

                float3 clara = _Cor.rgb, escura = _CorSombra.rgb;
                float risco = 0.0;   // linha onde duas partes se encostam
                float brilho = 0.10;
                float fino = 0.007 + larguraPixel;

                if (min(roupa.x, roupa.y) < min(palma, 0.004))
                {
                    clara  = (roupa.y < roupa.x) ? _CorPunho.rgb : _CorManga.rgb;
                    escura = clara * float3(0.60, 0.64, 0.80);
                    brilho = 0.03;
                }
                else
                {
                    float d1 = 10.0, d2 = 10.0, rubor = 0.0, unha = 0.0;
                    [loop] for (int f = 0; f < 5; f++)
                    {
                        float ponta = distPonta(p, f);
                        float dedo  = min(ponta, trecho(p, _Dedo[f * 4], _Dedo[f * 4 + 1]));
                        if (dedo < d1) { d2 = d1; d1 = dedo; } else d2 = min(d2, dedo);

                        // Dedo dobrado encostado na palma
                        risco = max(risco, 1.0 - smoothstep(fino * 0.5, fino * 1.8,
                                                            max(ponta, palma)));

                        // Ponta dos dedos mais rosada
                        float4 t = _Dedo[f * 4 + 3];
                        float perto = 1.0 - smoothstep(t.w * 0.8, t.w * 2.3, length(p - t.xyz));
                        rubor = max(rubor, perto * step(ponta, 0.01));

                        // Unha pintada sobre a ponta, do lado de fora do dedo
                        float3 q = p - _UnhaPos[f].xyz;
                        float3 lat = cross(_UnhaEixo[f].xyz, _UnhaCima[f].xyz);
                        float2 u = float2(dot(q, _UnhaEixo[f].xyz) / 0.92, dot(q, lat) / 0.70)
                                 / _UnhaPos[f].w;
                        float forma = pow(abs(u.x), 2.6) + pow(abs(u.y), 2.6);
                        float lado = step(0.15 * _UnhaPos[f].w, dot(q, _UnhaCima[f].xyz));
                        unha = max(unha, (1.0 - smoothstep(0.88, 1.12, forma)) * lado
                                         * step(ponta, 0.01));
                    }
                    // Unha encostada na palma: ali vale a linha, nao a unha
                    unha *= 1.0 - saturate(risco * 2.0);
                    // Dois dedos lado a lado
                    risco = max(risco, 1.0 - smoothstep(fino * 0.5, fino * 1.8, d2));

                    clara  = lerp(clara,  _CorRubor.rgb, rubor * 0.30);
                    escura = lerp(escura, _CorRubor.rgb * 0.85, rubor * 0.20);
                    clara  = lerp(clara,  _CorUnha.rgb, unha);
                    escura = lerp(escura, _CorUnha.rgb * float3(0.92, 0.76, 0.74), unha);
                    brilho += unha * 0.22;
                }

                // Luz fixa em relacao a camera: do alto, a esquerda, da frente
                float3 luz = normalize(-0.45 * normalize(_EixoX.xyz) + 0.65 * normalize(_EixoY.xyz)
                                       - 0.75 * _EixoZ.xyz);
                float d = smoothstep(0.12, 0.92, dot(n, luz) * 0.5 + 0.5);

                // Cantos e dobras recebem menos luz
                float canto = saturate(mapa(p + n * 0.06) / 0.06) * 0.5
                            + saturate(mapa(p + n * 0.16) / 0.16) * 0.5;
                d *= lerp(0.35, 1.0, canto);

                float3 cor = lerp(escura, clara, d);
                cor += pow(saturate(dot(n, normalize(luz - dir))), 36.0) * brilho;
                // Borda macia, um pouco mais quente
                float borda = pow(1.0 - saturate(dot(n, -dir)), 3.0);
                cor = lerp(cor, escura, borda * 0.45);
                return lerp(cor, _CorContorno.rgb, risco * 0.80);
            }

            // Traco que o dedo deixa no ar: por cima da mao, para a letra
            // desenhada nunca ficar escondida
            float4 comRastro (float4 mao, float2 xy)
            {
                if (_ForcaRastro <= 0.0) return mao;
                float d = 10.0;
                [loop] for (int k = 0; k < 23; k++)
                {
                    float2 pa = xy - _Rastro[k].xy, ba = _Rastro[k + 1].xy - _Rastro[k].xy;
                    d = min(d, length(pa - ba * saturate(dot(pa, ba) / max(dot(ba, ba), 1e-6))));
                }
                float px = fwidth(xy.x);
                float a = (1.0 - smoothstep(0.026 - px, 0.026 + px, d)) * _ForcaRastro;
                float total = a + mao.a * (1.0 - a);
                float3 cor = (_CorRastro.rgb * a + mao.rgb * mao.a * (1.0 - a)) / max(total, 1e-4);
                return float4(cor, total);
            }

            float4 desenharMao (saida i)
            {
                float3 ro = _Olho.xyz;
                float3 rd = normalize(_EixoZ.xyz + _EixoX.xyz * i.xy.x + _EixoY.xyz * i.xy.y);

                // So caminha dentro da esfera que envolve a mao
                float3 oc = ro - _Volta.xyz;
                float b = dot(oc, rd);
                float delta = b * b - dot(oc, oc) + _Volta.w * _Volta.w;
                if (delta <= 0.0) return float4(_CorContorno.rgb, 0);
                delta = sqrt(delta);
                float t = max(-b - delta, 0.0), fim = -b + delta;

                float anterior = 1e3; // menor distancia desde a ultima vez longe da mao
                float raspao = 0.0; // quanto o raio passou raspando na mao
                bool  bateu = false;
                float ultima = 1e3;

                [loop] for (int k = 0; k < PASSOS; k++)
                {
                    float d = mapa(ro + rd * t);
                    float px = _Pixel * t;
                    ultima = d;
                    if (d < 0.0015) { bateu = true; break; }
                    // Afastando: o menor valor foi o anterior. So vale como
                    // contorno se o raio se afastar de verdade; senao, uma
                    // dobra rasa da pele viraria uma mancha escura
                    if (d > anterior && d > _Contorno * 0.5)
                        raspao = max(raspao, 1.0 - smoothstep(_Contorno - px, _Contorno + px, anterior));
                    anterior = min(anterior, d);
                    if (d > _Contorno * 2.0) anterior = d;
                    // Perto da mao os passos sao curtos, para o contorno sair liso
                    t += (d < _Contorno * 2.5) ? max(d * 0.75, 0.006) : d * 0.88;
                    if (t > fim) break;
                }

                // Acabaram os passos dentro de uma fresta estreita: ja esta
                // encostado na mao (sem isto o fundo apareceria pela fresta)
                if (!bateu && t <= fim && ultima < 0.08) bateu = true;

                float4 cor = float4(_CorContorno.rgb, raspao);
                if (bateu)
                    cor = float4(lerp(pintar(ro + rd * t, rd, _Pixel * t), _CorContorno.rgb, raspao), 1);

                // A manga sai pela borda da imagem: some aos poucos
                float2 margem = 1.0 - abs(i.xy);
                cor.a *= smoothstep(0.0, 0.05, min(margem.x, margem.y));
                return saturate(cor);
            }

            fixed4 frag (saida i) : SV_Target
            {
                return comRastro(desenharMao(i), i.xy);
            }
            ENDCG
        }
    }

    Fallback Off
}
