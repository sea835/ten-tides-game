// Quy tắc súng dùng chung client/server (đường đạn, HITBOX ở Combat.BulletPhysics): giảm sát thương theo cự ly, vùng trúng, Minigun, hằng số.
// Port từ packages/content/src/battleItems.ts và streaks.ts (minigunRpm). Giữ đúng thứ tự phép tính để khớp bit với TS.
// Sát thương một viên theo bộ phận và năng lượng (SERVER-RULES-1209) ở Combat.Wounds; HitAmount chỉ gọi lại.
using System;
using System.Collections.Generic;
using TenTides.Core;

namespace TenTides.Core.Weapons
{
    public static class WeaponRules
    {
        /// <summary>Hộp đạn kép: lần "lật băng" mất chừng này phần thời gian thay thường.</summary>
        public const double DualMagReload = 0.5;

        /// <summary>Thời gian ngắm mặc định theo nhóm súng (giây).</summary>
        public static double AdsTimeByClass(string cls)
        {
            switch (cls)
            {
                case "pistol": return 0.12;
                case "smg": return 0.15;
                case "ar": return 0.2;
                case "lmg": return 0.32;
                case "dmr": return 0.27;
                case "sniper": return 0.38;
                case "shotgun": return 0.18;
                case "launcher": return 0.3;
                default: throw new ArgumentException("nhóm súng lạ: " + cls);
            }
        }

        /// <summary>adsTime: `ads` nếu súng có, không thì theo nhóm.</summary>
        public static double AdsTime(WeaponDef def) => def.Ads ?? AdsTimeByClass(def.Class);

        /// <summary>Đạn bay tối đa bao xa (m).</summary>
        public static double MaxRangeOf(WeaponDef def) => Math.Min(600, def.Range * 3);

        /// <summary>Sát thương giảm theo cự ly: đủ trong tầm, giảm dần còn một nửa ở gấp đôi tầm.</summary>
        public static double Falloff(WeaponDef def, double distance)
        {
            if (distance <= def.Range) return 1;
            return Math.Max(0.5, 1 - ((distance - def.Range) / def.Range) * 0.5);
        }

        /// <summary>
        /// Sát thương một viên trúng bộ phận zone (BattleRoom.shootRays, luật 09/12): damage × falloff × năng lượng còn lại ×
        /// hệ số bộ phận × hệ số xuyên / nảy. `through` do ballistics (xuyên vách, nảy) cung cấp; 1 nếu không qua vật nào.
        /// </summary>
        // TS: wounds.ts shotDamage; BattleRoom.ts dòng 1393–1397.
        public static double HitAmount(WeaponDef def, double distance, Combat.HitZone zone, double through) =>
            Combat.Wounds.ShotDamage(def, distance, zone, through);

        /// <summary>
        /// Dạng cũ đầu / thân: thân tính như ngực (hệ số 1). Chỉ dùng khi không biết điểm trúng; có điểm thì dùng
        /// Wounds.HitZoneOf rồi gọi bản theo bộ phận.
        /// </summary>
        public static double HitAmount(WeaponDef def, double distance, bool head, double through) =>
            HitAmount(def, distance, head ? Combat.HitZone.Head : Combat.HitZone.Chest, through);

        // ---- Minigun (streaks.ts) ----
        public const double MinigunSpinup = 450;
        public const double MinigunRamp = 700;
        public const double MinigunStart = 0.45;
        public const double MinigunIdle = 300;

        /// <summary>Tốc độ bắn (phát/phút) của Minigun sau `ms` mili giây kể từ phát đầu của loạt.</summary>
        public static double MinigunRpm(double rpm, double ms)
        {
            double k = Math.Min(1, Math.Max(0, ms) / MinigunRamp);
            return rpm * (MinigunStart + (1 - MinigunStart) * k);
        }

        // ---- Hằng số đòn đánh / ném (battleItems.ts, combat.ts) ----
        /// <summary>Dao (MELEE): tầm với, sát thương, đâm sau lưng nhân đôi, thời gian hồi.</summary>
        public static readonly MeleeSpec Melee = new MeleeSpec { Range = 2.4, Damage = 50, Backstab = 2, Cooldown = 0.7 };
        /// <summary>Tay không (FISTS trong combat.ts): không có đâm sau lưng, nên để Backstab = 1 (không nhân).</summary>
        public static readonly MeleeSpec Fists = new MeleeSpec { Range = 1.6, Damage = 5, Backstab = 1, Cooldown = 0.5 };
        /// <summary>Lựu đạn (FRAG): cầu chì, bán kính, sát thương tối đa ở tâm.</summary>
        public static readonly FragSpec Frag = new FragSpec { Fuse = 3.5, Radius = 8, Damage = 120 };
        /// <summary>Mìn (MINE): kích hoạt, sẵn sàng sau Arm giây, bán kính, sát thương.</summary>
        public static readonly MineSpec Mine = new MineSpec { Trigger = 1.2, Arm = 2, Radius = 5, Damage = 150 };

        public sealed class MeleeSpec
        {
            public double Range;
            public double Damage;
            /// <summary>Nhân sát thương khi đâm sau lưng (1 = không nhân).</summary>
            public double Backstab = 1;
            public double Cooldown;
        }

        public sealed class FragSpec
        {
            public double Fuse;
            public double Radius;
            public double Damage;
        }

        public sealed class MineSpec
        {
            public double Trigger;
            public double Arm;
            public double Radius;
            public double Damage;
        }
    }
}
