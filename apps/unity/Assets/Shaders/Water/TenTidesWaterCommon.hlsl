// Hàm dùng chung cho nước sông (TenTidesRiverWater) và biển hải chiến (TenTidesNavalWater), wave L vis-water-grass:
// nhiễu giá trị có đạo hàm (pháp tuyến chi tiết nhiều tầng, xoay từng tầng nên không lặp ô rõ), dòng chảy hai pha theo
// bản đồ dòng (flow map), specular mặt trời/trăng GGX có trần (không cháy trắng), hấp thụ theo quãng đường trong nước.
// Bản C# của phần số (hấp thụ, bọt, specular) ở Scripts/Naval/NavalOcean.cs (WaterLook) để test EditMode đo.
#ifndef TENTIDES_WATER_COMMON_INCLUDED
#define TENTIDES_WATER_COMMON_INCLUDED

// Trần specular mặt trời (đơn vị: lần màu đèn) và độ nhám GGX tối thiểu của mặt nước.
#define TT_WATER_SPEC_CAP 2.5
#define TT_WATER_ROUGH_MIN 0.06

// Màu nước sông theo độ sâu (wave M vis-wet-terrain). Thay cho bảng RiverLook đặt vào vật liệu (đó là nguồn của màu xanh lá
// bão hoà: lam hấp thụ nhanh hơn lục nên nước sâu chỉ còn lục). Bản C# của số ở Atmosphere/RiverColorMath.cs (test EditMode).
//   hấp thụ (1/m): đỏ mất nhanh nhất, lục kế, lam chậm nhất → sâu ngả lục-lam (teal), không lục thuần;
//   đục (1/m, mọi kênh): phù sa che đáy dần, nông trong (thấy cát nâu), sâu ≥ 3–4 m chỉ còn màu tán xạ;
//   tán xạ: nông nâu cát nhạt → sâu lục-lam tối. Mọi số hạng nhân ánh sáng tới nên ban đêm tối, không tự sáng.
#define TT_RIVER_ABSORB float3(0.62, 0.20, 0.14)
#define TT_RIVER_TURBIDITY 0.30
#define TT_RIVER_SCATTER_DENSITY 0.30
#define TT_RIVER_SCATTER_SHALLOW float3(0.075, 0.062, 0.040)
#define TT_RIVER_SCATTER_DEEP float3(0.006, 0.024, 0.032)
#define TT_RIVER_DEPTH_RANGE 4.0

// Thân nước: refr = màu đáy (khúc xạ), pathLen = quãng đường tia trong nước (m), depth = độ sâu thẳng đứng của đáy (m),
// lightIn = ánh sáng tới (SH + nắng/trăng). Không có số hạng tự phát sáng.
float3 TT_RiverBody(float3 refr, float pathLen, float depth, float3 lightIn, float clarity)
{
    float c = max(clarity, 0.05);
    float3 trans = exp(-(TT_RIVER_ABSORB + TT_RIVER_TURBIDITY) * pathLen / c);
    float scatter = 1.0 - exp(-pathLen * TT_RIVER_SCATTER_DENSITY / c);
    float3 scatterCol = lerp(TT_RIVER_SCATTER_SHALLOW, TT_RIVER_SCATTER_DEEP, saturate(depth / TT_RIVER_DEPTH_RANGE));
    return refr * trans + scatterCol * lightIn * scatter;
}

float TT_WaterHash(float2 p)
{
    float3 p3 = frac(float3(p.x, p.y, p.x) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Nhiễu giá trị + đạo hàm (x = giá trị 0–1, yz = d/dx, d/dy).
float3 TT_WaterNoiseD(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float2 du = 6.0 * f * (1.0 - f);
    float a = TT_WaterHash(i);
    float b = TT_WaterHash(i + float2(1.0, 0.0));
    float c = TT_WaterHash(i + float2(0.0, 1.0));
    float d = TT_WaterHash(i + float2(1.0, 1.0));
    float k1 = b - a, k2 = c - a, k4 = a - b - c + d;
    return float3(a + k1 * u.x + k2 * u.y + k4 * u.x * u.y,
                  du.x * (k1 + k4 * u.y),
                  du.y * (k2 + k4 * u.x));
}

// Độ dốc (xz) của mặt sóng chi tiết: 3 tầng, mỗi tầng xoay ~37° và co 2,03 lần, trôi theo `drift` (m). scale = bước sóng tầng đầu (m).
float2 TT_WaterDetailSlope(float2 xz, float2 drift, float scale, float amp)
{
    float2 g = 0.0;
    float2 p = (xz - drift) / scale;
    float a = amp;
    float freq = 1.0 / scale;
    const float2x2 rot = float2x2(0.80, -0.60, 0.60, 0.80);
    [unroll] for (int o = 0; o < 3; o++)
    {
        float3 n = TT_WaterNoiseD(p);
        // Đạo hàm theo p → theo mét: nhân tần số; quay ngược về hệ thế giới.
        float2 d = n.yz * freq;
        g += d * a;
        p = mul(rot, p) * 2.03 + 17.3;
        freq *= 2.03;
        a *= 0.48;
        // Hệ quay tích luỹ: đạo hàm của tầng sau đo trong hệ đã quay, xấp xỉ bỏ qua (nhiễu đẳng hướng).
    }
    return g;
}

// Dòng chảy hai pha (Vlachos 2010): trả độ dốc chi tiết khi mặt nước trôi theo vận tốc `flow` (m/s) không bị kéo giãn vô hạn.
float2 TT_WaterFlowSlope(float2 xz, float2 flow, float t, float scale, float amp)
{
    const float period = 2.2;
    float ph0 = frac(t / period);
    float ph1 = frac(t / period + 0.5);
    float w0 = 1.0 - abs(1.0 - 2.0 * ph0);
    float2 s0 = TT_WaterDetailSlope(xz + 3.7, flow * ph0 * period, scale, amp);
    float2 s1 = TT_WaterDetailSlope(xz - 5.1, flow * ph1 * period, scale, amp);
    return lerp(s1, s0, w0);
}

// Specular GGX của mặt trời/trăng trên nước, có trần TT_WATER_SPEC_CAP (lần màu đèn) để không cháy trắng.
float TT_WaterSpecular(float3 n, float3 v, float3 l, float roughness)
{
    float r = max(roughness, TT_WATER_ROUGH_MIN);
    float a2 = r * r * r * r;
    float3 h = normalize(l + v);
    float nh = saturate(dot(n, h));
    float nl = saturate(dot(n, l));
    float d = nh * nh * (a2 - 1.0) + 1.0;
    float D = a2 / (3.14159265 * d * d + 1e-5);
    float vh = saturate(dot(v, h));
    float F = 0.02 + 0.98 * pow(1.0 - vh, 5.0);
    // Visibility xấp xỉ (Kelemen): 1 / (4 · vh²).
    float spec = D * F * nl / (4.0 * vh * vh + 1e-4);
    return min(spec, TT_WATER_SPEC_CAP);
}

#endif
