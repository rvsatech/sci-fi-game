// Escudo de energia (barreira sci-fi): transparente, borda brilhante (fresnel), grade de hexágonos e
// linhas correndo para cima. Usa a posição no mundo, então funciona em qualquer malha (não precisa de UV).
// _BaseColor: cor e transparência (a barreira pisca branco ao levar tiro trocando essa cor).
Shader "SciFi/EnergyShield"
{
    Properties
    {
        [MainColor] _BaseColor ("Cor (alfa = transparência)", Color) = (0.2, 0.8, 1, 0.35)
        _RimPower ("Borda: fineza", Range(0.5, 8)) = 2.5
        _RimStrength ("Borda: brilho", Range(0, 8)) = 3
        _HexScale ("Hexágonos: tamanho (m)", Range(0.05, 2)) = 0.35
        _HexStrength ("Hexágonos: brilho", Range(0, 4)) = 1.2
        _LineSpeed ("Linhas: velocidade", Range(0, 5)) = 0.8
        _LineStrength ("Linhas: brilho", Range(0, 4)) = 0.8
        _Glow ("Brilho geral (bloom)", Range(0, 8)) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Shield"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _RimPower, _RimStrength, _HexScale, _HexStrength, _LineSpeed, _LineStrength, _Glow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }

            // Distância até a borda do hexágono mais perto (0 = borda).
            float HexEdge(float2 p)
            {
                const float2 r = float2(1.0, 1.7320508);
                float2 h = r * 0.5;
                float2 a = fmod(abs(p), r) - h;
                float2 b = fmod(abs(p - h), r) - h;
                float2 g = dot(a, a) < dot(b, b) ? a : b;
                g = abs(g);
                return 0.5 - max(dot(g, normalize(r)), g.x);
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                float rim = pow(1.0 - saturate(abs(dot(n, v))), _RimPower) * _RimStrength;

                float2 hp = float2(i.positionWS.x + i.positionWS.z, i.positionWS.y) / max(0.01, _HexScale);
                float edge = HexEdge(hp);
                float hex = (1.0 - smoothstep(0.0, 0.06, edge)) * _HexStrength;

                float lines = pow(saturate(sin((i.positionWS.y - _Time.y * _LineSpeed) * 12.0) * 0.5 + 0.5), 12) * _LineStrength;

                float intensity = 0.35 + rim + hex * (0.6 + 0.4 * sin(_Time.y * 3.0 + hp.x * 0.3)) + lines;
                half3 color = _BaseColor.rgb * intensity * _Glow;
                half alpha = saturate(_BaseColor.a * (0.6 + rim + hex * 0.5));
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
