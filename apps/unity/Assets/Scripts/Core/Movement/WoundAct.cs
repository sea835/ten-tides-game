using TenTides.Core.Combat;

namespace TenTides.Core.Movement
{
    /// <summary>Việc mà phím E (giữ) đang làm cho vết thương.</summary>
    public enum WoundAct { None, AidSelf, AidMate, Drag, Repair }

    /// <summary>Đọc bit wounds cho dáng và cho phím E. Bên: +1 trái, -1 phải (cùng quy ước Limp), 0 là không.</summary>
    public static class WoundActRules
    {
        private const int LostLimbs = WoundState.Bits.LostArmL | WoundState.Bits.LostArmR | WoundState.Bits.LostLegL | WoundState.Bits.LostLegR;

        private static int Side(int bits, int left, int right) => (bits & left) != 0 ? 1 : (bits & right) != 0 ? -1 : 0;

        public static int LostLegSide(int bits) => Side(bits, WoundState.Bits.LostLegL, WoundState.Bits.LostLegR);
        public static int LostArmSide(int bits) => Side(bits, WoundState.Bits.LostArmL, WoundState.Bits.LostArmR);
        public static int HurtLegSide(int bits) => Side(bits, WoundState.Bits.LegL, WoundState.Bits.LegR);

        /// <summary>Chỉ chi đã mất mới chảy máu cần garô (thân thì băng bó).</summary>
        public static bool LimbBleeding(int bits) =>
            (bits & LostLimbs) != 0 && (bits & WoundState.Bits.Tourniquet) == 0 && WoundState.BleedLevel(bits) > 0;

        /// <summary>Mất tay hay đang kéo người thì chỉ bắn được súng lục (server cũng từ chối).</summary>
        public static bool CanFire(string weaponClass, int bits, bool dragging) =>
            weaponClass == "pistol" || (WoundState.CanTwoHand(bits) && !dragging);

        /// <summary>Ưu tiên: garô mình &gt; lên xe &gt; garô đồng đội &gt; kéo &gt; sửa máy phát.</summary>
        public static WoundAct Pick(bool selfBleeding, bool vehicleNear, bool mateToAid, bool mateToDrag, bool generatorNear = false)
        {
            if (selfBleeding) return WoundAct.AidSelf;
            if (vehicleNear) return WoundAct.None;
            if (mateToAid) return WoundAct.AidMate;
            return mateToDrag ? WoundAct.Drag : generatorNear ? WoundAct.Repair : WoundAct.None;
        }
    }
}
