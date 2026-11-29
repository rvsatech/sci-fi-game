// Shader de desenho (anime) para URP: sombra em blocos, brilho na borda, emissão e contorno.
// Leve de propósito: uma luz principal com sombra + luzes extras simples.
Shader "SciFi/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap ("Textura", 2D) = "white" {}
        [MainColor] _BaseColor ("Cor", Color) = (1, 1, 1, 1)
        _ShadeColor ("Cor da sombra (multiplica)", Color) = (0.62, 0.64, 0.82, 1)
        _ShadeStep ("Onde a sombra começa", Range(0, 1)) = 0.48
        _ShadeSoftness ("Suavidade da borda da sombra", Range(0.001, 0.3)) = 0.03
        _AmbientStrength ("Luz do ambiente", Range(0, 1)) = 0.35
        _RimColor ("Brilho da borda (cor)", Color) = (1, 1, 1, 1)
        _RimStrength ("Brilho da borda (força)", Range(0, 1)) = 0.2
        _RimPower ("Brilho da borda (finura)", Range(0.5, 8)) = 3.5
        _EmissionMap ("Mapa de emissão", 2D) = "black" {}
        [HDR] _EmissionColor ("Emissão", Color) = (0, 0, 0, 1)
        _OutlineWidth ("Contorno (largura)", Range(0, 0.01)) = 0.0025
        _OutlineColor ("Contorno (cor)", Color) = (0.07, 0.07, 0.1, 1)
        _Cutoff ("Recorte pelo alfa (0 = sem recorte)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadeColor;
            half _ShadeStep;
            half _ShadeSoftness;
            half _AmbientStrength;
            half4 _RimColor;
            half _RimStrength;
            half _RimPower;
            half4 _EmissionColor;
            half _OutlineWidth;
            half4 _OutlineColor;
            half _Cutoff;
        CBUFFER_END

        TEXTURE2D(_BaseMap);      SAMPLER(sampler_BaseMap);
        TEXTURE2D(_EmissionMap);  SAMPLER(sampler_EmissionMap);
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                clip(albedo.a - _Cutoff);

                float3 normal = normalize(input.normalWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));

                // Sombra em blocos: meia-lambert passada por um degrau suave.
                half halfLambert = dot(normal, mainLight.direction) * 0.5h + 0.5h;
                half lit = smoothstep(_ShadeStep - _ShadeSoftness, _ShadeStep + _ShadeSoftness,
                                      halfLambert * mainLight.shadowAttenuation);
                half3 color = lerp(albedo.rgb * _ShadeColor.rgb, albedo.rgb, lit) * mainLight.color;

                // Luz do ambiente (céu), fraca para não lavar o desenho.
                color += SampleSH(normal) * albedo.rgb * _AmbientStrength;

            #if defined(_ADDITIONAL_LIGHTS)
                uint lightCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < lightCount; i++)
                {
                    Light light = GetAdditionalLight(i, input.positionWS);
                    half amount = saturate(dot(normal, light.direction)) * light.distanceAttenuation * light.shadowAttenuation;
                    color += albedo.rgb * light.color * smoothstep(0.15h, 0.2h, amount) * 0.7h;
                }
            #endif

                // Brilho fino na borda do lado iluminado (cara de anime).
                float3 viewDir = normalize(GetWorldSpaceViewDir(input.positionWS));
                half rim = pow(1.0h - saturate(dot(normal, viewDir)), _RimPower) * _RimStrength * lit;
                color += rim * _RimColor.rgb;

                color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        // Contorno: a malha é "inflada" um pouco e desenhada só por dentro (casca invertida).
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fogFactor : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float2 normalCS = mul((float3x3)UNITY_MATRIX_VP, normalWS).xy;
                float lengthCS = max(length(normalCS), 1e-5);
                normalCS /= lengthCS;
                normalCS.x *= _ScreenParams.y / _ScreenParams.x; // mesma espessura na horizontal e na vertical
                positionCS.xy += normalCS * _OutlineWidth * positionCS.w * 2.0;
                output.positionCS = positionCS;
                output.fogFactor = ComputeFogFactor(positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                clip(_OutlineWidth - 0.00001h);
                return half4(MixFog(_OutlineColor.rgb, input.fogFactor), 1.0h);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
