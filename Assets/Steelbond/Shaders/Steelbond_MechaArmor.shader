Shader "Steelbond/MechaArmor"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo (RGB)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.30, 0.16, 0.55, 1.0)

        _BumpMap("Normal Map", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0.0, 2.5)) = 1.0

        // Mask Map: R = Metallic, G = AO, B = EdgeWear/Curvature, A = Smoothness
        _MaskMap("Mask Map (R:Met G:AO B:Edge A:Smooth)", 2D) = "white" {}
        _MetallicGlossMap("Metallic Gloss Fallback", 2D) = "white" {}

        _Metallic("Base Metallic", Range(0.0, 1.0)) = 0.65
        _Smoothness("Base Smoothness", Range(0.0, 1.0)) = 0.84
        _OcclusionStrength("Occlusion Strength", Range(0.0, 1.0)) = 0.88

        [Header(Automotive Dual Lobe Clearcoat)]
        _ClearCoatMask("Clearcoat Coat Weight", Range(0.0, 1.0)) = 0.90
        _ClearCoatSmoothness("Clearcoat Gloss", Range(0.0, 1.0)) = 0.94
        _ClearCoatSpecBoost("Clearcoat Highlight Boost", Range(0.0, 2.0)) = 0.85
        _FlakeStrength("Metallic Paint Flake", Range(0.0, 1.0)) = 0.25

        [Header(Bevel Edge Wear and Grazing Rim)]
        _EdgeWear("Edge Wear Intensity", Range(0.0, 1.5)) = 0.45
        _EdgeWearColor("Edge Wear Metal Color", Color) = (0.85, 0.82, 0.76, 1.0)
        _RimSheen("Grazing Fresnel Rim", Range(0.0, 1.5)) = 0.42
        _RimColor("Rim Sheen Tint", Color) = (0.82, 0.88, 1.0, 1.0)

        [Header(Dynamic Combat Damage and Heat)]
        [HDR] _EmissionColor("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionMap("Emission Map", 2D) = "black" {}
        _Damage("Damage (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _DamageLevel("Damage Level Alias", Range(0.0, 1.0)) = 0.0
        _Heat("Heat (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _HeatLevel("Heat Level Alias", Range(0.0, 1.0)) = 0.0
        _ImpactFlash("Localized Hit Flash (0..1)", Range(0.0, 1.0)) = 0.0
        _DecalGlowBoost("Emblem Glow Boost", Range(0.0, 1.2)) = 0.0
        [HDR] _HeatColor("Overheat Glow Color", Color) = (2.4, 0.68, 0.14, 1.0)
        _ScratchScale("Damage Scratch Tiling", Float) = 7.0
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
            half _BumpScale;
            half _Metallic;
            half _Smoothness;
            half _OcclusionStrength;
            half _ClearCoatMask;
            half _ClearCoatSmoothness;
            half _ClearCoatSpecBoost;
            half _FlakeStrength;
            half _EdgeWear;
            half _RimSheen;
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
            Name "ForwardMechaClearcoat"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex MechaVert
            #pragma fragment MechaFrag

            // URP 17.6 Forward / Forward+ keywords (single pass, 60+ FPS)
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

            TEXTURE2D(_BaseMap);     SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);     SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap);     SAMPLER(sampler_MaskMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);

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
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), u.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), u.x),
                    u.y);
            }

            float Fbm2(float2 p)
            {
                return 0.62 * Noise2D(p) + 0.38 * Noise2D(p * 2.13 + float2(17.1, 31.7));
            }

            // Crisp analytic GGX secondary specular lobe for true automotive clearcoat lacquer (NaN/Inf-proof!)
            half ClearcoatGGX(half3 N, half3 V, half3 L, half rough)
            {
                half ndotl = saturate(dot(N, L));
                if (ndotl <= 0.001h) return 0.0h;
                half3 H = SafeNormalize(L + V);
                half ndoth = saturate(dot(N, H));
                half vdoth = saturate(dot(V, H));
                half r = max(rough, 0.045h);
                half a = max(0.045h, r * r);
                half a2 = a * a;
                half d = (ndoth * ndoth) * (a2 - 1.0h) + 1.0h;
                half denom = max(PI * d * d, 1e-4h);
                half D = a2 / denom;
                half F = 0.04h + 0.96h * pow(max(1.0h - vdoth, 1e-4h), 5.0h);
                half spec = D * F * ndotl * 0.20h;
                return clamp(spec, 0.0h, 0.85h);
            }

            Varyings MechaVert(Attributes input)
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

            half4 MechaFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                half4 baseSample = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
                half4 maskSample = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uv);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv), _BumpScale);
                half3 emissionTex = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, uv).rgb;

                half damage = saturate(max(_Damage, _DamageLevel));
                half heat = saturate(max(_Heat, _HeatLevel));

                // Smooth geometric normal + NaN-proof orthonormal TBN construction (handles zero/collinear tangents safely!)
                half3 geomN = SafeNormalize(input.normalWS);
                half3 rawT = input.tangentWS.xyz;
                half3 orthoT = rawT - geomN * dot(geomN, rawT);
                half3 fallbackAxis = (abs(geomN.y) < 0.99h) ? half3(0.0h, 1.0h, 0.0h) : half3(1.0h, 0.0h, 0.0h);
                half3 tWS = (dot(orthoT, orthoT) > 1e-6h) ? SafeNormalize(orthoT) : SafeNormalize(cross(fallbackAxis, geomN));
                half tSign = (input.tangentWS.w < 0.0h) ? -1.0h : 1.0h;
                half3 bWS = SafeNormalize(cross(geomN, tWS) * tSign);
                half3x3 TBN = half3x3(tWS, bWS, geomN);
                half3 worldNormal = SafeNormalize(mul(normalTS, TBN));
                half3 viewDirWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));

                // Crisp bevel edge wear from screen-space normal curvature + mask B
                half3 dN = fwidth(input.normalWS);
                half geomEdge = saturate(sqrt(max(dot(dN, dN), 0.0h)) * 1.95h);
                half edgeMask = saturate(max(maskSample.b * 0.85h, geomEdge * 0.92h) * _EdgeWear);

                // Subtle automotive metallic flake shimmer in paint coat
                half flake = (Hash21(floor(uv * 320.0)) - 0.5h) * _FlakeStrength * 0.14h;

                // Battle-worn scratches, dark crevice oil grime & combat damage
                float2 dmgCoordA = input.positionOS.xy * (_ScratchScale * 1.6) + input.positionOS.zy * (_ScratchScale * 1.1);
                float2 dmgCoordB = input.positionOS.xz * (_ScratchScale * 1.4) - input.positionOS.xy * (_ScratchScale * 0.9);
                half scorchMask = smoothstep(0.38, 0.78, Fbm2(dmgCoordA * 0.85 + float2(4.2, 8.1))) * saturate(damage * 1.12h);

                float ridgeA = 1.0 - abs(Noise2D(dmgCoordA * float2(3.4, 18.0)) * 2.0 - 1.0);
                float ridgeB = 1.0 - abs(Noise2D(dmgCoordB * float2(16.0, 3.0) + float2(3.7, 6.2)) * 2.0 - 1.0);
                half thinScratch = max(pow(max(saturate(ridgeA), 1e-4), 14.0), pow(max(saturate(ridgeB), 1e-4), 14.0));
                half scratchMask = saturate(thinScratch * damage * 1.35h);

                float crackDist = abs(Fbm2(dmgCoordA * 2.4 + float2(1.9, 5.7)) - 0.5) * 2.0;
                half crackLine = pow(max(saturate(1.0 - smoothstep(0.0, 0.044 + damage * 0.016, crackDist)), 1e-4), 6.0) * smoothstep(0.32, 0.88, damage);

                // Albedo composition: rich automotive basecoat + metallic bevel edge chips + deep crevice contrast
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half creviceAO = saturate(maskSample.g);
                // Deepen oil-grime crevices naturally for rich mechanical depth
                albedo *= lerp(0.46h, 1.0h, smoothstep(0.18h, 0.78h, creviceAO));
                albedo = lerp(albedo, _EdgeWearColor.rgb, edgeMask * 0.28h);
                albedo = lerp(albedo, half3(0.04h, 0.045h, 0.055h), scorchMask * 0.72h);
                albedo = lerp(albedo, half3(0.68h, 0.71h, 0.76h), scratchMask * 0.42h);
                albedo = lerp(albedo, half3(0.02h, 0.02h, 0.025h), crackLine * 0.90h);

                half metallic = saturate(_Metallic * maskSample.r + edgeMask * 0.16h + scratchMask * 0.22h - scorchMask * 0.42h);
                half smoothness = saturate(_Smoothness * lerp(0.75h, 1.0h, maskSample.a) + flake + edgeMask * 0.08h - scorchMask * 0.52h);
                half occlusion = lerp(1.0h, creviceAO, _OcclusionStrength) * (1.0h - scorchMask * 0.24h);

                // Perturb detail normal for scratches/cracks
                normalTS = SafeNormalize(normalTS + half3(scratchMask * 0.18h, -crackLine * 0.40h, 0.0h));
                worldNormal = SafeNormalize(mul(normalTS, TBN));

                // Clearcoat layer uses smoother blended normal so paint reflections flow cleanly over panel curves!
                half3 coatNormal = SafeNormalize(lerp(geomN, worldNormal, 0.35h));
                half coatWeight = saturate(_ClearCoatMask * (1.0h - scorchMask * 0.75h) * smoothstep(0.25h, 0.70h, creviceAO));
                half coatRough = max(saturate(1.0h - _ClearCoatSmoothness), 0.045h);

                half ndotv = saturate(dot(coatNormal, viewDirWS));
                half fresnel = pow(max(1.0h - ndotv, 1e-4h), 3.2h);

                // Analytic Dual-Lobe Clearcoat specular from Main Light + crisp studio/arena sky reflection glint
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half coatMainSpec = ClearcoatGGX(coatNormal, viewDirWS, mainLight.direction, coatRough) * mainLight.shadowAttenuation;
                // Subtle overhead stadium strip reflection on upward-facing curved lacquer (clamped below Bloom threshold so trim never clips white!)
                half3 overheadDir = normalize(half3(0.25h, 0.92h, 0.30h));
                half coatOverhead = ClearcoatGGX(coatNormal, viewDirWS, overheadDir, coatRough * 1.45h) * 0.24h;
                half3 coatLobe = min((mainLight.color * coatMainSpec + half3(0.82h, 0.88h, 0.96h) * coatOverhead) * coatWeight * _ClearCoatSpecBoost, half3(0.72h, 0.72h, 0.72h));

                // Grazing metallic clearcoat rim sheen (controlled below bloom clip so curved armor stays rich & deep!)
                half3 rimGlow = lerp(albedo, _RimColor.rgb, 0.52h) * fresnel * _RimSheen * (0.10h + coatWeight * 0.14h);

                // Controlled combat cracks, heat, localized impact flash & optional glowing emblem
                half pulse = 0.88h + 0.12h * sin(_Time.y * (4.0h + heat * 7.0h));
                half seamCrevice = saturate((1.0h - creviceAO) * 1.45h - 0.35h);
                half3 crackGlow = half3(1.45h, 0.36h, 0.06h) * crackLine * (0.35h + heat * 0.55h) * pulse;
                half3 seamHeat = half3(1.15h, 0.28h, 0.05h) * (heat * heat * seamCrevice * 0.45h) * pulse;
                half3 rigEmission = _EmissionColor.rgb * saturate(emissionTex + (crackLine + seamCrevice * heat * 0.45h) * 0.25h);
                half3 flashGlow = half3(1.15h, 0.68h, 0.28h) * saturate(_ImpactFlash) * (0.35h + edgeMask * 0.65h + fresnel * 0.45h);
                half3 totalThermal = min(crackGlow + seamHeat + rigEmission + flashGlow, half3(0.90h, 0.50h, 0.22h));

                // Assemble URP 17.6 InputData & SurfaceData
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = worldNormal;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = shadowCoord;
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
                surfaceData.emission = totalThermal + rimGlow + coatLobe;
                surfaceData.occlusion = occlusion;
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = coatWeight;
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
