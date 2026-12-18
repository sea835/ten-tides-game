using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Giật thân trên khi lính (người chơi khác, bot) bắn, nhìn từ ngoài (gun-recoil-vis, wave L). SoldierAnimator đã có cú lùi súng
    /// nhỏ (4 cm, 4°, tắt τ 62 ms) nhưng thân không nhúc nhích nên ở 10–30 m gần như không thấy. Component này chạy SAU SoldierAnimator
    /// (DefaultExecutionOrder 20 &gt; 0) và xoay CÙNG MỘT phép quay cứng quanh eo cho xương torso (kéo theo vai, tay, đầu) và súng
    /// (con của body) — tay vẫn nắm đúng chỗ trên súng, hông/chân không đổi nên IK chân giữ nguyên. Không giảm hoạt ảnh ở bất kỳ khoảng cách nào.
    /// Phát bắn lấy từ tin "shot" của server (<see cref="NetClient.OnShotReceived"/>): khớp người bắn theo id trong tên đối tượng
    /// (RemotePlayers đặt "Bot_{id}_{tên}" / "Player_{id}_{tên}"), không khớp thì theo lính gần điểm xuất phát nhất (≤ 1,6 m).
    /// Tự gắn vào mọi SoldierAnimator lúc chạy (<see cref="Hub"/>), không sửa prefab/cảnh.
    /// </summary>
    [DefaultExecutionOrder(20)]
    public sealed class SoldierRecoilKick : MonoBehaviour
    {
        /// <summary>Lò xo ngả thân: σ (1/s), ωd (rad/s) — đỉnh ~45 ms, còn ≤ 15% sau ~130 ms.</summary>
        public const float Sigma = 16f, Wd = 20f;
        /// <summary>Kẹp tổng ngả thân khi liên thanh (bội của đỉnh một phát).</summary>
        public const float CapMul = 2.2f;
        /// <summary>Khoảng cách tối đa từ điểm xuất phát đạn tới chân lính để coi là lính đó bắn (m, ngang).</summary>
        public const float MatchRadius = 1.6f;

        private FeelSpring _pitch, _yaw;
        private float _peak = 2.4f;
        private SoldierRig _rig;
        private string _name = "";
        private int _idStart = -1;

        private bool _wrote;
        private Quaternion _baseTorso, _wroteTorso;
        private Transform _gun;
        private Vector3 _baseGunPos, _wroteGunPos;
        private Quaternion _baseGunRot, _wroteGunRot;
        private readonly List<Transform> _weaponKids = new List<Transform>(4);
        private int _bodyKidCount = -1;

        /// <summary>Góc ngả thân hiện tại (độ, dương = ngả ra sau / nòng ngóc).</summary>
        public float PitchDeg => _pitch.X;
        /// <summary>Góc vặn thân (độ).</summary>
        public float YawDeg => _yaw.X;
        /// <summary>Số phát đã nhận (chẩn đoán).</summary>
        public int Kicks { get; private set; }

        // ------------------------------------------------------------------ toán thuần

        /// <summary>Lớp súng theo id (bảng nhỏ khớp Catalog; id lạ coi như súng trường).</summary>
        public static string ClassOf(string weaponId)
        {
            switch (weaponId)
            {
                case "p92": case "deagle": return "pistol";
                case "ump45": case "vector": return "smg";
                case "m249": case "dp28": case "minigun": return "lmg";
                case "sks": return "dmr";
                case "s686": case "s1897": return "shotgun";
                case "kar98k": case "awm": return "sniper";
                case "rpg7": case "igla": case "tow": return "launcher";
                default: return "ar";
            }
        }

        /// <summary>Đỉnh ngả thân một phát (độ) theo lớp súng.</summary>
        public static float PeakDegFor(string weaponClass)
        {
            switch (weaponClass)
            {
                case "pistol": return 1.4f;
                case "smg": return 1.8f;
                case "lmg": return 2.8f;
                case "dmr": return 3.4f;
                case "shotgun": return 4.6f;
                case "sniper": return 4.4f;
                case "launcher": return 3.6f;
                default: return 2.4f;
            }
        }

        /// <summary>Một phát của lính này: <paramref name="u"/> trong [0, 1) chọn chiều vặn thân.</summary>
        public void Kick(string weaponId, float u)
        {
            _peak = PeakDegFor(ClassOf(weaponId));
            _pitch.Kick(_peak, Sigma, Wd);
            _yaw.Kick(_peak * 0.3f * (u < 0.5f ? -1f : 1f), Sigma, Wd);
            Kicks++;
            Hub.Ensure();
        }

        /// <summary>Bước lò xo (cho test; trong trận gọi trong LateUpdate).</summary>
        public void StepSpring(float dt)
        {
            _pitch.Step(dt, Sigma, Wd, _peak * CapMul);
            _yaw.Step(dt, Sigma, Wd, _peak * CapMul);
        }

        public bool IsResting => _pitch.IsResting(0.01f, 0.2f) && _yaw.IsResting(0.01f, 0.2f);

        // ------------------------------------------------------------------ vòng đời

        private void OnEnable()
        {
            CacheName();
            Hub.Register(this);
        }

        /// <summary>Ghi nhớ tên một lần (đọc gameObject.name cấp phát chuỗi).</summary>
        private void CacheName()
        {
            _name = gameObject.name ?? "";
            _idStart = _name.IndexOf('_') + 1;
        }

        private void OnDisable()
        {
            Hub.Unregister(this);
            _wrote = false;
            _pitch.Reset();
            _yaw.Reset();
        }

        /// <summary>Tên đối tượng có dạng "{Bot|Player}_{id}_…" với đúng id này (không cấp phát).</summary>
        public bool MatchesId(string id)
        {
            if (_idStart < 0) CacheName();
            if (string.IsNullOrEmpty(id) || _idStart <= 0) return false;
            int end = _idStart + id.Length;
            return end < _name.Length && _name[end] == '_' && string.CompareOrdinal(_name, _idStart, id, 0, id.Length) == 0;
        }

        private void LateUpdate()
        {
            Apply(Time.deltaTime);
        }

        /// <summary>
        /// Gỡ phần đã cộng khung trước nếu SoldierAnimator không ghi lại tư thế, bước lò xo, rồi xoay torso + súng quanh eo.
        /// Gọi sau SoldierAnimator.Step trong cùng khung (test gọi thẳng).
        /// </summary>
        public void Apply(float dt)
        {
            if (_rig == null) _rig = GetComponent<SoldierRig>();
            if (_rig == null || _rig.Torso == null) return;
            Transform torso = _rig.Torso;
            Transform gun = ActiveGun();

            // SoldierAnimator ghi lại tư thế mỗi khung; khung nào nó không ghi (giá trị còn đúng bằng cái mình ghi) thì lấy lại gốc cũ.
            Quaternion lr = torso.localRotation;
            Quaternion torsoBase = _wrote && SameExact(lr, _wroteTorso) ? _baseTorso : lr;
            bool gunSame = _wrote && gun != null && gun == _gun;
            Vector3 gunBasePos = gun != null ? (gunSame && gun.localPosition == _wroteGunPos && SameExact(gun.localRotation, _wroteGunRot) ? _baseGunPos : gun.localPosition) : Vector3.zero;
            Quaternion gunBaseRot = gun != null ? (gunSame && gun.localPosition == _wroteGunPos && SameExact(gun.localRotation, _wroteGunRot) ? _baseGunRot : gun.localRotation) : Quaternion.identity;
            if (_wrote && _gun != null && _gun != gun && _gun.localPosition == _wroteGunPos)
            {
                _gun.localPosition = _baseGunPos;
                _gun.localRotation = _baseGunRot;
            }

            StepSpring(dt);
            if (IsResting && !_wrote)
            {
                return;
            }

            torso.localRotation = torsoBase;
            if (gun != null)
            {
                gun.localPosition = gunBasePos;
                gun.localRotation = gunBaseRot;
            }

            if (IsResting)
            {
                _pitch.Reset();
                _yaw.Reset();
                _wrote = false;
                return;
            }

            Vector3 pivot = torso.position;
            Vector3 up = transform.up;
            Vector3 right = transform.right;
            // Góc âm quanh trục phải = mặt trước ngóc lên (ngả ra sau).
            Quaternion r = Quaternion.AngleAxis(_yaw.X, up) * Quaternion.AngleAxis(-_pitch.X, right);
            torso.rotation = r * torso.rotation;
            if (gun != null)
            {
                gun.SetPositionAndRotation(pivot + r * (gun.position - pivot), r * gun.rotation);
                _wroteGunPos = gun.localPosition;
                _wroteGunRot = gun.localRotation;
            }

            _baseTorso = torsoBase;
            _baseGunPos = gunBasePos;
            _baseGunRot = gunBaseRot;
            _wroteTorso = torso.localRotation;
            _gun = gun;
            _wrote = true;
        }

        private static bool SameExact(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;

        /// <summary>Súng đang hiện trong tay: con của body tên "Weapon_*" đang bật (danh sách tên chỉ dựng lại khi số con đổi).</summary>
        private Transform ActiveGun()
        {
            Transform body = _rig.Body;
            if (body == null) return null;
            if (body.childCount != _bodyKidCount)
            {
                _bodyKidCount = body.childCount;
                _weaponKids.Clear();
                for (int i = 0; i < body.childCount; i++)
                {
                    Transform c = body.GetChild(i);
                    if (c.name.StartsWith("Weapon_", StringComparison.Ordinal)) _weaponKids.Add(c);
                }
            }

            for (int i = 0; i < _weaponKids.Count; i++)
            {
                Transform c = _weaponKids[i];
                if (c != null && c.gameObject.activeSelf) return c;
            }

            return null;
        }

        // ------------------------------------------------------------------ nối tin "shot" của server

        /// <summary>
        /// Danh bạ các lính và đăng ký nghe tin "shot" của NetClient. Lính mới (chưa có component) được gắn lười khi lần đầu gặp id lạ
        /// bắn (một lần FindObjectsByType), nên không quét mỗi khung.
        /// </summary>
        public static class Hub
        {
            private static readonly List<SoldierRecoilKick> s_all = new List<SoldierRecoilKick>(64);
            private static NetClient s_net;
            private static float s_nextFind;
            private static float s_nextScan;

            public static int Count => s_all.Count;

            public static void Register(SoldierRecoilKick k)
            {
                if (k != null && !s_all.Contains(k)) s_all.Add(k);
            }

            public static void Unregister(SoldierRecoilKick k)
            {
                s_all.Remove(k);
            }

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
            private static void ResetStatics()
            {
                s_all.Clear();
                s_net = null;
                s_nextFind = 0f;
                s_nextScan = 0f;
            }

            [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
            private static void Boot()
            {
                if (!Application.isPlaying) return;
                var go = new GameObject("SoldierRecoilKickHub") { hideFlags = HideFlags.HideInHierarchy };
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<HubPump>();
            }

            /// <summary>Gắn vào NetClient nếu chưa (tìm tối đa mỗi 2 s khi chưa có).</summary>
            public static void Ensure()
            {
                if (s_net != null) return;
                if (Time.unscaledTime < s_nextFind) return;
                s_nextFind = Time.unscaledTime + 2f;
                s_net = UnityEngine.Object.FindFirstObjectByType<NetClient>();
                if (s_net != null) s_net.OnShotReceived += HandleShot;
            }

            internal static void Drop()
            {
                if (s_net != null) s_net.OnShotReceived -= HandleShot;
                s_net = null;
            }

            private static void HandleShot(ShotMessage m)
            {
                // Phát của chính mình: thân mình góc 3 có lính riêng nhưng giật bắn do vũ khí góc 1/góc 3 thể hiện, bỏ để khỏi đá thân hay nhầm lính đứng sát.
                if (m == null || (s_net != null && !string.IsNullOrEmpty(s_net.MyPlayerId) && m.id == s_net.MyPlayerId)) return;
                OnShot(m);
            }

            /// <summary>Một tin "shot": tìm lính bắn theo id rồi theo vị trí, đá lò xo thân của lính đó.</summary>
            public static bool OnShot(ShotMessage m)
            {
                if (m == null) return false;
                SoldierRecoilKick k = Find(m);
                if (k == null && Application.isPlaying && Time.unscaledTime >= s_nextScan)
                {
                    // Lính chưa có component: gắn cho mọi SoldierAnimator rồi tìm lại (tối đa 2 lần/s).
                    s_nextScan = Time.unscaledTime + 0.5f;
                    SoldierAnimator[] all = UnityEngine.Object.FindObjectsByType<SoldierAnimator>(FindObjectsSortMode.None);
                    for (int i = 0; i < all.Length; i++)
                    {
                        if (all[i] != null && !all[i].TryGetComponent(out SoldierRecoilKick _)) all[i].gameObject.AddComponent<SoldierRecoilKick>();
                    }

                    k = Find(m);
                }

                if (k == null) return false;
                k.Kick(m.w, UnityEngine.Random.value);
                return true;
            }

            private static SoldierRecoilKick Find(ShotMessage m)
            {
                for (int i = 0; i < s_all.Count; i++)
                {
                    if (s_all[i] != null && s_all[i].isActiveAndEnabled && s_all[i].MatchesId(m.id)) return s_all[i];
                }

                if (m.o == null || m.o.Length < 3) return null;
                // Toạ độ web → Unity: x đảo dấu.
                float ox = (float)-m.o[0], oz = (float)m.o[2];
                SoldierRecoilKick best = null;
                float bestSq = MatchRadius * MatchRadius;
                for (int i = 0; i < s_all.Count; i++)
                {
                    SoldierRecoilKick k = s_all[i];
                    if (k == null || !k.isActiveAndEnabled) continue;
                    Vector3 p = k.transform.position;
                    float dx = p.x - ox, dz = p.z - oz;
                    float d = dx * dx + dz * dz;
                    if (d < bestSq)
                    {
                        bestSq = d;
                        best = k;
                    }
                }

                return best;
            }
        }

        /// <summary>Đối tượng ẩn giữ Hub sống: tìm NetClient khi chưa có, gỡ đăng ký khi tắt.</summary>
        private sealed class HubPump : MonoBehaviour
        {
            private void Update()
            {
                Hub.Ensure();
            }

            private void OnDestroy()
            {
                Hub.Drop();
            }
        }
    }
}
