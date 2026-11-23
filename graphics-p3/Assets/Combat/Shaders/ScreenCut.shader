// Full-screen "space cut": the image is split along a line on screen, the two halves slide past
// each other along the line, a burning seam and a chromatic split run along it, and the rest of
// the picture can be drained of colour or flashed white. Injected before post-processing by
// ScreenCut.cs (render graph blit), so the bright seam is caught by bloom.
//
// _CutLine.xy  a point on the line (screen uv)     _CutLine.zw  its direction (aspect-corrected)
Shader "Hidden/Combat/ScreenCut"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "ScreenCut"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _CutLine;
            float _CutAspect;
            float _CutShift;
            float _CutGlow;
            float _CutWidth;
            float _CutFlash;
            float _CutDesat;
            float4 _CutColor;

            half3 Sample(float2 uv) { return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb; }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 dir = _CutLine.zw;
                float2 p = float2((uv.x - _CutLine.x) * _CutAspect, uv.y - _CutLine.y);
                float side = dir.x * p.y - dir.y * p.x;          // signed distance to the line
                float s = side >= 0.0 ? 1.0 : -1.0;

                // each half slides along the line in opposite directions
                float2 shift = dir * (_CutShift * s);
                shift.x /= _CutAspect;
                float2 uvs = uv + shift;

                float near = exp(-abs(side) * 25.0);
                float ca = _CutGlow * 0.006 * near;
                float2 caDir = float2(-dir.y / _CutAspect, dir.x) * s;
                half3 col = half3(Sample(uvs + caDir * ca).r, Sample(uvs).g, Sample(uvs - caDir * ca).b);

                half lum = dot(col, half3(0.299, 0.587, 0.114));
                col = lerp(col, lum * half3(0.92, 0.97, 1.1), _CutDesat);

                float seam = exp(-abs(side) / max(_CutWidth, 1e-4));
                col += _CutColor.rgb * (_CutGlow * seam);
                col = lerp(col, half3(2.0, 2.0, 2.2), _CutFlash);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
