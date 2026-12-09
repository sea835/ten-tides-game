// Tiếng đạn bay ngang tai (client/src/game/sound/guns.ts playBulletWhiz dòng 1249–1291, acoustics.ts flybyTiming dòng 73–89):
// loại tiếng (nứt siêu thanh / rít cận âm / "chát" sát tai), lúc tới tai và mức từng lớp. Bản này không cấp phát (struct).
//
// Thêm so với web (B-AUD-7, ghi rõ): tuỳ chọn `drag` tính vận tốc và thời gian bay thật theo lực cản (BulletPhysics,
// SERVER-RULES-1209): đạn cận âm lúc tới điểm gần tai thì không còn tiếng nứt; drag = false thì khớp đúng flybyTiming của TS.
using System;
using TenTides.Core.Combat;

namespace TenTides.Core.Audio
{
    /// <summary>Kết quả <see cref="GunSoundFlyby.Plan"/>.</summary>
    public struct FlybyPlan
    {
        public FlybyZone Zone;
        /// <summary>Có tiếng nứt siêu thanh (đạn nhanh hơn âm thanh lúc bay ngang, không giảm thanh).</summary>
        public bool Supersonic;
        /// <summary>Lúc tiếng nứt / rít tới tai (giây kể từ lúc bắn).</summary>
        public double CrackDelay;
        /// <summary>Lúc tiếng nổ đầu nòng tới tai (giây).</summary>
        public double ReportDelay;
        /// <summary>Vận tốc đạn ở điểm gần tai (m/s).</summary>
        public double SpeedAt;
        /// <summary>Mức chung của tiếng (TS dòng 1260).</summary>
        public double Level;
        /// <summary>Độ gần cho tiếng rít (0 ở 4 m) và cho tiếng nứt (0 ở 12 m).</summary>
        public double Near, CrackNear;
        /// <summary>Sát tai (dưới 1 m).</summary>
        public bool Snap;
        /// <summary>Có tiếng rít (dưới 4 m).</summary>
        public bool Whizzes;
        /// <summary>Mức tiếng rít so với Level (TS dòng 1284).</summary>
        public double WhizzLevel;
        /// <summary>Độ "gắt" theo số Mach 0,2–1 (TS dòng 1271).</summary>
        public double Mach;
        /// <summary>Nhân độ lệch trái phải (TS dòng 1254: 1,6 sát tai, 1,3 còn lại).</summary>
        public double PanBoost;
    }

    public static class GunSoundFlyby
    {
        /// <summary>Tầm nghe tiếng đạn bay và ref (TS: spatial(at, 30, 3)).</summary>
        public const double Range = 30;
        public const double Ref = 3;

        private static double Clamp(double v, double a, double b) => Math.Max(a, Math.Min(b, v));

        /// <summary>
        /// Thời điểm và loại tiếng, như Acoustics.FlybyTiming (TS: flybyTiming) khi drag = false. drag = true: vận tốc ở điểm gần
        /// tai = BulletSpeed(v0, along), thời gian bay = BulletTime(v0, along).
        /// </summary>
        public static void Timing(double along, double miss, bool passes, double shooterDist, double velocity, bool suppressed, bool drag,
            ref FlybyPlan o, double minAlong = 4)
        {
            double a = Math.Max(0, along);
            double speedAt = drag ? BulletPhysics.BulletSpeed(velocity, a) : velocity;
            double flight = drag ? BulletPhysics.BulletTime(velocity, a) : a / Math.Max(1, velocity);
            bool supersonic = speedAt > Acoustics.SpeedOfSound && !suppressed;
            double reportDelay = Math.Min(Acoustics.MaxSoundDelay, Math.Max(0, shooterDist) / Acoustics.SpeedOfSound);
            double crackDelay = flight + miss / Acoustics.SpeedOfSound;
            if (supersonic) crackDelay = Math.Min(crackDelay, Math.Max(0, reportDelay - 0.02));
            else crackDelay = Math.Min(crackDelay, Acoustics.MaxSoundDelay);
            FlybyZone zone = FlybyZone.None;
            if (along > minAlong)
            {
                if (miss < Acoustics.SnapRange) zone = FlybyZone.Snap;
                else if (miss < Acoustics.WhizRange) zone = FlybyZone.Whiz;
                else if (supersonic && passes && miss < Acoustics.CrackRange) zone = FlybyZone.Crack;
            }
            o.Zone = zone;
            o.Supersonic = supersonic;
            o.CrackDelay = crackDelay;
            o.ReportDelay = reportDelay;
            o.SpeedAt = speedAt;
        }

        /// <summary>
        /// Mức các lớp (TS: playBulletWhiz dòng 1252–1286). `gain` là spatial(at, 30, 3).gain; `velocity` dùng cho độ gắt.
        /// Trả false nếu không có tiếng (cận âm và xa hơn 4 m).
        /// </summary>
        public static bool Levels(double miss, double gain, bool supersonic, double velocity, ref FlybyPlan o)
        {
            o.Snap = miss < Acoustics.SnapRange;
            o.PanBoost = o.Snap ? 1.6 : 1.3;
            o.Near = Clamp(1 - miss / Acoustics.WhizRange, 0, 1);
            o.CrackNear = Clamp(1 - miss / Acoustics.CrackRange, 0, 1);
            o.Whizzes = miss < Acoustics.WhizRange;
            o.Mach = Clamp((velocity - Acoustics.SpeedOfSound) / 450, 0.2, 1);
            if (!supersonic && !o.Whizzes)
            {
                o.Level = 0;
                o.WhizzLevel = 0;
                return false;
            }
            o.Level = (supersonic ? 0.3 + 0.9 * o.CrackNear * o.CrackNear : 0.35 + 0.75 * o.Near * o.Near)
                * Clamp(gain * 1.6, 0.3, 1) * (o.Snap ? 1.25 : 1);
            o.WhizzLevel = o.Whizzes ? (supersonic ? 0.35 : 0.9) * (0.5 + 0.5 * o.Near) : 0;
            return true;
        }
    }
}
