// Giọt mưa trên kính màn hình (A17 / B-VIS-4). Mỗi giọt 12 đỉnh thủ tục (SV_VertexID): quad đuôi vệt nước rồi quad thân,
// đọc mảng uniform _RG_Drop/_RG_Tail (pixel khung nửa độ phân giải, y hướng xuống như canvas web). Thân giọt lấy mẫu ảnh
// cảnh (bản chép nửa độ phân giải) lật ngược quanh tâm để giả khúc xạ, rồi phủ lõi tối, viền dưới sáng, chấm loé phía trên
// với đúng màu/alpha của RainGlass.tsx dòng 105–127. Xuất màu nhân sẵn alpha (Blend One OneMinusSrcAlpha).
Shader "Hidden/TenTides/RainGlass"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "RainGlassDrops"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define RG_MAX 48
            // (x, y, r, alpha) px nửa độ phân giải.
            float4 _RG_Drop[RG_MAX];
            // (tailY, có đuôi 0/1, 0, 0).
            float4 _RG_Tail[RG_MAX];
            // (W, H, 1/W, 1/H) của khung mô phỏng.
            float4 _RG_Size;
            // Độ đục chung: giọt không tự phát sáng nên đêm phải mờ.
            float _RG_Fade;
            TEXTURE2D(_RG_Scene);
            SAMPLER(sampler_RG_Scene);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 px : TEXCOORD0;
                nointerpolation float4 drop : TEXCOORD1;
                nointerpolation float4 tail : TEXCOORD2;
                nointerpolation float kind : TEXCOORD3;
            };

            Varyings Vert(uint id : SV_VertexID)
            {
                Varyings o;
                uint di = id / 12u;
                uint corner = id % 12u;
                uint quad = corner / 6u;
                uint v = corner % 6u;
                // Hai tam giác: (0,0) (1,0) (0,1) | (0,1) (1,0) (1,1).
                float2 c = float2((v == 1u || v == 4u || v == 5u) ? 1.0 : 0.0, (v == 2u || v == 3u || v == 5u) ? 1.0 : 0.0);
                float4 d = _RG_Drop[di];
                float4 t = _RG_Tail[di];
                float r = d.z;
                float2 lo, hi;
                if (quad == 0u)
                {
                    // Đuôi: nét rộng 0,7r đầu tròn từ (x, tail) tới (x, y).
                    float hw = r * 0.35 + 1.0;
                    lo = float2(d.x - hw, t.x - hw);
                    hi = float2(d.x + hw, d.y + hw);
                    if (t.y < 0.5) hi = lo; // không có đuôi: tam giác suy biến
                }
                else
                {
                    float pad = max(0.6, r * 0.25) * 0.5 + 1.5;
                    lo = float2(d.x - r * 0.9 - pad, d.y - r - pad);
                    hi = float2(d.x + r * 0.9 + pad, d.y + r + pad);
                }
                float2 p = lerp(lo, hi, c);
                o.px = p;
                float2 n = p * _RG_Size.zw;
                // Ảnh trung gian của URP: trên nền UV_STARTS_AT_TOP (Metal/D3D/Vulkan) mép trên ảnh nằm ở clip y = −1
                // (kiểm bằng ảnh: đuôi nằm phía trên giọt), giống quy ước Blitter (clip −1 ↔ v = 1).
                #if UNITY_UV_STARTS_AT_TOP
                o.positionCS = float4(n.x * 2.0 - 1.0, n.y * 2.0 - 1.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                #else
                o.positionCS = float4(n.x * 2.0 - 1.0, 1.0 - n.y * 2.0, UNITY_NEAR_CLIP_VALUE, 1.0);
                #endif
                o.drop = d;
                o.tail = t;
                o.kind = (float)quad;
                return o;
            }

            // Trộn lớp trong không gian sRGB như canvas 2D của web (trộn tuyến tính làm nét trắng mờ sáng gắt hơn hẳn).
            float3 ToLin(float3 c)
            {
                #if UNITY_COLORSPACE_GAMMA
                return c;
                #else
                c = max(c, 0.0);
                return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4);
                #endif
            }

            float3 ToSrgb(float3 c)
            {
                #if UNITY_COLORSPACE_GAMMA
                return c;
                #else
                c = max(c, 0.0);
                return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055;
                #endif
            }

            float2 SceneUv(float2 px)
            {
                return saturate(float2(px.x * _RG_Size.z, 1.0 - px.y * _RG_Size.w));
            }

            float3 SceneSrgb(float2 px)
            {
                return ToSrgb(SAMPLE_TEXTURE2D_LOD(_RG_Scene, sampler_RG_Scene, SceneUv(px), 0).rgb);
            }

            // Phủ một lớp (màu sRGB thẳng c, alpha a) lên tích luỹ (màu sRGB nhân sẵn, alpha) kiểu source-over.
            void Over(inout float4 acc, float3 c, float a)
            {
                acc.rgb = c * a + acc.rgb * (1.0 - a);
                acc.a = a + acc.a * (1.0 - a);
            }

            // Đổi tích luỹ sRGB thành đầu ra nhân sẵn (tuyến tính) sao cho sau blend One/OneMinusSrcAlpha ra đúng
            // kết quả trộn sRGB trên nền (nền lấy từ bản chép nửa độ phân giải; sai lệch chỉ ở phần (1 − A) của nền).
            float4 Resolve(float4 acc, float2 px)
            {
                if (acc.a <= 1e-4) return 0;
                float3 bgLin = SAMPLE_TEXTURE2D_LOD(_RG_Scene, sampler_RG_Scene, SceneUv(px), 0).rgb;
                float3 bgS = ToSrgb(bgLin);
                float3 target = ToLin(acc.rgb + bgS * (1.0 - acc.a));
                return float4(max(target - bgLin * (1.0 - acc.a), 0.0), acc.a);
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float4 d = i.drop;
                float r = d.z;
                float a = d.w;
                float2 l = i.px - d.xy;
                float4 acc = 0;

                if (i.kind < 0.5)
                {
                    // TS: RainGlass.tsx dòng 105–113 — vệt nước rgba(210,225,235, a×0,35), rộng 0,7r, đầu tròn; dừng ở tâm giọt.
                    float y0 = i.tail.x;
                    float py = clamp(i.px.y, y0, d.y);
                    float dist = length(float2(l.x, i.px.y - py));
                    float cov = saturate(r * 0.35 + 0.5 - dist);
                    // Phần nằm trong thân giọt để thân vẽ (tránh chồng hai lần).
                    float2 q = l / float2(r * 0.9, r);
                    cov *= saturate((dot(q, q) - 1.0) * r * 0.5 + 0.5);
                    // Vệt nước cũng bẻ cong nhẹ ảnh phía sau.
                    float3 bg = SceneSrgb(i.px + float2(-l.x * 0.6, 0.0));
                    Over(acc, bg, cov * saturate(a / 0.55) * 0.35);
                    Over(acc, float3(210.0, 225.0, 235.0) / 255.0, a * 0.35 * cov);
                    return Resolve(acc * _RG_Fade, i.px);
                }

                float2 rad = float2(r * 0.9, r);
                float2 q = l / rad;
                float len = length(q);
                float edge = (len - 1.0) * r * 0.95; // khoảng cách gần đúng tới mép elip (px)
                float body = saturate(0.5 - edge);

                // Giả khúc xạ: giọt như thấu kính lồi, thấy ảnh phía sau lật ngược và thu nhỏ, mép tối hơn.
                float2 refr = d.xy - l * 0.65;
                float3 scene = SceneSrgb(refr);
                float fadeN = saturate(a / 0.55);
                float rimDark = smoothstep(0.55, 1.0, len);
                Over(acc, scene * (1.06 - 0.4 * rimDark), body * fadeN * 0.92);

                // TS: RainGlass.tsx dòng 115–118 — lõi tối rgba(40,55,65, a×0,35).
                Over(acc, float3(40.0, 55.0, 65.0) / 255.0, a * 0.35 * body);

                // TS: RainGlass.tsx dòng 119–123 — viền dưới sáng rgba(230,240,248, a×0,7), cung 0,15π–0,85π, rộng max(0,6; 0,25r).
                float ang = atan2(q.y, q.x);
                float arc = smoothstep(0.15 * PI - 0.08, 0.15 * PI + 0.08, ang) * (1.0 - smoothstep(0.85 * PI - 0.08, 0.85 * PI + 0.08, ang));
                float rimW = max(0.6, r * 0.25);
                float rim = saturate(rimW * 0.5 + 0.5 - abs(edge)) * arc;
                Over(acc, float3(230.0, 240.0, 248.0) / 255.0, a * 0.7 * rim);

                // TS: RainGlass.tsx dòng 124–127 — chấm loé trắng a×0,9 ở (−0,3r, −0,4r), bán kính max(0,5; 0,22r).
                float hr = max(0.5, r * 0.22);
                float hd = length(l - float2(-0.3 * r, -0.4 * r));
                float hl = saturate(hr + 0.5 - hd);
                Over(acc, float3(1.0, 1.0, 1.0), a * 0.9 * hl);
                return Resolve(acc * _RG_Fade, i.px);
            }
            ENDHLSL
        }
    }
}
