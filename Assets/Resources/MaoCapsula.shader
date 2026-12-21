// Material da mao 3D do modo "Aprenda os sinais" (MaoCapsulas3D.cs).
//
// A iluminacao e calculada aqui mesmo, com uma luz fixa no espaco da camera,
// e nao pelas luzes da cena: assim a mao tem sempre o mesmo aspecto, sem
// depender de como o cenario do jogo esta iluminado.
//
// Primeira passada: a pele, com sombra suave e um leve escurecimento nas
// partes mais distantes (ajuda a ler o que esta na frente).
// Segunda passada: o contorno escuro, desenhado com as faces de tras
// infladas ao longo da normal, no mesmo estilo dos desenhos do jogo.
//
// Fica em Resources para entrar no executavel mesmo sem material salvo.
Shader "DitadoEstrelado/MaoCapsula"
{
    Properties
    {
        _Cor        ("Pele",                 Color) = (0.99, 0.82, 0.66, 1)
        _CorSombra  ("Pele na sombra",       Color) = (0.82, 0.56, 0.43, 1)
        _CorContorno("Contorno",             Color) = (0.24, 0.13, 0.09, 1)
        _Contorno   ("Espessura do contorno", Float) = 0.02
        _ProfCentro ("Distancia ate o centro da mao", Float) = 6
        _ProfFaixa  ("Meia profundidade da mao",      Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Cor, _CorSombra;
            float  _ProfCentro, _ProfFaixa;

            struct saida
            {
                float4 pos    : SV_POSITION;
                float3 normal : TEXCOORD0; // no espaco da camera
                float3 posVis : TEXCOORD1; // no espaco da camera
            };

            saida vert (appdata_base v)
            {
                saida o;
                o.pos    = UnityObjectToClipPos(v.vertex);
                o.normal = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                o.posVis = UnityObjectToViewPos(v.vertex.xyz);
                return o;
            }

            fixed4 frag (saida i) : SV_Target
            {
                float3 n   = normalize(i.normal);
                float3 luz = normalize(float3(-0.35, 0.55, 0.75)); // do alto, a esquerda, da frente
                float3 olho = normalize(-i.posVis);

                // Meia luz: o lado de tras nao fica preto, so mais escuro
                float d = saturate(dot(n, luz) * 0.5 + 0.5);
                d = smoothstep(0.2, 0.95, d);
                float3 cor = lerp(_CorSombra.rgb, _Cor.rgb, d);

                // Brilho discreto, da a leitura de volume
                float3 meio = normalize(luz + olho);
                cor += pow(saturate(dot(n, meio)), 28.0) * 0.10;

                // O que esta mais longe da camera fica um pouco mais escuro
                float prof = -i.posVis.z;
                float t = saturate((prof - _ProfCentro) / max(_ProfFaixa, 0.001) * 0.5 + 0.5);
                cor *= lerp(1.05, 0.80, t);

                return fixed4(cor, 1);
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _CorContorno;
            float  _Contorno;

            float4 vert (appdata_base v) : SV_POSITION
            {
                float3 p = UnityObjectToViewPos(v.vertex.xyz);
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal)));
                p += n * _Contorno;
                return mul(UNITY_MATRIX_P, float4(p, 1));
            }

            fixed4 frag () : SV_Target
            {
                return _CorContorno;
            }
            ENDCG
        }
    }

    Fallback Off
}
