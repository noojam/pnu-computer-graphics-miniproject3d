// Ground that can be cut open. Lit by the main light (with shadows and SSAO) like URP Lit, plus up to
// four "cracks": line segments on the ground along which the surface is clipped away (showing the
// glowing trench mesh underneath), with a hot glowing rim and scorched soil around the opening.
//
// Crack i (global arrays, set by GroundCracks.cs):
//   _CrackA[i].xz / _CrackB[i].xz   start / end of the cut line
//   _CrackP[i] = (half width, glow, seed, front)   front = how far the opening has travelled (m)
// Opening width at distance s along the line = halfWidth * jag(s) * taper(s), jag = 1D value noise.
Shader "Combat/Ground"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [HDR] _CrackGlowColor ("Crack Glow", Color) = (6, 2.2, 0.6, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _CrackGlowColor;
        CBUFFER_END

        #define MAX_CRACKS 4
        float4 _CrackA[MAX_CRACKS];
        float4 _CrackB[MAX_CRACKS];
        float4 _CrackP[MAX_CRACKS];
        float _CrackCount;

        float CrackHash(float n) { return frac(sin(n) * 43758.5453); }
        float CrackNoise(float x)
        {
            float i = floor(x);
            float f = frac(x);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(CrackHash(i), CrackHash(i + 1.0), f);
        }

        // x: distance to the nearest crack edge (negative = inside the opening), y: rim glow, z: scorch
        float3 Cracks(float3 positionWS)
        {
            float inside = 1e5;
            float glow = 0.0;
            float scorch = 0.0;
            for (int i = 0; i < MAX_CRACKS; i++)
            {
                if (i >= (int)_CrackCount) break;
                float4 P = _CrackP[i];
                if (P.x <= 0.0) continue;
                float2 a = _CrackA[i].xz;
                float2 ab = _CrackB[i].xz - a;
                float len = max(length(ab), 1e-4);
                float2 dir = ab / len;
                float2 rel = positionWS.xz - a;
                float along = dot(rel, dir);
                float perp = abs(dot(rel, float2(-dir.y, dir.x)));
                float reach = min(P.w, len);
                if (along < 0.0 || along > reach + 3.0) continue;

                float jag = 0.55 + 0.45 * CrackNoise(along * 1.7 + P.z) + 0.25 * CrackNoise(along * 6.1 + P.z * 3.0);
                float taper = saturate(along / 1.5) * saturate((reach - along) / 4.0);
                float w = P.x * jag * taper;
                float edge = perp - w;
                inside = min(inside, edge);
                float e = max(edge, 0.0);
                glow += P.y * exp(-e * 4.0) * saturate(taper * 4.0);
                scorch += saturate(1.0 - e / 1.8) * saturate(taper * 3.0);
            }
            return float3(inside, glow, saturate(scorch));
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs pos = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = pos.positionCS;
                o.positionWS = pos.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 c = Cracks(i.positionWS);
                clip(c.x);

                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                albedo *= 1.0 - 0.7 * c.z;                       // scorched around the opening
                float3 n = normalize(i.normalWS);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ao = 1.0;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor aof = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(i.positionCS));
                    ao = aof.indirectAmbientOcclusion * aof.directAmbientOcclusion;
                #endif
                half3 col = albedo * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation + SampleSH(n)) * ao;
                col += _CrackGlowColor.rgb * c.y;                 // HDR: picked up by bloom
                col = MixFog(col, i.fogFactor);
                return half4(col, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }
            half frag(Varyings i) : SV_Target
            {
                clip(Cracks(i.positionWS).x);
                return i.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(Cracks(i.positionWS).x);
                return half4(NormalizeNormalPerPixel(i.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
