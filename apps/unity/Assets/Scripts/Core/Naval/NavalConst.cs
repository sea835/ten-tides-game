// Hải chiến: hằng số, thông số vũ khí, giáp (TS: packages/content/src/naval.ts 110-218, 147-163, 165-213; server naval.ts
// 1-185 cho các hằng riêng của server). Mã vũ khí, bộ phận giữ nguyên chuỗi của TS để đối chiếu vector.
using System.Collections.Generic;

namespace TenTides.Core.Naval
{
    /// <summary>Thông số một loại vũ khí (TS: NavalWeapon, NAVAL_WEAPONS naval.ts 110-140).</summary>
    public sealed class NavalWeapon
    {
        public readonly string Id, Name;
        /// <summary>Hồi nạp (giây) mỗi ụ; sát thương; bán kính nổ (m); sơ tốc (m/s); tầm (m) hay thời gian bay (s); độ tản (rad); khả năng cháy 0–1.</summary>
        public readonly double Reload, Damage, Splash, Speed, Range, Spread, Fire;

        public NavalWeapon(string id, string name, double reload, double damage, double splash, double speed, double range, double spread, double fire)
        {
            Id = id; Name = name; Reload = reload; Damage = damage; Splash = splash; Speed = speed; Range = range; Spread = spread; Fire = fire;
        }
    }

    public static class NavalWeapons
    {
        // naval.ts 129-139.
        public static readonly IReadOnlyDictionary<string, NavalWeapon> All = new Dictionary<string, NavalWeapon>
        {
            ["bbGun"] = new NavalWeapon("bbGun", "Pháo chính 406 ly", 7.5, 220, 9, 150, 1600, 0.007, 0.3),
            ["ddGun"] = new NavalWeapon("ddGun", "Pháo 127 ly", 4.5, 75, 5, 140, 1300, 0.006, 0.15),
            ["aa"] = new NavalWeapon("aa", "Pháo phòng không 40 ly", 0.11, 13, 0, 650, 700, 0.018, 0.01),
            ["torpedo"] = new NavalWeapon("torpedo", "Ngư lôi", 14, 450, 8, 25, 1200, 0, 0.3),
            ["gtorpedo"] = new NavalWeapon("gtorpedo", "Ngư lôi dẫn đường", 20, 380, 8, 21, 65, 0, 0.3),
            ["missile"] = new NavalWeapon("missile", "Tên lửa chống hạm", 22, 410, 10, 68, 28, 0, 0.7),
            ["depth"] = new NavalWeapon("depth", "Bom chìm", 8, 320, 15, 0, 0, 0, 0),
            ["decoy"] = new NavalWeapon("decoy", "Mồi nhử", 25, 0, 0, 0, 0, 0, 0),
            ["jetGun"] = new NavalWeapon("jetGun", "Pháo máy bay 20 ly", 0.07, 15, 0, 800, 600, 0.01, 0.02),
            ["bomb"] = new NavalWeapon("bomb", "Bom 500 kg", 22, 380, 11, 0, 0, 0, 0.6),
            ["rocket"] = new NavalWeapon("rocket", "Rocket máy bay", 0.3, 130, 5, 230, 1000, 0.012, 0.25),
        };

        public static NavalWeapon Of(string id) => All[id];
    }

    public static class NavalConst
    {
        /// <summary>Nửa cạnh biển (TS: NAVAL_HALF naval.ts 575).</summary>
        public const double Half = 1000;

        // Tản đạn pháo (naval.ts 147): lệch xa/gần theo tầm × range + base; ngang theo lateral × range + baseLateral.
        public const double GunRange = 0.06, GunLateral = 0.02, GunBase = 20, GunBaseLateral = 8;

        // naval.ts 150: máu đơn vị bay / chạy.
        public static readonly IReadOnlyDictionary<string, double> UnitHp = new Dictionary<string, double>
        {
            ["missile"] = 80, ["gtorpedo"] = 9999, ["torpedo"] = 9999, ["plane"] = 260, ["decoy"] = 9999,
        };

        /// <summary>Đạn phòng không, pháo máy bay bắn vào tàu: trầy (naval.ts 166).</summary>
        public const double SmallArmsShip = 3;
        /// <summary>Sô-na tàu khu trục (naval.ts 168).</summary>
        public const double Sonar = 620;

        // Máy bay tiêm kích bom (naval.ts 171-196).
        public const double JetMin = 48, JetMax = 112, JetCruise = 80, JetAccel = 14, JetTurn = 0.9, JetClimb = 0.85, JetCeiling = 420;
        public const double JetBombs = 3, JetCluster = 2, JetTorps = 1, JetRockets = 8, JetTorpAlt = 45, JetWingmen = 4, JetWingBombs = 2, JetWingRockets = 4;
        public const double JetWingDamage = 0.4, JetRespawn = 18, JetRearm = 90;

        // naval.ts 199, 201, 204-207.
        public const double ClusterBomblets = 8, ClusterScale = 0.32, ClusterSpread = 7;
        public const double RocketGravity = 1.5;
        public const double MissileTurn = 1.15;
        public const double GtorpedoTurn = 0.45;
        public const double TorpedoDepth = -2.2;

        // Tàu ngầm (naval.ts 213).
        public const double SubDepth = -9, SubShallow = -6, SubDeepest = -30, SubDeep = -16, SubRate = 2.2, SubAir = 60, SubRecharge = 0.6, SubTorpedo = 2;

        // Đám cháy (naval.ts 215).
        public const double FireGrow = 6, FireBurn = 3.4, FirePartBurn = 4, FireDouse = 34, FireReach = 5.5, FireSpread = 0.035, FireMax = 4;

        // naval.ts 217-218.
        public const double Respawn = 9;
        public const double Time = 15 * 60;

        // Server naval.ts 58-173: ngưỡng bot phòng không và tỉ lệ đạn phòng không trúng tên lửa.
        public const double AaVsMissile = 0.6;
        public const double AaMissileLucky = 0.06;
        public const double AaMissileDetect = 460;
    }
}

namespace TenTides.Core.Naval
{
    public static class NavalCombat
    {
        /// <summary>
        /// Giáp theo lớp tàu: hệ số sát thương nhận vào theo loại vũ khí (TS: armorOf naval.ts 156-163). Thiết giáp hạm vỏ dày;
        /// tàu khu trục nhỏ, nhanh; tàu ngầm vỏ mỏng.
        /// </summary>
        public static double ArmorOf(string cls, string weapon)
        {
            if (cls == "battleship") return weapon == "ddGun" ? 0.4 : weapon == "aa" || weapon == "jetGun" ? 0.4 : weapon == "bbGun" ? 0.85 : weapon == "torpedo" || weapon == "gtorpedo" ? 0.55 : weapon == "missile" ? 0.85 : 1;
            if (cls == "carrier") return weapon == "ddGun" ? 0.85 : 1;
            if (cls == "destroyer") return weapon == "bomb" ? 0.7 : weapon == "missile" ? 0.7 : 1;
            if (cls == "submarine") return weapon == "torpedo" || weapon == "gtorpedo" ? 1.1 : 1;
            return 1;
        }
    }
}
