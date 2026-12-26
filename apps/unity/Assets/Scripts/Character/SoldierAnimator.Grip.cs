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
        /// <summary>Lùi tối đa dọc ốp lót (m) và tầm cổ tay dùng tới (phần của UPPER + FORE) để khuỷu không khoá thẳng.</summary>
        private const float GripSlideMax = 0.09f, GripReach = 0.93f;

        /// <summary>Tâm lòng bàn tay phải trong hệ xương hand_R (lòng quay về −x).</summary>
        public static readonly Vector3 PalmR = new Vector3(-0.01f, -0.085f, 0.003f);

        /// <summary>Tay phải nắm báng: lòng áp mặt phải tay cầm (gốc súng), ngón vòng ra trước báng, ngón trỏ ở cò.</summary>
        private void SolveTriggerArm(Vector3 shoulderWeb, Vector3 poleWeb)
        {
            Transform gun = _activeGunGo.transform, torso = _rig.Torso;
            Vector3 fingers = (gun.forward * 0.8f - gun.up * 0.25f - gun.right * 0.45f).normalized;
            Vector3 palmNormal = Vector3.ProjectOnPlane(-gun.right, fingers).normalized;
            // lòng bàn tay phải là −x cục bộ, ngón là −y cục bộ
            Quaternion handRot = Quaternion.LookRotation(Vector3.Cross(palmNormal, fingers), -fingers);
            Vector3 palm = gun.TransformPoint(new Vector3(0.025f, -0.02f, 0f));
            Vector3 v = torso.InverseTransformPoint(palm - handRot * PalmR);
            SolveArm(_rig.UpperR, _rig.ForeR, shoulderWeb, new Vector3(-v.x, v.y, v.z), poleWeb);
            _rig.HandR.rotation = handRot;
        }

        private static Quaternion SupportHandRotation(Transform gun)
        {
            Vector3 fingers = (gun.forward * 0.8f + gun.right * 0.45f + gun.up * 0.4f).normalized; // chạy chéo dọc ốp lót
            Vector3 palmNormal = Vector3.ProjectOnPlane(gun.up, fingers).normalized;
            return Quaternion.LookRotation(Vector3.Cross(palmNormal, -fingers), -fingers);
        }

        /// <summary>
        /// Nằm/nghiêng thân có thể đẩy ốp lót ra ngoài tầm tay trái (tay kẹp lại nửa đường, ngón đâm vào hộp khoá nòng):
        /// khi đó kéo súng lùi về vai đúng phần thiếu, trước khi giải IK hai tay.
        /// </summary>
        private void FitGunToSupport(Vector3 shoulderWeb)
        {
            Transform gun = _activeGunGo.transform, torso = _rig.Torso;
            Vector3 p = WeaponMetrics.SupportOffset(_activeWeaponSpec, _motion.Atts);
            var palm = new Vector3(-p.x, p.y, p.z - GripSlideMax);
            for (int i = 0; i < 3; i++)
            {
                Vector3 v = torso.InverseTransformPoint(gun.TransformPoint(palm) - SupportHandRotation(gun) * PalmL);
                float over = (new Vector3(-v.x, v.y, v.z) - shoulderWeb).magnitude - (UPPER + FORE - 0.006f);
                if (over <= 0f) return;
                gun.position -= gun.forward * Mathf.Min(over * 1.2f, 0.12f);
            }
        }

        private void SolveSupportArm(Vector3 shoulderWeb, Vector3 poleWeb, float reload)
        {
            Transform gun = _activeGunGo.transform, torso = _rig.Torso;
            Quaternion handRot = SupportHandRotation(gun);

            Vector3 p = WeaponMetrics.SupportOffset(_activeWeaponSpec, _motion.Atts);
            Vector3 wrist = default;
            for (int i = 0; i <= 6; i++)
            {
                Vector3 grip = gun.TransformPoint(new Vector3(-p.x, p.y, p.z - GripSlideMax * i / 6f));
                Vector3 v = torso.InverseTransformPoint(grip - handRot * PalmL);
                wrist = new Vector3(-v.x, v.y, v.z);
                if ((wrist - shoulderWeb).magnitude <= (UPPER + FORE) * GripReach) break;
            }

            float away = 0f;
            if (reload >= 0f && reload < 1f)
            {
                away = 0.85f * Mathf.Sin(Mathf.Min(1f, Mathf.Max(0f, (reload - 0.12f) / 0.66f)) * Mathf.PI);
                wrist = Vector3.Lerp(wrist, new Vector3(0.16f, -0.32f, 0.1f), away);
            }

            SolveArm(_rig.UpperL, _rig.ForeL, shoulderWeb, wrist, poleWeb);
            _rig.HandL.localRotation = WebEulerXYZ(0.1f, 0.4f, 0.9f);
            _rig.HandL.rotation = Quaternion.Slerp(handRot, _rig.HandL.rotation, away);
        }
    }
}
