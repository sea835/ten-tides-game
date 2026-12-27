using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Trao tư thế đang có cho ragdoll: khung đầu giữ đúng tư thế lúc chết, độ lệch so với hình nộm tắt dần trong
    /// DEATH_BLEND giây trong khi hình nộm đã chạy theo quán tính. Nổ, hồi sinh giữa trận thì vào ragdoll ngay.
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        public const float DEATH_BLEND = 0.25f;

        private Quaternion[] _dieRot, _dieOffRot;
        private Vector3[] _diePos, _dieOffPos;
        private float _dieT = DEATH_BLEND;
        private Transform _dieGun;
        private Vector3 _dieGunPos;
        private Quaternion _dieGunRot;

        private void CaptureDeathPose()
        {
            if (_dieRot == null)
            {
                _dieRot = new Quaternion[SoldierRig.BoneCount];
                _dieOffRot = new Quaternion[SoldierRig.BoneCount];
                _diePos = new Vector3[SoldierRig.BoneCount];
                _dieOffPos = new Vector3[SoldierRig.BoneCount];
            }
            for (int i = 0; i < SoldierRig.BoneCount; i++)
            {
                Transform b = _rig.GetBone(i);
                _dieRot[i] = b.localRotation;
                _diePos[i] = b.localPosition;
            }
            _dieGun = _activeGunGo != null && _activeGunGo.activeSelf ? _activeGunGo.transform : null;
            if (_dieGun == null) return;
            _dieGunPos = _rig.HandR.InverseTransformPoint(_dieGun.position);
            _dieGunRot = Quaternion.Inverse(_rig.HandR.rotation) * _dieGun.rotation;
        }

        /// <summary>Cộng độ lệch còn lại lên tư thế ragdoll; false khi đã trao xong.</summary>
        private bool BlendDeathPose(float dt)
        {
            if (_dieT >= DEATH_BLEND) return false;
            if (_dieT == 0f)
            {
                // Đo lệch với hình nộm sau bước đầu: khung đầu giữ đúng tư thế, quán tính hiện ra từ khung sau.
                for (int i = 0; i < SoldierRig.BoneCount; i++)
                {
                    Transform b = _rig.GetBone(i);
                    _dieOffRot[i] = _dieRot[i] * Quaternion.Inverse(b.localRotation);
                    _dieOffPos[i] = _diePos[i] - b.localPosition;
                }
            }
            float left = 1f - Mathf.SmoothStep(0f, 1f, _dieT / DEATH_BLEND);
            for (int i = 0; i < SoldierRig.BoneCount; i++)
            {
                Transform b = _rig.GetBone(i);
                b.localRotation = Quaternion.Slerp(Quaternion.identity, _dieOffRot[i], left) * b.localRotation;
                b.localPosition += _dieOffPos[i] * left;
            }
            _dieT += dt;
            return true;
        }

        /// <summary>Súng ở lại trong tay phải theo xác, không lơ lửng; đầu nòng và đế báng không chui xuống đất.</summary>
        private void HoldDeathGun()
        {
            if (_dieGun == null) return;
            Transform g = _dieGun, hand = _rig.HandR;
            g.SetPositionAndRotation(hand.TransformPoint(_dieGunPos), hand.rotation * _dieGunRot);
            float floor = (float)_rag.Ground.Y + 0.04f;
            if (g.position.y < floor) g.position += new Vector3(0f, floor - g.position.y, 0f);
            LiftTip(g, new Vector3(0f, 0.08f, 0.5f), floor);
            LiftTip(g, new Vector3(0f, 0.05f, -0.28f), floor);
        }

        private static void LiftTip(Transform g, Vector3 local, float floor)
        {
            Vector3 dir = g.TransformPoint(local) - g.position;
            if (g.position.y + dir.y >= floor) return;
            float y = Mathf.Max(floor - g.position.y, -dir.magnitude);
            Vector3 flat = new Vector3(dir.x, 0f, dir.z).normalized * Mathf.Sqrt(Mathf.Max(0f, dir.sqrMagnitude - y * y));
            g.rotation = Quaternion.FromToRotation(dir, flat + new Vector3(0f, y, 0f)) * g.rotation;
        }
    }
}
