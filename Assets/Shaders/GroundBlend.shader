Shader "Zombie/GroundBlend"
{
    Properties
    {
        [Header(Ground Layers)]
        _GrassMap ("Grass Albedo", 2D) = "white" {}
        _DirtMap ("Dirt Albedo", 2D) = "white" {}
        _GravelMap ("Gravel Albedo", 2D) = "white" {}
        _DryMap ("Dry Grass Albedo", 2D) = "white" {}
        _MacroMap ("Macro Mask (R=Dirt, G=Gravel, B=Tint)", 2D) = "gray" {}
        _NormalMap ("Normal Map", 2D) = "bump" {}
        _OcclusionMap ("Occlusion", 2D) = "white" {}

        [Header(Blending)]
        _Tiling ("World Tiling (per meter)", Float) = 0.55
        _DirtTiling ("Dirt Tiling Multiplier", Float) = 0.63
        _GravelTiling ("Gravel Tiling Multiplier", Float) = 0.41
        _MacroScale ("Macro Scale (per meter)", Float) = 0.012
        _DirtAmount ("Dirt Amount", Range(0, 1)) = 0.55
        _GravelAmount ("Gravel Amount", Range(0, 1)) = 0.25
        _DryAmount ("Dry Grass Amount", Range(0, 1)) = 0.35
        _BaseTint ("Base Tint", Color) = (1, 1, 1, 1)
        _TintContrast ("Tint Contrast", Range(0, 1)) = 0.35
        _DetailStrength ("Micro Detail", Range(0, 1)) = 0.3

        [Header(Surface)]
        _NormalStrength ("Normal Strength", Range(0, 2)) = 1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.12
        _Metallic ("Metallic", Range(0, 1)) = 0
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 0.7
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_GrassMap);     SAMPLER(sampler_GrassMap);
            TEXTURE2D(_DirtMap);      SAMPLER(sampler_DirtMap);
            TEXTURE2D(_GravelMap);    SAMPLER(sampler_GravelMap);
            TEXTURE2D(_DryMap);       SAMPLER(sampler_DryMap);
            TEXTURE2D(_MacroMap);     SAMPLER(sampler_MacroMap);
            TEXTURE2D(_NormalMap);    SAMPLER(sampler_NormalMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseTint;
                float _Tiling;
                float _DirtTiling;
                float _GravelTiling;
                float _MacroScale;
                float _DirtAmount;
                float _GravelAmount;
                float _DryAmount;
                float _TintContrast;
                float _DetailStrength;
                float _NormalStrength;
                float _Smoothness;
                float _Metallic;
                float _OcclusionStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float4 tangentWS  : TEXCOORD2;
                float  fogFactor  : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS = normalInputs.normalWS;
                output.tangentWS = float4(normalInputs.tangentWS, input.tangentOS.w);
                output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 groundUV = input.positionWS.xz * _Tiling;

                // Макро-маску искажаем второй выборкой, иначе рисунок читается как повторяющийся тайл.
                // Искажение берём с очень низкой частоты, иначе появляются полосы.
                float2 macroUV = input.positionWS.xz * _MacroScale;
                half4 warp = SAMPLE_TEXTURE2D(_MacroMap, sampler_MacroMap,
                                              input.positionWS.xz * _MacroScale * 0.19 + 0.53);
                macroUV += (warp.rg - 0.5) * 0.26;

                half4 macro = SAMPLE_TEXTURE2D(_MacroMap, sampler_MacroMap, macroUV);

                // Второй масштаб поворачиваем — так сетка тайла не совпадает сама с собой.
                float2 farUV = input.positionWS.xz * _MacroScale * 0.43;
                farUV = float2(farUV.x * 0.8 - farUV.y * 0.6, farUV.x * 0.6 + farUV.y * 0.8) + 0.17;
                half4 macroFar = SAMPLE_TEXTURE2D(_MacroMap, sampler_MacroMap, farUV);

                // Смешиваем два масштаба — крупный рисунок не повторяется каждые 20 метров.
                macro.r = lerp(macro.r, macroFar.g, 0.35);
                macro.b = lerp(macro.b, macroFar.b, 0.30);

                half3 grass = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, groundUV).rgb;
                half3 dirt = SAMPLE_TEXTURE2D(_DirtMap, sampler_DirtMap, groundUV * _DirtTiling).rgb;
                half3 gravel = SAMPLE_TEXTURE2D(_GravelMap, sampler_GravelMap, groundUV * _GravelTiling).rgb;
                half3 dryGrass = SAMPLE_TEXTURE2D(_DryMap, sampler_DryMap, groundUV * 0.47).rgb;

                // Мелкая карта, которой рвём границы пятен — иначе маски выглядят «нарисованными».
                half edge = (SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, groundUV * 2.7 + 0.19).g - 0.5h);

                // Сухая трава пятнами.
                half dryLo = 0.66 - _DryAmount * 0.22;
                half dryMask = smoothstep(dryLo, dryLo + 0.10, macro.b + edge * 0.12);
                half3 albedo = lerp(grass, dryGrass, dryMask * 0.85);

                // Крупные пятна земли среди травы.
                half dirtLo = 0.60 - _DirtAmount * 0.25;
                half dirtMask = smoothstep(dirtLo, dirtLo + 0.12, macro.r + edge * 0.14);

                albedo = lerp(albedo, dirt, dirtMask);

                // Гравийные проплешины и утоптанные участки.
                half gravelLo = 0.72 - _GravelAmount * 0.28;
                half gravelMask = smoothstep(gravelLo, gravelLo + 0.14, macro.g + edge * 0.12);
                albedo = lerp(albedo, gravel, gravelMask * 0.8);

                // Мягкая макро-вариация оттенка, чтобы не было видно повторов.
                half tint = lerp(1.0 - _TintContrast, 1.0 + _TintContrast, macro.r);
                albedo *= tint * _BaseTint.rgb;

                // Мелкая детализация вблизи: второй проход той же карты с большей частотой.
                half3 micro = SAMPLE_TEXTURE2D(_GrassMap, sampler_GrassMap, groundUV * 6.7 + 0.37).rgb;
                albedo *= lerp(1.0h, micro * 1.9h, _DetailStrength);

                half3 normalTS = UnpackNormalScale(
                    SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, groundUV), _NormalStrength);

                float3 tangentWS = input.tangentWS.xyz;
                float3 bitangentWS = cross(input.normalWS, tangentWS) * input.tangentWS.w;
                half3x3 tangentToWorld = half3x3(tangentWS, bitangentWS, input.normalWS);
                half3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));

                half occlusion = lerp(1.0, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, groundUV * 0.31).g,
                                      _OcclusionStrength);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.metallic = _Metallic;
                surfaceData.specular = 0;
                surfaceData.smoothness = _Smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.occlusion = occlusion;
                surfaceData.emission = 0;
                surfaceData.alpha = 1;
                surfaceData.clearCoatMask = 0;
                surfaceData.clearCoatSmoothness = 0;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.vertexLighting = half3(0, 0, 0);
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);

                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));

                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #endif

                output.positionCS = positionCS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
