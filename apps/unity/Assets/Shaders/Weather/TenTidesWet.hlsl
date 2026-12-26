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
float4 _TT_GroundRect; // (gốc xz, 1/kích thước xz; z <= 0 = chưa có bản đồ độ cao đất)
TEXTURE2D(_TT_GroundHeight);
SAMPLER(sampler_TT_GroundHeight);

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

// ---------------------------------------------------------------------------- phong hoá công trình theo toạ độ thế giới

float TT_SampleGroundY(float2 xz)
{
    if (_TT_GroundRect.z <= 0.0) return 0.0;
    float2 uv = saturate((xz - _TT_GroundRect.xy) * _TT_GroundRect.zw);
    return SAMPLE_TEXTURE2D_LOD(_TT_GroundHeight, sampler_TT_GroundHeight, uv, 0).r;
}

float TT_BldgFbm2(float2 p)
{
    return TT_WetNoise(p) * 0.65 + TT_WetNoise(p * 2.13 + float2(13.7, -5.9)) * 0.35;
}

// Nhiễu 3D rẻ từ hai mặt chiếu lệch góc để tường xoay góc bất kỳ không bị kéo vệt.
float TT_BldgNoise3D(float3 p)
{
    float a = TT_WetNoise(float2(p.x + p.z * 0.57, p.y * 0.91 - p.x * 0.23));
    float b = TT_WetNoise(float2(p.z - p.x * 0.43, p.y * 0.83 + p.z * 0.31) + 19.4);
    return 0.5 * (a + b);
}

// Mở rộng tương phản cho nhiễu đã cộng trung bình nhiều tầng để không bị co cụm quanh 0,5.
float TT_BldgContrast(float n, float gain)
{
    return saturate((n - 0.5) * gain + 0.5);
}

// ---- dữ liệu theo đỉnh của khối hộp (TenTidesBoxPass.hlsl gán; 0 = mesh không có).
static float4 TT_gEdge = float4(0.0, 0.0, 0.0, 0.0);  // (u, v) mét từ góc mặt hộp, (rộng, cao) của mặt
static float4 TT_gMeta = float4(0.0, 0.0, 0.0, 0.0);  // loại chất liệu, hạt giống theo khối, uv vân
static float3 TT_gGeoN = float3(0.0, 0.0, 0.0);       // pháp tuyến hình học (không normal map)

// Khớp MapLoader.WeatherKind.
#define TT_KIND_BRICK 1.0
#define TT_KIND_CONCRETE 2.0
#define TT_KIND_PLASTER 3.0
#define TT_KIND_WOOD 4.0
#define TT_KIND_STONE 5.0
#define TT_KIND_ROOF 6.0
#define TT_KIND_METAL 7.0
#define TT_KIND_SANDBAG 8.0
#define TT_PAINTED_METALLIC_MAX 0.15

float2 TT_Hash22(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

// F2 − F1 của Voronoi: ~0 trên biên ô → đường nứt gãy khúc.
float TT_CellEdge(float2 p)
{
    float2 ip = floor(p);
    float2 fp = frac(p);
    float d1 = 8.0;
    float d2 = 8.0;
    for (int j = -1; j <= 1; j++)
    {
        for (int i = -1; i <= 1; i++)
        {
            float2 g = float2(i, j);
            float2 r = g + TT_Hash22(ip + g) - fp;
            float d = dot(r, r);
            if (d < d1) { d2 = d1; d1 = d; }
            else if (d < d2) d2 = d;
        }
    }
    return sqrt(d2) - sqrt(d1);
}

// Màu gạch (tuyến tính) lộ ra dưới lớp vữa bong: hàng 7,5 cm, viên 22 cm so le, mạch vữa xám.
half3 TT_ExposedBrick(float2 p)
{
    float row = floor(p.y / 0.075);
    float x = p.x / 0.22 + 0.5 * (row - 2.0 * floor(row * 0.5));
    float h = TT_WetHash21(float2(floor(x), row));
    float mortar = max(1.0 - step(0.07, frac(x)), 1.0 - step(0.16, frac(p.y / 0.075)));
    half3 brick = lerp(half3(0.17h, 0.058h, 0.040h), half3(0.36h, 0.145h, 0.085h), (half)h);
    return lerp(brick, half3(0.30h, 0.27h, 0.22h), (half)mortar);
}

// Phong hoá nhà cửa (trời khô lẫn mưa), đặc trưng ở tần số thấp/vừa để không bị vân ảnh che:
// loang mảng, chi tiết theo chất liệu (gạch lệch màu từng viên, gỗ bạc theo thớ, vữa nứt + bong lộ gạch, đá địa y),
// ố chân tường (ẩm, bùn bắn, rêu), vệt nước chảy từ mép mái/bệ cửa, sờn sáng cạnh + góc hộp, mái bạc màu.
void TT_ApplyBuildingWeathering(
    float3 positionWS,
    float3 normalWS,
    inout half3 albedo,
    inout half smoothness,
    inout half occlusion,
    half dirtStrength,
    half dirtHeight,
    half streakStrength,
    half mossStrength,
    half macroStrength,
    half edgeWear,
    half roofWeather)
{
    float kind = floor(TT_gMeta.x + 0.5);
    float seed = TT_gMeta.y;
    float3 geoN = dot(TT_gGeoN, TT_gGeoN) > 0.5 ? TT_gGeoN : normalWS;
    bool hasEdge = TT_gEdge.z > 0.05 && TT_gEdge.w > 0.05;
    bool isMetal = abs(kind - TT_KIND_METAL) < 0.5;

    float wallMask = smoothstep(0.78, 0.22, abs(geoN.y));
    float horiz = positionWS.x * geoN.z - positionWS.z * geoN.x;
    float wallId = round((positionWS.x * geoN.x + positionWS.z * geoN.z) * 0.25) * 3.17;
    float hAboveGround = positionWS.y - TT_SampleGroundY(positionWS.xz);
    // Toạ độ phẳng theo mặt (mét): tường (dọc tường, cao), mặt ngang (xz).
    float2 planar = wallMask > 0.5 ? float2(horiz, positionWS.y) : positionWS.xz;
    float viewDist = length(_WorldSpaceCameraPos - positionWS);
    float nearFade = 1.0 - smoothstep(30.0, 70.0, viewDist);
    float notCeiling = step(-0.5, geoN.y);

    // 1) Loang màu mảng 3–6 m: sáng ±22 % tuyến tính, sắc ấm/lạnh.
    if (macroStrength > 0.001h)
    {
        float mA = TT_BldgNoise3D(positionWS / 5.7);
        float mB = TT_BldgNoise3D(positionWS / 3.1 + float3(7.1, -3.4, 11.2));
        float macroSigned = clamp(((mA * 0.65 + mB * 0.35) - 0.5) * 2.7, -1.0, 1.0);
        float macroHue = clamp((mB - 0.5) * 2.4, -1.0, 1.0);
        half mStr = saturate(macroStrength);
        half bright = 1.0h + (half)macroSigned * 0.22h * mStr;
        half3 hueShift = half3(1.0h + (half)macroHue * 0.045h * mStr, 1.0h, 1.0h - (half)macroHue * 0.045h * mStr);
        albedo *= bright * hueShift;
        smoothness *= 1.0h - max(-(half)macroSigned, 0.0h) * 0.15h * mStr;
    }

    // 2) Chi tiết riêng theo chất liệu.
    half decay = saturate((dirtStrength + streakStrength) * 0.5h);
    if (abs(kind - TT_KIND_BRICK) < 0.5)
    {
        // Gạch lệch màu từng viên: lưới khớp vân red_brick (20 hàng × 6 viên mỗi 2 m, mạch so le).
        float row = floor(TT_gMeta.w * 20.0 + 0.02);
        float odd = row - 2.0 * floor(row * 0.5);
        float col = floor((TT_gMeta.z - (odd > 0.5 ? 0.189 : 0.661)) * 6.0);
        float2 h = TT_Hash22(float2(col, row));
        half tone = (half)(0.78 + 0.46 * h.x);
        half3 hue = lerp(half3(0.86h, 0.90h, 0.96h), half3(1.14h, 1.02h, 0.90h), (half)h.y);
        half burnt = (half)step(0.90, h.x * 0.5 + TT_WetHash21(float2(row, col)) * 0.5);
        albedo *= lerp(tone * hue, half3(0.50h, 0.46h, 0.50h), burnt);
    }
    else if (abs(kind - TT_KIND_WOOD) < 0.5)
    {
        // Gỗ bạc màu theo thớ (thớ chạy dọc v của vân): sợi xám bạc dài, khe nứt sẫm; chân tường giữ nâu ẩm.
        float2 grain = TT_gMeta.zw * 2.0;
        float fibre = TT_WetNoise(float2(grain.x * 17.0, grain.y * 0.9)) * 0.55 + TT_WetNoise(float2(grain.x * 6.0 + 9.1, grain.y * 0.45)) * 0.45;
        float flake = TT_BldgFbm2(planar * 0.7 + seed * 31.0);
        float sun = smoothstep(0.25, 1.4, hAboveGround);
        half silver = (half)(smoothstep(0.40, 0.72, fibre) * smoothstep(0.30, 0.68, flake) * sun);
        half luma = dot(albedo, half3(0.2126h, 0.7152h, 0.0722h));
        albedo = lerp(albedo, half3(1.0h, 1.0h, 0.96h) * (luma * 1.7h + 0.075h), silver * 0.85h);
        half split = (half)(1.0 - smoothstep(0.20, 0.34, fibre)) * (half)nearFade;
        albedo *= 1.0h - 0.40h * split;
        smoothness *= 1.0h - 0.5h * silver;
    }
    else if (abs(kind - TT_KIND_PLASTER) < 0.5)
    {
        // Vữa trát: loang ố vàng/xám, hạt trát, mảng bong lộ gạch, vết nứt chân chim.
        float blot = TT_BldgFbm2(planar * 0.55 + seed * 17.0);
        half stain = (half)(smoothstep(0.48, 0.72, blot) * notCeiling);
        albedo = lerp(albedo, albedo * half3(0.80h, 0.70h, 0.52h), stain * 0.75h * decay);
        float trowel = TT_WetNoise(planar * 9.0) * 0.6 + TT_WetNoise(planar * 23.0) * 0.4;
        albedo *= 1.0h + (half)((trowel - 0.5) * 0.22 * nearFade);

        float low = 1.0 - smoothstep(0.1, 1.5, hAboveGround);
        float corner = 0.0;
        if (hasEdge)
        {
            float2 d = min(TT_gEdge.xy, TT_gEdge.zw - TT_gEdge.xy);
            corner = 1.0 - smoothstep(0.0, 0.8, length(d));
        }
        float spallN = TT_BldgFbm2(planar * 0.8 + seed * 53.0 + 2.7) * 0.82 + TT_WetNoise(planar * 4.3) * 0.18;
        float jag = (TT_WetNoise(planar * 11.0 + 1.9) - 0.5) * 0.09 + (TT_WetNoise(planar * 29.0) - 0.5) * 0.05;
        float spallV = spallN + 0.14 * low + 0.12 * corner + jag;
        half spall = (half)(smoothstep(0.722, 0.732, spallV) * wallMask);
        half lip = (half)(smoothstep(0.697, 0.722, spallV) * wallMask) * (1.0h - spall);

        float2 warp = float2(TT_WetNoise(planar * 3.1), TT_WetNoise(planar * 3.1 + 8.3)) - 0.5;
        float edge = TT_CellEdge(planar / 0.85 + warp * 0.45 + seed * 7.0);
        float region = smoothstep(0.46, 0.60, TT_WetNoise(planar * 0.6 + seed * 29.0));
        half crack = (half)((1.0 - smoothstep(0.004, 0.018, edge)) * region * nearFade * notCeiling);
        albedo *= 1.0h - 0.38h * crack * saturate(edgeWear * 1.3h);
        occlusion *= 1.0h - 0.3h * crack;

        albedo *= 1.0h + 0.22h * lip;
        albedo = lerp(albedo, TT_ExposedBrick(planar), spall);
        occlusion *= 1.0h - 0.20h * spall;
        smoothness *= 1.0h - 0.6h * spall;
    }
    else if (abs(kind - TT_KIND_STONE) < 0.5 || abs(kind - TT_KIND_CONCRETE) < 0.5)
    {
        bool stone = abs(kind - TT_KIND_STONE) < 0.5;
        // Địa y/ố loang (đá) hoặc ố nước đọng (bê tông) thành đốm rõ, viền lởm chởm.
        float n = TT_BldgFbm2(planar * (stone ? 1.1 : 0.35) + seed * 41.0) * 0.85 + TT_WetNoise(planar * 5.0) * 0.15;
        half spot = (half)(smoothstep(stone ? 0.62 : 0.50, stone ? 0.70 : 0.80, n) * notCeiling) * decay;
        half3 spotCol = stone ? albedo * half3(1.20h, 1.30h, 0.98h) + half3(0.045h, 0.052h, 0.020h) : albedo * half3(0.80h, 0.79h, 0.75h);
        albedo = lerp(albedo, spotCol, spot * 0.8h);
        // Muối trắng kết ở chân tường ẩm.
        float salt = (1.0 - smoothstep(0.10, 0.45, abs(hAboveGround - 0.65))) * smoothstep(0.50, 0.85, TT_WetNoise(planar * 0.9 + 6.0)) * wallMask;
        albedo = lerp(albedo, albedo * 1.35h + half3(0.07h, 0.07h, 0.065h), (half)salt * 0.6h * decay);
        if (!stone)
        {
            float edge = TT_CellEdge(planar / 1.7 + float2(TT_WetNoise(planar * 2.0), TT_WetNoise(planar * 2.0 + 4.0)) * 0.3);
            float region = smoothstep(0.52, 0.66, TT_WetNoise(planar * 0.4 + seed * 19.0));
            albedo *= 1.0h - 0.35h * (half)((1.0 - smoothstep(0.003, 0.012, edge)) * region * nearFade * notCeiling);
        }
    }

    if (abs(kind - TT_KIND_SANDBAG) < 0.5)
    {
        // Bao cát: mỗi bao một sắc (cũ/mới, ngả ô-liu hay đất), vân bố dệt, nếp vải, bụng bao tối.
        float2 h = TT_Hash22(float2(seed * 97.0, 3.1));
        albedo *= (half)(0.78 + 0.36 * h.x) * lerp(half3(0.90h, 0.98h, 0.92h), half3(1.08h, 0.99h, 0.90h), (half)h.y);
        float2 cloth = TT_gMeta.zw + (float2(TT_WetNoise(TT_gMeta.zw * 14.0 + seed * 9.0), TT_WetNoise(TT_gMeta.zw * 14.0 + 5.0)) - 0.5) * 0.012;
        float2 yarn = abs(frac(cloth / 0.016) - 0.5) * 2.0;
        float weaveFade = 1.0 - smoothstep(5.0, 11.0, viewDist);
        albedo *= 1.0h + (half)((yarn.x - yarn.y) * 0.22 * weaveFade);
        float crease = TT_WetNoise(TT_gMeta.zw * float2(9.0, 26.0) + seed * 41.0);
        albedo *= 1.0h + (half)((crease - 0.5) * 0.28 * nearFade);
        half under = (half)smoothstep(-0.7, 0.35, geoN.y);
        albedo *= 0.72h + 0.28h * under;
        occlusion *= 0.75h + 0.25h * under;
        smoothness *= 0.3h;
    }

    // 3) Ố chân tường: ẩm sẫm (mép trên lượn sóng), bùn bắn lốm đốm cao dần thưa.
    if (dirtStrength > 0.001h && wallMask > 0.001)
    {
        float wave = TT_WetNoise(float2(horiz * 0.35, seed * 9.0)) * 0.75 + TT_WetNoise(float2(horiz * 1.3, 2.0)) * 0.25;
        float dampTop = (float)dirtHeight * (0.20 + 0.75 * wave);
        float h = max(hAboveGround, 0.0);
        half damp = (half)((1.0 - smoothstep(dampTop - 0.25, dampTop + 0.20, h)) * wallMask) * saturate(dirtStrength);
        albedo = lerp(albedo, albedo * half3(0.50h, 0.44h, 0.36h) + half3(0.010h, 0.008h, 0.005h), damp * 0.68h);
        float speck = smoothstep(0.60, 0.78, TT_WetNoise(float2(horiz, positionWS.y) * 16.0) * 0.65 + TT_WetNoise(float2(horiz, positionWS.y) * 1.3 + 3.0) * 0.35);
        half splash = (half)(speck * (1.0 - smoothstep(0.1, (float)dirtHeight * 1.2, h)) * wallMask) * saturate(dirtStrength);
        albedo = lerp(albedo, half3(0.085h, 0.055h, 0.030h), splash * 0.45h);
        smoothness *= 1.0h - 0.45h * max(damp, splash);
        occlusion *= 1.0h - 0.25h * damp;
    }

    // 4) Vệt nước (tôn: gỉ cam) chảy từ mép trên của mảng: cột rộng hẹp, dài ngắn khác nhau, mép bên lượn và rỗ, nhạt dần
    // xuống dưới. Mọi ngưỡng đều qua smoothstep rộng + nhiễu theo cả hai trục để không có cạnh thẳng.
    if (streakStrength > 0.001h && wallMask > 0.001 && hasEdge && TT_gEdge.w > 1.0)
    {
        float along = TT_gEdge.x + seed * 37.0;
        float y = positionWS.y;
        float fromTop = TT_gEdge.w - TT_gEdge.y;
        float wob = along + (TT_WetNoise(float2(along * 2.3, y * 1.6)) - 0.5) * 0.22 + (TT_WetNoise(float2(along * 9.0, y * 7.0)) - 0.5) * 0.07;
        float len = min(lerp(0.3, 2.6, TT_WetNoise(float2(wob * 2.9, 5.3))), TT_gEdge.w * 0.85);
        float t = saturate(fromTop / len);
        float column = TT_WetNoise(float2(wob * 3.3, 1.7)) * 0.65 + TT_WetNoise(float2(wob * 9.7, 8.2)) * 0.35;
        // Ngưỡng tăng theo độ sâu: vệt thon dần rồi tắt.
        float drip = smoothstep(0.43 + 0.16 * t, 0.68 + 0.10 * t, column) * (1.0 - t * t);
        // Ố đứt quãng ngay dưới mép mái.
        float lip = 1.0 - smoothstep(0.0, 0.04 + 0.22 * TT_WetNoise(float2(wob * 3.7, 3.0)), fromTop);
        drip = max(drip, lip * smoothstep(0.38, 0.72, TT_WetNoise(float2(wob * 1.9, 6.4))) * 0.7);
        float grain = 0.55 + 0.45 * smoothstep(0.25, 0.7, TT_WetNoise(float2(wob * 21.0, y * 2.4)) * 0.6 + TT_WetNoise(float2(wob * 6.0, y * 11.0)) * 0.4);
        half streak = (half)(drip * grain * wallMask) * saturate(streakStrength);
        // Gỉ: nâu xám bẩn, nhân theo sơn nền (cam bão hoà pha với sơn sáng ra màu hồng).
        half3 wet = isMetal ? albedo * half3(0.40h, 0.33h, 0.25h) + half3(0.028h, 0.018h, 0.008h) : albedo * half3(0.48h, 0.45h, 0.40h);
        albedo = lerp(albedo, wet, streak * 0.9h);
        smoothness *= 1.0h - 0.3h * streak;
    }

    // 5) Rêu: chân tường ẩm và mặt khuất nắng (+Z).
    if (mossStrength > 0.001h && wallMask > 0.001 && !isMetal)
    {
        float north = smoothstep(-0.10, 0.75, geoN.z);
        float foot = 1.0 - smoothstep(0.15, 0.9, max(hAboveGround, 0.0));
        float shelter = saturate(foot + north * 0.55 * (1.0 - smoothstep(0.6, 3.8, max(hAboveGround, 0.0))));
        float mRaw = TT_BldgFbm2(float2(horiz * 1.2, positionWS.y * 1.5 + wallId)) * 0.75 + TT_WetNoise(float2(horiz, positionWS.y) * 6.0) * 0.25;
        bool soft = abs(kind - TT_KIND_CONCRETE) < 0.5;
        half moss = (half)(wallMask * shelter * smoothstep(0.54, soft ? 0.82 : 0.66, mRaw)) * saturate(mossStrength * (soft ? 0.9h : 1.5h));
        albedo = lerp(albedo, half3(0.048h, 0.078h, 0.022h) + albedo * 0.18h, moss * 0.85h);
        smoothness *= 1.0h - 0.50h * moss;
    }

    // 6) Sờn mép: các miếng mẻ rời nhau, sâu nông không đều (to hơn ở góc), lộ lõi vật liệu; viền trong tối như gờ vỡ,
    // không có dải sáng liền.
    if (edgeWear > 0.001h && hasEdge)
    {
        float2 d = min(TT_gEdge.xy, TT_gEdge.zw - TT_gEdge.xy);
        float dEdge = min(d.x, d.y);
        float cornerBoost = 1.0 - smoothstep(0.05, 0.55, length(d));
        float bite = saturate((TT_BldgNoise3D(positionWS * 3.3 + seed * 23.0) - 0.54) * 4.5 + cornerBoost * 0.45);
        float jag = (TT_BldgNoise3D(positionWS * 17.0) - 0.5) * 0.07;
        float depth = bite * (0.11 + 0.12 * cornerBoost) * (abs(kind - TT_KIND_STONE) < 0.5 || abs(kind - TT_KIND_PLASTER) < 0.5 ? 1.3 : 1.0);
        depth = min(depth + jag * step(0.01, bite), 0.22 * min(TT_gEdge.z, TT_gEdge.w));  // thanh mảnh không bị sờn kín mặt
        float has = step(0.015, depth) * nearFade * saturate(edgeWear * 1.3h);
        half wear = (half)((1.0 - smoothstep(depth - 0.006, depth + 0.006, dEdge)) * has);
        half rim = (half)((1.0 - smoothstep(0.006, 0.026, abs(dEdge - depth))) * has);

        float grit = TT_WetNoise(planar * 38.0) * 0.6 + TT_WetNoise(planar * 13.0 + 7.0) * 0.4;
        half3 core = albedo * half3(0.72h, 0.66h, 0.58h);                              // bê tông/đá: ruột sẫm, cốt liệu
        if (abs(kind - TT_KIND_PLASTER) < 0.5) core = TT_ExposedBrick(planar);
        else if (abs(kind - TT_KIND_BRICK) < 0.5) core = half3(0.34h, 0.12h, 0.060h);  // ruột gạch mới vỡ
        else if (abs(kind - TT_KIND_WOOD) < 0.5) core = half3(0.36h, 0.23h, 0.11h);    // dăm gỗ mới
        else if (isMetal) core = half3(0.10h, 0.085h, 0.072h);                         // tróc sơn lộ thép gỉ xỉn
        core *= (half)(0.55 + 0.9 * grit);
        albedo = lerp(albedo, core, wear);
        albedo *= 1.0h - 0.45h * rim;
        occlusion *= 1.0h - 0.3h * max(wear * 0.5h, rim);
        smoothness *= 1.0h - 0.5h * wear;
    }

    // 7) Mái bạc màu + ố, và gỗ xám bạc ở phần phơi nắng mưa (trên cao / mặt ngửa).
    if (roofWeather > 0.001h)
    {
        half rStr = saturate(roofWeather);
        float upMask = smoothstep(0.20, 0.72, normalWS.y);
        float exposedWall = wallMask * smoothstep(0.55, 1.45, max(hAboveGround, 0.0)) * 0.65;
        float sunExpose = saturate(upMask + exposedWall * saturate((float)rStr * 1.4));
        if (sunExpose > 0.001)
        {
            float bleachRaw = TT_BldgFbm2(positionWS.xz * 0.28 + positionWS.y * 0.15 + 4.7);
            float bleachN = TT_BldgContrast(bleachRaw, 2.2);
            half bleach = saturate((half)(sunExpose * smoothstep(0.25, 0.80, bleachN)) * rStr);
            half luma = dot(albedo, half3(0.2126h, 0.7152h, 0.0722h));
            half3 bleachedCol = lerp(albedo, half3(luma, luma, luma) * half3(1.18h, 1.15h, 1.10h) + half3(0.055h, 0.052h, 0.048h), 0.72h);
            albedo = lerp(albedo, bleachedCol, bleach * 0.78h);
        }

        if (upMask > 0.001)
        {
            float roofNorth = 0.55 + 0.45 * smoothstep(-0.25, 0.55, normalWS.z);
            float stainRaw = TT_BldgFbm2(positionWS.xz * 0.75 - 3.1) * 0.65 + TT_WetNoise(positionWS.xz * 2.4) * 0.35;
            float stainN = TT_BldgContrast(stainRaw, 2.2);
            half roofStain = saturate((half)(upMask * roofNorth * smoothstep(0.40, 0.80, stainN)) * rStr);
            half3 stainCol = albedo * half3(0.45h, 0.52h, 0.36h) + half3(0.022h, 0.028h, 0.016h);
            albedo = lerp(albedo, stainCol, roofStain * 0.76h);
            smoothness *= 1.0h - 0.55h * roofStain;
        }

        float downMask = smoothstep(-0.12, -0.70, normalWS.y);
        if (downMask > 0.001)
        {
            half eaveDark = (half)downMask * rStr;
            albedo *= 1.0h - 0.42h * eaveDark;
            occlusion *= 1.0h - 0.35h * eaveDark;
        }
    }
}

#endif
