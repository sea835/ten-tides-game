using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Tay trái đỡ súng dài: đặt LÒNG BÀN TAY (không phải cổ tay) lên ốp lót. Bàn tay xoay theo súng (ngửa lòng, ngón chạy dọc dưới
    /// ốp lót) nên biết trước cổ tay phải ở đâu; điểm đỡ ngoài tầm tay thì nắm lùi dọc ốp lót. Ngón tay gập ở SoldierAnimator.Fingers.cs.
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        /// <summary>Tâm lòng bàn tay trong hệ xương hand_L (dưới cổ tay 8,5 cm).</summary>
        public static readonly Vector3 PalmL = new Vector3(0.01f, -0.085f, 0.003f);
        /// <summary>Phần tầm cổ tay dùng tới (của UPPER + FORE) để khuỷu không khoá thẳng.</summary>
        private const float GripReach = 0.93f;

        /// <summary>Tâm lòng bàn tay phải trong hệ xương hand_R (lòng quay về −x).</summary>
        public static readonly Vector3 PalmR = new Vector3(-0.01f, -0.085f, 0.003f);

        /// <summary>Đích lòng bàn tay (thế giới) khung này, sau khi trượt trên ốp lót; chưa tính nạp đạn / lên khoá.</summary>
        public Vector3 SupportGripWorld { get; private set; }
        public Vector3 TriggerGripWorld { get; private set; }

        // Toạ độ súng kiểu web → cục bộ Unity.
        private static Vector3 GunLocal(Vector3 web) => new Vector3(-web.x, web.y, web.z);

        private Vector3 TorsoWeb(Vector3 world)
        {
            Vector3 v = _rig.Torso.InverseTransformPoint(world);
            return new Vector3(-v.x, v.y, v.z);
        }

        private Vector3 ShoulderWeb(Transform upper) => TorsoWeb(upper.position);

        /// <summary>Tay phải nắm báng: lòng áp mặt phải tay cầm, ngón vòng ra trước báng, ngón trỏ ở cò.</summary>
        private void SolveTriggerArm(Vector3 shoulderWeb, Vector3 poleWeb)
        {
            TriggerGripWorld = _activeGunGo.transform.TransformPoint(GunLocal(_activeWeaponSpec.Grip));
            Vector3 palm = BoltPalm(TriggerGripWorld);
            if (_lostArm == 1) palm = ReloadPalm(palm); // tay cò tự thay đạn
            PlaceRightPalm(shoulderWeb, poleWeb, palm);
        }

        private Quaternion TriggerHandRotation(Transform gun)
        {
            Vector3 fingers = (gun.forward * 0.8f - gun.up * 0.25f - gun.right * 0.45f).normalized;
            Vector3 palmNormal = Vector3.ProjectOnPlane(-gun.right, fingers).normalized;
            // lòng bàn tay phải là −x cục bộ, ngón là −y cục bộ
            return Quaternion.LookRotation(Vector3.Cross(palmNormal, fingers), -fingers);
        }

        private void PlaceRightPalm(Vector3 shoulderWeb, Vector3 poleWeb, Vector3 palm)
        {
            Quaternion handRot = TriggerHandRotation(_activeGunGo.transform);
            SolveArm(_rig.UpperR, _rig.ForeR, shoulderWeb, TorsoWeb(palm - handRot * PalmR), poleWeb);
            _rig.HandR.rotation = handRot;
        }

        /// <summary>Súng dài: ngón chạy chéo dọc ốp lót. Súng lục: ôm mặt trái tay cầm, ngón vòng ra trước (không úp lên khoá nòng).</summary>
        private Quaternion SupportHandRotation(Transform gun)
        {
            bool pistol = _activeWeaponSpec.IsPistol;
            Vector3 fingers = pistol
                ? (gun.forward * 0.75f - gun.up * 0.35f + gun.right * 0.55f).normalized
                : (gun.forward * 0.8f + gun.right * 0.45f + gun.up * 0.4f).normalized;
            Vector3 palmNormal = Vector3.ProjectOnPlane(pistol ? gun.right : gun.up, fingers).normalized;
            return Quaternion.LookRotation(Vector3.Cross(palmNormal, -fingers), -fingers);
        }

        private Vector3 SupportLocal(float slid)
        {
            Vector3 p = GunLocal(WeaponMetrics.SupportOffset(_activeWeaponSpec, _motion.Atts));
            p.z -= slid;
            return p;
        }

        /// <summary>
        /// Nằm/nghiêng thân hay súng dài có thể đẩy điểm nắm ra ngoài tầm một tay: kéo súng lùi về vai đúng phần thiếu
        /// trước khi giải IK hai tay.
        /// </summary>
        private void FitGunToHands(Vector3 shoulderL, Vector3 shoulderR)
        {
            Transform gun = _activeGunGo.transform;
            float slide = _activeWeaponSpec.IsPistol ? 0f : _activeWeaponSpec.Slide;
            const float max = UPPER + FORE - 0.006f;
            for (int i = 0; i < 3; i++)
            {
                // Tay đỡ giữ khuỷu gập (GripReach); tay cò được duỗi hết tầm.
                float over = (TorsoWeb(gun.TransformPoint(SupportLocal(slide)) - SupportHandRotation(gun) * PalmL) - shoulderL).magnitude - (UPPER + FORE) * GripReach;
                over = Mathf.Max(over, (TorsoWeb(gun.TransformPoint(GunLocal(_activeWeaponSpec.Grip)) - TriggerHandRotation(gun) * PalmR) - shoulderR).magnitude - max);
                if (over <= 0f) return;
                gun.position -= gun.forward * Mathf.Min(over * 1.2f, 0.1f);
            }
        }

        private void SolveSupportArm(Vector3 shoulderWeb, Vector3 poleWeb)
        {
            Transform gun = _activeGunGo.transform;
            Quaternion handRot = SupportHandRotation(gun);

            // Đang ném: súng nằm trong tay trái, nắm ở tay cầm.
            bool carried = (_throwW > 0.5f || _lostArm == -1) && _activeWeaponSpec.IsPistol;
            Vector3 palm = default;
            for (int i = 0; i <= 6; i++)
            {
                palm = gun.TransformPoint(carried ? GunLocal(_activeWeaponSpec.Grip) : SupportLocal(_activeWeaponSpec.IsPistol ? 0f : _activeWeaponSpec.Slide * i / 6f));
                if ((TorsoWeb(palm - handRot * PalmL) - shoulderWeb).magnitude <= (UPPER + FORE) * GripReach) break;
            }
            SupportGripWorld = palm;

            // Đang nạp: khuỷu dang ra cho thấy tay đi.
            SolveArm(_rig.UpperL, _rig.ForeL, shoulderWeb, TorsoWeb(ReloadPalm(palm) - handRot * PalmL), Vector3.Lerp(poleWeb, new Vector3(1f, -0.5f, 0.1f), _reloadW));
            _rig.HandL.rotation = handRot;
        }
    }
}
