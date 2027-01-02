using TenTides.Core.Combat;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Rung tay nhẹ khi nhìn qua ống: xoay camera thật theo <see cref="ScopeSway"/>. Không còn hơi thở / nín thở (bỏ 2026-12-23).
    /// Áp TRƯỚC khi ghi tư thế nhắm sạch (<c>FeelApplyView</c>), nên lắc ảnh hưởng đường đạn như web (stance.swayYaw/Pitch xoay camera
    /// trước khi bắn). Chỉ có khi nhìn qua ống có kính và đã đưa súng lên (AdsT &gt; 0,6).
    /// // TS: apps/client/src/game/battle/Shooter.tsx dòng 738–757; apps/client/src/game/LocalPlayer.tsx dòng 1105–1108
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Góc lắc đang áp lên camera (độ; yaw, pitch), cho test/chẩn đoán.</summary>
        public Vector2 ScopeSwayDeg { get; private set; }

        /// <summary>Không qua ống mà tay bị thương: rung bằng chừng này phần rung ống.</summary>
        private const float WoundHipSway = 0.35f;

        /// <summary>Biên độ lắc (rad) cho tư thế hiện tại; 0 khi không nhìn qua ống (trừ khi tay bị thương).</summary>
        private float ScopeSwayAmplitude()
        {
            bool scopedNow = _stance.FirstPerson && _stance.Aiming && _stance.Scoped && _stance.AdsT > ScopeBreath.ScopedAdsT;
            float wound = (float)WoundState.WoundSway(WoundBits);
            if (!scopedNow && !(wound > 1f && _stance.FirstPerson))
            {
                return 0f;
            }

            return ScopeSway.Amplitude(_stance.Prone, _stance.Crouching, _stance.Moving) * wound * (scopedNow ? 1f : WoundHipSway);
        }

        /// <summary>Xoay camera theo lắc tay (gọi trong LateUpdate, sau punch của Core Recoil, trước khi ghi tư thế nhắm sạch).</summary>
        private void ScopeSwayApplyView(Camera cam)
        {
            float amp = ScopeSwayAmplitude();
            if (amp <= 0f)
            {
                ScopeSwayDeg = Vector2.zero;
                return;
            }

            ScopeSway.Angles((float)Time.realtimeSinceStartupAsDouble, amp, out float yawRad, out float pitchRad);
            ScopeSwayDeg = new Vector2(yawRad, pitchRad) * Mathf.Rad2Deg;
            cam.transform.rotation *= Quaternion.Euler(-ScopeSwayDeg.y, ScopeSwayDeg.x, 0f);
        }
    }
}
