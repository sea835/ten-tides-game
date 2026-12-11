using TenTides.Core.Audio;
using TenTides.Settings;

namespace TenTides.Weapons
{
    /// <summary>
    /// Rung màn hình khi đạn sượt (B-GUN-7, phần còn lại): zone "snap" (dưới 1 m) cộng 0,16 (trần 0,5) đúng lúc tiếng nứt tới
    /// (trễ <c>crackDelay</c>), zone "whiz" trượt dưới 2 m cộng 0,04 (trần 0,4). Chỉ gọi khi mình còn sống (người gọi đã kiểm).
    /// Số đo ở <see cref="FeelMath.WhizShakeFor"/>; <see cref="FeelBus"/> giữ hàng đợi, CameraDirector phát khi đến hạn.
    /// Móc: một dòng trong WeaponController.Audio.cs (TryPlayRemoteFlyby, cạnh SuppressionBus.NotifyWhiz).
    /// // TS: apps/client/src/game/battle/Effects.tsx dòng 929–939
    /// </summary>
    public sealed partial class WeaponController
    {
        private void FeelWhizShake(FlybyZone zone, float missMeters, float crackDelaySec)
        {
            GameSettingsData s = GameSettings.Current;
            float amount = FeelMath.WhizShakeFor(zone == FlybyZone.Snap, zone == FlybyZone.Whiz, missMeters, true, in s, out float cap);
            if (amount <= 0f)
            {
                return;
            }

            // Web: chỉ "snap" trễ theo tiếng nứt (khi trễ > 30 ms); "whiz" cộng ngay.
            float delay = zone == FlybyZone.Snap && crackDelaySec > 0.03f ? crackDelaySec : 0f;
            FeelBus.NotifyWhizShake(amount, cap, delay);
        }
    }
}
