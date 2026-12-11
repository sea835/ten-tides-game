// Mặt ướt khi mưa (B-VIS-4): độ ướt toàn cục, vũng nước ở chỗ phẳng và gợn tròn của hạt mưa rơi.
// Biến toàn cục (ngoài CBUFFER nên không ảnh hưởng SRP Batcher), AtmosphereController đặt mỗi khung:
//   _TT_Wetness    0–1 độ ướt bề mặt (ướt nhanh, khô chậm; WetnessMath).
//   _TT_Rain       0–1 cường độ mưa (thô, giữ cho shader cũ).
//   _TT_Puddle     0–1 mức đầy vũng (đầy sau 60 s mưa to, khô 120 s; đã về 0 ở mức chất lượng "Rất thấp"; PuddleMath).
//   _TT_RippleRain 0–1 độ mạnh gợn mưa (0 khi không mưa, trong nhà, hoặc chất lượng Thấp; PuddleMath.RippleStrength).
// TerrainTexturer đặt cho địa hình: _TT_TerrainRect (gốc xz, 1/kích thước xz; z ≤ 0 = chưa có) và _TT_TerrainPuddle
// (mức nhận vũng của 4 kênh splat: cỏ 0, đường/bùn 1; TerrainPuddleLayers).
// RainOcclusion đặt _TT_RainOcclusion (lưới 1 m, độ cao mặt trên cao nhất của khối che) và _TT_RainOccRect (gốc xz,
// 1/kích thước; z ≤ 0 = chưa có): dưới mái, sàn trong nhà, gầm cầu không có vũng/gợn.
// Công thức mặt nạ có bản C# giống hệt ở Atmosphere/PuddleMath.cs (test EditMode đo trên bản đó).
#ifndef TENTIDES_WET_INCLUDED
#define TENTIDES_WET_INCLUDED

float _TT_Wetness;
float _TT_Rain;
float _TT_Puddle;
float _TT_RippleRain;
float4 _TT_TerrainRect;
float4 _TT_TerrainPuddle;
float4 _TT_RainOccRect;
TEXTURE2D(_TT_RainOcclusion);
SAMPLER(sampler_TT_RainOcclusion);

// Hằng số khớp PuddleMath (C#): test PuddleShaderTests đọc tệp này để so.
#define TT_PUDDLE_NORMAL_MIN 0.92
#define TT_PUDDLE_NORMAL_FULL 0.975
#define TT_PUDDLE_CELL 8.0
#define TT_PUDDLE_DETAIL 2.9
#define TT_PUDDLE_THRESHOLD_LOW 0.80
#define TT_PUDDLE_THRESHOLD_FULL 0.62
#define TT_PUDDLE_EDGE 0.04
#define TT_PUDDLE_SMOOTHNESS 0.95
#define TT_PUDDLE_DARKEN 0.45

float TT_WetHash21(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float TT_WetNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = TT_WetHash21(i);
    float b = TT_WetHash21(i + float2(1.0, 0.0));
    float c = TT_WetHash21(i + float2(0.0, 1.0));
    float d = TT_WetHash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Nhiễu vũng theo toạ độ thế giới: lưới xoay 31° (không thẳng trục đường/hộp), ô chính 8 m + chi tiết 2,9 m.
float TT_PuddleNoise(float2 xz)
{
    float2 p = float2(xz.x * 0.857 - xz.y * 0.515, xz.x * 0.515 + xz.y * 0.857);
    return TT_WetNoise(p / TT_PUDDLE_CELL) * 0.7 + TT_WetNoise(p / TT_PUDDLE_DETAIL + 7.3) * 0.3;
}

// Mặt nạ vũng nước 0–1: chỉ ở mặt gần nằm ngang (pháp tuyến y ≥ 0,92), vũng loang rộng dần khi đầy.
// rim (ra) là vành ẩm ngay ngoài mép vũng để mép không cắt gắt.
float TT_PuddleMask(float3 positionWS, float3 normalWS, float fill, out float rim)
{
    rim = 0.0;
    if (fill <= 0.001) return 0.0;
    float flat = smoothstep(TT_PUDDLE_NORMAL_MIN, TT_PUDDLE_NORMAL_FULL, normalWS.y);
    if (flat <= 0.0) return 0.0;
    float n = TT_PuddleNoise(positionWS.xz);
    float th = lerp(TT_PUDDLE_THRESHOLD_LOW, TT_PUDDLE_THRESHOLD_FULL, saturate(fill));
    float grow = saturate(fill * 4.0);
    rim = flat * smoothstep(th - 0.07, th, n) * grow;
    return flat * smoothstep(th, th + TT_PUDDLE_EDGE, n) * grow;
}

// Một lớp gợn: mỗi ô một giọt mỗi chu kỳ (vị trí và có/không đổi theo chu kỳ, theo mật độ), vòng đồng tâm lan ra
// rồi tắt. Trả về độ dốc (xz) để cộng vào pháp tuyến.
float2 TT_RainRippleLayer(float2 p, float t, float rate, float density)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    float cyc = t * rate + TT_WetHash21(cell);
    float k = floor(cyc);
    float phase = cyc - k;
    float alive = step(TT_WetHash21(cell + k * 0.173 + 3.1), density);
    float2 c = float2(TT_WetHash21(cell + 17.1 + k), TT_WetHash21(cell + 31.7 + k)) * 0.5 + 0.25;
    float2 d = f - c;
    float r = length(d);
    float ring = r - phase * 0.42;
    float window = saturate(1.0 - abs(ring) / 0.09);
    float fade = (1.0 - phase) * (1.0 - phase);
    float wave = sin(ring * 70.0) * window * fade * alive;
    return (r > 1e-4 ? d / r : 0.0) * wave;
}

// Gợn mưa (0 khi strength ≈ 0): mật độ 35→100 % ô có giọt, nhịp 0,7→1,3 giọt/s theo cường độ; 2 lớp lệch ô.
float2 TT_RainRipples(float2 positionXZ, float time, float strength)
{
    if (strength < 0.01) return 0.0;
    float s = saturate(strength);
    float density = lerp(0.35, 1.0, s);
    float rate = lerp(0.7, 1.3, s);
    float2 p = positionXZ / 0.55;
    float2 g = TT_RainRippleLayer(p, time, rate * 1.1, density) + TT_RainRippleLayer(p * 1.3 + 5.31, time, rate * 0.9, density);
    return g * 0.55 * s;
}

// Mức nhận vũng của địa hình tại điểm (1 nếu chưa có splat/không phải địa hình): trộn theo kênh splat.
float TT_TerrainPuddleAccept(float4 control)
{
    if (_TT_TerrainRect.z <= 0.0) return 1.0;
    return saturate(dot(control, _TT_TerrainPuddle));
}

// 1 nếu điểm hứng mưa (không có khối nào che phía trên), 0 nếu ở dưới mái/sàn trên. Dung sai 0,15 m để mặt trên của
// chính khối che (sàn mái bằng, mặt đường lát) vẫn tính là hứng mưa. Khớp RainOcclusion.Exposed.
float TT_RainExposed(float3 positionWS)
{
    if (_TT_RainOccRect.z <= 0.0) return 1.0;
    float2 uv = (positionWS.xz - _TT_RainOccRect.xy) * _TT_RainOccRect.zw;
    if (any(uv < 0.0) || any(uv > 1.0)) return 1.0;
    float top = SAMPLE_TEXTURE2D_LOD(_TT_RainOcclusion, sampler_TT_RainOcclusion, uv, 0).r;
    return positionWS.y >= top - 0.15 ? 1.0 : 0.0;
}

// Áp vũng lên dữ liệu bề mặt PBR: tối màu (đất chìm dưới nước), gần gương, pháp tuyến phẳng + gợn.
void TT_ApplyPuddle(float3 positionWS, inout float3 normalWS, inout half3 albedo, inout half smoothness,
                    inout half metallic, inout half occlusion, float accept)
{
    float fill = _TT_Puddle * accept;
    if (fill <= 0.001) return;
    fill *= TT_RainExposed(positionWS);
    float rim;
    half puddle = (half)TT_PuddleMask(positionWS, normalWS, fill, rim);
    // Vành ẩm: tối thêm và bóng thêm một chút ngay quanh vũng.
    albedo *= 1.0h - 0.12h * (half)rim;
    smoothness = lerp(smoothness, max(smoothness, 0.82h), (half)rim * 0.6h);
    if (puddle <= 0.001h) return;
    float2 rip = TT_RainRipples(positionWS.xz, _Time.y, _TT_RippleRain);
    float3 flatN = normalize(float3(rip.x, 1.0, rip.y));
    normalWS = normalize(lerp(normalWS, flatN, puddle));
    albedo *= 1.0h - (half)TT_PUDDLE_DARKEN * puddle;
    smoothness = lerp(smoothness, (half)TT_PUDDLE_SMOOTHNESS, puddle);
    metallic = lerp(metallic, 0.0h, puddle);
    occlusion = lerp(occlusion, 1.0h, puddle * 0.5h);
}

#endif
