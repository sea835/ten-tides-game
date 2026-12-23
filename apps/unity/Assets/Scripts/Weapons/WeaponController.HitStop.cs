using TenTides.Core.Protocol;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Hitstop của súng trên tay (U3a): hạ gục bằng súng khoá nòng (awm, kar98k) khựng viewmodel 40 ms ở 0,15.
    /// Chỉ nhân vào dt của <c>WeaponViewModel.UpdateViewModel</c>; camera, di chuyển, HUD, âm thanh không bị nhân.
    /// </summary>
    public sealed partial class WeaponController
    {
        private readonly HitStopClock _hitStop = new HitStopClock();

        /// <summary>Hook từ HandleServerHit: ghi khựng theo tin `hit` của server.</summary>
        private void OnHitStopServerHit(HitMessage h)
        {
            double nowMs = Time.realtimeSinceStartupAsDouble * 1000.0;
            _hitStop.OnServerHit(h.kind, h.crew.HasValue, _fireState.Gun.Weapon, _fireState.Gun.LastShot, nowMs, h.head == 1);
        }

        /// <summary>Hook từ Update: dt cho viewmodel sau khi nhân hệ số khựng.</summary>
        private float HitStopDt(double nowMs, float rawDt)
        {
            return _hitStop.ScaledDt(nowMs, rawDt);
        }
    }
}
