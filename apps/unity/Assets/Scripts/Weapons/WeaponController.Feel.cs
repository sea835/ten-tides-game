using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Tư thế nhắm sạch: camera sau punch của Core Recoil nhưng trước đá camera giả và rung Cinemachine, ghi mỗi LateUpdate.
    /// Phát bắn ở Update khung kế tiếp đọc lại tư thế này (không đọc camera đã bị rung) nên cảm giác không làm lệch đường đạn.
    /// Bản ghi quá cũ (hơn 2 khung) thì bỏ, người gọi quay về tư thế camera hiện tại.
    /// </summary>
    public sealed class FeelAimBuffer
    {
        public const int MaxAgeFrames = 2;

        private Vector3 _pos;
        private Quaternion _rot = Quaternion.identity;
        private int _frame = int.MinValue;

        public void Capture(Vector3 pos, Quaternion rot, int frame)
        {
            _pos = pos;
            _rot = rot;
            _frame = frame;
        }

        public bool TryGet(int frame, out Vector3 pos, out Quaternion rot)
        {
            if (_frame != int.MinValue && frame - _frame <= MaxAgeFrames && frame >= _frame)
            {
                pos = _pos;
                rot = _rot;
                return true;
            }

            pos = default;
            rot = Quaternion.identity;
            return false;
        }
    }

    /// <summary>
    /// Phần "cảm giác" của WeaponController (B-GUN-4, B-GUN-5, B-VIS-7). Chỉ là cảm giác, không đổi độ giật thật của Core
    /// (riêng độ giật ngắm được khuếch thêm theo lớp súng ở tầng Unity, xem <see cref="RecoilFeel.AmplifyAimKick"/>):
    ///  - view-kick: lò xo đá camera lên một chút mỗi phát, theo lớp súng (<see cref="FeelMath.GunKickFor"/>), cộng Impulse rung vai
    ///    qua CameraDirector (qua <see cref="FeelBus.FireShake"/>); tắt theo "tắt rung màn hình" và công tắc riêng;
    ///  - tư thế nhắm SẠCH: đạn bắn theo tư thế camera trước khi cộng đá/rung giả, nên rung (kể cả rung nổ, trúng đạn) không làm
    ///    lệch đường đạn (<see cref="FeelAimPose"/>);
    ///  - nòng nóng của súng trước mặt (<see cref="BarrelHeatFx"/>);
    ///  - đẩy trạng thái ngắm/súng hiện/máu sang <see cref="FeelBus"/> cho hậu kỳ phản hồi (FeelPostFx).
    /// Móc trong WeaponController.cs: <c>FeelApplyView</c> (LateUpdate, sau punch), <c>FeelLateUpdate</c> (cuối LateUpdate),
    /// <c>FeelAimPose</c> + <c>FeelOnFired</c> (ExecuteFire).
    /// </summary>
    public sealed partial class WeaponController
    {
        private readonly KickSpring _feelKick = new KickSpring();
        private BarrelHeatFx _feelBarrel;
        private readonly FeelAimBuffer _feelAim = new FeelAimBuffer();
        private string _feelLastWeapon = "";

        /// <summary>Góc đá lên đang áp (độ), cho test/chẩn đoán.</summary>
        public float FeelKickPitchDeg => _feelKick.PitchDeg;

        /// <summary>Nòng nóng của súng trước mặt (null tới khi bật lần đầu).</summary>
        public BarrelHeatFx FeelBarrel => _feelBarrel;

        /// <summary>
        /// Gọi trong LateUpdate ngay sau khi áp punch của Core Recoil: ghi tư thế nhắm sạch rồi cộng đá camera.
        /// Ghi TRƯỚC khi xoay để đạn không dính phần đá; rung Cinemachine còn xảy ra sau nữa.
        /// </summary>
        private void FeelApplyView(Camera cam, float dt)
        {
            ScopeSwayApplyView(cam); // B-GUN-6: lắc tay qua ống theo hơi thở (WeaponController.Sway.cs), TRƯỚC khi ghi tư thế nhắm
            Transform t = cam.transform;
            _feelAim.Capture(t.position, t.rotation, Time.frameCount);
            BoltApplyView(cam, Time.realtimeSinceStartupAsDouble * 1000.0); // khoá nòng bắn tỉa: ống nhún theo nhịp (WeaponController.Bolt.cs)

            GameSettingsData s = GameSettings.Current;
            bool on = s.feelGunKick && !s.screenShakeDisabled && s.feelGunKickAmount > 0f && _stance.FirstPerson;
            if (!on)
            {
                if (!_feelKick.IsResting) _feelKick.Reset();
                return;
            }

            _feelKick.Step(dt, FeelMath.MaxKickPitchDegrees * s.feelGunKickAmount);
            if (!_feelKick.IsResting)
            {
                // Góc X âm = nhìn lên trong Unity.
                t.Rotate(-_feelKick.PitchDeg, 0f, _feelKick.RollDeg, Space.Self);
            }
        }

        /// <summary>
        /// Tư thế camera để bắn: tư thế đã ghi ở LateUpdate khung trước (gồm punch của Core Recoil, như trước đây) nhưng không gồm
        /// đá camera giả và rung Cinemachine. Không có bản ghi mới thì dùng thẳng tư thế camera.
        /// </summary>
        private void FeelAimPose(Camera cam, out Vector3 pos, out Quaternion rot)
        {
            if (_feelAim.TryGet(Time.frameCount, out pos, out rot))
            {
                return;
            }

            pos = cam.transform.position;
            rot = cam.transform.rotation;
        }

        /// <summary>Gọi ngay sau khi phát bắn của người chơi cục bộ đã được tính: đá camera, rung vai, nòng nóng.</summary>
        private void FeelOnFired(double nowMs, WeaponDef def, ShotResult res)
        {
            if (def == null) return;
            // Độ giật ngắm: khuếch theo lớp súng ở tầng Unity (không sửa số trong Core), hồi về tâm theo đường cũ của Core.
            if (res != null)
            {
                RecoilFeel.AmplifyAimKick(_fireState.Recoil, res.Kick, def.Class);
            }

            GameSettingsData s = GameSettings.Current;
            float ads = (float)_stance.AdsT;

            float kick = FeelMath.ComputeKickDegrees(def.Id, def.Class, ads, in s);
            if (kick > 0f && _stance.FirstPerson)
            {
                // Qua ống ngắm phóng đại cùng một góc to hơn trên màn hình: chia theo độ phóng đại để cảm giác như nhau.
                float zoomDamp = _stance.Scoped && ads > 0f ? 1f / Mathf.Lerp(1f, Mathf.Max(1f, (float)_stance.Zoom), Mathf.Clamp01(ads)) : 1f;
                float roll = ((float)_rng.NextDouble() - 0.5f) * 0.5f * kick;
                _feelKick.Kick(kick * zoomDamp, roll * zoomDamp);
            }

            float shake = FeelMath.ComputeFireStrength(def.Id, def.Class, ads, in s);
            if (shake > 0f)
            {
                FeelBus.RaiseFireShake(shake);
            }

            if (_stance.FirstPerson && FeelMath.Amount(in s, FeelEffect.BarrelHeat) > 0f)
            {
                EnsureFeelBarrel().Shot(nowMs / 1000.0, 1, def.Class == "sniper" || def.Class == "shotgun" || def.Class == "dmr");
            }
        }

        /// <summary>Gọi cuối LateUpdate (sau viewModel.UpdateViewModel): nòng nóng và trạng thái cho hậu kỳ phản hồi.</summary>
        private void FeelLateUpdate(float dt, double nowMs)
        {
            BoltSettleStep(dt, nowMs); // súng lên đạn chậm: tâm ngắm hồi nhanh về chỗ cũ (WeaponController.Bolt.cs)
            GameSettingsData s = GameSettings.Current;
            float now = Time.unscaledTime;

            bool gunVisible = viewModel != null && viewModel.ViewCamera != null && viewModel.ViewCamera.enabled;

            // --- Trạng thái ngắm cho DOF.
            FeelBus.WeaponStamp = now;
            FeelBus.AdsT = (float)_stance.AdsT;
            FeelBus.Scoped = _stance.Scoped;
            FeelBus.GunVisible = gunVisible;

            // --- Máu/choáng cho vignette máu, chromatic.
            if (netClient != null && netClient.TryGetMyServerPlayer(out PlayerState me) && me != null)
            {
                FeelBus.PlayerStamp = now;
                FeelBus.Hp = me.hp;
                FeelBus.MaxHp = me.maxHp > 0 ? me.maxHp : 100f;
                FeelBus.Alive = me.alive;
                FeelBus.Stun01 = FeelMath.StunLevel(me.stun, me.dizzy);
            }

            // --- Nòng nóng. Đổi súng thì nòng nguội.
            string wid = _fireState.Gun.Weapon ?? "";
            if (wid != _feelLastWeapon)
            {
                _feelLastWeapon = wid;
                _feelBarrel?.Sim.Clear();
            }

            if (_feelBarrel == null && FeelMath.Amount(in s, FeelEffect.BarrelHeat) <= 0f)
            {
                return; // chưa từng bật và đang tắt: không tạo gì
            }

            MuzzleInfo muzzle = MuzzleInfo.From(viewModel);
            EnsureFeelBarrel().Tick(dt, nowMs / 1000.0, viewModel != null ? viewModel.ViewCamera : null, in muzzle, gunVisible, in s, (float)_stance.AdsT);
        }

        private BarrelHeatFx EnsureFeelBarrel()
        {
            if (_feelBarrel == null)
            {
                _feelBarrel = gameObject.AddComponent<BarrelHeatFx>();
            }

            return _feelBarrel;
        }
    }
}
