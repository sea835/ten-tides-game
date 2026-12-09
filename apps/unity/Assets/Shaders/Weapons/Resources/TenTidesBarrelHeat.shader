// Nòng nóng ở súng trước mặt (B-GUN-4): khí nóng làm méo hình, khói mỏng, nòng đỏ. Một shader, ba chế độ (_Mode):
//   0 = khí nóng: lấy mẫu _CameraOpaqueTexture tại toạ độ màn hình xô lệch theo nhiễu chạy dọc lên (như không khí khúc xạ);
//       không lấy được ảnh cảnh (_Refract = 0, đồ hoạ Thấp) thì chỉ còn làn hơi mờ gợn sóng.
//   1 = khói: tấm billboard mềm, rách theo nhiễu, cuộn chậm (màu đỉnh: r = độ đậm, g = hạt giống).
//   2 = nòng đỏ: quầng đỏ cam nhạt quanh đầu nòng sau băng dài.
// Chỉ vẽ ở lớp súng (Overlay Camera của WeaponViewModel). Port từ apps/client/src/game/battle/BarrelFx.tsx dòng 76–122.
// Nằm trong Resources để có mặt trong bản build (Shader.Find chỉ thấy shader đã đưa vào build); BarrelHeatFx nạp bằng Resources.Load.
Shader "TenTides/Weapons/BarrelHeat"
{
    Properties
    {
        _Mode ("Mode (0 khí nóng, 1 khói, 2 nòng đỏ)", Float) = 0
        _Level ("Mức 0-1", Range(0, 1)) = 0
        _Px ("Độ xô lệch (điểm ảnh)", Float) = 10
        _Refract ("Có ảnh cảnh để khúc xạ", Float) = 1
        _Tint ("Màu khói / nòng đỏ", Color) = (0.6, 0.61, 0.63, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "BarrelHeat"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Mode;
                float _Level;
                float _Px;
                float _Refract;
                float4 _Tint;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // Nhiễu giá trị 2D mượt (0–1).
            float noise2(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1));
                float d = hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float2 uv = IN.uv;

                if (_Mode < 0.5)
                {
                    // Quầng hẹp dần lên trên, đậm gần đầu nòng, tan ở ngọn.
                    float w = lerp(0.55, 1.0, uv.y);
                    float edge = 1.0 - smoothstep(w * 0.15, w * 0.5, abs(uv.x - 0.5));
                    float fade = smoothstep(0.0, 0.1, uv.y) * (1.0 - smoothstep(0.45, 1.0, uv.y));
                    float mask = edge * fade * _Level;
                    clip(mask - 0.004);

                    float2 q = float2(uv.x * 5.0, uv.y * 4.0 - t * 2.6);
                    float2 n0 = float2(noise2(q), noise2(q + float2(7.3, 2.1))) - 0.5;
                    float2 n = n0 + (float2(noise2(q * 2.3 + 4.0), noise2(q * 2.1 + 9.0)) - 0.5) * 0.5;

                    if (_Refract > 0.5)
                    {
                        float2 suv = GetNormalizedScreenSpaceUV(IN.positionCS);
                        suv += n * _Px * mask / _ScreenParams.xy;
                        half3 c = SampleSceneColor(suv);
                        return half4(c, saturate(mask * 1.6));
                    }

                    return half4(0.92, 0.93, 0.95, saturate(mask * (0.16 + n.x * 0.30)));
                }

                if (_Mode < 1.5)
                {
                    float density = IN.color.r;
                    float seed = IN.color.g;
                    float2 p = uv - 0.5;
                    float r = length(p * float2(1.6, 1.0)) * 2.0;
                    float n0 = noise2(uv * 3.0 + float2(seed * 17.0, seed * 5.0 - t * 0.6));
                    float n = n0 * 0.65 + noise2(uv * 7.0 + seed * 31.0 + t * 0.3) * 0.35;
                    float a = (1.0 - smoothstep(0.25, 1.0, r + (n - 0.5) * 0.6)) * density;
                    clip(a - 0.003);
                    // Khói không phát sáng: tối theo ánh sáng chính (ban đêm xám tối).
                    float lum = saturate(dot(_MainLightColor.rgb, float3(0.33, 0.33, 0.33)) * 0.55 + 0.35);
                    return half4(_Tint.rgb * (0.85 + n * 0.3) * lum, a * 0.8);
                }

                // Nòng đỏ: quầng elip mềm, nhấp nhẹ.
                float2 g = (uv - 0.5) * float2(1.0, 1.6) * 2.0;
                float glow = saturate(1.0 - dot(g, g));
                glow = glow * glow;
                float flicker = 0.92 + 0.08 * sin(t * 9.0 + uv.y * 6.0);
                float ga = glow * _Level * flicker * 0.55;
                clip(ga - 0.004);
                return half4(_Tint.rgb, ga);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
