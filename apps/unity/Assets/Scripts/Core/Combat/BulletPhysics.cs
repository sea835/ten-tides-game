// Port packages/content/src/battleItems.ts (phần đường đạn và HITBOX): quỹ đạo đạn, rocket tăng tốc, thân người.
// Client và server gọi cùng hàm này nên kiểm tra trúng khớp nhau.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Combat
{
    /// <summary>Động cơ rocket: sơ tốc ra ống rồi tăng tốc đều tới Vmax (TS: Boost).</summary>
    public readonly struct Boost
    {
        public readonly double Vmax;
        public readonly double Accel;
        public Boost(double vmax, double accel) { Vmax = vmax; Accel = accel; }
    }

    public enum HitPart { Head, Body }

    public static class BulletPhysics
    {
        /// <summary>Gia tốc trọng trường kéo đạn xuống (m/s²).</summary>
        public const double BulletGravity = 9.81;

        public static V3 BulletAt(V3 o, V3 d, double velocity, double s)
        {
            double t = s / velocity;
            return new V3(o.X + d.X * s, o.Y + d.Y * s - 0.5 * BulletGravity * t * t, o.Z + d.Z * s);
        }

        /// <summary>Đạn rơi bao nhiêu mét so với đường thẳng khi đã bay s mét.</summary>
        public static double BulletDrop(double velocity, double s)
        {
            double t = s / velocity;
            return 0.5 * BulletGravity * t * t;
        }

        /// <summary>Chia đường đạn thành các mốc s từ 0 tới max.</summary>
        public static List<double> BulletSteps(double velocity, double max)
        {
            // Đạn nhanh thì đoạn dài hơn; sai lệch giữa dây cung và cung dưới 2 cm.
            double seg = Math.Max(12, Math.Min(60, velocity / 18));
            var output = new List<double> { 0 };
            for (double s = seg; s < max; s += seg) output.Add(s);
            output.Add(max);
            return output;
        }

        /// <summary>Thời gian (giây) để đạn đi được s mét (có động cơ rocket nếu boost).</summary>
        public static double FlightTime(double velocity, double s, Boost? boost = null)
        {
            if (boost == null || boost.Value.Vmax <= velocity || boost.Value.Accel <= 0) return s / velocity;
            double accel = boost.Value.Accel;
            double tb = (boost.Value.Vmax - velocity) / accel;
            double sb = velocity * tb + 0.5 * accel * tb * tb;
            if (s <= sb) return (-velocity + Math.Sqrt(velocity * velocity + 2 * accel * s)) / accel;
            return tb + (s - sb) / boost.Value.Vmax;
        }

        /// <summary>Ngược lại của FlightTime: sau t giây đạn đã đi được bao nhiêu mét.</summary>
        public static double FlightDistance(double velocity, double t, Boost? boost = null)
        {
            if (boost == null || boost.Value.Vmax <= velocity || boost.Value.Accel <= 0) return t * velocity;
            double accel = boost.Value.Accel;
            double tb = (boost.Value.Vmax - velocity) / accel;
            if (t <= tb) return velocity * t + 0.5 * accel * t * t;
            return velocity * tb + 0.5 * accel * tb * tb + (t - tb) * boost.Value.Vmax;
        }

        /// <summary>Như BulletAt nhưng tính cả động cơ rocket: rơi g·t²/2 với t là thời gian bay thật tới s.</summary>
        public static V3 ProjectileAt(V3 o, V3 d, double velocity, double s, Boost? boost = null)
        {
            if (boost == null) return BulletAt(o, d, velocity, s);
            double t = FlightTime(velocity, s, boost);
            return new V3(o.X + d.X * s, o.Y + d.Y * s - 0.5 * BulletGravity * t * t, o.Z + d.Z * s);
        }

        /// <summary>Đạn của khẩu này rơi bao nhiêu mét ở cự ly s (rocket tính cả tăng tốc).</summary>
        public static double WeaponDrop(double velocity, double s, Boost? boost = null)
        {
            double t = FlightTime(velocity, s, boost);
            return 0.5 * BulletGravity * t * t;
        }

        /// <summary>Chiều cao thân người (m) khi đứng / ngồi xổm.</summary>
        public static double HitboxHeight(bool crouch) => crouch ? 1.12 + Hitbox.HeadR : 1.62 + Hitbox.HeadR;

        /// <summary>Phân loại điểm trúng: ngưỡng là đáy cầu đầu (headY − headR). claim "head" mới có thể thành head.</summary>
        public static HitPart HitPartOf(bool claimHead, double py, double targetY, bool crouch)
        {
            if (!claimHead) return HitPart.Body;
            double headBottom = targetY + (crouch ? Hitbox.HeadYCrouch : Hitbox.HeadYStand) - Hitbox.HeadR;
            return py >= headBottom ? HitPart.Head : HitPart.Body;
        }
    }

    /// <summary>Thân người dùng chung client và server (TS: HITBOX).</summary>
    public static class Hitbox
    {
        public const double HeadR = 0.15;
        public const double HeadYStand = 1.62;
        public const double HeadYCrouch = 1.12;
        public const double BodyR = 0.3;
        public const double BodyTopStand = 1.46;
        public const double BodyTopCrouch = 0.98;
        public const double SlackXZ = 1.6;
        public const double SlackDown = 0.5;
        public const double SlackUp = 0.5;
        public const double WallSlack = 0.6;
    }
}
