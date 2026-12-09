using TenTides.Core.Fire;
using TenTides.Net.Schema;
using TenTides.UI;

namespace TenTides.Weapons
{
    /// <summary>
    /// Băng bó / túi y tế (phím 8, 9, gói <c>heal</c> do BattleShopController gửi) phải huỷ lần nạp đạn đang dở như web:
    /// server bỏ nạp khi băng bó, máy mình bỏ theo để hoạt ảnh/chặn bắn khớp. Bị thương thì hết băng bó.
    /// // TS: apps/client/src/game/battle/Shooter.tsx dòng 301–317 (phím 8/9), 425–428 (bị thương), 510–521 (heal).
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Máu của mình ở khung trước (để biết vừa bị thương); âm = chưa có mẫu.</summary>
        private int _healLastHp = -1;

        /// <summary>Đang băng bó (đồng hồ HealUntil còn chạy).</summary>
        public bool IsHealing => _fireState.Gun.HealUntil > UnityEngine.Time.realtimeSinceStartupAsDouble * 1000.0;

        /// <summary>
        /// Luật web khi bấm 8/9: đủ điều kiện (BuyRules.CanHeal) thì bỏ lần nạp dở và bắt đầu đồng hồ băng bó theo
        /// thời lượng của món (băng gạc 2.5 s, hộp cứu thương 6 s). Trả true nếu đã bắt đầu.
        /// // TS: Shooter.tsx dòng 510–521.
        /// </summary>
        public static bool TryStartHeal(FireState state, string kind, bool alive, bool inVehicle, int have, double hp, double nowMs)
        {
            if (state == null || !BuyRules.CanHeal(kind, alive, inVehicle, have, hp)) return false;
            foreach (BuyConsumable h in BattleShopData.Heals)
            {
                if (h.Id != kind) continue;
                FireTrigger.StartHeal(state, h.Seconds, nowMs);
                return true;
            }
            return false;
        }

        /// <summary>Bị thương (máu giảm) trong lúc băng bó thì hết băng bó (web: tin hurt). Trả true nếu vừa huỷ.</summary>
        public static bool CancelHealIfHurt(FireState state, int lastHp, int hp, double nowMs)
        {
            if (state == null || lastHp < 0 || hp >= lastHp || state.Gun.HealUntil <= nowMs) return false;
            FireTrigger.CancelHealOnHurt(state);
            return true;
        }

        /// <summary>
        /// Gọi mỗi khung từ Update (sau HandleInputActions). Cùng phím và cùng luật với BattleShopController.TryHeal
        /// (khi cửa hàng mở, nhóm Player bị tắt nên không bấm được).
        /// </summary>
        private void HealStep(double nowMs, PlayerState me)
        {
            if (me == null || me.kit == null)
            {
                _healLastHp = -1;
                return;
            }

            CancelHealIfHurt(_fireState, _healLastHp, me.hp, nowMs);
            _healLastHp = me.hp;

            var input = playerMotor != null ? playerMotor.Input : null;
            if (input == null) return;

            bool inVehicle = !string.IsNullOrEmpty(me.vehicle);
            if (input.Player.Slot8.WasPressedThisFrame())
            {
                TryStartHeal(_fireState, BuyRules.KindBandage, me.alive, inVehicle, me.kit.bandage, me.hp, nowMs);
            }
            else if (input.Player.Slot9.WasPressedThisFrame())
            {
                TryStartHeal(_fireState, BuyRules.KindMedkit, me.alive, inVehicle, me.kit.medkit, me.hp, nowMs);
            }
        }
    }
}
