// Stylised puffy clouds that can be sliced.
//   shape    the mesh is a cluster of spheres; vertices are pushed along their normals by 3D value
//            noise (in object space, so both halves of a cut cloud keep the same shape)
//   light    wrapped two-tone lighting from the main light plus a soft rim; own distance haze
//            (the scene's ground fog is far too thick for the sky)
//   cut      _CutPlane is a plane in object space; pixels on the wrong side (_CutSide) are clipped.
//            Back faces exposed by the cut are the cloud's interior: drawn as a glowing section
//            that cools down with _CutGlow, plus a bright seam along the plane.
Shader "Combat/Cloud"
{
    Properties
    {
        _LitColor ("Lit", Color) = (1, 0.98, 0.95, 1)
        _ShadeColor ("Shade", Color) = (0.6, 0.67, 0.8, 1)
        _RimColor ("Rim", Color) = (1, 0.95, 0.88, 1)
        _InsideColor ("Inside (cooled cut)", Color) = (0.72, 0.78, 0.9, 1)
        [HDR] _CutColor ("Cut glow", Color) = (2.5, 3.5, 6, 1)
        _HorizonColor ("Horizon haze", Color) = (0.75, 0.82, 0.9, 1)
        _FogDensity ("Haze density", Float) = 0.0022
        _Puff ("Puff amount (m)", Float) = 1.6
        _PuffScale ("Puff noise scale", Float) = 0.18
        _CutPlane ("Cut plane (object space)", Vector) = (0, 1, 0, 0)
        _CutSide ("Cut side (+1/-1, 0 = whole)", Float) = 0
        _CutGlow ("Cut glow 0..1", Float) = 0
        _SeamWidth ("Seam width (m)", Float) = 2.5
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _LitColor, _ShadeColor, _RimColor, _InsideColor, _CutColor, _HorizonColor;
                float _FogDensity, _Puff, _PuffScale;
                float4 _CutPlane;
                float _CutSide, _CutGlow, _SeamWidth;
            CBUFFER_END

            float Hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }
            float Noise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(Hash3(i + float3(0, 0, 0)), Hash3(i + float3(1, 0, 0)), f.x),
                                 lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x),
                                 lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS.xyz;
                float n = Noise3(p * _PuffScale) * 0.65 + Noise3(p * _PuffScale * 2.7) * 0.35;
                p += v.normalOS * (n - 0.35) * _Puff;
                o.positionOS = p;
                o.positionWS = TransformObjectToWorld(p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                float d = dot(i.positionOS, _CutPlane.xyz) - _CutPlane.w;
                if (_CutSide != 0) clip(d * _CutSide);

                bool front = IS_FRONT_VFACE(face, true, false);
                float3 n = normalize(i.normalWS) * (front ? 1.0 : -1.0);
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light light = GetMainLight();
                float ndl = dot(n, light.direction);
                half3 col = lerp(_ShadeColor.rgb, _LitColor.rgb, smoothstep(-0.35, 0.75, ndl)) * lerp(1.0, light.color, 0.35);
                col += _RimColor.rgb * pow(1.0 - saturate(dot(n, v)), 3.0) * 0.3;

                if (!front && _CutSide != 0)   // the exposed inside of a cut cloud
                    col = lerp(_InsideColor.rgb, _CutColor.rgb, _CutGlow);
                if (_CutSide != 0)
                    col += _CutColor.rgb * _CutGlow * exp(-abs(d) / _SeamWidth);

                float dist = length(i.positionWS - GetCameraPositionWS());
                float haze = exp(-pow(_FogDensity * dist, 2.0));
                col = lerp(_HorizonColor.rgb, col, haze);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
