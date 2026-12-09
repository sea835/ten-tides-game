using TenTides.Core.Fire;
using TenTides.Net.Schema;
using TenTides.UI;

namespace TenTides.Weapons
{
    /// <summary>
    /// Băng bó / túi y tế (phím 8, 9 do BattleShopController đọc và gửi gói <c>heal</c>, rồi gọi <see cref="BeginHeal"/>) phải huỷ lần nạp đạn đang dở như web:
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
        /// BattleShopController gọi sau khi gửi <c>heal</c> (nơi duy nhất đọc phím 8/9): bắt đầu đồng hồ băng bó và bỏ lần nạp dở.
        /// Trả true nếu đã bắt đầu.
        /// </summary>
        public bool BeginHeal(string kind, bool alive, bool inVehicle, int have, double hp)
        {
            return TryStartHeal(_fireState, kind, alive, inVehicle, have, hp, UnityEngine.Time.realtimeSinceStartupAsDouble * 1000.0);
        }

        /// <summary>
        /// Gọi mỗi khung từ Update (sau HandleInputActions): chỉ theo dõi máu để bị thương thì hết băng bó. Phím 8/9 không đọc ở đây
        /// (xem <see cref="BeginHeal"/>).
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
        }
    }
}
