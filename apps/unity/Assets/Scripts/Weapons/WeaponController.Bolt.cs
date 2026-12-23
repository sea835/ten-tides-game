using System;
using TenTides.Audio;
using TenTides.Core.Audio;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Input;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Súng lên đạn chậm (bắn tỉa): (1) tâm ngắm hồi về chỗ cũ nhanh sau mỗi phát (<see cref="FireRecoil.SettleSlowGun"/>), không chĩa lên
    /// trời; (2) chu trình khoá nòng (<see cref="BoltCycle"/>): ống ngắm nhún / nghiêng theo từng nhịp kéo khoá và bốn nhịp tiếng
    /// (nâng – kéo – đẩy – hạ) khớp hoạt ảnh tay trong <see cref="WeaponViewModel"/>.
    /// Hook: <c>BoltApplyView</c> + <c>BoltSettleStep</c> trong WeaponController.Feel.cs, <c>ScheduleBoltAudio</c> trong WeaponController.Audio.cs.
    /// </summary>
    public sealed partial class WeaponController
    {
        private static readonly GunFoleyEvent[] BoltBuf = new GunFoleyEvent[4];

        /// <summary>Độ nhún tối đa của ống ngắm (độ) khi ngắm ống: nghiêng khi nâng cần, chúi + lệch khi kéo khoá.</summary>
        public const float BoltScopeRollDeg = 1.1f, BoltScopePitchDeg = 0.7f, BoltScopeYawDeg = 0.35f;
        /// <summary>Khi không ngắm ống (thấy cả súng) camera chỉ nhún chừng này so với lúc ngắm ống.</summary>
        public const float BoltHipViewKeep = 0.25f;

        /// <summary>Độ nghiêng/chúi/lệch ống (độ) cho một tư thế khoá; <paramref name="scoped"/>: đang nhìn qua ống.</summary>
        public static void BoltViewDelta(in BoltPose p, bool scoped, out float roll, out float pitch, out float yaw)
        {
            float k = scoped ? 1f : BoltHipViewKeep;
            roll = k * BoltScopeRollDeg * p.Lift;
            pitch = k * BoltScopePitchDeg * p.Pull;
            yaw = -k * BoltScopeYawDeg * p.Pull;
        }

        /// <summary>
        /// Trong FeelApplyView, SAU khi ghi tư thế nhắm sạch: nhún camera theo chu trình khoá (không đổi đường đạn, mà phát kế cũng chỉ
        /// được bắn sau khi chu trình xong).
        /// </summary>
        private void BoltApplyView(Camera cam, double nowMs)
        {
            if (!_stance.FirstPerson) return;
            WeaponDef def = CurrentBoltDef();
            if (!BoltCycle.Applies(def)) return;
            BoltCycle.Evaluate((nowMs - _fireState.Gun.LastShot) / 1000.0, def.Rpm, out BoltPose p);
            if (p.Phase == 0) return;
            bool scoped = _stance.Aiming && _stance.Scoped && _stance.AdsT > 0.5;
            BoltViewDelta(in p, scoped, out float roll, out float pitch, out float yaw);
            cam.transform.Rotate(pitch, yaw, roll, Space.Self);
        }

        /// <summary>Mỗi khung: súng lên đạn chậm thì kéo tâm ngắm về chỗ cũ (phần giật Core còn nợ).</summary>
        private void BoltSettleStep(float dt, double nowMs)
        {
            WeaponDef def = CurrentBoltDef(anySlow: true);
            if (def == null || playerMotor == null) return;
            LookController lc = playerMotor.LookController;
            if (lc == null) return;
            _recoilLook.Pitch = lc.RawPitchDeg * Mathf.Deg2Rad;
            _recoilLook.Yaw = -lc.RawYawDeg * Mathf.Deg2Rad;
            double prevPitch = _recoilLook.Pitch, prevYaw = _recoilLook.Yaw;
            FireRecoil.SettleSlowGun(_fireState.Recoil, _recoilLook, dt, nowMs, _fireState.Gun.LastShot, def.Rpm,
                p => Math.Clamp(p, -77.35 * Mathf.Deg2Rad, 77.35 * Mathf.Deg2Rad));
            if (_recoilLook.Pitch != prevPitch || _recoilLook.Yaw != prevYaw)
            {
                lc.SetAngles((float)(-_recoilLook.Yaw * Mathf.Rad2Deg), (float)(_recoilLook.Pitch * Mathf.Rad2Deg), snap: false);
            }
        }

        private WeaponDef CurrentBoltDef(bool anySlow = false)
        {
            string wid = _fireState.Gun.Weapon;
            if (_tables == null || string.IsNullOrEmpty(wid) || !_tables.Catalog.Weapons.TryGetValue(wid, out WeaponDef d)) return null;
            return anySlow || BoltCycle.Applies(d) ? d : null;
        }

        /// <summary>Bốn nhịp tiếng khoá nòng (thay tiếng bolt một nhịp cũ). <paramref name="pos"/> null: tiếng của mình; có: người khác, chỉ khi ở gần.</summary>
        private static void ScheduleBoltAudio(AudioEngine engine, int owner, WeaponDef def, Vector3? pos)
        {
            if (engine == null || def == null) return;
            if (pos.HasValue && Vector3.Distance(pos.Value, engine.ListenerPosition) > AudioEngine.RemoteFoleyHearing) return;
            int n = BoltCycle.Beats(def.Rpm, BoltBuf);
            for (int i = 0; i < n; i++)
            {
                engine.ScheduleGunFoley(owner, (float)BoltBuf[i].T, BoltBuf[i].Kind, (float)BoltBuf[i].Gain, pos);
            }
        }
    }
}
