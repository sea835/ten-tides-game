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
// Wave L (vis-water-grass): mặt nạ thêm trường "trũng" 21 m, ô chính 8 m giảm còn 30 % (một ô không ngập kín đoạn
// đường), phủ ≈ 22 % mặt phẳng khi đầy (mảng 20 m phân vị 90 ≈ 34 %), mép mềm 0,12, nhám tăng dần ra mép; ngoài vũng lớp
// nước mỏng chỉ bóng nhẹ (độ bóng ≤ 0,5);
// mái che lấy mẫu song tuyến + rung mép (không còn đường thẳng 1 m sát tường); phản chiếu trời bị chặn theo ánh sáng
// nền SH của giờ hiện tại (TT_SkyReflection: đêm không còn gương xanh dù probe trễ hay chưa render).
// Tệp này cần Lighting.hlsl của URP được include TRƯỚC (SampleSH, GlossyEnvironmentReflection).
#ifndef TENTIDES_WET_INCLUDED
#define TENTIDES_WET_INCLUDED

float _TT_Wetness;
float _TT_Rain;
float _TT_Puddle;
float _TT_RippleRain;
float4 _TT_TerrainRect;
float4 _TT_TerrainPuddle;
float4 _TT_RainOccRect;
float4 _TT_RainOccTexel; // (số ô x, số ô z, 1/x, 1/z) của lưới mái che; RainOcclusion đặt.
TEXTURE2D(_TT_RainOcclusion);
SAMPLER(sampler_TT_RainOcclusion);

// Hằng số khớp PuddleMath (C#): test PuddleShaderTests đọc tệp này để so.
#define TT_PUDDLE_NORMAL_MIN 0.92
#define TT_PUDDLE_NORMAL_FULL 0.975
#define TT_PUDDLE_CELL 8.0
#define TT_PUDDLE_DETAIL 2.9
#define TT_PUDDLE_THRESHOLD_LOW 0.78
#define TT_PUDDLE_THRESHOLD_FULL 0.59
#define TT_PUDDLE_EDGE 0.12
#define TT_PUDDLE_SMOOTHNESS 0.95
#define TT_PUDDLE_DARKEN 0.45
#define TT_PUDDLE_BASIN 21.0
#define TT_PUDDLE_BASIN_WEIGHT 0.15
#define TT_PUDDLE_MAIN_WEIGHT 0.3
#define TT_PUDDLE_RIM 0.05
#define TT_WET_SMOOTH_MAX 0.5
// Đất/lớp phủ ướt (khớp WetnessMath: DarkenBase/DarkenPorous/WetSmoothness).
#define TT_WET_DARKEN_BASE 0.24
#define TT_WET_DARKEN_POROUS 0.08
#define TT_WET_SMOOTHNESS 0.50
#define TT_WET_OCCLUSION 0.20
#define TT_SKY_BOUND 1.6
#define TT_OCC_JITTER 0.45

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

// Nhiễu vũng theo toạ độ thế giới: lưới xoay 31° (không thẳng trục đường/hộp), ô chính 8 m (30 %) + chi tiết 2,9 m (70 %).
float TT_PuddleNoise(float2 xz)
{
    float2 p = float2(xz.x * 0.857 - xz.y * 0.515, xz.x * 0.515 + xz.y * 0.857);
    // Ô chính chỉ 30 % (trước 70 %): một ô 8 m không phủ kín cả đoạn đường; chi tiết 2,9 m xé vũng thành mảng.
    float n = TT_WetNoise(p / TT_PUDDLE_CELL) * TT_PUDDLE_MAIN_WEIGHT + TT_WetNoise(p / TT_PUDDLE_DETAIL + 7.3) * (1.0 - TT_PUDDLE_MAIN_WEIGHT);
    // Trường "trũng" tần số thấp: vũng gom về vệt lớn thay vì rải đều khắp mặt đường.
    float basin = TT_WetNoise(p / TT_PUDDLE_BASIN + float2(19.1, -4.7));
    return n * (1.0 - TT_PUDDLE_BASIN_WEIGHT) + basin * TT_PUDDLE_BASIN_WEIGHT;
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
    rim = flat * smoothstep(th - TT_PUDDLE_RIM, th, n) * grow;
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
float TT_RainExposedCell(float2 uv, float y)
{
    if (any(uv < 0.0) || any(uv > 1.0)) return 1.0;
    float top = SAMPLE_TEXTURE2D_LOD(_TT_RainOcclusion, sampler_TT_RainOcclusion, uv, 0).r;
    return y >= top - 0.15 ? 1.0 : 0.0;
}

// Bản mượt (wave L): toạ độ rung ±0,45 ô theo nhiễu (mép không thẳng theo lưới), rồi trộn song tuyến kết quả hứng/che
// của 4 ô quanh điểm (so độ cao từng ô trước khi trộn, nên mép mái không loang độ cao). 0–1. Khớp RainOcclusion.ExposedSoft.
float TT_RainExposed(float3 positionWS)
{
    if (_TT_RainOccRect.z <= 0.0) return 1.0;
    float2 cells = _TT_RainOccTexel.x > 0.0 ? _TT_RainOccTexel.xy : 1.0 / _TT_RainOccRect.zw;
    float2 g = (positionWS.xz - _TT_RainOccRect.xy) * _TT_RainOccRect.zw * cells;
    g += (float2(TT_WetNoise(positionWS.xz * 0.9 + 3.1), TT_WetNoise(positionWS.xz * 0.9 - 8.7)) - 0.5) * (2.0 * TT_OCC_JITTER);
    float2 b = floor(g - 0.5);
    float2 f = g - 0.5 - b;
    float2 inv = 1.0 / cells;
    float e00 = TT_RainExposedCell((b + float2(0.5, 0.5)) * inv, positionWS.y);
    float e10 = TT_RainExposedCell((b + float2(1.5, 0.5)) * inv, positionWS.y);
    float e01 = TT_RainExposedCell((b + float2(0.5, 1.5)) * inv, positionWS.y);
    float e11 = TT_RainExposedCell((b + float2(1.5, 1.5)) * inv, positionWS.y);
    float e = lerp(lerp(e00, e10, f.x), lerp(e01, e11, f.x), f.y);
    return smoothstep(0.15, 0.85, e);
}

// Hệ số chặn phản chiếu môi trường (0–1): độ sáng probe theo hướng R không vượt TT_SKY_BOUND lần ánh sáng nền SH theo
// cùng hướng (SH do AtmosphereProbe dựng theo giờ/thời tiết mỗi lần cập nhật). Probe đúng giờ thì gần như luôn 1; probe
// trễ (ảnh ngày khi đã đêm) hoặc skybox mặc định thì bị kéo về mức trời thật. Khớp PuddleMath.SkyBoundScale.
half TT_SkyBoundScale(half3 probe, float3 R)
{
    half3 sh = max(SampleSH(half3(R)), half3(0.0h, 0.0h, 0.0h));
    float ls = dot(float3(sh), float3(0.2126, 0.7152, 0.0722)) + 0.002;
    float lp = dot(float3(probe), float3(0.2126, 0.7152, 0.0722));
    return (half)min(1.0, TT_SKY_BOUND * ls / max(lp, 1e-4));
}

// Phản chiếu trời đã chặn theo SH (dùng cho nước sông, biển, vũng).
half3 TT_SkyReflection(float3 R, half perceptualRoughness)
{
    half3 probe = GlossyEnvironmentReflection(half3(R), perceptualRoughness, half(1.0));
    return probe * TT_SkyBoundScale(probe, R);
}

// Áp vũng lên dữ liệu bề mặt PBR khi đang có vũng (_TT_Puddle > 0):
// 1) ngoài vũng: lớp nước mỏng chỉ bóng nhẹ (độ bóng ≤ TT_WET_SMOOTH_MAX, chặn lớp ướt 0,80 của địa hình);
// 2) trong vũng: tối màu (đất chìm dưới nước), bóng tăng dần từ mép vào lòng (mép nhám), pháp tuyến phẳng dần + gợn;
// 3) phản chiếu môi trường của mặt ướt bị chặn theo SH (qua occlusion gián tiếp, TT_SkyBoundScale).
void TT_ApplyPuddle(float3 positionWS, inout float3 normalWS, inout half3 albedo, inout half smoothness,
                    inout half metallic, inout half occlusion, float accept)
{
    if (_TT_Wetness > 0.001) smoothness = min(smoothness, (half)TT_WET_SMOOTH_MAX);
    float fill = _TT_Puddle * accept;
    half puddle = 0.0h;
    if (fill > 0.001)
    {
        fill *= TT_RainExposed(positionWS);
        float rim;
        puddle = (half)TT_PuddleMask(positionWS, normalWS, fill, rim);
        // Vành ẩm: chỉ tối thêm một chút ngay quanh vũng.
        albedo *= 1.0h - 0.08h * (half)rim;
        if (puddle > 0.001h)
        {
            float2 rip = TT_RainRipples(positionWS.xz, _Time.y, _TT_RippleRain);
            float3 flatN = normalize(float3(rip.x, 1.0, rip.y));
            // Mép vũng nước mỏng: vẫn thấy gồ ghề của mặt đường; lòng vũng phẳng như gương.
            half core = smoothstep(0.15h, 0.9h, puddle);
            normalWS = normalize(lerp(normalWS, flatN, core));
            albedo *= 1.0h - (half)TT_PUDDLE_DARKEN * puddle;
            smoothness = lerp(smoothness, (half)TT_PUDDLE_SMOOTHNESS, core);
            metallic = lerp(metallic, 0.0h, puddle);
        }
    }
    // Chặn phản chiếu trời theo SH (đêm: tối, không xanh). Chỉ ảnh hưởng ánh sáng gián tiếp.
    float3 V = normalize(_WorldSpaceCameraPos - positionWS);
    float3 R = reflect(-V, normalWS);
    R.y = max(R.y, 0.02);
    half3 probe = GlossyEnvironmentReflection(half3(R), 1.0h - smoothness, half(1.0));
    occlusion *= TT_SkyBoundScale(probe, R);
}

#endif
