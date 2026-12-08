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

        [Header(Localized Impact Craters and Spiderweb Fractures)]
        _ImpactCrater0("Impact Crater 0 (xyz:PosOS w:Severity)", Vector) = (0, -999, 0, 0)
        _ImpactCrater1("Impact Crater 1 (xyz:PosOS w:Severity)", Vector) = (0, -999, 0, 0)
        _ImpactCrater2("Impact Crater 2 (xyz:PosOS w:Severity)", Vector) = (0, -999, 0, 0)
        _ImpactCrater3("Impact Crater 3 (xyz:PosOS w:Severity)", Vector) = (0, -999, 0, 0)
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
            float4 _ImpactCrater0;
            float4 _ImpactCrater1;
            float4 _ImpactCrater2;
            float4 _ImpactCrater3;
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

            // Evaluates one object-space localized impact crater:
            // - UV-seam-free world-space concave metallic dent + subtle buckled plastic-deformation rim
            // - Piecewise-sharp angular radial rays + broken polygonal chord spiderweb cracks (Image-1 shatter look!)
            // - Tight irregular clearcoat paint-chipping revealing brushed forged titanium + radial knuckle gouges + dark soot core
            // 100% single-pass, early-out when inactive/far, rotation-locked, mirror-safe, NaN/Inf-proof!
            void EvaluateImpactCrater(
                float4 crater,
                float3 positionOS,
                half3 geomN,
                inout half3 dentOffsetWS,
                inout half dentWeight,
                inout half crackMask,
                inout half chipEdgeMask,
                inout half scrapeMask,
                inout half sootMask)
            {
                float sev = saturate(crater.w);
                if (sev <= 0.01) return;

                float3 deltaOS = positionOS - crater.xyz;
                float3 deltaWS = mul((float3x3)GetObjectToWorldMatrix(), deltaOS);
                float distWS = sqrt(max(dot(deltaWS, deltaWS), 0.0));
                float radius = lerp(0.088, 0.168, sev);
                if (distWS >= radius * 1.18) return;

                float rNorm = distWS / max(radius, 1e-4);

                // 100% UV-seam-free world-space surface radial direction for smooth concave dent normal tilt
                float3 nWS = (float3)geomN;
                float3 radialSurfWS = deltaWS - nWS * dot(deltaWS, nWS);
                float rSurf = sqrt(max(dot(radialSurfWS, radialSurfWS), 0.0));
                float3 radDirWS = (rSurf > 1e-4) ? (radialSurfWS / rSurf) : float3(0.0, 0.0, 0.0);

                // 100% UV-seam-free, rotation-locked object-space tangent plane for spiderweb fracture geometry
                float3 nOS = SafeNormalize(mul((float3x3)GetWorldToObjectMatrix(), nWS));
                float3 upOS = (abs(nOS.y) < 0.92) ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                float3 uOS = SafeNormalize(cross(upOS, nOS));
                float3 vOS = SafeNormalize(cross(nOS, uOS));
                float2 p = float2(dot(deltaOS, uOS), dot(deltaOS, vOS));
                float ang = (abs(p.x) + abs(p.y) > 1e-5) ? atan2(p.y, p.x) : 0.0;

                // Unique deterministic seed per impact location
                float seed = frac(sin(dot(crater.xyz, float3(127.1, 311.7, 74.7))) * 43758.5453) * 6.2831853;
                float patchNoise = Fbm2(p * 42.0 + float2(seed * 3.7, seed * 5.3));
                float fineChipNoise = Noise2D(p * 115.0 + float2(seed * 9.1, seed * 2.3));

                // 1. Concave metallic dent bowl (tilts normal inward toward punch center) + subtle buckled outer ridge
                float bowlFalloff = 1.0 - smoothstep(0.0, 0.72, rNorm);
                float bowlSlope = sin(saturate(rNorm / 0.70) * PI) * (1.0 - step(0.70, rNorm));
                float lipSlope = -0.24 * sin(saturate((rNorm - 0.70) / 0.28) * PI) * step(0.70, rNorm) * (1.0 - step(0.98, rNorm));
                float dentMag = (bowlSlope * 0.88 + lipSlope) * lerp(0.42, 1.0, sev);
                dentOffsetWS -= (half3)(radDirWS * dentMag);
                dentWeight = max(dentWeight, (half)(saturate(bowlFalloff * 1.25) * sev));

                // 2. Piecewise-straight jagged radial spiderweb fracture rays (sharp angular kinks, zero wavy noodles!)
                float rayCount1 = 9.0 + floor(frac(seed * 3.71) * 4.0); // 9..12 irregular primary rays
                float baseRayCoord = (ang + seed + 6.2831853) * (rayCount1 / 6.2831853);
                float sectorIdx = floor(baseRayCoord);
                float rSeg = rNorm * 5.2;
                float rSegId = floor(rSeg);
                float kinkA = Hash21(float2(rSegId + seed * 3.1, sectorIdx + 5.7)) - 0.5;
                float kinkB = Hash21(float2(rSegId + 1.0 + seed * 3.1, sectorIdx + 5.7)) - 0.5;
                float angKink = lerp(kinkA, kinkB, frac(rSeg)) * 0.26 * smoothstep(0.04, 0.20, rNorm);

                float rayPos = lerp(0.26, 0.74, Hash21(float2(sectorIdx + 17.3, seed * 9.7))) + angKink;
                float sectorFrac = frac(baseRayCoord);
                float angDist1 = abs(sectorFrac - clamp(rayPos, 0.08, 0.92)) * (6.2831853 / rayCount1);
                float arcDist1 = angDist1 * max(rNorm, 0.04);

                float rayReach1 = lerp(0.46, 1.08, Hash21(float2(sectorIdx + 41.1, seed * 5.3))) * lerp(0.78, 1.05, sev);
                float rayFade1 = 1.0 - smoothstep(rayReach1 * 0.74, rayReach1, rNorm);
                float rayW1 = lerp(0.0115, 0.0022, saturate(rNorm / max(rayReach1, 0.1))) * lerp(0.75, 1.15, sev);
                float primaryRay = (1.0 - smoothstep(rayW1 * 0.30, rayW1, arcDist1)) * rayFade1;
                float primaryChip = (1.0 - smoothstep(rayW1 * 0.85, rayW1 * (1.75 + fineChipNoise * 1.35), arcDist1)) * rayFade1;

                // Secondary sharp splinter forks near core
                float rayCount2 = 17.0;
                float baseRayCoord2 = (ang + seed + 0.37 + 6.2831853) * (rayCount2 / 6.2831853);
                float sectorIdx2 = floor(baseRayCoord2);
                float kink2 = (Hash21(float2(floor(rNorm * 7.0) + seed * 7.1, sectorIdx2)) - 0.5) * 0.20;
                float angDist2 = abs(frac(baseRayCoord2) - clamp(0.5 + kink2, 0.15, 0.85)) * (6.2831853 / rayCount2);
                float arcDist2 = angDist2 * max(rNorm, 0.04);
                float rayReach2 = lerp(0.28, 0.64, Hash21(float2(sectorIdx2 + 23.9, seed * 11.3))) * lerp(0.75, 1.05, sev);
                float rayFade2 = (1.0 - smoothstep(rayReach2 * 0.65, rayReach2, rNorm)) * smoothstep(0.05, 0.12, rNorm);
                float rayW2 = lerp(0.0075, 0.0018, saturate(rNorm / max(rayReach2, 0.1)));
                float secondaryRay = (1.0 - smoothstep(rayW2 * 0.30, rayW2, arcDist2)) * rayFade2 * smoothstep(0.25, 0.65, sev);
                float secondaryChip = (1.0 - smoothstep(rayW2 * 0.85, rayW2 * (1.65 + fineChipNoise), arcDist2)) * rayFade2 * smoothstep(0.25, 0.65, sev);

                // 3. Broken polygonal spiderweb cross-cracks (straight chords per sector, asymmetric presence -> ZERO bullseye circles!)
                float chordR = rNorm * cos(clamp((sectorFrac - 0.5) * (6.2831853 / rayCount1), -1.1, 1.1));
                float r1Pos = 0.20 + (Hash21(float2(sectorIdx + 3.1, seed * 13.7)) - 0.5) * 0.08;
                float r2Pos = 0.43 + (Hash21(float2(sectorIdx + 19.7, seed * 17.3)) - 0.5) * 0.12;
                float r3Pos = 0.67 + (Hash21(float2(sectorIdx + 37.9, seed * 21.1)) - 0.5) * 0.14;

                float r1On = step(0.10, Hash21(float2(sectorIdx + 1.3, seed * 4.1)));
                float r2On = step(0.28, Hash21(float2(sectorIdx + 7.9, seed * 6.3))) * smoothstep(0.28, 0.58, sev);
                float r3On = step(0.54, Hash21(float2(sectorIdx + 14.7, seed * 8.9))) * smoothstep(0.58, 0.88, sev);
                float sectorMask = (1.0 - smoothstep(rayReach1 * 0.82, rayReach1 * 0.98, rNorm));

                float dRing1 = abs(chordR - r1Pos);
                float dRing2 = abs(chordR - r2Pos);
                float dRing3 = abs(chordR - r3Pos);
                float cross1 = (1.0 - smoothstep(0.0025, 0.0085, dRing1)) * r1On * sectorMask;
                float cross2 = (1.0 - smoothstep(0.0022, 0.0072, dRing2)) * r2On * sectorMask;
                float cross3 = (1.0 - smoothstep(0.0018, 0.0060, dRing3)) * r3On * sectorMask;
                float crossChip = max(
                    (1.0 - smoothstep(0.007, 0.015 + fineChipNoise * 0.008, dRing1)) * r1On,
                    max((1.0 - smoothstep(0.006, 0.013 + fineChipNoise * 0.007, dRing2)) * r2On,
                        (1.0 - smoothstep(0.005, 0.011 + fineChipNoise * 0.006, dRing3)) * r3On)) * sectorMask;

                float localCrack = saturate(max(max(primaryRay, secondaryRay * 0.90), max(cross1, max(cross2, cross3 * 0.88))));
                float rawChip = saturate(max(max(primaryChip, secondaryChip * 0.85), crossChip * 0.80));
                float localChipEdge = saturate((rawChip - localCrack * 0.92) * lerp(0.55, 1.10, fineChipNoise) * lerp(0.70, 1.15, sev));

                // Subtle sharp fracture-edge normal bevel catch
                dentOffsetWS += (half3)(radDirWS * ((localChipEdge - localCrack) * 0.28 * sev));

                // 4. RDR2/GTA VI localized clearcoat paint scrape -> raw forged titanium core + razor radial knuckle scratches + dark soot core
                float streakField = 1.0 - abs(Noise2D(float2(ang * 16.0 + seed * 2.1, rNorm * 2.2)) * 2.0 - 1.0);
                float radialGouge = pow(max(saturate(streakField), 1e-4), 13.0) * (1.0 - smoothstep(0.38, 1.02, rNorm)) * sev;

                // Keep outer glossy automotive paint intact between spiderweb cracks; strip paint mainly inside crushed impact center + gouges!
                float corePaintStrip = smoothstep(0.46, 0.72, (1.0 - rNorm * 1.95) + (patchNoise - 0.45) * 0.55) * sev;
                float localScrape = saturate(max(corePaintStrip, max(radialGouge * 0.95, localChipEdge * 0.85)));
                float localSoot = saturate((1.0 - smoothstep(0.05, 0.24 + patchNoise * 0.10, rNorm)) * lerp(0.48, 0.92, sev));

                crackMask = max(crackMask, (half)localCrack);
                chipEdgeMask = max(chipEdgeMask, (half)localChipEdge);
                scrapeMask = max(scrapeMask, (half)localScrape);
                sootMask = max(sootMask, (half)localSoot);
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

                // Wave 20 Localized Object-Space Impact Craters (4 zero-GC slots: UV-free concave dent + jagged spiderweb fractures + raw brushed titanium + soot core)
                half3 craterDentWS = half3(0.0h, 0.0h, 0.0h);
                half craterDentWeight = 0.0h;
                half craterCrack = 0.0h;
                half craterBevel = 0.0h;
                half craterScrape = 0.0h;
                half craterSoot = 0.0h;
                EvaluateImpactCrater(_ImpactCrater0, input.positionOS, geomN, craterDentWS, craterDentWeight, craterCrack, craterBevel, craterScrape, craterSoot);
                EvaluateImpactCrater(_ImpactCrater1, input.positionOS, geomN, craterDentWS, craterDentWeight, craterCrack, craterBevel, craterScrape, craterSoot);
                EvaluateImpactCrater(_ImpactCrater2, input.positionOS, geomN, craterDentWS, craterDentWeight, craterCrack, craterBevel, craterScrape, craterSoot);
                EvaluateImpactCrater(_ImpactCrater3, input.positionOS, geomN, craterDentWS, craterDentWeight, craterCrack, craterBevel, craterScrape, craterSoot);

                // Albedo composition: rich automotive basecoat + metallic bevel edge chips + deep crevice contrast
                half3 albedo = baseSample.rgb * _BaseColor.rgb;
                half creviceAO = saturate(maskSample.g);
                // Deepen oil-grime crevices naturally for rich mechanical depth
                albedo *= lerp(0.46h, 1.0h, smoothstep(0.18h, 0.78h, creviceAO));
                albedo = lerp(albedo, _EdgeWearColor.rgb, edgeMask * 0.28h);
                albedo = lerp(albedo, half3(0.04h, 0.045h, 0.055h), scorchMask * 0.72h);
                albedo = lerp(albedo, half3(0.68h, 0.71h, 0.76h), scratchMask * 0.42h);
                albedo = lerp(albedo, half3(0.02h, 0.02h, 0.025h), crackLine * 0.90h);

                // Localized crater paint-strip -> raw forged brushed titanium (#7C8490), crisp micro-chipped fracture lips, and dark charred soot (#0E1014)
                half brushedGrain = (half)Noise2D(input.positionOS.xy * 78.0 + input.positionOS.zy * 62.0);
                half3 rawTitanium = half3(0.44h, 0.47h, 0.52h) * lerp(0.80h, 1.18h, brushedGrain);
                half3 craterBevelSilver = half3(0.68h, 0.72h, 0.78h);
                half3 charredSoot = half3(0.024h, 0.028h, 0.034h);
                albedo = lerp(albedo, rawTitanium, craterScrape * 0.88h);
                albedo = lerp(albedo, craterBevelSilver, craterBevel * 0.72h);
                albedo = lerp(albedo, charredSoot, saturate(craterSoot * 0.86h + craterCrack * 0.96h));

                half metallic = saturate(_Metallic * maskSample.r + edgeMask * 0.16h + scratchMask * 0.22h - scorchMask * 0.42h);
                metallic = lerp(metallic, 0.96h, saturate(craterScrape + craterBevel * 0.85h));
                metallic = lerp(metallic, 0.16h, saturate(craterSoot * 0.82h + craterCrack * 0.94h));

                half smoothness = saturate(_Smoothness * lerp(0.75h, 1.0h, maskSample.a) + flake + edgeMask * 0.08h - scorchMask * 0.52h);
                smoothness = lerp(smoothness, 0.42h, craterScrape);
                smoothness = lerp(smoothness, 0.66h, craterBevel * 0.65h);
                smoothness = lerp(smoothness, 0.12h, saturate(craterSoot * 0.86h + craterCrack * 0.96h));

                half occlusion = lerp(1.0h, creviceAO, _OcclusionStrength) * (1.0h - scorchMask * 0.24h) * (1.0h - craterCrack * 0.65h - craterSoot * 0.30h);

                // Perturb detail normal for scratches/cracks + UV-seam-free world-space concave dent & fracture lips
                normalTS = SafeNormalize(normalTS + half3(scratchMask * 0.18h, -crackLine * 0.40h, 0.0h));
                half3 dentClampedWS = clamp(craterDentWS, half3(-1.1h, -1.1h, -1.1h), half3(1.1h, 1.1h, 1.1h));
                worldNormal = SafeNormalize(mul(normalTS, TBN) + dentClampedWS);

                // Clearcoat layer uses smoother blended normal so paint reflections flow cleanly over panel curves,
                // warping realistically into concave impact dents while clearcoat lacquer strips off where scraped!
                half3 coatNormal = SafeNormalize(lerp(geomN, worldNormal, 0.35h) + dentClampedWS * 0.85h);
                half coatStrip = saturate(craterScrape * 1.12h + craterSoot * 1.18h + craterCrack * 1.25h);
                half coatWeight = saturate(_ClearCoatMask * (1.0h - scorchMask * 0.75h) * (1.0h - coatStrip) * smoothstep(0.25h, 0.70h, creviceAO));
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
                half3 crackGlow = half3(1.45h, 0.36h, 0.06h) * saturate(crackLine + craterCrack * smoothstep(0.32h, 0.90h, heat) * 0.65h) * (0.35h + heat * 0.55h) * pulse;
                half3 seamHeat = half3(1.15h, 0.28h, 0.05h) * (heat * heat * seamCrevice * 0.45h) * pulse;
                half3 rigEmission = _EmissionColor.rgb * saturate(emissionTex + (crackLine + seamCrevice * heat * 0.45h) * 0.25h);
                half3 flashGlow = half3(1.15h, 0.68h, 0.28h) * saturate(_ImpactFlash) * (0.35h + edgeMask * 0.65h + fresnel * 0.45h + craterBevel * 0.85h + craterCrack * 0.55h);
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
