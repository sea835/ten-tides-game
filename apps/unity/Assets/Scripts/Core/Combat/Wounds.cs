// Port packages/content/src/wounds.ts: sát thương đạn theo bộ phận (đầu/cổ/ngực/bụng/tay/chân) và năng lượng còn lại
// (SERVER-RULES-1209). Server quyết; client dùng để đoán trước (dấu trúng, số sát thương). Vector: CoreTests~/Vectors/combat.json.
using System;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;

namespace TenTides.Core.Combat
{
    /// <summary>Bộ phận trúng đạn (TS: HitZone).</summary>
    public enum HitZone { Head, Neck, Chest, Stomach, Arm, Leg }

    /// <summary>Giáp đỡ bộ phận nào (TS: zoneArmor).</summary>
    public enum ZoneArmor { None, Helmet, Vest }

    public static class Wounds
    {
        // TS: wounds.ts ZONE_MULT — hệ số theo cỡ đạn (Heavy, Rifle, Light, Pellet) cho cổ, ngực, bụng, tay, chân.
        private static readonly double[][] ZoneMultArr =
        {
            new[] { 1.6, 1, 0.95, 0.7, 0.8 },
            new[] { 1.5, 1, 0.9, 0.6, 0.7 },
            new[] { 1.4, 1, 0.85, 0.55, 0.6 },
            new[] { 1.3, 1, 0.9, 0.7, 0.75 },
        };

        // TS: wounds.ts ZONE_GEOMETRY.
        public const double NeckY = 1.4;
        public const double ChestY = 1.08;
        public const double StomachY = 0.88;
        public const double ArmSide = 0.2;
        public const double ArmLow = 0.88;
        public const double ProneChest = 0.35;
        public const double ProneStomach = 0.6;
        public const double ProneNeck = 0.3;

        /// <summary>Đạn còn ≥ chừng này phần động năng thì gây đủ sát thương (TS: ENERGY_FULL).</summary>
        public const double EnergyFull = 0.7;

        /// <summary>Hệ số trong bảng (không phải đầu) theo cỡ đạn.</summary>
        public static double TableMult(Caliber cal, HitZone zone)
        {
            if (zone == HitZone.Head) throw new ArgumentException("đầu dùng Headshot của súng");
            return ZoneMultArr[(int)cal][(int)zone - 1];
        }

        /// <summary>Độ cao chuẩn khi đứng ứng với độ cao h ở tư thế ngồi xổm (TS: standEquivalent).</summary>
        private static double StandEquivalent(double h, bool crouch)
        {
            if (!crouch) return h;
            double hipS = HitBody.LeanHipStand;
            double hipC = HitBody.LeanHipCrouch;
            if (h <= hipC) return (h * hipS) / hipC;
            return hipS + ((h - hipC) * (1.62 - hipS)) / (1.12 - hipC);
        }

        /// <summary>Bộ phận trúng của điểm p trên thân tư thế b; head là kết quả trúng đầu của CheckBodyPoint (TS: hitZone).</summary>
        public static HitZone HitZoneOf(V3 p, BodyPose b, bool head)
        {
            if (head) return HitZone.Head;
            if (b.Prone)
            {
                var (hc, _, c) = HitBody.ProneParts(b);
                double fx = Math.Sin(b.RotY);
                double fz = Math.Cos(b.RotY);
                double back = -((p.X - c.X) * fx + (p.Z - c.Z) * fz);
                if (back < 0) return JsMath.Hypot(p.X - hc.X, p.Y - hc.Y, p.Z - hc.Z) < ProneNeck ? HitZone.Neck : HitZone.Arm;
                if (back < ProneChest) return HitZone.Chest;
                if (back < ProneStomach) return HitZone.Stomach;
                return HitZone.Leg;
            }
            double h = p.Y - b.Y;
            V3 sh = HitBody.LeanShift(b.RotY, b.Lean, b.Crouch, h);
            var (rx, rz) = HitBody.RightOf(b.RotY);
            double side = Math.Abs((p.X - b.X - sh.X) * rx + (p.Z - b.Z - sh.Z) * rz);
            double e = StandEquivalent(h, b.Crouch);
            if (side > ArmSide && e >= ArmLow) return HitZone.Arm;
            if (e >= NeckY) return HitZone.Neck;
            if (e >= ChestY) return HitZone.Chest;
            if (e >= StomachY) return HitZone.Stomach;
            return HitZone.Leg;
        }

        /// <summary>Súng bắn tỉa: tay, chân luôn mất chừng này máu trong tầm hiệu quả (TS: SNIPER_LIMB).</summary>
        public const double SniperLimb = 90;

        /// <summary>Hệ số sát thương của bộ phận zone với súng def (TS: zoneMult).</summary>
        public static double ZoneMult(WeaponDef def, HitZone zone)
        {
            if (zone == HitZone.Head) return def.Headshot;
            if (def.Class == "sniper" && (zone == HitZone.Arm || zone == HitZone.Leg)) return SniperLimb / def.Damage;
            double m = TableMult(Ballistics.CaliberOf(def.Ammo, def.Pellets), zone);
            return zone == HitZone.Neck ? Math.Min(def.Headshot, m) : m;
        }

        /// <summary>Giáp nào đỡ bộ phận này: mũ cho đầu, áo giáp cho ngực và bụng (TS: zoneArmor).</summary>
        public static ZoneArmor ArmorOf(HitZone zone)
        {
            if (zone == HitZone.Head) return ZoneArmor.Helmet;
            if (zone == HitZone.Chest || zone == HitZone.Stomach) return ZoneArmor.Vest;
            return ZoneArmor.None;
        }

        /// <summary>Hệ số sát thương theo năng lượng còn lại ở quãng s (TS: energyFactor).</summary>
        public static double EnergyFactor(double velocity, double s)
        {
            double e = BulletPhysics.BulletEnergy(velocity, s);
            return e >= EnergyFull ? 1 : Math.Sqrt(e / EnergyFull);
        }

        /// <summary>Hệ số sát thương theo cự ly: tầm hiệu quả × năng lượng còn lại (TS: damageAt).</summary>
        public static double DamageAt(WeaponDef def, double s) => WeaponRules.Falloff(def, s) * EnergyFactor(def.Velocity, s);

        /// <summary>Sát thương một viên trúng bộ phận zone ở quãng s, qua các lớp xuyên còn through (TS: shotDamage).</summary>
        public static double ShotDamage(WeaponDef def, double s, HitZone zone, double through = 1) =>
            def.Damage * DamageAt(def, s) * ZoneMult(def, zone) * through;
    }
}
