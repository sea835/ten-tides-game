// Mặt ướt khi mưa (B-VIS-4): độ ướt toàn cục, vũng nước ở chỗ phẳng và gợn tròn của hạt mưa rơi.
// _TT_Wetness (0–1, ướt nhanh khô chậm) và _TT_Rain (cường độ mưa) do AtmosphereController đặt.
#ifndef TENTIDES_WET_INCLUDED
#define TENTIDES_WET_INCLUDED

float _TT_Wetness;
float _TT_Rain;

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

// Mặt nạ vũng nước 0–1: chỉ ở mặt gần nằm ngang, theo vệt nhiễu lớn; vũng lớn dần khi càng ướt.
float TT_PuddleMask(float3 positionWS, float3 normalWS, float wet)
{
    float flat = smoothstep(0.90, 0.985, normalWS.y);
    float n = TT_WetNoise(positionWS.xz * 0.11) * 0.65 + TT_WetNoise(positionWS.xz * 0.37 + 7.3) * 0.35;
    float threshold = lerp(0.82, 0.52, saturate((wet - 0.35) / 0.65));
    return flat * smoothstep(threshold, threshold + 0.08, n) * saturate((wet - 0.35) * 3.0);
}

// Gợn tròn của hạt mưa: trả về độ dốc (xz) để cộng vào pháp tuyến. Mỗi ô 0,55 m một giọt, pha ngẫu nhiên,
// vòng lan ra rồi tắt; 2 lớp lệch ô để không lộ lưới.
float2 TT_RainRippleLayer(float2 p, float t, float rate)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    float h = TT_WetHash21(cell);
    float2 c = float2(TT_WetHash21(cell + 17.1), TT_WetHash21(cell + 31.7)) * 0.5 + 0.25;
    float phase = frac(t * rate + h);
    float2 d = f - c;
    float r = length(d);
    float ring = r - phase * 0.45;
    float wave = sin(clamp(ring * 60.0, -3.14159, 3.14159)) * (1.0 - phase) * (1.0 - phase);
    wave *= step(abs(ring), 0.06);
    return (r > 1e-4 ? d / r : 0.0) * wave;
}

float2 TT_RainRipples(float2 positionXZ, float time, float rain)
{
    if (rain < 0.01) return 0.0;
    float2 p = positionXZ / 0.55;
    float2 g = TT_RainRippleLayer(p, time, 1.1) + TT_RainRippleLayer(p * 1.3 + 5.31, time, 0.9);
    return g * 0.55 * saturate(rain * 1.4);
}

#endif
