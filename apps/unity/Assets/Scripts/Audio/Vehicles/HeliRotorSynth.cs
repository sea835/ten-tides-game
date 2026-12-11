// AUD-HELI (wave M): đại tu tiếng trực thăng tổng hợp. Bản wave L (AUD-OVERHAUL C) đo lại thấy:
//  - Năng lượng dồn dưới 60 Hz (trọng tâm phổ 58–76 Hz, ~86 % công suất < 60 Hz): loa laptop / tai nghe thường không phát ra, nên
//    nghe thành "ù" mờ chứ không "thình thịch"; thân cú thình chỉ là sin 58 Hz.
//  - Mỗi lá cánh qua thì cú thình trước bị CẮT NGANG (chỉ một xung đang chạy, tắt dần 26 ms trong khi nhịp cách 54 ms: ngắt ở ~12 %
//    biên độ) → bước nhảy đều đặn 18 Hz = "rè" nền; softClip y/(1 + 0,5|y|) thêm méo.
//  - Độ sâu điều biến nhịp cánh 55 % (< 60 %).
// Bản này (mọi lớp mono, trước khoảng cách / Doppler của AudioSource):
//  1. Nhịp chém gió (blade slap): mỗi lá cánh qua là một xung kích (nửa cửa sổ Hann 3 ms) vào bộ ba cộng hưởng thân 80 / 140 / 235 Hz
//     (tắt dần 25–40 ms, CHỒNG lên nhau tự nhiên, không cắt) + một nhát "phạch" ồn thông dải 900 Hz (BVI) tăng theo tải. Cao độ theo RPM và Doppler.
//  2. Rotor đuôi: ~4,93 × nhịp chính (≈ 90 Hz) + 2 hài, nhỏ, chỉ nghe gần.
//  3. Tua-bin: rít mềm 1,15 kHz + hài 2 + ít hơi, biên độ trôi nhẹ, tắt theo khoảng cách (exp(−d/90)).
//  4. Rotor wash: ồn hồng lọc thấp 380 Hz, phập phồng theo nhịp cánh.
//  5. Buồng lái: lọc thấp ≤ 700 Hz, thêm rung thân (cộng hưởng 62 Hz + 330 Hz kích bởi nhịp cánh) và tiếng tua-bin trầm 345 / 690 Hz.
// Sau cùng: lọc thấp bậc 4 (Butterworth) theo khoảng cách (7 kHz sát → 575 Hz ở 300 m → sàn 260 Hz: xa chỉ còn nhịp trầm), lọc cao 32 Hz
// (bỏ dưới tai nghe), giới hạn mềm đỉnh ≤ −1 dBFS (đầu gối 0,6 → tiệm cận 0,891). Không có phép nhân nào trong chuỗi, nên không có hài lạ.
// Bật: vào mượt 25 ms; tắt (Stop) tắt dần ≈ 50 ms. Bước nhảy giữa hai mẫu liền nhau luôn nhỏ (test HeliAudioTests).
// TS (gốc tham chiếu mức): sound/air.ts rotorSound (LFO nhịp cánh, tua-bin) — web cũng tổng hợp, không dùng mẫu.
using System;

namespace TenTides.Audio
{
    /// <summary>Bộ tổng hợp tiếng trực thăng (thuần C#, chạy trên luồng audio; một phiên bản mỗi trực thăng; không cấp phát khi chạy).</summary>
    public sealed class HeliRotorSynth
    {
        /// <summary>Số lá cánh chính và vòng quay rotor ở độ quay đủ (Hz): 4 × 4,6 = 18,4 Hz nhịp cánh.</summary>
        public const int Blades = 4;
        public const double RotorHz = 4.6;
        /// <summary>Rotor đuôi / nhịp cánh chính (không nguyên để khỏi khoá pha với xung cánh).</summary>
        public const double TailRatio = 4.93;
        public const double TurbineHz = 1150;
        /// <summary>Mode thân chính của cú thình (Hz) ở độ quay đủ.</summary>
        public const double ThumpHz = 140;
        /// <summary>Đỉnh tối đa của đầu ra (−1 dBFS).</summary>
        public const double PeakCeiling = 0.891;
        /// <summary>Tần số cắt lọc thấp trong buồng lái (Hz).</summary>
        public const double CockpitCutoff = 700;
        /// <summary>Hệ số mức đầu ra (đặt để RMS ≈ −15 dBFS ở 30 m, độ quay đủ, tải 0,5).</summary>
        public const double OutGain = 1.9;

        private const int CoefEvery = 16;
        private static readonly double[] BladeAmp = { 1.0, 0.93, 0.97, 0.90 };

        private readonly int _sr;
        private readonly double _dt;
        private uint _rng;

        // Thông số đích (ghi từ luồng chính) và đã làm mượt (luồng audio).
        private volatile float _tSpin, _tLoad, _tDist, _tDop = 1f, _tScale = 1f;
        private volatile bool _tCockpit;
        private volatile bool _stopping, _snapPending;
        private double _spin, _load, _dist = 30, _dop = 1, _cockpit, _scale = 1, _fade;

        private double _bladePhase, _exT = 1, _exAmp;
        private int _blade, _n;
        private double _tailPhase, _turbPhase, _cabPhase, _wob, _wobTarget;
        private double _pk0, _pk1, _pk2;

        private HeliBiquad _m1, _m2, _m3, _vib1, _vib2, _crack, _crackLp, _wash, _hiss, _lp1, _lp2, _hp;
        private float _peak, _peakMax;
        private float _cutoffNow;

        public HeliRotorSynth(int sampleRate, uint seed = 0x2468ACE1u)
        {
            _sr = Math.Max(8000, sampleRate);
            _dt = 1.0 / _sr;
            _rng = seed == 0 ? 1u : seed;
            UpdateCoefs();
        }

        public int SampleRate => _sr;

        /// <summary>Đỉnh |đầu ra| gần nhất (giảm dần ~0,3 s) — chẩn đoán trong trận (live_heli.cs).</summary>
        public float Peak => _peak;

        /// <summary>Đỉnh lớn nhất từ lần ResetPeakMax gần nhất (đo trong trận: live_heli.cs).</summary>
        public float PeakMax => _peakMax;

        public void ResetPeakMax()
        {
            _peakMax = 0f;
        }

        /// <summary>Độ quay (0–1) và vòng quay rotor (vòng/phút) đang dùng — chẩn đoán.</summary>
        public float SpinNow => (float)_spin;

        public float RpmNow => (float)(RotorHz * 60.0 * _spin);

        /// <summary>Hệ số Doppler đang dùng.</summary>
        public float DopplerNow => (float)_dop;

        /// <summary>Tần số cắt lọc thấp chính đang dùng (Hz) — chẩn đoán.</summary>
        public float CutoffNow => _cutoffNow;

        /// <summary>Đã yêu cầu Stop và đã tắt hẳn.</summary>
        public bool Silent => _stopping && _fade < 1e-4;

        /// <summary>Nhịp cánh (Hz) ở độ quay `spin` 0–1 và hệ số Doppler.</summary>
        public static double BladeRate(double spin, double doppler = 1) => Blades * RotorHz * Clamp01(spin) * doppler;

        /// <summary>Tần số cắt lọc thấp theo khoảng cách (m) và buồng lái: hấp thụ không khí xấp xỉ 7 kHz·exp(−d/120), sàn 260 Hz.</summary>
        public static double CutoffFor(double distance, bool cockpit)
        {
            double fc = 5200 * Math.Exp(-Math.Max(0, distance) / 115);
            if (fc < 260) fc = 260;
            if (cockpit && fc > CockpitCutoff) fc = CockpitCutoff;
            return fc;
        }

        /// <summary>
        /// Đặt thông số (luồng chính). `doppler` là hệ số nhân tần số (1: không Doppler). `cutoffScale` (0–1) là hệ số nhân thêm cho tần số
        /// cắt (che khuất tường, hướng) — bên gọi lấy từ AudioMath.OcclusionCutoffFactor.
        /// </summary>
        public void Set(float spin, float load, float distance, bool cockpit, float doppler, float cutoffScale = 1f)
        {
            _tSpin = spin < 0 ? 0 : (spin > 1 ? 1 : spin);
            _tLoad = load < 0 ? 0 : (load > 1 ? 1 : load);
            _tDist = Math.Max(0f, distance);
            _tCockpit = cockpit;
            _tDop = doppler < 0.7f ? 0.7f : (doppler > 1.3f ? 1.3f : doppler);
            _tScale = cutoffScale < 0.1f ? 0.1f : (cutoffScale > 1f ? 1f : cutoffScale);
            _stopping = false;
        }

        /// <summary>
        /// Nhảy thẳng tới thông số đích và bắt đầu lại từ im lặng (vào mượt 25 ms): lúc mới tạo, test. Chỉ đặt cờ; luồng audio
        /// thực hiện ở mẫu kế tiếp (không ghi trạng thái bộ lọc từ luồng chính).
        /// </summary>
        public void Snap()
        {
            _snapPending = true;
        }

        private void ApplySnap()
        {
            _snapPending = false;
            _spin = _tSpin;
            _load = _tLoad;
            _dist = _tDist;
            _dop = _tDop;
            _scale = _tScale;
            _cockpit = _tCockpit ? 1 : 0;
            _fade = 0;
            _stopping = false;
            UpdateCoefs();
        }

        /// <summary>Tắt dần (≈ 50 ms) rồi im hẳn; Set() hoặc Snap() gọi lại sẽ bật lại.</summary>
        public void Stop()
        {
            _stopping = true;
        }

        /// <summary>Điền `count` mẫu mono vào `buffer` từ `offset`.</summary>
        public void Render(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++) buffer[offset + i] = Next();
        }

        /// <summary>Một mẫu kế tiếp.</summary>
        public float Next()
        {
            if (_snapPending) ApplySnap();

            // Làm mượt thông số (≈ 60 ms), Doppler nhanh hơn (≈ 30 ms) để khỏi "nhảy" cao độ.
            double a = _dt / 0.06, ad = _dt / 0.03;
            _spin += (_tSpin - _spin) * a;
            _load += (_tLoad - _load) * a;
            _dist += (_tDist - _dist) * a;
            _dop += (_tDop - _dop) * ad;
            _scale += (_tScale - _scale) * a;
            _cockpit += ((_tCockpit ? 1 : 0) - _cockpit) * a;
            _fade += ((_stopping ? 0.0 : 1.0) - _fade) * (_dt / 0.012);
            if (_fade > 0.9999) _fade = 1;

            double s = _spin;
            double g = s * s * (3 - 2 * s);
            if (g < 1e-5 || (_stopping && _fade < 1e-4))
            {
                _peak *= 0.999f;
                return 0f;
            }

            if ((_n++ & (CoefEvery - 1)) == 0) UpdateCoefs();
            if ((_n & 0xFFF) == 0) _wobTarget = Rand01() * 2 - 1;
            _wob += (_wobTarget - _wob) * (_dt / 0.6);

            double c = _cockpit;
            double fBlade = Blades * RotorHz * s * _dop * (1 + 0.004 * _wob);
            double load = _load, dist = _dist;

            // 1. Nhịp cánh: xung kích thân + phạch.
            _bladePhase += fBlade * _dt;
            if (_bladePhase >= 1)
            {
                double over = (_bladePhase - 1) / Math.Max(fBlade, 1e-6);
                _bladePhase -= Math.Floor(_bladePhase);
                _blade = (_blade + 1) % Blades;
                _exT = over;
                _exAmp = BladeAmp[_blade] * (0.88 + 0.24 * Rand01());
            }
            else
            {
                _exT += _dt;
            }

            const double exLen = 0.003;
            double ex = _exT < exLen ? _exAmp * (0.5 - 0.5 * Math.Cos(2 * Math.PI * _exT / exLen)) : 0;
            double bodyAmp = g * (0.55 + 0.45 * load);
            double body = bodyAmp * (0.90 * _m1.Process(ex) + 1.00 * _m2.Process(ex) + 0.60 * _m3.Process(ex)) * (1 + 0.3 * c);

            double crackEnv = _exT < 0.03 ? (1 - Math.Exp(-_exT / 0.0004)) * Math.Exp(-_exT / 0.0045) : 0;
            double crack = _crackLp.Process(_crack.Process(Rand01() * 2 - 1)) * crackEnv * _exAmp * g * (0.25 + 0.75 * load * load) * 1.0;

            // 2. Rotor đuôi.
            _tailPhase += fBlade * TailRatio * _dt;
            if (_tailPhase >= 1) _tailPhase -= Math.Floor(_tailPhase);
            double tp = 2 * Math.PI * _tailPhase;
            double near = Math.Max(0, 1 - dist / 200);
            double tail = (Math.Sin(tp) + 0.5 * Math.Sin(2 * tp) + 0.25 * Math.Sin(3 * tp)) * 0.016 * g * near;

            // 3. Tua-bin rít mềm (+ hơi) và tiếng trầm trong buồng lái.
            double fT = TurbineHz * (0.55 + 0.45 * s) * _dop;
            _turbPhase += fT * _dt;
            if (_turbPhase >= 1) _turbPhase -= Math.Floor(_turbPhase);
            double tb = 2 * Math.PI * _turbPhase;
            double whine = Math.Sin(tb) + 0.18 * Math.Sin(2 * tb + 0.7);
            double hiss = _hiss.Process(Rand01() * 2 - 1);
            double turb = (whine + 0.15 * hiss) * (1 + 0.08 * _wob) * 0.018 * g * g * Math.Exp(-dist / 90) * (1 - 0.8 * c);
            _cabPhase += 0.3 * fT * _dt;
            if (_cabPhase >= 1) _cabPhase -= Math.Floor(_cabPhase);
            double cb = 2 * Math.PI * _cabPhase;
            double cab = (Math.Sin(cb) + 0.4 * Math.Sin(2 * cb)) * 0.05 * g * g * c;

            // 4. Rotor wash: ồn hồng lọc thấp, phập phồng theo nhịp cánh.
            double w = Rand01() * 2 - 1;
            _pk0 = 0.99765 * _pk0 + w * 0.0990460;
            _pk1 = 0.96300 * _pk1 + w * 0.2965164;
            _pk2 = 0.57000 * _pk2 + w * 1.0526913;
            double pink = (_pk0 + _pk1 + _pk2 + w * 0.1848) * 0.25;
            double swell = Math.Exp(-_bladePhase / 0.22);
            double wash = _wash.Process(pink) * g * (0.35 + 0.5 * load) * (0.45 + 0.9 * swell) * Math.Exp(-dist / 500) * (1 + 0.3 * c) * 0.22;

            // 5. Rung thân buồng lái.
            double vib = c > 1e-3 ? bodyAmp * c * (0.9 * _vib1.Process(ex) + 0.45 * _vib2.Process(ex)) : 0;

            double x = body + crack + tail + turb + cab + wash + vib + (_n & 1) * 2e-15 - 1e-15;

            // Lọc thấp bậc 4 theo khoảng cách / buồng lái, lọc cao 32 Hz.
            double y = _hp.Process(_lp2.Process(_lp1.Process(x))) * OutGain;
            y = SoftLimit(y) * _fade;
            float o = (float)y;
            float ao = o < 0 ? -o : o;
            _peak = ao > _peak ? ao : _peak * 0.99995f;
            if (ao > _peakMax) _peakMax = ao;
            return o;
        }

        /// <summary>Giới hạn mềm: tuyến tính tới 0,6, sau đó tiệm cận 0,891 (−1 dBFS), đạo hàm liên tục ở đầu gối.</summary>
        public static double SoftLimit(double y)
        {
            const double knee = 0.6, room = PeakCeiling - knee;
            double a = y < 0 ? -y : y;
            if (a <= knee) return y;
            double r = knee + room * Math.Tanh((a - knee) / room);
            return y < 0 ? -r : r;
        }

        private void UpdateCoefs()
        {
            double s = _spin, k = (0.8 + 0.2 * s) * _dop;
            double sr = _sr;
            _m1.Bandpass(80 * k, 3.5, sr);
            _m2.Bandpass(140 * k, 5, sr);
            _m3.Bandpass(235 * k, 6.5, sr);
            _vib1.Bandpass(62 * k, 5, sr);
            _vib2.Bandpass(330 * k, 10, sr);
            _crack.Bandpass(800 * k, 1.1, sr);
            _crackLp.Lowpass(1500, 0.7071, sr);
            _hiss.Bandpass(1800, 2.0, sr);
            _wash.Lowpass(380, 0.7071, sr);
            double fc = CutoffFor(_dist, false);
            double fcCk = Math.Min(fc, CockpitCutoff);
            fc = (fc + (fcCk - fc) * _cockpit) * _scale;
            if (fc < 120) fc = 120;
            _cutoffNow = (float)fc;
            _lp1.Lowpass(fc, 0.5412, sr);
            _lp2.Lowpass(fc, 1.3066, sr);
            _hp.Highpass(45, 0.7071, sr);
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
