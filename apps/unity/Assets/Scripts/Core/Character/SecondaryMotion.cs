// Chuyển động thứ cấp của lính (W23 chars): thở + mệt, khựng khi dừng gấp, nảy bước, súng/giáp lò xo trễ, đổi chân đứng,
// lảo đảo khi trúng chân, liếc đầu theo tiếng súng. C# thuần, không cấp phát; mọi biên độ là hằng số bên dưới.
// Toạ độ web như SoldierAnimator: +X trái, +Z trước; góc dương quanh X = cúi/chúi về trước, quanh Y = quay sang trái.
using System;

namespace TenTides.Core.Character
{
    /// <summary>Đầu vào mỗi khung của <see cref="SecondaryMotion.Update"/> (toạ độ web, vận tốc theo hệ thân).</summary>
    public struct SecondaryIn
    {
        public double Dt;
        /// <summary>Tốc độ ngang đã làm mượt (m/s).</summary>
        public double Speed;
        /// <summary>Vận tốc ngang trong hệ thân: X = sang trái, Z = về trước (m/s).</summary>
        public double LocalVx, LocalVz;
        /// <summary>Tốc độ quay thân (rad/s), dương = quay trái.</summary>
        public double YawRate;
        /// <summary>Mức đang đi 0–1, mức chạy 0–1 (Gait.RunBlend × go).</summary>
        public double Go, RunK;
        /// <summary>Mức đứng yên thảnh thơi 0–1 (đứng thẳng, không đi, không ngắm).</summary>
        public double Calm;
        /// <summary>Pha chân (rad) đã bù duty, cùng pha với sinP/cosP của SoldierAnimator.</summary>
        public double Phase;
        /// <summary>Có bàn chân vừa chạm đất ở khung này.</summary>
        public bool Strike;
    }

    public sealed class SecondaryMotion
    {
        // ---- hằng số (rad / m / giây) ----
        public const double BreathPeriodMin = 3.2, BreathPeriodSpan = 1.0; // chu kỳ đứng yên 3,2–4,2 s tuỳ lính
        public const double FatiguePeriodCut = 0.62;                        // mệt tối đa rút chu kỳ còn 38%
        public const double FatigueAmpBoost = 1.2;                          // mệt tối đa: biên độ ×2,2
        public const double FatigueRise = 0.12, FatigueFall = 0.08;         // /s (≈8 s mệt đầy, ≈12 s hồi)
        public const double ChestPitchAmp = 0.022;                          // rad ngực ngửa/cúi theo nhịp thở
        public const double ShoulderLiftAmp = 0.035;                        // rad vai nhô khi hít
        public const double TwistBase = 0.02, TwistRun = 0.035;             // rad xoắn hông/vai ngược nhau
        public const double StopDecelMin = 5.0, StopPitchMax = 0.16;        // m/s² ngưỡng khựng; rad chúi tối đa
        public const double StopDropGain = 0.15;                            // m hạ hông mỗi rad chúi
        public const double StagDropMax = 0.14, StagPitchMax = 0.32, StagRollMax = 0.3;
        public const double SwapMinSec = 4.0, SwapMaxSec = 8.0;             // đổi chân trụ khi đứng yên
        public const double GunShiftMax = 0.015, GunRotMax = 0.05;          // m, rad độ lệch súng do trễ
        public const double PouchMax = 0.008;                               // m giáp/túi nảy
        public const double HeadGlanceMax = 1.1;                            // rad liếc đầu tối đa
        public const double ArmOutRun = 0.1, ArmOutBase = 0.04;             // rad tay thả vung ra ngoài
        public const double ForeLagAmp = 0.45;                              // rad cẳng tay trễ pha khi chạy

        // ---- đầu ra ----
        /// <summary>sin pha thở (−1..1), mệt 0–1, hệ số biên độ thở (1..2,2).</summary>
        public double Breath, Fatigue, BreathAmp;
        /// <summary>Ngực ngửa/cúi (rad, + = cúi), vai nhô (rad), hông và vai xoắn (rad).</summary>
        public double ChestPitch, ShoulderLift, HipTwist, ShoulderTwist;
        /// <summary>Khựng khi dừng gấp: chúi (rad, + = chúi trước), hạ hông (m ≥ 0); nén gối mỗi bước (m ≥ 0).</summary>
        public double StopPitch, StopDrop, StrikeDip;
        /// <summary>Dồn trọng tâm khi đứng: −1..1 (dấu = chân trụ), số lần đổi.</summary>
        public double SwapShift;
        public int SwapCount;
        /// <summary>Súng trễ: lệch vị trí (m) ngang/dọc/trước, nghiêng chúi (rad), lệch hướng (rad).</summary>
        public double GunDx, GunDy, GunDz, GunRx, GunRy;
        /// <summary>Giáp/túi nảy (m) dọc/trước và nghiêng (rad).</summary>
        public double PouchY, PouchZ, PouchPitch;
        /// <summary>Lảo đảo khi trúng chân: hạ hông (m ≥ 0), chúi, nghiêng (rad).</summary>
        public double StaggerDrop, StaggerPitch, StaggerRoll;
        /// <summary>Liếc đầu (rad, + = trái).</summary>
        public double HeadYaw;
        /// <summary>Tay thả (không súng): vung ra ngoài (rad) và cẳng tay trễ pha trái/phải (rad).</summary>
        public double ArmOut, ForeLagL, ForeLagR;

        private readonly Spring _stop = new Spring();
        private readonly Spring _dip = new Spring();
        private readonly Spring _gx = new Spring();
        private readonly Spring _gy = new Spring();
        private readonly Spring _gz = new Spring();
        private readonly Spring _gyaw = new Spring();
        private readonly Spring _py = new Spring();
        private readonly Spring _pz = new Spring();
        private readonly Spring _sDrop = new Spring();
        private readonly Spring _sPitch = new Spring();
        private readonly Spring _sRoll = new Spring();
        private readonly Spring _head = new Spring();

        private uint _rng = 1u;
        private double _periodBase, _breathPhase, _armScale;
        private double _swapT, _swapSide, _swap;
        private double _ax, _az, _sa, _pvx, _pvz, _pspd;
        private double _glT = 99, _glYaw;
        private bool _primed;

        public SecondaryMotion() { Reset(1u); }

        /// <summary>Đặt lại mọi trạng thái; seed khác nhau cho pha thở, nhịp đổi chân, biên độ vung tay khác nhau.</summary>
        public void Reset(uint seed)
        {
            _rng = seed == 0 ? 0x9E3779B9u : seed * 2654435761u + 12345u;
            if (_rng == 0) _rng = 1u;
            Rand(); Rand();
            _periodBase = BreathPeriodMin + BreathPeriodSpan * Rand();
            _breathPhase = Rand() * 2 * Math.PI;
            _armScale = 0.85 + 0.3 * Rand();
            _swapSide = Rand() < 0.5 ? -1 : 1;
            _swapT = SwapMinSec + (SwapMaxSec - SwapMinSec) * Rand() * Rand(); // lần đổi đầu lệch pha giữa các lính
            _swap = 0; SwapCount = 0;
            Fatigue = 0; _primed = false; _glT = 99; _glYaw = 0;
            _ax = _az = _sa = _pvx = _pvz = _pspd = 0;
            Spring[] all = { _stop, _dip, _gx, _gy, _gz, _gyaw, _py, _pz, _sDrop, _sPitch, _sRoll, _head };
            for (int i = 0; i < all.Length; i++) { all[i].X = 0; all[i].V = 0; }
            Breath = Math.Sin(_breathPhase);
            BreathAmp = 1;
            ChestPitch = ShoulderLift = HipTwist = ShoulderTwist = StopPitch = StopDrop = StrikeDip = SwapShift = 0;
            GunDx = GunDy = GunDz = GunRx = GunRy = PouchY = PouchZ = PouchPitch = 0;
            StaggerDrop = StaggerPitch = StaggerRoll = HeadYaw = ArmOut = ForeLagL = ForeLagR = 0;
        }

        private double Rand()
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            return (_rng & 0xFFFFFF) / 16777216.0;
        }

        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        private static void Follow(Spring s, double target, double stiff, double damp, double dt)
        {
            s.V += (-stiff * (s.X - target) - damp * s.V) * dt;
            s.X += s.V * dt;
        }

        /// <summary>Trúng chân: side dương = nghiêng sang phải (như HitReact rollV), power ~ 0,5–1,5.</summary>
        public void Stagger(double side, double power)
        {
            power = Clamp(power, 0, 2);
            _sDrop.V += 1.0 * power;
            _sPitch.V += 3.2 * power;
            _sRoll.V += 3.0 * power * (side > 0 ? 1 : side < 0 ? -1 : (Rand() < 0.5 ? -1 : 1));
        }

        /// <summary>Nghe/thấy nguồn tiếng súng ở góc yawLeft (rad, + = bên trái thân): liếc đầu về đó.</summary>
        public void Glance(double yawLeft, double strength)
        {
            _glYaw = Clamp(yawLeft, -HeadGlanceMax, HeadGlanceMax) * Clamp(strength, 0, 1);
            _glT = 0;
        }

        public void Update(in SecondaryIn i)
        {
            double dt = Math.Min(i.Dt, 0.05);
            if (dt <= 0) return;

            // Mệt: chạy nhanh tích dần, nghỉ thì hồi; thở nhanh và sâu hơn.
            double exert = Clamp(i.Speed / 5.5, 0, 1) * i.RunK * i.Go;
            Fatigue = Clamp(Fatigue + (exert > 0.6 ? FatigueRise * exert : -FatigueFall) * dt, 0, 1);
            double period = _periodBase * (1 - FatiguePeriodCut * Fatigue);
            _breathPhase += 2 * Math.PI * dt / period;
            if (_breathPhase > 2 * Math.PI) _breathPhase -= 2 * Math.PI;
            Breath = Math.Sin(_breathPhase);
            BreathAmp = (1 + FatigueAmpBoost * Fatigue) * (0.6 + 0.4 * (1 - i.Go));
            ChestPitch = -Breath * ChestPitchAmp * BreathAmp;
            ShoulderLift = Breath * ShoulderLiftAmp * BreathAmp;

            // Gia tốc cục bộ (lọc) từ vận tốc hệ thân.
            if (!_primed) { _pvx = i.LocalVx; _pvz = i.LocalVz; _pspd = i.Speed; _primed = true; }
            double k = Math.Min(1, dt * 12);
            _ax += (Clamp((i.LocalVx - _pvx) / dt, -30, 30) - _ax) * k;
            _az += (Clamp((i.LocalVz - _pvz) / dt, -30, 30) - _az) * k;
            _sa += (Clamp((i.Speed - _pspd) / dt, -40, 40) - _sa) * k;
            _pvx = i.LocalVx; _pvz = i.LocalVz; _pspd = i.Speed;

            // Xoắn hông–vai ngược nhau theo bước, lớn dần theo tốc độ.
            double sp = Math.Sin(i.Phase);
            double tw = (TwistBase + TwistRun * i.RunK) * i.Go;
            HipTwist = sp * tw;
            ShoulderTwist = -sp * tw * 1.2;

            // Khựng khi dừng gấp: giảm tốc mạnh từ tốc độ đáng kể → chúi về trước rồi bật lại, hông hạ.
            if (_sa < -StopDecelMin && i.Speed > 1.0) _stop.V += (-_sa - StopDecelMin) * 0.3 * dt;
            Gait.SpringStep(_stop, dt, 120, 12);
            _stop.X = Clamp(_stop.X, -StopPitchMax, StopPitchMax);
            StopPitch = _stop.X;
            StopDrop = Math.Abs(_stop.X) * StopDropGain;

            // Chạm đất: nén gối, giáp/túi nảy, súng nảy trễ.
            if (i.Strike)
            {
                double s = 0.4 + 0.6 * i.RunK;
                _dip.V += 45 * (0.0093 + 0.0205 * i.RunK); // đỉnh ≈ 5 mm (đi) … 16 mm (chạy); đỉnh lò xo ≈ 0,54 × hệ số
                _py.V -= 0.05 + 0.10 * i.RunK;
                _gy.V -= (0.12 + 0.18 * i.RunK) * s;
            }
            Gait.SpringStep(_dip, dt, 400, 30);
            StrikeDip = Clamp(_dip.X, 0, 0.02);

            Gait.SpringStep(_py, dt, 260, 14);
            Follow(_pz, Clamp(-0.0006 * _az, -PouchMax, PouchMax), 220, 14, dt);
            PouchY = Clamp(_py.X, -PouchMax, PouchMax);
            PouchZ = Clamp(_pz.X, -PouchMax, PouchMax);
            PouchPitch = PouchZ * 2;

            // Súng trễ: lệch ngược gia tốc, nảy theo bước, chậm hướng khi quay thân.
            Follow(_gx, Clamp(-0.0018 * _ax, -GunShiftMax, GunShiftMax), 180, 16, dt);
            Follow(_gz, Clamp(0.0018 * _az, -GunShiftMax, GunShiftMax), 180, 16, dt);
            Gait.SpringStep(_gy, dt, 220, 11);
            Follow(_gyaw, Clamp(-0.03 * i.YawRate, -GunRotMax, GunRotMax), 150, 14, dt);
            GunDx = Clamp(_gx.X, -GunShiftMax, GunShiftMax);
            GunDz = Clamp(_gz.X, -GunShiftMax, GunShiftMax);
            GunDy = Clamp(_gy.X, -GunShiftMax, GunShiftMax);
            GunRx = Clamp(GunDy * 2 + GunDz * 1.5, -GunRotMax, GunRotMax);
            GunRy = Clamp(_gyaw.X, -GunRotMax, GunRotMax);

            // Đứng yên: 4–8 s đổi chân trụ, chuyển mượt ~0,45 s; khi đang đi thì về 0.
            _swapT -= dt;
            if (_swapT <= 0)
            {
                _swapSide = -_swapSide;
                _swapT = SwapMinSec + (SwapMaxSec - SwapMinSec) * Rand();
                SwapCount++;
            }
            _swap += (_swapSide * Clamp(i.Calm, 0, 1) - _swap) * Math.Min(1, dt * 2.2);
            SwapShift = _swap;

            // Lảo đảo khi trúng chân.
            Gait.SpringStep(_sDrop, dt, 140, 10);
            Gait.SpringStep(_sPitch, dt, 110, 9);
            Gait.SpringStep(_sRoll, dt, 100, 8);
            StaggerDrop = Clamp(_sDrop.X, 0, StagDropMax);
            StaggerPitch = Clamp(_sPitch.X, -StagPitchMax, StagPitchMax);
            StaggerRoll = Clamp(_sRoll.X, -StagRollMax, StagRollMax);

            // Liếc đầu: lên nhanh, giữ ~1 s, buông dần.
            _glT += dt;
            double env = _glT < 0.25 ? _glT / 0.25 : _glT < 1.3 ? 1 : Math.Max(0, 1 - (_glT - 1.3) / 1.2);
            Follow(_head, _glYaw * env, 90, 14, dt);
            HeadYaw = Clamp(_head.X, -HeadGlanceMax, HeadGlanceMax);

            // Tay thả khi chạy: vung ra ngoài theo tốc độ (mỗi lính một biên độ), cẳng tay trễ pha khoảng 1,1 rad.
            ArmOut = (ArmOutBase + ArmOutRun * i.RunK) * i.Go * _armScale;
            double lag = ForeLagAmp * i.RunK * i.Go * _armScale;
            ForeLagL = lag * Math.Max(0, Math.Sin(i.Phase - 1.1));
            ForeLagR = lag * Math.Max(0, Math.Sin(i.Phase + Math.PI - 1.1));
        }
    }
}
