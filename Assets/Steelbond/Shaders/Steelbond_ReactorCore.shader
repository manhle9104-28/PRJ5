Shader "Steelbond/ReactorCore"
{
    Properties
    {
        [MainColor] _BaseColor("Cool Core Color", Color) = (0.09, 0.88, 1.0, 1.0)
        _OverheatColor("Overheat Core Color", Color) = (1.0, 0.28, 0.06, 1.0)
        [HDR] _EmissionColor("HDR Emission Tint", Color) = (0.18, 1.85, 2.25, 1.0)
        _EmissionIntensity("HDR Emission Boost", Range(0.5, 8.0)) = 2.8

        _SwirlSpeed("Plasma Swirl Speed", Float) = 2.4
        _PulseSpeed("Core Pulse Speed", Float) = 3.5
        _BandFrequency("Energy Band Density", Float) = 7.0
        _FresnelPower("Fresnel Rim Power", Range(0.5, 6.0)) = 2.2
        _GridScale("Containment Grid Scale", Float) = 10.0

        _Heat("Heat (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _HeatLevel("Heat Level Alias", Range(0.0, 1.0)) = 0.0
        _Damage("Damage (RobotRigRefs)", Range(0.0, 1.0)) = 0.0
        _DamageLevel("Damage Level Alias", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }
        LOD 250

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _OverheatColor;
            half4 _EmissionColor;
            half _EmissionIntensity;
            half _SwirlSpeed;
            half _PulseSpeed;
            half _BandFrequency;
            half _FresnelPower;
            half _GridScale;
            half _Heat;
            half _HeatLevel;
            half _Damage;
            half _DamageLevel;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardCore"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex CoreVert
            #pragma fragment CoreFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half fogFactor    : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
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

            Varyings CoreVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.positionOS = input.positionOS.xyz;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 CoreFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half heat = saturate(max(_Heat, _HeatLevel));
                half damage = saturate(max(_Damage, _DamageLevel));
                float t = _Time.y;

                half3 nWS = SafeNormalize(input.normalWS);
                half3 vWS = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                half ndotv = saturate(dot(nWS, vWS));
                half fresnel = pow(max(1.0h - ndotv, 1e-4h), max(_FresnelPower, 0.01h));

                // Concentric turbine plasma vortex + turbulent arc filaments (zero NaN at center pole!)
                float2 centered = input.positionOS.xy * 11.0;
                float radius = sqrt(max(dot(centered, centered), 0.0));
                float angle = (abs(centered.x) + abs(centered.y) > 1e-5) ? atan2(centered.y, centered.x) : 0.0;

                float swirl1 = sin(angle * 6.0 + radius * _BandFrequency - t * (_SwirlSpeed + heat * 4.5));
                float swirl2 = cos(angle * 3.0 - radius * (_BandFrequency * 0.85) + t * (_SwirlSpeed * 1.55));
                float filament = Noise2D(float2(angle * 2.5 + t * 0.8, radius * 3.2 - t * 1.6));
                float plasmaCore = exp(-radius * 0.55);
                half energyBand = saturate(0.42 + 0.26 * swirl1 + 0.18 * swirl2 + 0.36 * (filament - 0.5) + plasmaCore * 0.35);

                // Subtle radial concentric containment rings instead of square latitude/longitude grid
                half radialRing = smoothstep(0.86, 0.97, abs(sin(radius * _GridScale * 0.42)));

                // Glitch flicker when damaged
                float glitchTick = Hash21(float2(floor(t * 18.0), 3.7));
                half glitchDip = 1.0h - (damage * 0.52h * step(0.74, glitchTick));

                // Breathing heartbeat pulse
                half pulse = 0.86h + 0.14h * sin(t * (_PulseSpeed + heat * 6.0));

                // Color shift from saturated cool base -> fiery overheat (strictly capped <= 1.08 idle / 1.32 overheat so NEVER pure-white glare!)
                half3 coreColor = lerp(_BaseColor.rgb, _OverheatColor.rgb, saturate(heat * 0.92 + damage * 0.20));
                half3 hotCenter = lerp(coreColor, half3(0.95h, 0.98h, 1.0h), saturate(plasmaCore * 0.22 + energyBand * 0.14 + heat * 0.14));

                half3 finalRadiance = lerp(coreColor * 0.35h, hotCenter * 0.92h, energyBand);
                finalRadiance += coreColor * fresnel * 0.38h;
                finalRadiance *= lerp(1.0h, 0.58h, radialRing * 0.45h);

                half emLuma = max(0.001h, dot(_EmissionColor.rgb, half3(0.3, 0.59, 0.11)));
                half3 emissionTint = lerp(half3(1.0, 1.0, 1.0), _EmissionColor.rgb / emLuma, 0.20h);
                half boost = _EmissionIntensity * (1.0h + heat * 0.25h) * pulse * glitchDip;

                half maxCap = lerp(1.08h, 1.32h, heat);
                half3 hdrColor = min(finalRadiance * emissionTint * boost, half3(maxCap, maxCap, maxCap));
                hdrColor = MixFog(hdrColor, input.fogFactor);
                hdrColor.r = isfinite(hdrColor.r) ? clamp(hdrColor.r, 0.0h, 16.0h) : 0.0h;
                hdrColor.g = isfinite(hdrColor.g) ? clamp(hdrColor.g, 0.0h, 16.0h) : 0.0h;
                hdrColor.b = isfinite(hdrColor.b) ? clamp(hdrColor.b, 0.0h, 16.0h) : 0.0h;
                return half4(hdrColor, 1.0h);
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

    FallBack "Universal Render Pipeline/Unlit"
}
