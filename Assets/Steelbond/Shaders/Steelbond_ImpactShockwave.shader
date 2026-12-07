Shader "Steelbond/VFX/ImpactShockwave"
{
    Properties
    {
        [HDR] _Color ("Ring Color", Color) = (1.25, 1.38, 1.55, 0.34)
        _Progress ("Expansion Progress", Range(0, 1)) = 0.0
        _Thickness ("Ring Thickness", Range(0.015, 0.25)) = 0.042
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+25"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ShockwaveRing"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Progress;
                half _Thickness;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.uv * 2.0 - 1.0;
                float dist = length(p);

                // Butter-smooth concentric air-compression wave (ZERO sawtooth distortion)
                float targetRadius = lerp(0.18, 0.92, _Progress);
                float thickness = max(0.018, _Thickness * (1.0 - _Progress * 0.42));

                float delta = abs(dist - targetRadius);
                float coreBand = exp(-(delta * delta) / (thickness * thickness * 0.55));

                // Subtle soft feathered inner air-wake halo
                float innerDelta = max(0.0, targetRadius - dist);
                float wake = exp(-(innerDelta * innerDelta) / (thickness * thickness * 3.8)) * step(dist, targetRadius) * 0.24;

                float outerClip = 1.0 - smoothstep(0.90, 1.0, dist);
                float fadeOut = pow(max(saturate(1.0 - _Progress), 1e-4), 1.45) * step(0.001, 1.0 - _Progress);

                float alpha = saturate((coreBand + wake) * outerClip * fadeOut * _Color.a);
                alpha = min(alpha, 0.36);

                half3 rgb = _Color.rgb * (0.95h + (half)coreBand * 0.35h);
                rgb.r = isfinite(rgb.r) ? clamp(rgb.r, 0.0h, 16.0h) : 0.0h;
                rgb.g = isfinite(rgb.g) ? clamp(rgb.g, 0.0h, 16.0h) : 0.0h;
                rgb.b = isfinite(rgb.b) ? clamp(rgb.b, 0.0h, 16.0h) : 0.0h;
                return half4(rgb, (half)alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
