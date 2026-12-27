// Hàm dùng chung cho mặt nước (TenTidesRiverWater) và pass trong nước (TenTidesUnderwater). Biến toàn cục do
// Scripts/Water/WaterSurface đặt; không có bản đồ nước thì _TT_WaterWave.w = 0 và mọi thứ phẳng như cũ.
// Sóng và biên độ khớp Core/Water/WaterMath (test ở CoreTests~).
#ifndef TENTIDES_WATER_SURFACE_INCLUDED
#define TENTIDES_WATER_SURFACE_INCLUDED

float4 _TT_WaterWave;      // x = gió 0–1, y = thời gian (s), z = mực nước, w = bật
float4 _TT_WaterWind;      // xy = hướng gió
float4 _TT_WaterDepthRect; // gốc xz, 1/kích thước
float4 _TT_RippleRect;     // gốc xz, 1/kích thước, w = bật
float4 _TT_WaterAmbient;   // rgb = nền trời tuyến tính
TEXTURE2D(_TT_WaterDepth); // r = độ sâu (m, âm = trên cạn), g = độ thoáng
TEXTURE2D(_TT_Ripple);     // r = độ cao gợn (m)
SAMPLER(sampler_linear_clamp);

float2 TT_WaterInfo(float2 xz)
{
    if (_TT_WaterWave.w < 0.5) return float2(100.0, 0.0);
    return SAMPLE_TEXTURE2D_LOD(_TT_WaterDepth, sampler_linear_clamp, (xz - _TT_WaterDepthRect.xy) * _TT_WaterDepthRect.zw, 0).rg;
}

float TT_WaveAmp(float2 info)
{
    float w = _TT_WaterWave.x;
    return lerp(lerp(0.02, 0.08, w), lerp(0.05, 0.20, w), info.g) * smoothstep(0.1, 1.2, info.r) * step(0.5, _TT_WaterWave.w);
}

void TT_Wave(float2 xz, float turn, float len, float weight, inout float h, inout float2 slope)
{
    float s, c;
    sincos(turn, s, c);
    float2 d = float2(_TT_WaterWind.x * c - _TT_WaterWind.y * s, _TT_WaterWind.x * s + _TT_WaterWind.y * c);
    float k = 6.2831853 / len;
    float ph = dot(xz, d) * k - _TT_WaterWave.y * sqrt(9.81 * k);
    h += weight * sin(ph);
    slope += weight * k * cos(ph) * d;
}

// x = độ cao sóng (m), yz = độ dốc.
float3 TT_Waves(float2 xz, float amp)
{
    float h = 0.0;
    float2 s = 0.0;
    TT_Wave(xz, 0.0, 6.5, 0.5, h, s);
    TT_Wave(xz, 0.7, 3.7, 0.3, h, s);
    TT_Wave(xz, -1.1, 2.4, 0.2, h, s);
    return float3(h, s) * amp;
}

float TT_RippleHeight(float2 xz)
{
    if (_TT_RippleRect.w < 0.5) return 0.0;
    float2 uv = (xz - _TT_RippleRect.xy) * _TT_RippleRect.z;
    float2 edge = saturate((0.5 - abs(uv - 0.5)) * 10.0);
    return clamp(SAMPLE_TEXTURE2D_LOD(_TT_Ripple, sampler_linear_clamp, uv, 0).r, -0.3, 0.3) * edge.x * edge.y;
}

float2 TT_RippleSlope(float2 xz)
{
    const float e = 0.19;
    return float2(TT_RippleHeight(xz + float2(e, 0)) - TT_RippleHeight(xz - float2(e, 0)),
                  TT_RippleHeight(xz + float2(0, e)) - TT_RippleHeight(xz - float2(0, e))) / (2.0 * e);
}

// Nước là một khối: tắt dần theo quãng nhìn (extinction) và theo độ sâu (ánh trời chiếu xuống), mỗi kênh một khác.
// Sông phù sa: lam mất trước, rồi đỏ → ô liu; sâu ngả nâu. Biển: đỏ mất trước.
float3 TT_WaterExtinction(float openness) { return lerp(float3(0.55, 0.42, 0.62), float3(0.27, 0.11, 0.09), openness); }
float3 TT_WaterDownK(float openness) { return lerp(float3(0.36, 0.30, 0.50), float3(0.35, 0.08, 0.06), openness); }

float3 TT_WaterAlbedo(float openness, float depth)
{
    float3 river = lerp(float3(0.068, 0.074, 0.040), float3(0.042, 0.038, 0.021), saturate(depth / 2.5));
    return lerp(river, float3(0.012, 0.070, 0.085), openness);
}

// Tích phân tán xạ dọc tia: từ độ sâu d0, hướng dirY, dài len (đã gồm phần 1 − truyền qua). Nhìn lên sáng, nhìn xuống tối.
float3 TT_WaterInscatter(float openness, float dirY, float d0, float len, float3 light)
{
    float3 sigma = TT_WaterExtinction(openness);
    float3 kd = TT_WaterDownK(openness);
    float3 denom = max(sigma - kd * dirY, 0.08);
    float3 amount = sigma * exp(-kd * d0) * (1.0 - exp(-denom * len)) / denom;
    float mid = d0 - dirY * min(len, 4.0) * 0.5;
    float phase = lerp(0.6, 1.5, smoothstep(-0.6, 0.9, dirY));
    return TT_WaterAlbedo(openness, mid) * light * amount * phase;
}

// Đáp ứng dốc: ban ngày giữ nguyên, đêm gần đen (khớp WaterMath.LightIn).
float3 TT_WaterLightIn(float3 sunColor, float sunY)
{
    float3 l = _TT_WaterAmbient.rgb + sunColor * saturate(sunY) * 0.55;
    return l * saturate(dot(l, float3(0.2126, 0.7152, 0.0722)) / 0.8);
}

// Nắng đủ mạnh mới có tia xiên và vân nắng (trăng thì không).
float TT_WaterDay(float3 sunColor, float sunY)
{
    return smoothstep(0.35, 1.0, dot(sunColor, float3(0.2126, 0.7152, 0.0722))) * saturate(sunY * 2.0);
}

float TT_CellF1(float2 p, float t)
{
    float2 i = floor(p - 0.5);
    float best = 8.0;
    [unroll] for (int k = 0; k < 4; k++)
    {
        float2 c = i + float2(k & 1, k >> 1);
        float2 h2 = float2(TT_WaterHash(c), TT_WaterHash(c + 19.7));
        float2 d = p - (c + 0.5 + 0.35 * sin(t + 6.2831853 * h2));
        best = min(best, dot(d, d));
    }
    return sqrt(best);
}

// Vân nắng trên đáy/người: hai lớp ô (~0,65 m và 0,45 m) trôi khác nhau, lấy min → gân sáng mềm. p = điểm chiếu theo tia nắng.
float TT_Caustic(float2 p, float depth)
{
    float t = _TT_WaterWave.y;
    float a = TT_CellF1(p / 0.65 + float2(0.11, 0.05) * t, t * 1.3);
    float b = TT_CellF1(float2(p.x * 0.8 - p.y * 0.6, p.x * 0.6 + p.y * 0.8) / 0.45 - float2(0.07, 0.13) * t + 3.1, -t * 1.7);
    float c = smoothstep(0.3, 0.75, min(a, b));
    return c * c * smoothstep(0.02, 0.25, depth) * (1.0 - smoothstep(1.2, 3.5, depth));
}

#endif
