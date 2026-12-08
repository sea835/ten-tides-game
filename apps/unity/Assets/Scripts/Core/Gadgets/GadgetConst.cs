// Số liệu khí tài: packages/content/src/classes.ts dòng 135–151 (Adrenaline, M203, ống nhòm, hộp đạn, bao cát, mỏ lết,
// mìn chống tăng) và server BOX_HEAL (apps/server/src/battle/gadgets.ts dòng 51). Tên hằng đổi sang PascalCase.
namespace TenTides.Core.Gadgets
{
    public static class GadgetConst
    {
        // ADRENALINE {seconds 10, speed 1.25}
        public const double AdrenalineSeconds = 10;
        public const double AdrenalineSpeed = 1.25;

        // M203 {velocity 62, radius 4.2, damage 95, armor 140}
        public const double M203Velocity = 62;
        public const double M203Radius = 4.2;
        public const double M203Damage = 95;
        public const double M203Armor = 140;

        // SPOT {range 420, seconds 15, zoom 4}
        public const double SpotRange = 420;
        public const double SpotSeconds = 15;
        public const double SpotZoom = 4;

        // AMMO_BOX {radius 3, every 2, life 120, xpEvery 20}
        public const double AmmoBoxRadius = 3;
        public const double AmmoBoxEvery = 2;
        public const double AmmoBoxLife = 120;
        public const double AmmoBoxXpEvery = 20;

        // SANDBAG {w 1.8, h 1.0, d 0.55, ahead 1.4, max 3}
        public const double SandbagW = 1.8;
        public const double SandbagH = 1.0;
        public const double SandbagD = 0.55;
        public const double SandbagAhead = 1.4;
        public const int SandbagMax = 3;

        // REPAIR {rate 70, reach 2.2, xpPer 250}
        public const double RepairRate = 70;
        public const double RepairReach = 2.2;
        public const double RepairXpPer = 250;

        // AT_MINE {trigger 2.6, armor 650, radius 4, damage 70, arm 2}
        public const double AtMineTrigger = 2.6;
        public const double AtMineArmor = 650;
        public const double AtMineRadius = 4;
        public const double AtMineDamage = 70;
        public const double AtMineArm = 2;

        // BOX_HEAL (server gadgets.ts dòng 51): hồi cho người dưới cap máu trong radius, sau calm giây không giao tranh.
        public const double BoxHealRadius = 4;
        public const double BoxHealRate = 10;
        public const double BoxHealCap = 70;
        public const double BoxHealCalm = 2;
        public const double BoxHealEvery = 0.5;

        /// <summary>Server giữ thời gian chờ còn 90% (gadgets.ts dòng 193); máy mình dùng đủ 100% để khỏi bị server từ chối.</summary>
        public const double ServerCooldownFactor = 0.9;

        /// <summary>Phím rút khí tài (client gadgets.ts dòng 17).</summary>
        public const string KeyLabel = "0";
    }
}
