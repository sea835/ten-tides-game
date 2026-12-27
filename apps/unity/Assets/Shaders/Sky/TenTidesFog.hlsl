// Sương mù hàm mũ theo độ cao + phối cảnh không khí (B-VIS-3). Biến toàn cục do AtmosphereFog.PushGlobals đặt;
// công thức khớp từng dòng với Scripts/Atmosphere/AtmosphereFog.cs (có test EditMode).
#ifndef TENTIDES_FOG_INCLUDED
#define TENTIDES_FOG_INCLUDED

// x = mật độ (1/m), y = độ cao gốc, z = 1/H sương sát đất, w = 1/H lớp mù.
float4 _TT_FogParams0;
// x = phần lớp mù, y = khoảng trong quanh camera, z = độ đục tối đa, w = bật (1) / tắt (0).
float4 _TT_FogParams1;
// rgb = màu sương (chân trời), a = độ mạnh phối cảnh không khí.
float4 _TT_FogColor;
float4 _TT_FogAerialColor;
float4 _TT_FogSunColor;
// xyz = hướng tới mặt trời, w = mặt phẳng xa của camera.
float4 _TT_FogSunDir;
// x = 1 / quãng sương (m), y = số mũ phụ của đường cong theo quãng (0 = tuyến tính), z = độ phủ bầu trời (0 = như cũ).
float4 _TT_FogParams2;
// xy = trôi của nhiễu bờ sương (ô lưới), z = độ mạnh bờ (0 = tắt), w = 1/kích thước đặc trưng (m).
float4 _TT_FogBank;
// rgb = hệ số màu phía mặt trời / phía đối diện; a = 1 khi đã đặt (chưa đặt thì không đổi màu).
float4 _TT_FogWarm;
float4 _TT_FogCool;

float3 TT_FogTint(float3 dirWS)
{
    if (_TT_FogWarm.a < 0.5) return float3(1.0, 1.0, 1.0);
    float2 s = _TT_FogSunDir.xz;
    float c = dot(dirWS.xz, s) * rsqrt(max(dot(dirWS.xz, dirWS.xz) * dot(s, s), 1e-6));
    return lerp(_TT_FogCool.rgb, _TT_FogWarm.rgb, c * 0.5 + 0.5);
}

// Độ đục bầu trời theo độ cao nhìn, khớp AtmosphereFog.SkyAmount (C#).
float TT_SkyAmount(float upY)
{
    float old = 1.0 - smoothstep(0.0, 0.22, upY);
    float covered = lerp(1.0, 0.85, saturate(upY));
    return lerp(old, covered, saturate(_TT_FogParams2.z));
}

// Hash nguyên → [0,1], khớp AtmosphereFog.BankHash (C#); đầu vào đã quấn theo chu kỳ 128 ô.
float TT_BankHash(int2 p)
{
    uint h = (uint)p.x * 374761393u + (uint)p.y * 668265263u;
    h = (h ^ (h >> 13)) * 1274126177u;
    h ^= h >> 16;
    return (float)(h & 0xffffffu) / 16777215.0;
}

// Hằng số bờ sương: khớp AtmosphereFog.BankPeriodCells / BankPeriodMask / BankAmplitude / BankContrast (C#).
#define TT_BANK_PERIOD 128
#define TT_BANK_MASK 127
#define TT_BANK_AMPLITUDE 0.9
#define TT_BANK_CONTRAST 1.6

// Nhiễu giá trị 2D tuần hoàn 128 ô (mặt nạ bit), khớp AtmosphereFog.BankNoise (C#).
float TT_BankNoise(float2 p)
{
    float2 f0 = floor(p);
    int2 i0 = int2((int)f0.x & TT_BANK_MASK, (int)f0.y & TT_BANK_MASK);
    int2 i1 = (i0 + 1) & TT_BANK_MASK;
    float2 t = p - f0;
    t = t * t * (3.0 - 2.0 * t);
    float a = TT_BankHash(int2(i0.x, i0.y)), b = TT_BankHash(int2(i1.x, i0.y));
    float c = TT_BankHash(int2(i0.x, i1.y)), d = TT_BankHash(int2(i1.x, i1.y));
    return lerp(lerp(a, b, t.x), lerp(c, d, t.x), t.y);
}

// Hệ số bờ sương tại (x,z), khớp AtmosphereFog.BankAt (C#).
float TT_BankAt(float2 xz)
{
    float n = TT_BankNoise(xz * _TT_FogBank.w + _TT_FogBank.xy);
    return 1.0 + _TT_FogBank.z * TT_BANK_AMPLITUDE * clamp(TT_BANK_CONTRAST * (2.0 * n - 1.0), -1.0, 1.0);
}

// Hệ số (len·invSpan)^curve, khớp AtmosphereFog.DistanceShape (C#).
float TT_FogDistanceShape(float len)
{
    if (_TT_FogParams2.y <= 0.0 || _TT_FogParams2.x <= 0.0) return 1.0;
    return pow(max(1e-4, len * _TT_FogParams2.x), _TT_FogParams2.y);
}

bool TT_FogEnabled()
{
    return _TT_FogParams1.w > 0.5;
}

float TT_FogLayer(float startY, float dirY, float len, float baseY, float invScale)
{
    float start = exp(min(1.0, -(startY - baseY) * invScale));
    float k = max(-2.0, dirY * len * invScale);
    float avg = abs(k) > 1e-3 ? (1.0 - exp(-k)) / k : 1.0 - 0.5 * k;
    return start * avg;
}

// Độ đục sương từ camera tới điểm, trả thêm độ dài đoạn có sương (để tính màu phối cảnh).
float TT_FogAmount(float3 camPos, float3 worldPos, out float fogLen)
{
    float3 d = worldPos - camPos;
    float dist = length(d);
    fogLen = 0.0;
    if (dist < 1e-4) return 0.0;
    float dirY = d.y / dist;
    float len = max(0.0, dist - _TT_FogParams1.y);
    fogLen = len;
    if (len <= 0.0) return 0.0;
    float startY = camPos.y + dirY * (dist - len);
    float hazeFrac = _TT_FogParams1.x;
    // Bờ sương: trung bình 4 mẫu cố định dọc đoạn (trong đoạn, theo thế giới) — tắt (strength 0) thì bằng 1.
    float bank = 1.0;
    if (_TT_FogBank.z > 0.0)
    {
        bank = 0.0;
        float3 dir = d / dist;
        [unroll] for (int k = 0; k < 4; k++)
        {
            float3 p = camPos + dir * (dist - len + len * (k + 0.5) / 4.0);
            bank += TT_BankAt(p.xz);
        }
        bank *= 0.25;
    }
    float ground = (1.0 - hazeFrac) * TT_FogLayer(startY, dirY, len, _TT_FogParams0.y, _TT_FogParams0.z) * bank;
    float haze = hazeFrac * TT_FogLayer(startY, dirY, len, _TT_FogParams0.y, _TT_FogParams0.w);
    float tau = _TT_FogParams0.x * len * (ground + haze) * TT_FogDistanceShape(len);
    // Gần mặt phẳng xa thì kín hẳn (đứng trên đồi sương mỏng hơn, không để lộ đường cắt của mặt phẳng xa).
    float farFade = smoothstep(0.7, 0.98, dist / max(_TT_FogSunDir.w, 1.0));
    return min(_TT_FogParams1.z, max(1.0 - exp(-tau), farFade));
}

// Màu trong sương theo hướng nhìn: xa ngả xanh nhạt (phối cảnh không khí), về phía mặt trời thì ấm lên.
half3 TT_FogInscatter(float3 viewDirWS, float fogLen)
{
    float aerial = _TT_FogColor.a * (1.0 - exp(-fogLen / 450.0));
    half3 col = lerp(_TT_FogColor.rgb, _TT_FogAerialColor.rgb, (half)(aerial * 0.6));
    col *= (half3)TT_FogTint(viewDirWS);
    float cosS = saturate(dot(viewDirWS, _TT_FogSunDir.xyz));
    // Quầng rộng quanh mặt trời trong sương (độ phủ fog), 0 khi trời quang.
    float mie = pow(cosS, 6.0) * 0.6 + pow(cosS, 32.0) * 0.9 + saturate(_TT_FogParams2.z) * 0.35 * pow(cosS, 2.0);
    return col + _TT_FogSunColor.rgb * (half)mie;
}

// Áp sương lên màu đã chiếu sáng của một điểm (dùng cho vật trong suốt tự vẽ sương: nước sông).
half3 TT_ApplyFog(half3 color, float3 worldPos)
{
    float3 cam = _WorldSpaceCameraPos.xyz;
    float fogLen;
    float amount = TT_FogAmount(cam, worldPos, fogLen);
    float3 v = normalize(worldPos - cam);
    return lerp(color, TT_FogInscatter(v, fogLen), (half)amount);
}

#endif
