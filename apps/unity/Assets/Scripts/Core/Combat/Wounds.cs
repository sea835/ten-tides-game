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

        /// <summary>Bên trúng: -1 trái, 0 giữa, 1 phải (của người bị trúng); tay, chân không bao giờ 0 (TS: hitSide).</summary>
        public static int HitSideOf(V3 p, BodyPose b, HitZone zone)
        {
            var (rx, rz) = HitBody.RightOf(b.RotY);
            double x;
            if (b.Prone)
            {
                var (_, _, c) = HitBody.ProneParts(b);
                x = (p.X - c.X) * rx + (p.Z - c.Z) * rz;
            }
            else
            {
                V3 sh = HitBody.LeanShift(b.RotY, b.Lean, b.Crouch, p.Y - b.Y);
                x = (p.X - b.X - sh.X) * rx + (p.Z - b.Z - sh.Z) * rz;
            }
            if (zone != HitZone.Arm && zone != HitZone.Leg && Math.Abs(x) <= WoundState.CenterHalf) return 0;
            return x < 0 ? -1 : 1;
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

    /// <summary>Luật vết thương theo bit của PlayerState.wounds (TS: wounds.ts WOUND, WOUND_BITS, woundSpeed...).</summary>
    public static class WoundState
    {
        /// <summary>TS: WOUND_BITS. Trái / phải là của chính người bị trúng.</summary>
        public static class Bits
        {
            public const int ArmL = 1 << 0;
            public const int ArmR = 1 << 1;
            public const int LegL = 1 << 2;
            public const int LegR = 1 << 3;
            public const int Torso = 1 << 4;
            public const int Tourniquet = 1 << 5;
            public const int LostArmL = 1 << 6;
            public const int LostArmR = 1 << 7;
            public const int LostLegL = 1 << 8;
            public const int LostLegR = 1 << 9;
            public const int BleedShift = 10;
            public const int BleedMask = 3 << 10;
        }

        // TS: wounds.ts WOUND.
        public const double ArmSway = 1.35;
        public const double ArmReload = 1.25;
        public const double LegSpeed = 0.8;
        public const double BothLegsSpeed = 0.65;
        public const double LostLegSpeed = 0.45;
        public const double TorsoBleed = 1;
        public const double TorsoBleedMax = 25;
        public const double TorsoFloor = 1;
        public const double LimbBleed = 3;
        public const double SeverDamage = 60;
        public const double SeverBlast = 40;
        public const double SeverShotgunRange = 8;
        public const double BlastWound = 15;
        public const double KnockdownDamage = 8;
        public const double KnockdownSeconds = 2;
        public const double TourniquetSelf = 3;
        public const double TourniquetMate = 1.5;
        public const double AidRange = 2;
        public const double DragSpeed = 0.5;
        public const double DragRange = 2;
        public const double DragBreak = 3;
        public const int BagSize = 12;
        public const double AttachSeconds = 1.2;
        public const double SightSeconds = 1.8;
        public const double MoveGrace = 0.4;
        public const double CenterHalf = 0.08;

        private const int Arms = Bits.ArmL | Bits.ArmR | Bits.LostArmL | Bits.LostArmR;
        private const int LostArms = Bits.LostArmL | Bits.LostArmR;
        private const int LostLegs = Bits.LostLegL | Bits.LostLegR;
        private const int Legs = Bits.LegL | Bits.LegR | LostLegs;

        public static int BleedLevel(int bits) => (bits & Bits.BleedMask) >> Bits.BleedShift;

        public static double WoundSpeed(int bits)
        {
            if ((bits & LostLegs) != 0) return LostLegSpeed;
            if ((bits & Bits.LegL) != 0 && (bits & Bits.LegR) != 0) return BothLegsSpeed;
            return (bits & (Bits.LegL | Bits.LegR)) != 0 ? LegSpeed : 1;
        }

        public static double WoundSway(int bits) => (bits & Arms) != 0 ? ArmSway : 1;
        public static double WoundReload(int bits) => (bits & Arms) != 0 ? ArmReload : 1;
        public static bool CanSprint(int bits) => (bits & Legs) == 0;
        public static bool CanJump(int bits) => (bits & LostLegs) == 0;
        public static bool CanTwoHand(int bits) => (bits & LostArms) == 0;
        public static bool CanClimb(int bits) => (bits & LostArms) == 0;
    }
}
