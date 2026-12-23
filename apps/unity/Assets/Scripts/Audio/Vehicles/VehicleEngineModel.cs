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
        /// <summary>W23: tốc độ quay thân xe quanh trục đứng, chuẩn hoá 0–1 (xe tăng quay tại chỗ → xích rít, máy gồng).</summary>
        public float Turn;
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
        /// <summary>W23: lớp giữa, lớp phụ (xích rít / lốp / nước vỗ), tổng mức trước khi chia lớp, vị trí trượt idle→mid→rev (0–1),
        /// hệ số rung nhẹ cao độ (≈1 ± 1,5 %, rõ nhất ở không tải), cường độ tiếng ục nhả ga (0 = không).</summary>
        public float MidLevel, MidRate, AuxLevel, AuxRate, Master, Blend, Wobble, Pop;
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
        private float _time, _loadHold, _popCool;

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
            _time = 0f;
            _loadHold = 0f;
            _popCool = 0f;
        }

        /// <summary>Tần số nổ ảo (Hz) ở vòng tua `rpm`: nội suy mũ giữa idle và rev nên cao độ tăng đều theo tai.</summary>
        public static float FireHz(VehicleEngineProfile p, float rpm)
        {
            return p.IdleHz * Mathf.Pow(p.RevHz / Mathf.Max(1f, p.IdleHz), Mathf.Clamp01(rpm));
        }

        /// <summary>Equal-power ba lớp: t ∈ [0, 0,5] idle → mid, t ∈ [0,5, 1] mid → rev. Tổng bình phương luôn bằng 1.</summary>
        public static void CrossFade3(float t, out float idle, out float mid, out float rev)
        {
            float x = Mathf.Clamp01(t);
            if (x < 0.5f)
            {
                float a = x * Mathf.PI;
                idle = Mathf.Cos(a);
                mid = Mathf.Sin(a);
                rev = 0f;
            }
            else
            {
                float a = (x - 0.5f) * Mathf.PI;
                idle = 0f;
                mid = Mathf.Cos(a);
                rev = Mathf.Sin(a);
            }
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
            var m = new EngineMix { Wobble = 1f };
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
                    float turn = Mathf.Clamp01(f.Turn);
                    // Quay tại chỗ: máy gồng lên (W23).
                    float target = Mathf.Clamp01(0.1f + 0.78f * k + 0.12f * load + 0.22f * turn);
                    _rpm = Ease(_rpm, target, dt, 0.7f, 1.0f);
                    m.BasicLevel = (0.35f + 0.35f * _rpm) * loc;
                    m.BasicRate = 0.8f + 0.4f * _rpm;
                    FillLayers(ref m, loc * Push(load), 0.55f + 0.3f * _rpm, SmoothStep(0.15f, 0.85f, _rpm), load);
                    // Xích: nhịp lách cạch tỉ lệ tốc độ, im khi đứng yên — nhưng quay tại chỗ thì xích vẫn lết (W23: xích luôn bật khi xe gần).
                    float kt = Mathf.Max(k, 0.55f * turn);
                    float movement = Mathf.Max(speedAbs, 3f * turn);
                    m.TrackLevel = (0.12f + 0.45f * kt) * SmoothStep(0.1f, 0.7f, movement) * (f.Local ? 0.8f : 1f);
                    m.TrackRate = 0.5f + 1.1f * kt;
                    // Xích rít kim loại khi quay: mạnh nhất lúc đứng yên, át dần khi chạy thẳng nhanh.
                    m.AuxLevel = 0.5f * SmoothStep(0.12f, 0.6f, turn) * (1f - 0.5f * k) * loc;
                    m.AuxRate = 0.9f + 0.25f * turn;
                    break;
                }
                case EngineKind.Jeep:
                {
                    // TS: motors.ts: rev = 0.3 + 0.7·((k·2.2) % 1)·0.6 + 0.4k ("số": tua tụt giữa dải); ở đây 4 số thật.
                    float k = Mathf.Clamp01(speedAbs / _p.TopSpeed);
                    float kk = k * JeepGears;
                    int gear = JeepGearFor(k);
                    // Trễ 0,06 số khi tụt số: tốc độ dao động quanh ranh giới không được nhấp nháy sang số liên tục.
                    if (gear < _gear && kk > _gear - 0.06f) gear = _gear;
                    float frac = kk - gear;
                    float target = speedAbs < 0.3f && load < 0.1f ? 0.18f : JeepRpmTarget(gear, frac, load);
                    if (gear > _gear)
                    {
                        m.Shifted = true;
                        _shiftDip = 1f;
                    }
                    else if (gear < _gear)
                    {
                        _rpm = Mathf.Min(1f, _rpm + 0.14f); // tụt số: máy "rồ" bù ga
                    }
                    _gear = gear;
                    _rpm = Ease(_rpm, target, dt, 0.22f, 0.12f);
                    _shiftDip = Mathf.Max(0f, _shiftDip - dt / ShiftDipSeconds);
                    float dip = 1f - 0.35f * _shiftDip;
                    m.BasicLevel = (0.3f + 0.4f * k) * loc * dip;
                    m.BasicRate = (0.75f + 0.55f * _rpm) * pitch;
                    FillLayers(ref m, loc * dip * Push(load), 0.5f + 0.25f * _rpm, SmoothStep(0.18f, 0.9f, _rpm), load);
                    // Lốp / sỏi / gió: theo tốc độ, không theo vòng tua (lái xuống dốc không ga vẫn nghe).
                    m.AuxLevel = 0.55f * SmoothStep(0.12f, 0.85f, k) * (f.Local ? 1.15f : 1f);
                    m.AuxRate = 0.75f + 0.5f * k;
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
                    FillLayers(ref m, loc * Push(load), 0.45f + 0.3f * _rpm, SmoothStep(0.25f, 0.9f, _rpm), load);
                    // Nước vỗ thân + bọt rẽ nước: lên theo tốc độ (lướt thì dày).
                    m.AuxLevel = 0.7f * SmoothStep(0.05f, 0.9f, k) * loc;
                    m.AuxRate = 0.7f + 0.5f * k;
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

            _time = (_time + dt) % 628.3f;
            if (_p.Kind == EngineKind.Tank || _p.Kind == EngineKind.Jeep || _p.Kind == EngineKind.Boat || _p.Kind == EngineKind.Rhib)
            {
                // Rung cao độ nhẹ, không đều (rõ nhất ở không tải): máy sống chứ không đều đều như đồng hồ.
                float idleness = 1f - Mathf.Clamp01(_rpm);
                m.Wobble = 1f + (0.014f * Mathf.Sin(_time * 4.3f) + 0.009f * Mathf.Sin(_time * 11.7f + 1.3f) + 0.006f * Mathf.Sin(_time * 1.9f + 0.4f))
                    * (0.35f + 0.65f * idleness);
                // Nhả ga từ tải cao khi vòng tua còn cao → "ục" + lép bép; sang số lên lúc đang ăn ga cũng xì nhẹ.
                _popCool = Mathf.Max(0f, _popCool - dt);
                _loadHold = Mathf.Max(load, _loadHold - dt / 0.9f);
                if (_loadHold > 0.45f && load < 0.12f && _rpm > 0.4f && _popCool <= 0f)
                {
                    m.Pop = Mathf.Clamp01(0.35f + 0.65f * _rpm);
                    _popCool = 1.2f;
                    _loadHold = 0f;
                }

                if (m.Shifted && load > 0.3f)
                {
                    m.Pop = Mathf.Max(m.Pop, 0.3f);
                }
            }

            m.Rpm = _rpm;
            m.Gear = _gear;
            return m;
        }

        /// <summary>Ăn ga mạnh thì máy to và thô hơn (tăng tốc, leo dốc).</summary>
        private static float Push(float load) => 1f + 0.2f * Mathf.Clamp01(load);

        /// <summary>
        /// Chia ba lớp idle/mid/rev theo vòng tua, equal-power (tổng công suất không thủng ở đường nối), và đặt cao độ từng lớp theo CÙNG
        /// một tần số nổ ảo nên không có "hai động cơ" lệch tông ở chỗ giao. Tải cao đẩy trượt về phía rev (thô hơn).
        /// </summary>
        private void FillLayers(ref EngineMix m, float level, float master, float crossT, float load)
        {
            float blend = Mathf.Clamp01(crossT + 0.1f * load * _rpm);
            CrossFade3(blend, out float wi, out float wm, out float wr);
            m.Master = level * master;
            m.Blend = blend;
            m.IdleLevel = m.Master * wi;
            m.MidLevel = m.Master * wm;
            m.RevLevel = m.Master * wr;
            float fv = FireHz(_p, _rpm) * _p.PitchScale;
            m.IdleRate = Mathf.Clamp(fv / _p.IdleHz, 0.7f, 1.9f);
            m.MidRate = Mathf.Clamp(fv / _p.MidHz, 0.65f, 1.6f);
            m.RevRate = Mathf.Clamp(fv / _p.RevHz, 0.6f, 1.25f);
        }
    }
}
