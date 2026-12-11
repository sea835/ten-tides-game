// AUD-OVERHAUL (C): tổng hợp tiếng trực thăng thời gian thực thay hai vòng mẫu eng_heli_blade (nhịp 11 Hz cố định, ồn trắng
// đầu cánh + softClip) / eng_heli_turbine (hài 820 Hz + ồn dải 3,2 kHz → "rè, chói") và bản ghi eng_heli_348991 ở xa.
// Lớp (mono, trước khoảng cách / Doppler của AudioSource):
//  1. Nhịp chém gió cánh chính (blade slap): mỗi lần một lá cánh qua (Blades × vòng quay rotor, 18,4 Hz ở vòng quay đủ) phát
//     một cú "thình" trầm — sin 58 Hz tắt dần 26 ms + tiếng "phạch" ngắn (ồn lọc thấp 900 Hz, tắt 7 ms) — biên độ từng lá hơi
//     khác nhau (lá 1 to nhất) và mạnh lên khi kéo cần (tải). Cao độ cú thình và nhịp cùng theo vòng quay.
//  2. Cánh đuôi: rền 4 lá × 4,9 × vòng quay rotor (≈ 90 Hz), nhỏ, chỉ nghe ở gần.
//  3. Tua-bin: một hài ~1,15 kHz + hài 2 nhỏ, lọc thấp 1,8 kHz, nhỏ (−24 dB so với nhịp cánh), tắt dần theo khoảng cách.
//  4. Gió / rotor wash: ồn nâu lọc 300 Hz, phập phồng theo nhịp cánh, to lên khi kéo cần.
// Sau cùng lọc thấp hai cực theo khoảng cách (9 kHz ở sát, ~600 Hz ở 300 m: xa chỉ còn nhịp trầm) và trong buồng lái
// (≤ 750 Hz, tua-bin còn 35 %, gió còn 50 %). Doppler nhân mọi tần số (nhịp cánh, cao độ) — bên gọi chỉ bật khi nguồn > 20 m/s.
// TS (gốc tham chiếu mức): sound/air.ts rotorSound (LFO nhịp cánh, tua-bin) — web cũng tổng hợp, không dùng mẫu.
using System;

namespace TenTides.Audio
{
    /// <summary>Bộ tổng hợp tiếng trực thăng (thuần C#, chạy trên luồng audio; một phiên bản mỗi trực thăng).</summary>
    public sealed class HeliRotorSynth
    {
        /// <summary>Số lá cánh chính và vòng quay rotor ở độ quay đủ (Hz): 4 × 4,6 = 18,4 Hz nhịp cánh.</summary>
        public const int Blades = 4;
        public const double RotorHz = 4.6;
        public const double TailRatio = 4.9;
        public const double TurbineHz = 1150;
        public const double ThumpHz = 58;

        private static readonly double[] BladeAmp = { 1.0, 0.95, 0.98, 0.93 };

        private readonly int _sr;
        private readonly double _dt;
        private uint _rng;

        // Thông số đích (ghi từ luồng chính) và đã làm mượt (luồng audio).
        private volatile float _tSpin, _tLoad, _tDist, _tDop = 1f;
        private volatile bool _tCockpit;
        private double _spin, _load, _dist = 30, _dop = 1, _cockpit;

        private double _bladePhase, _tPass = 1, _passAmp;
        private int _blade;
        private double _tailPhase, _turbPhase;
        private double _chopLp1, _chopLp2, _washLp, _washLp2, _turbLp, _tailLp;
        private double _out1, _out2;

        public HeliRotorSynth(int sampleRate, uint seed = 0x2468ACE1u)
        {
            _sr = Math.Max(8000, sampleRate);
            _dt = 1.0 / _sr;
            _rng = seed == 0 ? 1u : seed;
        }

        public int SampleRate => _sr;

        /// <summary>Nhịp cánh (Hz) ở độ quay `spin` 0–1 và hệ số Doppler.</summary>
        public static double BladeRate(double spin, double doppler = 1) => Blades * RotorHz * Clamp01(spin) * doppler;

        /// <summary>Tần số cắt lọc thấp theo khoảng cách (m) và buồng lái.</summary>
        public static double CutoffFor(double distance, bool cockpit)
        {
            double fc = 9000 * Math.Exp(-Math.Max(0, distance) / 110);
            if (fc < 300) fc = 300;
            if (cockpit && fc > 750) fc = 750;
            return fc;
        }

        /// <summary>Đặt thông số (luồng chính). `doppler` là hệ số nhân tần số (1: không Doppler).</summary>
        public void Set(float spin, float load, float distance, bool cockpit, float doppler)
        {
            _tSpin = spin < 0 ? 0 : (spin > 1 ? 1 : spin);
            _tLoad = load < 0 ? 0 : (load > 1 ? 1 : load);
            _tDist = Math.Max(0f, distance);
            _tCockpit = cockpit;
            _tDop = doppler < 0.7f ? 0.7f : (doppler > 1.3f ? 1.3f : doppler);
        }

        /// <summary>Nhảy thẳng tới thông số đích (lúc mới tạo, test).</summary>
        public void Snap()
        {
            _spin = _tSpin;
            _load = _tLoad;
            _dist = _tDist;
            _dop = _tDop;
            _cockpit = _tCockpit ? 1 : 0;
        }

        /// <summary>Điền `count` mẫu mono vào `buffer` từ `offset`.</summary>
        public void Render(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++) buffer[offset + i] = Next();
        }

        /// <summary>Một mẫu kế tiếp.</summary>
        public float Next()
        {
            // Làm mượt thông số (≈ 60 ms), Doppler nhanh hơn (≈ 30 ms) để khỏi "nhảy" cao độ.
            double a = _dt / 0.06, ad = _dt / 0.03;
            _spin += (_tSpin - _spin) * a;
            _load += (_tLoad - _load) * a;
            _dist += (_tDist - _dist) * a;
            _dop += (_tDop - _dop) * ad;
            _cockpit += ((_tCockpit ? 1 : 0) - _cockpit) * a;

            double s = _spin;
            if (s < 1e-4) return 0f;
            double fBlade = Blades * RotorHz * s * _dop;

            // 1. Nhịp cánh.
            _bladePhase += fBlade * _dt;
            if (_bladePhase >= 1)
            {
                _bladePhase -= 1;
                _blade = (_blade + 1) % Blades;
                _tPass = 0;
                _passAmp = BladeAmp[_blade] * (0.9 + 0.2 * Rand01()) * (0.55 + 0.45 * _load) * (0.35 + 0.65 * s);
            }
            else
            {
                _tPass += _dt;
            }
            double tp = _tPass;
            double thumpF = ThumpHz * (0.75 + 0.25 * s) * _dop;
            double thump = tp < 0.12 ? Math.Sin(2 * Math.PI * thumpF * tp) * Math.Exp(-tp / 0.026) : 0;
            double n = Rand01() * 2 - 1;
            double chopIn = tp < 0.05 ? n * Math.Exp(-tp / 0.007) : 0;
            double kc = OnePole(900);
            _chopLp1 += (chopIn - _chopLp1) * kc;
            _chopLp2 += (_chopLp1 - _chopLp2) * kc;
            double slap = _passAmp * (thump + 1.6 * _chopLp2);

            // 2. Cánh đuôi (rền ~90 Hz, chỉ gần).
            double fTail = fBlade * TailRatio;
            _tailPhase += fTail * _dt;
            if (_tailPhase >= 1) _tailPhase -= Math.Floor(_tailPhase);
            double saw = 2 * _tailPhase - 1;
            _tailLp += (saw - _tailLp) * OnePole(500);
            double near = Math.Max(0, 1 - _dist / 180);
            double tail = _tailLp * 0.09 * s * near;

            // 3. Tua-bin rít mềm.
            double fT = TurbineHz * (0.55 + 0.45 * s) * _dop;
            _turbPhase += fT * _dt;
            if (_turbPhase >= 1) _turbPhase -= Math.Floor(_turbPhase);
            double turbRaw = Math.Sin(2 * Math.PI * _turbPhase) + 0.25 * Math.Sin(4 * Math.PI * _turbPhase);
            _turbLp += (turbRaw - _turbLp) * OnePole(1800);
            double turb = _turbLp * 0.055 * s * s * Math.Exp(-_dist / 90) * (1 - 0.65 * _cockpit);

            // 4. Gió / rotor wash.
            double kw = OnePole(300);
            _washLp += (n - _washLp) * kw;
            _washLp2 += (_washLp - _washLp2) * kw;
            double wash = _washLp2 * 1.8 * (0.25 + 0.35 * _load) * s * (0.55 + 0.45 * Math.Exp(-tp / 0.03)) * (1 - 0.5 * _cockpit);

            double x = slap + tail + turb + wash;

            // Lọc theo khoảng cách / buồng lái (hai cực).
            double fc = 9000 * Math.Exp(-_dist / 110);
            if (fc < 300) fc = 300;
            double fcCockpit = 750;
            fc = fc + (Math.Min(fc, fcCockpit) - fc) * _cockpit;
            double k = OnePole(fc);
            _out1 += (x - _out1) * k;
            _out2 += (_out1 - _out2) * k;
            double y = _out2 * 0.8;
            // Mềm hoá đỉnh (không cứng như softClip 1,4 của mẫu cũ).
            return (float)(y / (1 + Math.Abs(y) * 0.5));
        }

        private double OnePole(double fc)
        {
            double k = 1 - Math.Exp(-2 * Math.PI * fc * _dt);
            return k;
        }

        private double Rand01()
        {
            _rng ^= _rng << 13;
            _rng ^= _rng >> 17;
            _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216.0;
        }

        private static double Clamp01(double x) => x < 0 ? 0 : (x > 1 ? 1 : x);
    }
}
