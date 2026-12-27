using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Ngón tay và xương xoắn cẳng tay. Chạy ở mọi khoảng cách, không cấp phát; ngón chỉ ghi lại khi đổi kiểu nắm nên
    /// khung bình thường gần như không tốn gì. Trục gập: ngón quay về phía lòng bàn tay (trái +x, phải −x cục bộ).
    /// </summary>
    public sealed partial class SoldierAnimator
    {
        public enum HandPose { Relaxed, Open, Trigger, Support, PistolSupport }

        // Góc gập (độ) đốt 1–3: [kiểu][ngón cái, trỏ, giữa/áp út/út].
        private static readonly Vector3[,] Curl =
        {
            { new Vector3(5f, 10f, 8f), new Vector3(14f, 22f, 14f), new Vector3(20f, 30f, 18f) },  // Relaxed: khép tự nhiên
            { new Vector3(0f, 0f, 0f), new Vector3(0f, 6f, 4f), new Vector3(0f, 8f, 6f) },         // Open: chống mép
            { new Vector3(15f, 30f, 30f), new Vector3(15f, 30f, 20f), new Vector3(60f, 80f, 55f) }, // Trigger
            { new Vector3(10f, 20f, 20f), new Vector3(35f, 50f, 35f), new Vector3(40f, 55f, 35f) }, // Support
            { new Vector3(15f, 25f, 25f), new Vector3(55f, 70f, 45f), new Vector3(60f, 75f, 50f) }, // PistolSupport
        };

        public string ActiveWeaponId => _activeWeaponId;
        private Vector3[] _curlAxis; // theo từng đốt, trong khung xương cha (mọi xương nghỉ không xoay)
        private HandPose _poseL, _poseR;
        private int _poseEpoch = -1;

        private void PoseHandsFor(bool withGun, bool acting, bool pistol)
        {
            if (_vaultW > 0.5f) PoseHands(HandPose.Open, HandPose.Open);
            else if (_throwW > 0.5f) PoseHands(withGun ? HandPose.Support : HandPose.Relaxed, _actT < 0.08f ? HandPose.Support : HandPose.Open);
            else if (!withGun || acting || _activeGunGo == null) PoseHands(HandPose.Relaxed, HandPose.Relaxed);
            else
            {
                bool off = _slide > 0.5f; // tay trái rời súng
                PoseHands(off ? HandPose.Relaxed : pistol ? HandPose.PistolSupport : HandPose.Support, HandPose.Trigger);
            }
        }

        private void PoseHands(HandPose left, HandPose right)
        {
            TwistForearm(_rig.HandL, 6);
            TwistForearm(_rig.HandR, 7);
            bool stale = _poseEpoch != _rig.RestEpoch;
            if (_curlAxis == null) BuildCurlAxes();
            if (stale || left != _poseL) ApplyCurl(0, _poseL = left);
            if (stale || right != _poseR) ApplyCurl(1, _poseR = right);
            _poseEpoch = _rig.RestEpoch;
        }

        // Xương xoắn nhận nửa góc vặn của cổ tay quanh trục cẳng tay để tay áo không thắt ở cổ tay.
        private void TwistForearm(Transform hand, int extra)
        {
            Transform t = _rig.Extra(extra);
            if (t == null) return;
            Quaternion q = hand.localRotation;
            float s = q.w < 0f ? -1f : 1f;
            float y = q.y * s, w = q.w * s, m = Mathf.Sqrt(y * y + w * w);
            t.localRotation = m > 1e-4f ? Quaternion.Slerp(Quaternion.identity, new Quaternion(0f, y / m, 0f, w / m), 0.5f) : Quaternion.identity;
        }

        private void BuildCurlAxes()
        {
            _curlAxis = new Vector3[SoldierRig.FingerBones];
            for (int i = 0; i < SoldierRig.FingerBones; i++)
            {
                Transform b = _rig.Extra(SoldierRig.FirstFinger + i);
                if (b == null) continue;
                float side = i < 15 ? 1f : -1f;
                int k = i % 3;
                // hướng đốt: tới đốt con; đốt cuối lấy theo đốt trước
                Transform next = k < 2 ? _rig.Extra(SoldierRig.FirstFinger + i + 1) : null;
                Vector3 dir = next != null ? next.localPosition : b.localPosition;
                bool thumb = i % 15 < 3;
                Vector3 toward = thumb ? new Vector3(side, -0.3f, -0.6f) : new Vector3(side, 0f, 0f);
                _curlAxis[i] = Vector3.Cross(dir, toward).normalized;
            }
        }

        private void ApplyCurl(int hand, HandPose pose)
        {
            for (int j = 0; j < 15; j++)
            {
                int i = hand * 15 + j;
                Transform b = _rig.Extra(SoldierRig.FirstFinger + i);
                if (b == null) continue;
                Vector3 c = Curl[(int)pose, Mathf.Min(j / 3, 2)];
                int k = j % 3;
                float angle = k == 0 ? c.x : k == 1 ? c.y : c.z;
                b.localRotation = Quaternion.AngleAxis(angle, _curlAxis[i]) * _rig.ExtraRestRotation(SoldierRig.FirstFinger + i);
            }
        }
    }
}
