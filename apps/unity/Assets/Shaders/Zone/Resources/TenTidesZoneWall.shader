// Tường vùng an toàn: màn xanh cao vút, vân chạy, mờ dần lên đỉnh, rõ hơn khi lại gần.
// TS: apps/client/src/game/battle/Effects.tsx dòng 70–92 (zoneMaterial).
// Nằm trong thư mục Resources để bản build luôn có shader (ZoneWallView nạp bằng Shader.Find / Resources.Load).
Shader "TenTides/ZoneWall"
{
    Properties
    {
        _ColorA ("Màu vân tối", Color) = (0.15, 0.45, 1.0, 1.0)
        _ColorB ("Màu vân sáng", Color) = (0.55, 0.8, 1.0, 1.0)
        _Gain ("Độ sáng", Float) = 1.6
        _AlphaBase ("Độ đục nền", Float) = 0.16
        _AlphaStripe ("Độ đục theo vân", Float) = 0.14
        _NearFar ("Gần (m), xa (m) cho độ đậm theo khoảng cách", Vector) = (8, 120, 0, 0)
        _FarFloor ("Độ đậm tối thiểu ở xa", Float) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+4"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ZoneWall"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ColorA;
                half4 _ColorB;
                float _Gain;
                float _AlphaBase;
                float _AlphaStripe;
                float4 _NearFar;
                float _FarFloor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 wp = TransformObjectToWorld(IN.positionOS.xyz);
                float4 cs = TransformWorldToHClip(wp);
                // Tường phải thấy từ xa dù camera chỉ nhìn tới mặt phẳng xa: phần xa hơn thì ép sát mặt phẳng xa
                // thay vì bị cắt mất (TS: Effects.tsx dòng 72–76).
                #if UNITY_REVERSED_Z
                    cs.z = max(cs.z, cs.w * 0.00001);
                #else
                    cs.z = min(cs.z, cs.w * 0.99999);
                #endif
                OUT.positionCS = cs;
                OUT.positionWS = wp;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Vân chạy lên theo độ cao thế giới và góc quanh tâm vùng (tâm = gốc của vật thể).
                float ang = atan2(IN.positionOS.z, IN.positionOS.x);
                float stripes = 0.5 + 0.5 * sin(IN.positionWS.y * 0.9 + _Time.y * 2.0 + ang * 40.0);
                float fadeTop = 1.0 - smoothstep(0.35, 1.0, IN.uv.y);
                float dist = length(_WorldSpaceCameraPos.xz - IN.positionWS.xz);
                // Gần (≤ _NearFar.x) đậm 1, xa (≥ _NearFar.y) còn _FarFloor.
                float nearK = 1.0 - smoothstep(_NearFar.x, _NearFar.y, dist);
                float nearMul = _FarFloor + nearK * (1.0 - _FarFloor);
                half3 col = lerp(_ColorA.rgb, _ColorB.rgb, (half)stripes) * (half)_Gain;
                float a = (_AlphaBase + stripes * _AlphaStripe) * fadeTop * nearMul;
                return half4(col, (half)a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
