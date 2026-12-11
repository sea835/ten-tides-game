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
// x = 1 / quãng sương (m), y = số mũ phụ của đường cong theo quãng (0 = tuyến tính). wave-l perf-gfx: gần trong, xa giữ không khí.
float4 _TT_FogParams2;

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
    float ground = (1.0 - hazeFrac) * TT_FogLayer(startY, dirY, len, _TT_FogParams0.y, _TT_FogParams0.z);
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
    float cosS = saturate(dot(viewDirWS, _TT_FogSunDir.xyz));
    float mie = pow(cosS, 6.0) * 0.6 + pow(cosS, 32.0) * 0.9;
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
