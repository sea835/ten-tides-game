using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Đầu vào mỗi khung của mô hình máy.</summary>
    public struct EngineFrame
    {
        /// <summary>Tốc độ dọc (m/s, có dấu). Máy bay: tốc độ bay.</summary>
        public float Speed;
        /// <summary>Tải / ga 0–1 (đang tăng tốc, kéo cần). Trực thăng: kéo cần + chúc mũi.</summary>
        public float Load;
        /// <summary>Trực thăng: độ quay cánh 0–1 (AirWorld.AirEntry.Spin).</summary>
        public float Spin;
        /// <summary>Tàu: cỡ tàu = chiều dài / 140 (naval.ts shipEngineSound `size`).</summary>
        public float Size;
        /// <summary>Người nghe đang ngồi trong phương tiện này.</summary>
        public bool Local;
    }

    /// <summary>Mức và tốc độ phát từng lớp (trước khi nhân khoảng cách/Doppler).</summary>
    public struct EngineMix
    {
        public float Rpm;
        public int Gear;
        /// <summary>Vòng đơn ghi âm thật (chế độ Basic).</summary>
        public float BasicLevel, BasicRate;
        /// <summary>Lớp tổng hợp (chế độ Full): idle/nhịp cánh, rev/tua-bin, xích.</summary>
        public float IdleLevel, IdleRate, RevLevel, RevRate, TrackLevel, TrackRate;
        /// <summary>Vừa sang số lên trong khung này.</summary>
        public bool Shifted;
    }

    /// <summary>
    /// Mô hình vòng tua + số + tải cho từng loại máy. Thuần toán, giữ trạng thái vòng tua đã làm mượt.
    /// Công thức gốc của web: motors.ts dòng 85–100, guns.ts tankEngine, air.ts rotorSound, naval.ts.
    /// </summary>
    public sealed class VehicleEngineModel
    {
        public const int JeepGears = 4;
        private const float ShiftDipSeconds = 0.3f;

        private readonly VehicleEngineProfile _p;
        private float _rpm;
        private int _gear;
        private float _shiftDip;

        public VehicleEngineProfile Profile => _p;
        public float Rpm => _rpm;
        public int Gear => _gear;

        public VehicleEngineModel(VehicleEngineProfile profile)
        {
            _p = profile;
            _rpm = 0.12f;
        }

        public void Reset()
        {
            _rpm = 0.12f;
            _gear = 0;
            _shiftDip = 0f;
        }

        /// <summary>Số của jeep theo tỉ lệ tốc độ k (0–1): 0 = số 1 … 3 = số 4.</summary>
        public static int JeepGearFor(float k)
        {
            return Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp01(k) * JeepGears), 0, JeepGears - 1);
        }

        /// <summary>Vòng tua đích của jeep ở số `gear` với tỉ lệ trong số `frac` (0–1): sang số lên thì tua tụt về ~0,5.</summary>
        public static float JeepRpmTarget(int gear, float frac, float load)
        {
            float lo = gear == 0 ? 0.2f : 0.5f;
            return Mathf.Clamp01(Mathf.Lerp(lo, 0.95f, Mathf.Clamp01(frac)) + 0.06f * Mathf.Clamp01(load));
        }

        private static float Ease(float current, float target, float dt, float tauUp, float tauDown)
        {
            float tau = target > current ? tauUp : tauDown;
            float a = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, tau));
            return current + (target - current) * a;
        }

        /// <summary>Equal-power: trọng số idle và rev theo t (0 → idle hết, 1 → rev hết).</summary>
        public static void CrossFade(float t, out float idle, out float rev)
        {
            float x = Mathf.Clamp01(t);
            idle = Mathf.Cos(x * Mathf.PI * 0.5f);
            rev = Mathf.Sin(x * Mathf.PI * 0.5f);
        }

        public static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }

        public EngineMix Step(float dt, in EngineFrame f)
        {
            dt = Mathf.Clamp(dt, 0f, 0.25f);
            var m = new EngineMix();
            float load = Mathf.Clamp01(f.Load);
            float loc = f.Local ? _p.LocalGain : 1f;
            float speedAbs = Mathf.Abs(f.Speed);
            float pitch = _p.PitchScale;

            switch (_p.Kind)
            {
                case EngineKind.Tank:
                {
                    // TS: guns.ts tankEngine: k = min(1, |v|/8); rec.set((0.35 + 0.35k) * (local ? 0.7 : 1), 0.8 + 0.4k).
                    float k = Mathf.Clamp01(speedAbs / _p.TopSpeed);
                    float target = Mathf.Clamp01(0.1f + 0.78f * k + 0.12f * load);
                    _rpm = Ease(_rpm, target, dt, 0.7f, 1.0f);
                    m.BasicLevel = (0.35f + 0.35f * _rpm) * loc;
                    m.BasicRate = 0.8f + 0.4f * _rpm;
                    FillLayers(ref m, loc, 0.55f + 0.3f * _rpm, SmoothStep(0.2f, 0.8f, _rpm),
                        Mathf.Lerp(0.8f, 1.25f, _rpm), Mathf.Lerp(0.7f, 1.2f, _rpm));
                    // Xích: nhịp lách cạch tỉ lệ tốc độ, im khi đứng yên.
                    m.TrackLevel = (0.12f + 0.45f * k) * SmoothStep(0.1f, 0.7f, speedAbs) * (f.Local ? 0.8f : 1f);
                    m.TrackRate = 0.5f + 1.1f * k;
                    break;
                }
                case EngineKind.Jeep:
                {
                    // TS: motors.ts: rev = 0.3 + 0.7·((k·2.2) % 1)·0.6 + 0.4k ("số": tua tụt giữa dải); ở đây 4 số thật.
                    float k = Mathf.Clamp01(speedAbs / _p.TopSpeed);
                    float kk = k * JeepGears;
                    int gear = JeepGearFor(k);
                    float frac = kk - gear;
                    float target = speedAbs < 0.3f && load < 0.1f ? 0.18f : JeepRpmTarget(gear, frac, load);
                    if (gear > _gear)
                    {
                        m.Shifted = true;
                        _shiftDip = 1f;
                    }
                    _gear = gear;
                    _rpm = Ease(_rpm, target, dt, 0.22f, 0.12f);
                    _shiftDip = Mathf.Max(0f, _shiftDip - dt / ShiftDipSeconds);
                    float dip = 1f - 0.35f * _shiftDip;
                    m.BasicLevel = (0.3f + 0.4f * k) * loc * dip;
                    m.BasicRate = (0.75f + 0.55f * _rpm) * pitch;
                    float rotHz = 800f + _rpm * 2800f;
                    float idleRate = Mathf.Clamp(rotHz / 800f, 1f, 1.5f);
                    float revRate = Mathf.Clamp(rotHz / 2900f, 0.6f, 1.15f);
                    FillLayers(ref m, loc * dip, 0.5f + 0.25f * _rpm, SmoothStep(0.28f, 0.55f, _rpm), idleRate * pitch, revRate * pitch);
                    break;
                }
                case EngineKind.Boat:
                case EngineKind.Rhib:
                {
                    // TS: motors.ts: rev = 0.35 + 0.65k; rec.set((0.3 + 0.4k) * (local ? 0.6 : 1), (0.75 + 0.55k) * high).
                    float k = Mathf.Clamp01(speedAbs / _p.TopSpeed);
                    float target = Mathf.Clamp01(0.28f + 0.72f * k + 0.05f * load);
                    _rpm = Ease(_rpm, target, dt, 0.35f, 0.5f);
                    m.BasicLevel = (0.3f + 0.4f * k) * loc;
                    m.BasicRate = (0.75f + 0.55f * k) * pitch;
                    FillLayers(ref m, loc, 0.45f + 0.3f * _rpm, SmoothStep(0.25f, 0.7f, _rpm),
                        Mathf.Lerp(0.85f, 1.35f, _rpm) * pitch, Mathf.Lerp(0.65f, 1.2f, _rpm) * pitch);
                    break;
                }
                case EngineKind.Heli:
                {
                    // TS: air.ts rotorSound: rec.set((0.15 + 0.55s)(0.85 + 0.25 load)·s·(local ? 0.55 : 1), 0.55 + 0.45s).
                    float s = Mathf.Clamp01(f.Spin);
                    _rpm = s;
                    float blade = (0.15f + 0.55f * s) * (0.85f + 0.25f * load) * s * loc;
                    float bladeRate = 0.55f + 0.45f * s + 0.04f * load;
                    m.BasicLevel = blade;
                    m.BasicRate = bladeRate;
                    // Hai lớp CỘNG vào nhau (nhịp cánh + tua-bin), không crossfade.
                    m.IdleLevel = blade;
                    m.IdleRate = bladeRate;
                    m.RevLevel = 0.3f * s * s * (0.7f + 0.3f * load) * (f.Local ? 0.7f : 1f);
                    m.RevRate = 0.6f + 0.7f * s;
                    break;
                }
                case EngineKind.Ship:
                {
                    // TS: naval.ts: rec.set((local ? 0.22 : 0.45)(0.4 + 0.6l), (0.7 + 0.35l)/sqrt(max(0.6, size))).
                    float l = Mathf.Clamp01(f.Load);
                    _rpm = l;
                    m.BasicLevel = (f.Local ? 0.22f : 0.45f) * (0.4f + 0.6f * l);
                    m.BasicRate = (0.7f + 0.35f * l) / Mathf.Sqrt(Mathf.Max(0.6f, f.Size));
                    break;
                }
                case EngineKind.Plane:
                {
                    // TS: naval.ts planeEngineSound: l = clamp(load, 0, 1.3); rec.set((local ? 0.25 : 0.5)(0.6 + 0.4 min(1, l)), 0.8 + 0.3l).
                    float l = Mathf.Clamp(f.Load, 0f, 1.3f);
                    _rpm = Mathf.Clamp01(l);
                    m.BasicLevel = (f.Local ? 0.25f : 0.5f) * (0.6f + 0.4f * Mathf.Min(1f, l));
                    m.BasicRate = 0.8f + 0.3f * l;
                    break;
                }
            }

            m.Rpm = _rpm;
            m.Gear = _gear;
            return m;
        }

        private static void FillLayers(ref EngineMix m, float level, float master, float crossT, float idleRate, float revRate)
        {
            CrossFade(crossT, out float wi, out float wr);
            m.IdleLevel = level * master * wi;
            m.RevLevel = level * master * wr;
            m.IdleRate = idleRate;
            m.RevRate = revRate;
        }
    }
}
