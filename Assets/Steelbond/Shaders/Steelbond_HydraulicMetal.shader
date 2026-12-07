Shader "Steelbond/HydraulicMetal"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo (RGB)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.72, 0.76, 0.82, 1.0)

        _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0.0, 2.5)) = 1.0

        // Mask Map: R = Metallic, G = AO, B = Brushed/Edge Mask, A = Smoothness
        _MaskMap("Mask Map (R:Met G:AO B:Edge A:Smooth)", 2D) = "white" {}
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.94
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.78
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 0.85

        [Header(Brushed Metal and Specular Response)]
        _AnisoStrength("Brushed Highlight Boost", Range(0.0, 1.0)) = 0.35
        _RimHighlight("Edge Specular Rim", Range(0.0, 1.0)) = 0.22

        [Header(Thermal and Oil Grime)]
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _Damage("Damage (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _DamageLevel("Damage Level Alias", Range(0.0, 1.0)) = 0.0
        _Heat("Heat (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _HeatLevel("Heat Level Alias", Range(0.0, 1.0)) = 0.0
        _ImpactFlash("Localized Hit Flash (0..1)", Range(0.0, 1.0)) = 0.0
        [HDR] _HeatColor("Thermal Red Glow", Color) = (2.4, 0.45, 0.08, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "Queue" = "Geometry"
        }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BumpMap_ST;
            float4 _MaskMap_ST;
            half4 _BaseColor;
            half4 _EmissionColor;
            half4 _HeatColor;
            half _BumpScale;
            half _Metallic;
            half _Smoothness;
            half _OcclusionStrength;
            half _AnisoStrength;
            half _RimHighlight;
            half _Damage;
            half _DamageLevel;
            half _Heat;
            half _HeatLevel;
            half _ImpactFlash;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardHydraulic"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex HydroVert
            #pragma fragment HydroFrag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap); SAMPLER(sampler_MaskMap);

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
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half4 tangentWS   : TEXCOORD3;
                half3 vertexSH    : TEXCOORD4;
                half fogFactor    : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings HydroVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;

                real sign = input.tangentOS.w * GetOddNegativeScale();
                output.tangentWS = half4(normInputs.tangentWS.xyz, sign);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexSH = SampleSHVertex(normInputs.normalWS);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 HydroFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half4 maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);

                half damage = saturate(max(_Damage, _DamageLevel));
                half heat = saturate(max(_Heat, _HeatLevel));

                half3 nWS = SafeNormalize(input.normalWS);
                half3 rawT = input.tangentWS.xyz;
                half3 orthoT = rawT - nWS * dot(nWS, rawT);
                half3 fallbackAxis = (abs(nWS.y) < 0.99h) ? half3(0.0h, 1.0h, 0.0h) : half3(1.0h, 0.0h, 0.0h);
                half3 tWS = (dot(orthoT, orthoT) > 1e-6h) ? SafeNormalize(orthoT) : SafeNormalize(cross(fallbackAxis, nWS));
                half tSign = (input.tangentWS.w < 0.0h) ? -1.0h : 1.0h;
                half3 bWS = SafeNormalize(cross(nWS, tWS) * tSign);
                half3x3 TBN = half3x3(tWS, bWS, nWS);
                half3 worldNormal = SafeNormalize(mul(normalTS, TBN));
                half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

                // Kajiya-Kay-inspired brushed anisotropic sheen along tangent axis (NaN-proof!)
                Light mainLight = GetMainLight();
                half3 halfVec = SafeNormalize(mainLight.direction + viewDirWS);
                half tdoth = clamp(dot(tWS, halfVec), -1.0h, 1.0h);
                half sinTH = sqrt(max(1.0h - tdoth * tdoth, 0.0h));
                half anisoSpec = pow(max(sinTH, 1e-4h), 24.0h) * _AnisoStrength * _Metallic * saturate(dot(worldNormal, mainLight.direction) * 0.5h + 0.5h);

                // Oil grime & scorch darkening on damaged internals
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                albedo = lerp(albedo, albedo * half3(0.45h, 0.42h, 0.40h), damage * 0.55h);

                half metallic = saturate(_Metallic * maskSample.r - damage * 0.15h);
                half smoothness = saturate(_Smoothness * maskSample.a + maskSample.b * 0.08h - damage * 0.22h);
                half occlusion = lerp(1.0h, maskSample.g, _OcclusionStrength);

                // Subtle grazing glint & crevice-masked thermal glow (zero specular bloom glare on chrome/titanium!)
                half ndotv = saturate(dot(worldNormal, viewDirWS));
                half fresnel = pow(max(1.0h - ndotv, 1e-4h), 3.6h);
                half creviceMask = saturate((1.0h - maskSample.g) * 1.35h + maskSample.b * 0.25h);
                half3 rimSpec = albedo * fresnel * _RimHighlight * metallic * 0.08h;
                half3 thermalGlow = _HeatColor.rgb * (heat * heat * creviceMask * 0.28h) * (0.82h + 0.18h * sin(_Time.y * 5.0h));
                half3 rigEmission = _EmissionColor.rgb * (creviceMask * 0.18h);
                half3 flashGlow = half3(0.95h, 0.55h, 0.22h) * saturate(_ImpactFlash) * (0.35h + fresnel * 0.50h);
                half3 cappedHeat = min(thermalGlow + rigEmission + flashGlow, half3(0.78h, 0.42h, 0.18h));
                half3 emission = cappedHeat + rimSpec + (albedo * mainLight.color * anisoSpec * 0.06h);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = worldNormal;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.bakedGI = SampleSHPixel(input.vertexSH, worldNormal);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.specular = half3(0.0, 0.0, 0.0);
                surfaceData.metallic = metallic;
                surfaceData.smoothness = smoothness;
                surfaceData.normalTS = normalTS;
                surfaceData.emission = emission;
                surfaceData.occlusion = occlusion;
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = 0.08h * metallic;
                surfaceData.clearCoatSmoothness = 0.85h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.r = isfinite(color.r) ? clamp(color.r, 0.0h, 16.0h) : 0.0h;
                color.g = isfinite(color.g) ? clamp(color.g, 0.0h, 16.0h) : 0.0h;
                color.b = isfinite(color.b) ? clamp(color.b, 0.0h, 16.0h) : 0.0h;
                color.a = 1.0h;
                return color;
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
            #pragma target 2.0
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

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
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirWS = _LightDirection;
                #endif
                output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirWS)));
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return 0;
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
            #pragma target 2.0
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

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

            Varyings DepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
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
            #pragma target 2.0
            #pragma vertex DepthNormVert
            #pragma fragment DepthNormFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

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

            Varyings DepthNormVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(input.normalOS));
                return output;
            }

            half4 DepthNormFrag(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float3 nWS = SafeNormalize(input.normalWS);
                    float2 octN = PackNormalOctQuadEncode(nWS);
                    return half4(PackFloat2To888(saturate(octN * 0.5 + 0.5)), 0.0);
                #else
                    return half4(SafeNormalize(input.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
