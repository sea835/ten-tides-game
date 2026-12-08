// Giáp và mũ (ARMOR / HELMETS trong battleItems.ts): phần sát thương bị chặn và độ bền còn lại.
// Port từ bước giáp trong BattleRoom.damage (apps/server/src/battle/BattleRoom.ts). Đó là hàm có trạng thái, nên chỉ phần số học được port.
using System;

namespace TenTides.Core.Weapons
{
    public sealed class ArmorStep
    {
        /// <summary>Sát thương còn lại sau khi giáp chặn.</summary>
        public double Amount;
        /// <summary>Độ bền còn lại của giáp / mũ; về 0 thì vỡ.</summary>
        public int Durability;
    }

    public static class ArmorRules
    {
        /// <summary>Làm tròn kiểu Math.round của JS (nửa lên), không phải làm tròn chẵn của Math.Round.</summary>
        public static double JsRound(double x) => JsMath.Round(x);

        /// <summary>
        /// Giáp chặn `absorb` phần sát thương; độ bền trừ round(blocked × 1,5) và không xuống dưới 0.
        /// </summary>
        public static ArmorStep Absorb(double amount, double absorb, int durability)
        {
            double blocked = amount * absorb;
            return new ArmorStep
            {
                Amount = amount - blocked,
                Durability = (int)Math.Max(0, durability - JsRound(blocked * 1.5)),
            };
        }

        /// <summary>HP mất đi: sát thương làm tròn, tối thiểu 1 (BattleRoom.damage).</summary>
        public static int HpLoss(double amount) => (int)Math.Max(1, JsRound(amount));
    }
}
