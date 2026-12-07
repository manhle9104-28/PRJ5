Shader "Steelbond/RobotArmor"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo (RGB)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.35, 0.38, 0.42, 1.0)

        _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0.0, 2.5)) = 1.0

        // Mask Map: R = Metallic, G = AO, B = EdgeWear/Curvature, A = Smoothness
        _MaskMap("Mask Map (R:Met G:AO B:Edge A:Smooth)", 2D) = "white" {}
        _MetallicGlossMap("Metallic Gloss Fallback", 2D) = "white" {}

        _Metallic("Metallic", Range(0.0, 1.0)) = 0.80
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.46
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 0.85

        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionMap("Emission Map", 2D) = "black" {}

        [Header(Industrial Edge Wear and Sheen)]
        _EdgeWear("Edge Wear Intensity", Range(0.0, 1.5)) = 0.45
        _EdgeWearColor("Edge Wear Metal Color", Color) = (0.72, 0.77, 0.84, 1.0)
        _RimSheen("Metallic Rim Sheen", Range(0.0, 1.0)) = 0.25
        _RimColor("Rim Sheen Tint", Color) = (0.65, 0.82, 1.0, 1.0)
        _ClearCoatMask("Clear Coat", Range(0.0, 1.0)) = 0.15
        _ClearCoatSmoothness("Clear Coat Smoothness", Range(0.0, 1.0)) = 0.72

        [Header(Dynamic Combat Damage and Heat)]
        _Damage("Damage (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _DamageLevel("Damage Level Alias", Range(0.0, 1.0)) = 0.0
        _Heat("Heat (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _HeatLevel("Heat Level Alias", Range(0.0, 1.0)) = 0.0
        _ImpactFlash("Localized Hit Flash (0..1)", Range(0.0, 1.0)) = 0.0
        _DecalGlowBoost("Emblem Cyan/Emerald Glow Boost", Range(0.0, 1.2)) = 0.0
        [HDR] _HeatColor("Overheat Glow Color", Color) = (2.8, 0.72, 0.12, 1.0)
        _ScorchColor("Battle Scorch Color", Color) = (0.09, 0.08, 0.08, 1.0)
        _ScratchScale("Damage Scratch Tiling", Float) = 6.0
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
            half4 _EdgeWearColor;
            half4 _RimColor;
            half4 _HeatColor;
            half4 _ScorchColor;
            half _BumpScale;
            half _Metallic;
            half _Smoothness;
            half _OcclusionStrength;
            half _EdgeWear;
            half _RimSheen;
            half _ClearCoatMask;
            half _ClearCoatSmoothness;
            half _Damage;
            half _DamageLevel;
            half _Heat;
            half _HeatLevel;
            half _ImpactFlash;
            half _DecalGlowBoost;
            half _ScratchScale;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex ArmorVert
            #pragma fragment ArmorFrag

            // URP 17.6 Forward / Forward+ keywords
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

            TEXTURE2D(_BaseMap);          SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);          SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap);          SAMPLER(sampler_MaskMap);
            TEXTURE2D(_EmissionMap);      SAMPLER(sampler_EmissionMap);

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
                float3 positionOS : TEXCOORD4;
                half3 vertexSH    : TEXCOORD5;
                half fogFactor    : TEXCOORD6;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Fast deterministic procedural hash & value noise for combat scratches/cracks
            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise2D(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm2(float2 p)
            {
                float v = 0.0;
                v += 0.62 * Noise2D(p);
                v += 0.38 * Noise2D(p * 2.13 + float2(17.1, 31.7));
                return v;
            }

            Varyings ArmorVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.positionOS = input.positionOS.xyz;
                output.normalWS = normInputs.normalWS;

                real sign = input.tangentOS.w * GetOddNegativeScale();
                output.tangentWS = half4(normInputs.tangentWS.xyz, sign);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.vertexSH = SampleSHVertex(normInputs.normalWS);
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);

                return output;
            }

            half4 ArmorFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half4 maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                half3 emissionTex = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb;

                // Combine both RobotRigRefs (_Damage/_Heat) and alias (_DamageLevel/_HeatLevel)
                half damage = saturate(max(_Damage, _DamageLevel));
                half heat = saturate(max(_Heat, _HeatLevel));

                // Reconstruct NaN-proof orthonormal tangent-to-world normal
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

                // Geometric bevel curvature from screen-space normal derivatives + mask B channel
                half3 dN = fwidth(input.normalWS);
                half geomEdge = saturate(sqrt(max(dot(dN, dN), 0.0h)) * 1.85h);
                half texEdge = saturate(maskSample.b);
                half edgeMask = saturate(max(texEdge * 0.85h, geomEdge * 0.90h) * _EdgeWear);

                // Procedural battle-scarred damage: charred dark soot, thin brushed silver micro-scratches, and razor-thin molten ember hairlines
                float2 dmgCoordA = input.positionOS.xy * (_ScratchScale * 1.65) + input.positionOS.zy * (_ScratchScale * 1.15);
                float2 dmgCoordB = input.positionOS.xz * (_ScratchScale * 1.45) - input.positionOS.xy * (_ScratchScale * 0.95);

                // Charred matte soot blotches (strictly dark #0C0D10 — NEVER bright white/cream!)
                float sootNoise = Fbm2(dmgCoordA * 0.85 + float2(5.2, 9.4));
                half scorchMask = smoothstep(0.36, 0.78, sootNoise) * saturate(damage * 1.15h);

                // Thin, sharp metallic paint-chip scratches (high-frequency ridges, low subtle blend)
                float ridgeA = 1.0 - abs(Noise2D(dmgCoordA * float2(3.2, 19.0)) * 2.0 - 1.0);
                float ridgeB = 1.0 - abs(Noise2D(dmgCoordB * float2(17.0, 2.8) + float2(4.1, 7.3)) * 2.0 - 1.0);
                float thinScratch = max(pow(max(saturate(ridgeA), 1e-4), 14.0), pow(max(saturate(ridgeB), 1e-4), 14.0));
                float scratchCluster = smoothstep(0.42, 0.72, Fbm2(dmgCoordA * 1.6 + float2(11.3, 2.7)));
                half scratchMask = saturate(thinScratch * scratchCluster * damage * 1.35h);

                // Razor-thin fracture cracks (pow 6 tight hairlines — never smeared patches)
                float crackDist = abs(Fbm2(dmgCoordA * 2.45 + float2(1.9, 6.1)) - 0.5) * 2.0;
                half crackCore = pow(max(saturate(1.0 - smoothstep(0.0, 0.048 + damage * 0.018, crackDist)), 1e-4), 6.0);
                half crackLine = crackCore * smoothstep(0.30, 0.88, damage);

                // Albedo composition: base armor -> subtle bevel edge wear -> charred dark soot -> thin gunmetal silver scratches -> charred crack center
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                albedo = lerp(albedo, _EdgeWearColor.rgb, edgeMask * 0.36h);
                albedo = lerp(albedo, half3(0.045h, 0.050h, 0.062h), scorchMask * 0.74h);
                albedo = lerp(albedo, half3(0.49h, 0.53h, 0.58h), scratchMask * 0.35h);
                albedo = lerp(albedo, half3(0.02h, 0.02h, 0.025h), crackLine * 0.90h);

                // PBR metallic / smoothness / AO (scorch kills gloss & metallic cleanly into gritty carbon soot)
                half metallic = saturate(_Metallic * maskSample.r + edgeMask * 0.14h + scratchMask * 0.18h - scorchMask * 0.45h);
                half smoothness = saturate(_Smoothness * maskSample.a + edgeMask * 0.12h + scratchMask * 0.16h - scorchMask * 0.48h);
                half occlusion = lerp(1.0h, maskSample.g, _OcclusionStrength) * (1.0h - scorchMask * 0.28h);

                // Subtle Fresnel metallic rim boost so dark obsidian & gunmetal silhouettes always read sharply
                half ndotv = saturate(dot(worldNormal, viewDirWS));
                half fresnel = pow(max(1.0h - ndotv, 1e-4h), 3.4h);

                // Razor-thin ember cracks & tight panel-seam thermal glow (strictly capped <= 0.72 so NO blinding glare!)
                half pulse = 0.88h + 0.12h * sin(_Time.y * (4.0h + heat * 7.0h));
                half seamCrevice = saturate((1.0h - maskSample.g) * 1.45h - 0.35h);
                half emberMask = saturate(crackLine * 1.35h + seamCrevice * heat * 0.55h);
                half3 crackGlow = half3(1.45h, 0.36h, 0.06h) * crackLine * (0.35h + heat * 0.55h) * pulse;
                half3 seamHeat = half3(1.15h, 0.28h, 0.05h) * (heat * heat * seamCrevice * 0.45h) * pulse;
                half3 rimGlow = _RimColor.rgb * fresnel * _RimSheen * (0.045h + metallic * 0.055h);

                // Respect RobotRigRefs _EmissionColor ONLY inside tight cracks/panel crevices + localized impact flash + glowing chest crest
                half3 rigEmission = _EmissionColor.rgb * saturate(emissionTex + emberMask * 0.22h);
                half3 flashGlow = half3(1.15h, 0.68h, 0.28h) * saturate(_ImpactFlash) * (0.35h + edgeMask * 0.65h + fresnel * 0.45h);
                half glyphMask = smoothstep(0.28h, 0.62h, max(baseSample.g, baseSample.b) - baseSample.r) * _DecalGlowBoost;
                half3 crestGlow = baseSample.rgb * glyphMask * 0.92h;
                half3 totalThermal = min(crackGlow + seamHeat + rigEmission + flashGlow, half3(0.88h, 0.48h, 0.20h));
                half3 emission = totalThermal + rimGlow + crestGlow;

                // Perturb normal cleanly along thin scratches & fracture hairlines
                normalTS = SafeNormalize(normalTS + half3(scratchMask * 0.18h, -crackLine * 0.42h, 0.0h));
                worldNormal = SafeNormalize(mul(normalTS, TBN));

                // Assemble URP 17.6 InputData & SurfaceData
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
                surfaceData.clearCoatMask = _ClearCoatMask * (1.0h - scorchMask * 0.7h);
                surfaceData.clearCoatSmoothness = _ClearCoatSmoothness;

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

                float4 posCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirWS));
                output.positionCS = ApplyShadowClamping(posCS);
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
                float4 tangentOS  : TANGENT;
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
                    float2 remapped = saturate(octN * 0.5 + 0.5);
                    return half4(PackFloat2To888(remapped), 0.0);
                #else
                    return half4(SafeNormalize(input.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Lit"
}
