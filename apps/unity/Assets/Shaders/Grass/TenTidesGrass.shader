// Thảm cỏ: mỗi instance (SV_InstanceID) là một khóm cỏ, vị trí tính trên GPU trong ô lặp quanh camera (không có bộ đệm
// điểm, không cấp phát). Độ cao và mật độ đọc từ hai ảnh nướng một lần mỗi bản đồ (GrassField.Build). Gió theo thời gian,
// lính/xe làm cỏ rạp (_GrassTrample). Mờ dần ở mép vòng bằng dither (IGN) để không lộ đường ô.
// Wave L (vis-water-grass): mỗi instance là một khóm 1–3 lá (z của đỉnh = chỉ số lá; _ClumpBlades), 2 dạng lá, màu
// theo mảng nhiễu (xanh/vàng/khô) + chiều cao theo khóm, cong theo cung tròn giữ chiều dài lá (bão rạp gần sát đất,
// dải giật chạy qua đồng), tối gốc, xuyên sáng khi ngược nắng, nhận bóng mặt trời. Bản C# của phần số: GrassLook.cs.
// Wave M (vis-wet-terrain): lá thân rộng đầu tròn (không còn gai nhọn), khóm 1–5 lá chụm lại, mép lá mềm bằng dither
// theo toạ độ ngang lá (IGN), ánh trời lấp mạnh hơn để hoàng hôn/bão không đen, tông vàng bớt cam.
// W23 (veg): lớp phủ hỗn hợp thay vì thảm đều — mảng trơ đất (TT_GRASS_BARE_*, mirror GrassLook.BareFactor), ba "loài" theo mảng
// nhiễu 7 m (cỏ bông cao, ngọn vàng rơm; lá rộng thấp xanh đậm; cỏ mảnh mặc định), ngọn xuyên sáng mạnh hơn, xa pha màu đất khớp
// địa hình để mép vòng cỏ không lộ.
Shader "TenTides/Grass/Blades"
{
    Properties
    {
        _LushColor ("Lush Colour", Color) = (0.29, 0.42, 0.17, 1)
        _DryColor ("Dry Colour", Color) = (0.52, 0.47, 0.27, 1)
        _GrassHeight ("Height map (internal)", 2D) = "black" {}
        _GrassMask ("Mask R=density G=dry (internal)", 2D) = "black" {}
        _GrassGroundColor ("Ground colour sRGB (internal)", 2D) = "white" {}
        _GrassOrigin ("Terrain origin xz, size xz (internal)", Vector) = (0, 0, 1, 1)
        _RingTile ("Ring tile (internal)", Float) = 44
        _RingGrid ("Ring grid (internal)", Float) = 233
        _RingFade ("Ring fade inFrom inTo outFrom outTo (internal)", Vector) = (-2, -1, 18, 22)
        _ClumpBlades ("Blades per clump (internal)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 100

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_GrassHeight);      SAMPLER(sampler_GrassHeight);
            TEXTURE2D(_GrassMask);        SAMPLER(sampler_GrassMask);
            TEXTURE2D(_GrassGroundColor); SAMPLER(sampler_GrassGroundColor);

            CBUFFER_START(UnityPerMaterial)
                half4 _LushColor;
                half4 _DryColor;
                float4 _GrassOrigin;
                float _RingTile;
                float _RingGrid;
                float4 _RingFade;
                float4 _GrassCam;
                float _ClumpBlades;
            CBUFFER_END

            // Gió (xy = hướng, z = biên độ, w = độ giật 0–1; AtmosphereController/WindMath), điểm rạp cỏ, tuyết đọng
            // và độ ướt toàn cục.
            float4 _GrassWind;
            float _SnowCover;
            float _TT_GrassNight;
            float _TT_GrassEvening;
            float _TT_Wetness;
            float4 _GrassTrample[64];
            int _GrassTrampleCount;

            struct Attributes
            {
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 albedo : TEXCOORD2;
                float fade : TEXCOORD3;
                float t : TEXCOORD4;
                float fogCoord : TEXCOORD5;
                float edge : TEXCOORD6;
                float4 snow : TEXCOORD7; // rgb = màu tuyết, a = lượng phủ
            };

            uint HashU(uint x)
            {
                x ^= x >> 16;
                x *= 0x7feb352du;
                x ^= x >> 15;
                x *= 0x846ca68bu;
                x ^= x >> 16;
                return x;
            }

            float Hash01(uint x)
            {
                return HashU(x) * (1.0 / 4294967296.0);
            }

            float Smooth01(float a, float b, float x)
            {
                float t = saturate((x - a) / max(b - a, 1e-4));
                return t * t * (3.0 - 2.0 * t);
            }

            // Hằng số khớp Scripts/Grass/GrassLook.cs (test GrassLookTests đọc tệp này để so).
            #define TT_GRASS_PATCH 23.0
            #define TT_GRASS_CLUMP 6.5
            #define TT_GRASS_DRY_VAR 0.55
            #define TT_GRASS_DRY_BIAS 0.12
            #define TT_GRASS_HEIGHT_MIN 0.55
            #define TT_GRASS_HEIGHT_MAX 1.45
            #define TT_GRASS_ROOT_AO 0.38
            #define TT_GRASS_BEND_BASE 0.50
            #define TT_GRASS_BEND_WIND 1.05
            #define TT_GRASS_BEND_MAX 1.35
            #define TT_GRASS_GROUND_ROOT 0.45
            #define TT_GRASS_TIP_TAPER 0.78
            #define TT_GRASS_HALF_WIDTH 0.016
            #define TT_GRASS_WIDE_HALF_WIDTH 0.026
            #define TT_GRASS_WIDE_SHARE 0.15
            #define TT_GRASS_DEAD_SHARE 0.12
            #define TT_GRASS_SKY_FILL 1.2
            #define TT_GRASS_KEEP_GAIN 1.10
            // W23: mảng trơ đất (nhiễu 11 m, dưới 0,18 hết cỏ, trên 0,34 đủ) và mật độ phập phồng (nhiễu 4,7 m) nhân vào mask.
            // Ô lưới gom bụi cỏ (m).
            #define TT_GRASS_TUFT_CELL 1.1
            #define TT_GRASS_BARE_LO 0.18
            #define TT_GRASS_BARE_HI 0.34
            #define TT_GRASS_DENS_LO 0.62
            #define TT_GRASS_DENS_HI 1.35
            // W24: vùng rộng ~67 m đẩy cả cánh đồng về xanh hoặc vàng khô (cộng vào độ khô); gần camera (3→12 m) nâng độ phủ lên tối thiểu 0,9
            // để không thấy sọc đất trọc ngay dưới chân, xa vẫn loang lổ. Khớp GrassLook.Zone/NearCover.
            #define TT_GRASS_ZONE 67.0
            #define TT_GRASS_ZONE_DRY 0.28
            #define TT_GRASS_NEAR_FILL_LO 3.0
            #define TT_GRASS_NEAR_FILL_HI 12.0
            #define TT_GRASS_NEAR_COVER 0.9
            // Gần camera còn hạ ngưỡng giữ khóm (mảng 2,5 m không còn đục lỗ) và bớt gom bụi.
            #define TT_GRASS_NEAR_THR 0.45

            // Bán kính bao một khóm (m): kéo về bụi + tản lá + lá cao nhất ≈ 1,9 m.
            #define TT_GRASS_CULL_RADIUS 2.0

            float TT_GrassHash21(float2 p)
            {
                float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float TT_GrassNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = TT_GrassHash21(i);
                float b = TT_GrassHash21(i + float2(1.0, 0.0));
                float c = TT_GrassHash21(i + float2(0.0, 1.0));
                float d = TT_GrassHash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            Varyings vert(Attributes IN, uint instanceID : SV_InstanceID)
            {
                Varyings OUT = (Varyings)0;
                uint id = instanceID;

                // Lưới G×G trong ô T×T: điểm (gx, gz) + độ lệch ngẫu nhiên cố định theo id (một điểm = một khóm).
                uint grid = (uint)_RingGrid;
                uint gx = id % grid;
                uint gz = id / grid;
                float2 jit = float2(Hash01(id * 2u + 1u), Hash01(id * 2u + 2u));
                float2 cell = (float2(gx, gz) + jit) / _RingGrid;
                float2 basePos = cell * _RingTile;

                // Chọn bản sao của ô gần camera nhất: vị trí cố định trong thế giới, không nhảy khi camera đi.
                float2 cam = _GrassCam.xy;
                float2 rel = (frac((basePos - cam) / _RingTile + 0.5) - 0.5) * _RingTile;
                float2 xz = cam + rel;
                float dist = length(rel);

                float fade = Smooth01(_RingFade.x, _RingFade.y, dist) * (1.0 - Smooth01(_RingFade.z, _RingFade.w, dist));

                float2 uvT = (xz - _GrassOrigin.xy) / _GrassOrigin.zw;
                bool inside = all(uvT >= 0.0) && all(uvT <= 1.0);

                // W24 perf: bỏ sớm (trước nhiễu, ảnh và vòng giẫm) khóm ngoài vòng hoặc ngoài khung nhìn; GPU vốn cũng cắt chúng.
                bool visible = inside && fade > 0.001;
                if (visible)
                {
                    float rootY = SAMPLE_TEXTURE2D_LOD(_GrassHeight, sampler_GrassHeight, uvT, 0).r;
                    float4 c = TransformWorldToHClip(float3(xz.x, rootY + 0.5, xz.y));
                    float2 margin = TT_GRASS_CULL_RADIUS * (abs(float2(UNITY_MATRIX_P._m00, UNITY_MATRIX_P._m11)) + 1.0);
                    visible = c.w > -TT_GRASS_CULL_RADIUS && all(abs(c.xy) <= c.w + margin);
                }
                if (!visible)
                {
                    OUT.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return OUT;
                }

                float4 mask = SAMPLE_TEXTURE2D_LOD(_GrassMask, sampler_GrassMask, uvT, 0);

                // Mảng nhiễu theo thế giới: mảng lớn (xanh ↔ vàng/khô), mảng nhỏ (khóm cao/thấp, dày/thưa).
                float patch = TT_GrassNoise(xz / TT_GRASS_PATCH) * 0.65 + TT_GrassNoise(xz / TT_GRASS_CLUMP + 3.7) * 0.35;
                float clumpN = TT_GrassNoise(xz / TT_GRASS_CLUMP + float2(11.3, -5.1));
                float clumpS = clumpN * clumpN * (3.0 - 2.0 * clumpN);

                // Giữ khóm theo mảng nhiễu mượt cỡ 2,5 m + chút băm ở rìa để tránh rải đều kiểu muối tiêu khi mask < 1.
                float keepThr = 0.85 * TT_GrassNoise(xz / 2.5 + float2(7.1, 3.3)) + 0.15 * Hash01(id * 3u + 7u);
                // Chỗ trơ đất + chỗ rậm/thưa: cỏ thật không phủ đều tăm tắp.
                float bareN = TT_GrassNoise(xz / 11.0 + float2(31.7, 9.2));
                float densN = TT_GrassNoise(xz / 4.7 + float2(-12.4, 21.9));
                float cover = Smooth01(TT_GRASS_BARE_LO, TT_GRASS_BARE_HI, bareN) * lerp(TT_GRASS_DENS_LO, TT_GRASS_DENS_HI, densN);
                float nearFill = 1.0 - Smooth01(TT_GRASS_NEAR_FILL_LO, TT_GRASS_NEAR_FILL_HI, dist);
                cover = lerp(cover, max(cover, TT_GRASS_NEAR_COVER), nearFill);
                keepThr *= lerp(1.0, TT_GRASS_NEAR_THR, nearFill);
                bool keep = keepThr < mask.r * TT_GRASS_KEEP_GAIN * cover;
                if (!keep)
                {
                    OUT.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    return OUT;
                }

                // Lá thứ b trong khóm (z của đỉnh): bước 16 để khóm 9 lá không trùng id khi băm.
                uint b = (uint)(IN.positionOS.z + 0.5);
                uint bid = id * 16u + b;
                float spread = _ClumpBlades > 1.5 ? 0.05 + 0.014 * _ClumpBlades : 0.0;
                float2 off = (float2(Hash01(bid * 17u + 3u), Hash01(bid * 19u + 5u)) - 0.5) * 2.0 * spread;
                // Gom khóm: kéo điểm về tâm "bụi" gần nhất (lưới ô 1,1 m, tâm lệch ngẫu nhiên) nên cỏ mọc thành bụi dày xen khoảng thưa,
                // thay vì rải đều từng lá. Mức kéo thay đổi theo mảng (có chỗ rải đều hơn).
                float2 tuftCell = floor(xz / TT_GRASS_TUFT_CELL);
                float2 tuftCentre = (tuftCell + 0.5 + (float2(TT_GrassHash21(tuftCell + 3.1), TT_GrassHash21(tuftCell + 9.7)) - 0.5) * 0.6) * TT_GRASS_TUFT_CELL;
                float pull = lerp(0.30, 0.78, TT_GrassNoise(xz / 9.0 + float2(5.5, -8.1)));
                float2 xzB = lerp(xz, tuftCentre, pull * (1.0 - 0.6 * nearFill)) + off;
                float2 uvH = (xzB - _GrassOrigin.xy) / _GrassOrigin.zw;
                float gY = SAMPLE_TEXTURE2D_LOD(_GrassHeight, sampler_GrassHeight, uvH, 0).r;
                half3 groundCol = SAMPLE_TEXTURE2D_LOD(_GrassGroundColor, sampler_GrassGroundColor, uvH, 0).rgb;

                float h1 = Hash01(bid * 5u + 11u);
                float h2 = Hash01(bid * 7u + 13u);
                float h3 = Hash01(bid * 11u + 17u);
                float h4 = Hash01(id * 13u + 19u);
                float zone = TT_GrassNoise(xz / TT_GRASS_ZONE + float2(-8.3, 14.6));
                float dry = saturate(mask.g + TT_GRASS_DRY_BIAS + (patch - 0.5) * 2.0 * TT_GRASS_DRY_VAR + (zone - 0.5) * 2.0 * TT_GRASS_ZONE_DRY);

                // "Loài" theo mảng 7 m: cỏ bông cao (spN cao), lá rộng thấp (spN thấp), còn lại cỏ lá mảnh.
                float spN = TT_GrassNoise(xz / 7.3 + float2(-4.2, 17.9));
                float seedGrass = Smooth01(0.64, 0.72, spN);
                float broadLeaf = 1.0 - Smooth01(0.22, 0.32, spN);
                float relH = lerp(TT_GRASS_HEIGHT_MIN, TT_GRASS_HEIGHT_MAX, clumpS) * lerp(1.0, 1.18, seedGrass) * lerp(1.0, 0.6, broadLeaf);
                float height = (0.22 + 0.40 * h1 * h1) * relH * lerp(1.0, 0.72, dry) * (b == 0u ? 1.0 : lerp(0.65, 0.95, h3));
                float ang = h2 * 6.2831853;
                float2 dir = float2(cos(ang), sin(ang));
                float2 perp = float2(-dir.y, dir.x);
                // Dạng lá: ~15 % lá rộng (cỏ lá), phần còn lại là lá mảnh thực tế (0,5–3 cm) theo băm của lá.
                float wide = max(step(0.85, h3), broadLeaf * step(0.3, h3));
                float halfW = lerp(TT_GRASS_HALF_WIDTH + 0.008 * h3, TT_GRASS_WIDE_HALF_WIDTH, wide) * lerp(1.0, 1.25, broadLeaf);
                // Mở rộng lá mảnh theo khoảng cách (tối đa 1,6×) để lá xa không co còn 1–2 px; lá rộng giữ nguyên, nhân thêm thì thành hình nón.
                halfW *= lerp(1.0, lerp(1.6, 1.0, wide), smoothstep(12.0, 50.0, dist));

                float snowThick = 0.0;
                if (_SnowCover > 0.001)
                {
                    // Cùng nhiễu dày/mỏng với mặt đất (TenTidesTerrainSnow), coi đất phẳng (normal.y = 1).
                    float broad = TT_GrassNoise(xzB * 0.07);
                    float drift = TT_GrassNoise(xzB * 0.31 + float2(7.3, -2.9));
                    float fine = TT_GrassNoise(xzB * 1.7);
                    snowThick = smoothstep(0.35, 0.65, broad * 0.5 + drift * 0.4 + fine * 0.1 + 0.12);
                    // Tuyết vùi: lá ngắn lại theo độ dày, chỗ dày thưa hẳn.
                    float cov = saturate(_SnowCover);
                    height *= 1.0 - cov * lerp(0.2, 0.6, snowThick);
                    if (Hash01(bid * 41u + 7u) < cov * snowThick * 0.6)
                    {
                        OUT.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                        return OUT;
                    }
                }

                float t = IN.positionOS.y;
                float width = IN.positionOS.x * 2.0 * halfW * (1.0 - TT_GRASS_TIP_TAPER * pow(t, lerp(2.4, 1.8, wide)));

                // Gió: sóng mượt nhiều lớp + cơn giật chạy theo hướng gió thành dải sóng trên đồng (bão: dải rạp chạy qua).
                float windT = _Time.y * 1.45;
                float wave1 = sin(windT + xz.x * 0.16 + xz.y * 0.11);
                float wave2 = sin(windT * 1.9 - xz.x * 0.27 + xz.y * 0.34);
                float gust = 0.35 + 0.30 * wave1 + 0.12 * wave2;
                float along = dot(xz, _GrassWind.xy);
                float front = sin(along * 0.085 - _Time.y * 0.9) * 0.6 + sin(along * 0.031 - _Time.y * 0.43 + xz.x * 0.02) * 0.4;
                gust += _GrassWind.w * 1.2 * max(0.0, front) * max(0.0, front);
                gust = max(0.0, gust);
                float2 flutter = float2(-_GrassWind.y, _GrassWind.x) * sin(_Time.y * 7.3 + h3 * 31.0) * 0.18 * _GrassWind.w;

                // Người và xe: cỏ bị đẩy ra theo hướng xa tâm và rạp xuống theo độ gần.
                float2 push = 0;
                float flatten = 0;
                for (int i = 0; i < _GrassTrampleCount; i++)
                {
                    float4 tr = _GrassTrample[i];
                    float2 d = xzB - tr.xz;
                    float r = max(tr.w, 1e-3);
                    float dd = dot(d, d);
                    if (dd < r * r)
                    {
                        float f = 1.0 - sqrt(dd) / r;
                        push += normalize(d + 1e-4) * f;
                        flatten = max(flatten, f);
                    }
                }

                // Cong theo cung tròn (giữ chiều dài lá): lá càng cao càng rủ tự nhiên + gió (GrassLook.BendAngle) + giẫm.
                float windBend = max(0.0, _GrassWind.z) * TT_GRASS_BEND_WIND * (0.35 + gust);
                float2 bendVec = dir * (TT_GRASS_BEND_BASE * relH * (0.3 + 0.9 * h1)) + (_GrassWind.xy + flutter) * windBend + push * 1.3;
                float theta = min(length(bendVec), TT_GRASS_BEND_MAX);
                float2 bdir = bendVec / max(length(bendVec), 1e-4);
                float a = theta * t;
                float2 arc = theta > 1e-3 ? float2((1.0 - cos(a)) / theta, sin(a) / theta) : float2(0.0, t);

                float2 xzPos = xzB + perp * width + bdir * arc.x * height;
                float yPos = gY - 0.02 + arc.y * height * (1.0 - 0.35 * flatten);
                float3 pos = float3(xzPos.x, yPos, xzPos.y);

                OUT.positionWS = pos;
                OUT.positionCS = TransformWorldToHClip(pos);
                // Pháp tuyến mặt lá (vuông góc bề rộng và trục lá cong); frag lật theo mặt nhìn và trộn với trục đứng.
                float3 axis = float3(bdir.x * sin(a), cos(a), bdir.y * sin(a));
                OUT.normalWS = normalize(cross(float3(perp.x, 0.0, perp.y), axis));

                // Màu: bảng màu cảnh quan (xanh ↔ khô theo mảng lớn, có tông vàng giữa), gốc pha màu đất, ngọn sáng hơn.
                half3 lush = _LushColor.rgb;
                half3 dryC = _DryColor.rgb;
                half3 golden = lerp(lush, dryC, 0.55) * half3(1.08, 1.04, 0.84);
                half3 biomeCol = dry < 0.5 ? lerp(lush, golden, dry * 2.0) : lerp(golden, dryC, dry * 2.0 - 1.0);
                float shade = 0.82 + 0.34 * h2;
                half3 hueTint = lerp(half3(0.94, 1.03, 0.90), half3(1.10, 1.04, 0.82), smoothstep(0.55, 1.0, h4));
                half3 bladeBase = biomeCol * hueTint * shade;
                // Trộn ~12 % lá khô vàng và biến thiên độ sáng theo khóm để thảm cỏ không bệt thành khối đồng nhất.
                float dead = step(0.88, Hash01(bid * 23u + 29u));
                bladeBase = lerp(bladeBase, dryC * 1.05, 0.7 * dead);
                bladeBase *= lerp(0.85, 1.12, Hash01(id * 31u + 37u));
                // Lá rộng thấp: xanh đậm, mướt hơn nền; cỏ bông: ngả vàng rơm nhẹ cả thân.
                bladeBase = lerp(bladeBase, lush * half3(0.82, 0.96, 0.72), 0.55 * broadLeaf * (1.0 - dead));
                bladeBase = lerp(bladeBase, golden, 0.25 * seedGrass);
                half3 rootCol = lerp(bladeBase * 0.75, groundCol * 0.9, TT_GRASS_GROUND_ROOT);
                // Ngọn pha màu khô nhẹ để bớt gắt xanh.
                half3 tipCol = lerp(bladeBase * 1.32, dryC, 0.14);
                half3 bladeCol = lerp(rootCol, tipCol, pow(t, 0.8));
                // Bông cỏ: ngọn nhạt màu rơm/hạt (nhìn như cụm bông chín) trên cỏ bông cao.
                bladeCol = lerp(bladeCol, half3(0.55, 0.47, 0.25) * (0.6 + 0.4 * shade), seedGrass * smoothstep(0.82, 0.97, t) * 0.55);
                // Xa: pha dần sang màu đất/cỏ của địa hình để mép vòng cỏ hoà vào nền (không lộ ranh).
                bladeCol = lerp(bladeCol, lerp(bladeCol, groundCol, 0.55), smoothstep(26.0, 54.0, dist) * 0.45);
                if (_SnowCover > 0.001)
                {
                    // Tuyết đọng ở ngọn và đoạn lá đã ngả ngang; chỗ dày thì xuống thấp hơn, gốc còn cỏ khô nâu.
                    float hold = smoothstep(0.35, 0.95, t + 0.3 * sin(a) + (snowThick - 0.5) * 0.45);
                    half3 withered = lerp(half3(0.09, 0.055, 0.028), half3(0.30, 0.21, 0.10), t) * shade;
                    bladeCol = lerp(bladeCol, withered, 0.9 * saturate(_SnowCover));
                    OUT.snow = float4(lerp(float3(0.30, 0.39, 0.55), float3(0.60, 0.66, 0.76), snowThick),
                                      saturate(_SnowCover) * hold * lerp(0.6, 0.95, snowThick));
                }
                // Cỏ ướt sẫm màu hơn (nước bám lá).
                bladeCol *= 1.0 - 0.2 * saturate(_TT_Wetness);
                OUT.albedo = bladeCol;
                OUT.fade = fade;
                OUT.t = t;
                OUT.edge = IN.positionOS.x * 2.0;
                OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            // Cắt phủ dùng chung cho ForwardLit và pass depth: dither IGN (Jimenez 2014) theo mép vòng và mép lá mềm.
            void TT_GrassClip(Varyings IN)
            {
                float ign = frac(52.9829189 * frac(dot(IN.positionCS.xy, float2(0.06711056, 0.00583715))));
                // Vòng xa đảo ngưỡng dither để vùng chồng 16–22 m cộng độ phủ giữa hai vòng thay vì hở cùng lỗ.
                float thr = _RingFade.x > 0.0 ? (1.0 - ign) : ign;
                clip(IN.fade * smoothstep(1.02, 0.55, abs(IN.edge)) - thr);
            }

        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            half4 frag(Varyings IN, half facing : VFACE) : SV_Target
            {
                TT_GrassClip(IN);

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 nb = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                // Lá mỏng nhiều hướng: trộn pháp tuyến lá với trục đứng để khóm không nhấp nháy theo mặt.
                float3 n = normalize(lerp(nb, float3(0.0, 1.0, 0.0), 0.45));
                // Mặt dưới của lá ít tuyết hơn mặt trên.
                float frost = IN.snow.a * lerp(0.45, 1.0, smoothstep(-0.2, 0.2, nb.y));
                IN.albedo = lerp(IN.albedo, IN.snow.rgb * (1.0 - 0.2 * saturate(_TT_Wetness)), frost);
                float ndl = saturate((dot(n, mainLight.direction) + 0.5) / 1.5);
                float shadow = lerp(0.30, 1.0, mainLight.shadowAttenuation);
                // Tối gốc: lá che nhau ở gốc (GrassLook.RootOcclusion), ánh nắng trực tiếp tới gốc cũng ít hơn.
                float ao = TT_GRASS_ROOT_AO + (1.0 - TT_GRASS_ROOT_AO) * pow(saturate(IN.t), 0.6);
                // Ánh trời lấp: nửa theo pháp tuyến lá, nửa theo trời (lá mỏng nhận sáng từ mọi phía), nhân nhẹ để cỏ trong bóng cây,
                // lúc hoàng hôn và bão không đen kịt (đo: sunset Frontier trước ≈ 4 % độ sáng đất).
                float3 sky = lerp(SampleSH(n), SampleSH(float3(0.0, 1.0, 0.0)), 0.5) * TT_GRASS_SKY_FILL;
                float3 lit = IN.albedo * (sky * ao + mainLight.color * (ndl * shadow * (0.55 + 0.45 * ao)));

                // Xuyên sáng khi nhìn ngược nắng (lá mỏng): sắc vàng-lục, mạnh ở ngọn, tắt trong bóng.
                float back = pow(saturate(dot(V, -mainLight.direction)), 4.0);
                half3 transCol = IN.albedo * half3(1.25, 1.30, 0.75);
                lit += transCol * mainLight.color * (0.8 * (1.0 - 0.8 * _TT_GrassEvening) * back * IN.t * IN.t * mainLight.shadowAttenuation);

                // Lá ướt: ánh nắng phản chiếu bóng nhẹ trên ngọn cỏ.
                if (_TT_Wetness > 0.01)
                {
                    float3 H = normalize(V + mainLight.direction);
                    float spec = pow(saturate(dot(nb, H)), 48.0) * 0.5 * saturate(_TT_Wetness) * IN.t;
                    lit += mainLight.color * spec * mainLight.shadowAttenuation;
                }

                // Đêm và chiều nắng thấp: cỏ không được sáng chói hơn đất quanh nó (xanh neon / vàng chanh).
                float dull = max(_TT_GrassNight, _TT_GrassEvening);
                lit = lerp(lit, dot(lit, float3(0.2126, 0.7152, 0.0722)), 0.25 * dull);
                lit *= 1.0 - max(0.3 * _TT_GrassNight, 0.25 * _TT_GrassEvening);

                // Trần độ sáng như đất tuyết (≤ sRGB 240).
                lit = lerp(lit, min(lit, float3(1.22, 1.25, 1.3)), frost);

                lit = MixFog(lit, IN.fogCoord);
                return half4(lit, 1);
            }
            ENDHLSL
        }

        // Cỏ là vật đặc có cắt phủ: thiếu pass DepthOnly/DepthNormals thì không vào _CameraDepthTexture (cùng lỗi với cây).
        // Cùng đỉnh và cùng TT_GrassClip như ForwardLit; pháp tuyến depth là pháp tuyến hình học của lá.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment DepthOnlyFrag

            half4 DepthOnlyFrag(Varyings IN) : SV_Target
            {
                TT_GrassClip(IN);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment DepthNormalsFrag

            half4 DepthNormalsFrag(Varyings IN, half facing : VFACE) : SV_Target
            {
                TT_GrassClip(IN);
                float3 nb = normalize(IN.normalWS) * (facing >= 0 ? 1.0 : -1.0);
                return half4(nb, 0.0);
            }
            ENDHLSL
        }
    }
}
