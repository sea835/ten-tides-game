using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Khoá nòng súng bắn tỉa lên đạn tay (Kar98k, AWM): tay phải rời tay cầm → nâng cần ~75° → kéo ra sau → đẩy tới → hạ cần → tay về.
    /// Đường thời gian là <see cref="BoltCycle"/> (Core), tính từ <c>Gun.LastShot</c> nên đúng cả khi phát bắn xảy ra lúc đang ngắm ống
    /// (viewmodel ẩn) rồi thả ngắm giữa chu trình. Cần khoá nâng bằng cách xoay nút "action" quanh trục nòng.
    /// </summary>
    public sealed partial class WeaponViewModel
    {
        private BoltPose _bolt;
        private bool _boltArmPosed;
        private Quaternion _actionBaseRot = Quaternion.identity;
        private float _boreY;
        private Vector3 _boltKnob;
        private Vector3 _boltWrist;
        private float _boltReach;

        /// <summary>Tư thế chu trình khoá nòng của khung này (cho test, ảnh chụp).</summary>
        public BoltPose BoltNow => _bolt;

        /// <summary>Gọi khi dựng lại mô hình súng: nhớ độ cao trục nòng và núm khoá, bỏ trạng thái chu trình cũ.</summary>
        private void BoltOnRebuild(GunSpecs.Spec spec, string weaponId)
        {
            _bolt = default;
            _boltArmPosed = false;
            _boltReach = 0f;
            _boreY = spec.Muzzle.y;
            _boltKnob = GunSpecs.BoltKnob(weaponId);
            _actionBaseRot = _actionTransform != null ? _actionTransform.localRotation : Quaternion.identity;
        }

        /// <summary>Vị trí núm khoá (toạ độ nhóm súng) khi cần nâng <paramref name="lift"/> và khoá lùi <paramref name="pull"/>.</summary>
        public Vector3 BoltKnobAt(float lift, float pull)
        {
            Vector3 rel = new Vector3(_boltKnob.x, _boltKnob.y - _boreY, 0f);
            Vector3 r = Quaternion.AngleAxis(lift * BoltCycle.LiftDegrees, Vector3.forward) * rel; // +Z: +X (bên phải) quay lên trên
            return new Vector3(r.x, _boreY + r.y, _boltKnob.z - _actionTravel * pull);
        }

        /// <summary>Mỗi khung: tính tư thế, đặt tay phải và khoá nòng. Không phải súng lên đạn tay thì để nguyên (trả false).</summary>
        private bool UpdateBoltCycle(double nowMs, float dt, WeaponDef def, FireState fs, bool reloading)
        {
            bool applies = BoltCycle.Applies(def);
            if (applies && !reloading)
            {
                BoltCycle.Evaluate((nowMs - fs.Gun.LastShot) / 1000.0, def.Rpm, out _bolt);
            }
            else
            {
                _bolt = default;
            }

            // Chu trình bị cắt (nạp đạn): tay phải về tay cầm trong 0,12 s thay vì nhảy.
            float reach = _bolt.Reach;
            if (reach <= 0f) reach = Mathf.MoveTowards(_boltReach, 0f, dt / 0.12f);
            _boltReach = reach;

            if (_armsRig != null)
            {
                if (reach > 0f)
                {
                    // Cổ tay đặt sau núm một đoạn (bàn tay ôm núm, ngón hướng về phía trước).
                    if (_bolt.Reach > 0f) _boltWrist = BoltKnobAt(_bolt.Lift, _bolt.Pull) + new Vector3(0.02f, -0.012f, -0.05f);
                    _armsRig.PoseRightBolt(_weaponClass, _boltWrist, reach);
                    _boltArmPosed = true;
                }
                else if (_boltArmPosed)
                {
                    _armsRig.ApplyPose(_weaponClass, _atts, showLeft: true, weaponId: _weaponId); // về tư thế nghỉ
                    _boltArmPosed = false;
                }
            }

            return applies;
        }

        /// <summary>Xoay cần khoá quanh trục nòng (đi kèm lùi theo trục Z đã đặt ở UpdateViewModel).</summary>
        private void ApplyBoltAction()
        {
            if (_actionTransform == null) return;
            Quaternion roll = Quaternion.AngleAxis(_bolt.Lift * BoltCycle.LiftDegrees, Vector3.forward);
            Vector3 pivot = new Vector3(0f, _boreY, 0f);
            _actionTransform.localRotation = roll * _actionBaseRot;
            _actionTransform.localPosition += pivot - roll * pivot;
        }

        /// <summary>Súng nhún theo thao tác: nâng cần hơi nghiêng, kéo khoá thì mũi súng chúi nhẹ (m, rad, rad).</summary>
        private void BoltGunJolt(out float dx, out float dRoll, out float dPitch)
        {
            dx = -0.006f * _bolt.Lift;
            dRoll = 0.035f * _bolt.Lift - 0.02f * _bolt.Pull;
            dPitch = -0.025f * _bolt.Pull;
        }
    }
}
