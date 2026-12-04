// Fog wall in a boss room's doorway: a transparent quad whose alpha is animated procedural noise.
//
//   noise    value noise summed over 4 octaves (fBm), sampled through a second fBm (domain warp) so it
//            swirls instead of just scrolling; drifts upward with time
//   shape    faded out at the quad's sides and top, so the doorway edge, not a rectangle, frames it
//   blend    alpha blended, ZWrite Off (sorted with the other transparents), Cull Off (both sides)
// _Color is HDR so a white fog blooms a little; _Alpha is driven from script (fades out when cleared).
Shader "Combat/FogGate"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1.6, 1.5, 1.3, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.85
        _Speed ("Speed", Float) = 0.35
        _Scale ("Noise scale", Float) = 3
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Alpha, _Speed, _Scale;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float v = 0.0, a = 0.5;
                for (int k = 0; k < 4; k++) { v += a * ValueNoise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return v;
            }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float2 p = i.uv * _Scale * float2(1.0, 1.5);
                float2 warp = float2(Fbm(p + float2(0.0, -t)), Fbm(p + float2(5.2, t * 0.7)));
                float n = Fbm(p + warp * 1.6 + float2(t * 0.3, -t));
                float edge = smoothstep(0.0, 0.14, i.uv.x) * smoothstep(0.0, 0.14, 1.0 - i.uv.x)
                           * smoothstep(0.0, 0.25, 1.0 - i.uv.y) * smoothstep(0.0, 0.04, i.uv.y);
                float a = saturate((0.3 + 0.95 * n) * edge * _Alpha);
                return half4(_Color.rgb * (0.55 + 0.9 * n), a);
            }
            ENDHLSL
        }
    }
}
