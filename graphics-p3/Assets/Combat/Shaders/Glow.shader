// Two small unlit shaders for effects.
//
// Combat/Fissure  (opaque) the trench walls under a ground crack: vertex colour, with the part
//                 marked by vertex alpha (the bottom) multiplied by _Glow so it can blaze and cool.
// Combat/Particle (transparent) sparks, flashes, dust, sword trails: texture x vertex colour x _Tint,
//                 blending set per material (additive for light, alpha for dust).
Shader "Combat/Fissure"
{
    Properties
    {
        _Glow ("Glow", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Glow;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float fog : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 col = i.color.rgb * lerp(1.0, _Glow, i.color.a);
                return half4(MixFog(col, i.fog), 1.0);
            }
            ENDHLSL
        }
    }
}
