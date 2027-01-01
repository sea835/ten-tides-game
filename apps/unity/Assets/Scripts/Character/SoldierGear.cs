using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Character
{
    /// <summary>
    /// Trang bị chiến thuật của lính (mũ MICH phủ vải + băng phe, kính, dây cằm, chụp tai, áo giáp tấm + túi đạn, bộ đàm,
    /// balo/túi nước, dây súng, thắt lưng + túi, băng tay phe, đệm gối, cổ + đế bốt). Một SkinnedMeshRenderer con dùng chung
    /// xương của SoldierRig, trọng số cứng → trang bị đi theo mọi tư thế, ragdoll; không LOD, không cắt hoạt ảnh
    /// (cập nhật khi ngoài màn hình chép đúng lưới thân). Lưới dựng một lần cho mỗi vai trò rồi dùng chung cho mọi lính.
    /// Gắn bởi SoldierAnimator.EnsureInitialized; phe và vai trò cập nhật qua <see cref="Sync"/> mỗi khung (so chuỗi, không cấp phát).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoldierGear : MonoBehaviour
    {
        public const string RendererName = "SoldierGear";

        private static readonly Dictionary<int, Mesh> s_meshes = new Dictionary<int, Mesh>();
        private static readonly Dictionary<int, string[]> s_items = new Dictionary<int, string[]>();

        private SoldierRig _rig;
        private SkinnedMeshRenderer _smr;
        private string _teamKey;
        private bool _red;
        private int _variant;
        private SoldierRole _role = SoldierRole.Assault;
        private string _lastWeapon;
        private bool _built;

        public SkinnedMeshRenderer Renderer => _smr;
        public bool IsRed => _red;
        public SoldierRole Role => _role;
        public int Variant => _variant;

        /// <summary>Danh sách món của lưới hiện tại (vai trò, phe, biến thể).</summary>
        public IReadOnlyList<string> Items => s_items.TryGetValue(Key(_role, _red, _variant), out string[] it) ? it : Array.Empty<string>();

        private static int Key(SoldierRole role, bool red, int variant) => ((int)role * 2 + (red ? 1 : 0)) * SoldierGearLayout.Variants + variant;

        /// <summary>
        /// Biến thể theo tên lính (RemotePlayers đặt "Bot_{id}_{tên}" / "Player_{id}_{tên}"), nên mọi máy thấy giống nhau.
        /// FNV-1a vì string.GetHashCode không cố định giữa các tiến trình.
        /// </summary>
        public static int VariantFor(string name)
        {
            uint h = 2166136261u;
            foreach (char c in name ?? "") h = unchecked((h ^ c) * 16777619u);
            return (int)(h % SoldierGearLayout.Variants);
        }

        /// <summary>Gắn (hoặc lấy) trang bị cho lính có rig hợp lệ; trả null nếu thiếu xương.</summary>
        public static SoldierGear Attach(GameObject root, SoldierRig rig)
        {
            if (root == null || rig == null || !rig.AllBonesValid) return null;
            SoldierGear gear = root.GetComponent<SoldierGear>();
            if (gear == null) gear = root.AddComponent<SoldierGear>();
            gear.Build(rig);
            return gear;
        }

        /// <summary>Phe "red" → bộ Đỏ (cát sáng, mũ trùm), còn lại → Xanh (ô liu tối, mũ vành). Vai trò theo nhóm súng chính.</summary>
        public void Sync(string team, string weapon)
        {
            if (!_built) return;
            bool dirty = false;
            if (!ReferenceEquals(team, _teamKey) && !string.Equals(team, _teamKey, StringComparison.Ordinal))
            {
                _teamKey = team;
                // Đọc tên ở đây (không ở Build): lúc Build tên chưa được RemotePlayers đặt; gameObject.name cấp phát chuỗi.
                _variant = VariantFor(gameObject.name);
                bool red = IsRedTeam(team);
                if (red != _red || _smr.sharedMaterial == null)
                {
                    _red = red;
                    ApplyMaterial();
                }
                dirty = true;
            }
            if (!ReferenceEquals(weapon, _lastWeapon) && !string.Equals(weapon, _lastWeapon, StringComparison.Ordinal))
            {
                _lastWeapon = weapon;
                SoldierRole role = RoleForWeapon(weapon, _role);
                if (role != _role)
                {
                    _role = role;
                    dirty = true;
                }
            }
            if (dirty) _smr.sharedMesh = MeshFor(_role, _rig, _red, _variant);
        }

        public static bool IsRedTeam(string team) => string.Equals(team, "red", StringComparison.Ordinal);

        /// <summary>
        /// Vai trò theo nhóm súng (weapons.json "class"): ar → Đột kích, lmg → Quân nhu, sniper/dmr → Bắn tỉa,
        /// smg/shotgun/launcher → Kỹ thuật; súng lục/dao/không rõ giữ vai trò cũ.
        /// </summary>
        public static SoldierRole RoleForWeapon(string weapon, SoldierRole fallback)
        {
            switch (weapon)
            {
                case "m416": case "akm": case "scar": return SoldierRole.Assault;
                case "m249": case "dp28": return SoldierRole.Support;
                case "sks": case "kar98k": case "awm": return SoldierRole.Recon;
                case "ump45": case "vector": case "s686": case "s1897": case "rpg7": case "igla": return SoldierRole.Engineer;
                default: return fallback;
            }
        }

        private void Build(SoldierRig rig)
        {
            if (_built) return;
            _rig = rig;
            SkinnedMeshRenderer body = rig.BodyRenderer;
            var go = new GameObject(RendererName);
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            _smr = go.AddComponent<SkinnedMeshRenderer>();
            var bones = new Transform[SoldierRig.BoneCount];
            for (int i = 0; i < bones.Length; i++) bones[i] = rig.GetBone(i);
            _smr.bones = bones;
            _smr.rootBone = body != null && body.rootBone != null ? body.rootBone : rig.Body;
            _smr.sharedMesh = MeshFor(_role, rig);
            if (body != null)
            {
                // Cùng cài đặt với thân: không bật/tắt khác đi để trang bị không lệch khung với người.
                _smr.updateWhenOffscreen = body.updateWhenOffscreen;
                _smr.localBounds = body.localBounds;
                _smr.shadowCastingMode = body.shadowCastingMode;
                _smr.receiveShadows = body.receiveShadows;
                _smr.skinnedMotionVectors = body.skinnedMotionVectors;
                _smr.quality = body.quality;
                _smr.lightProbeUsage = body.lightProbeUsage;
            }
            else
            {
                _smr.localBounds = new Bounds(new Vector3(0f, 0.9f, 0f), new Vector3(1.4f, 2.1f, 1.4f));
                _smr.shadowCastingMode = ShadowCastingMode.On;
            }
            _built = true;
            ApplyMaterial();
        }

        private void ApplyMaterial()
        {
            SoldierGearLibrary lib = SoldierGearLibrary.Current;
            Material m = lib != null ? lib.GearFor(_red) : null;
            _smr.sharedMaterial = m;
            _smr.enabled = m != null;
        }

        /// <summary>Lưới dùng chung theo vai trò, phe, biến thể (dựng lần đầu theo tư thế nghỉ của rig).</summary>
        public static Mesh MeshFor(SoldierRole role, SoldierRig rig, bool red = false, int variant = 0)
        {
            int key = Key(role, red, variant);
            if (s_meshes.TryGetValue(key, out Mesh m) && m != null) return m;
            using var hitch = TenTides.Core.HitchLog.Scope("lính.lưới-trang-bị");
            var g = new GearMeshBuilder();
            var items = new List<string>();
            SoldierGearLayout.Build(g, role, items, red, variant);
            m = g.ToMesh("SoldierGear_" + role + (red ? "_red_" : "_blue_") + variant, RestBindposes(rig));
            m.hideFlags = HideFlags.DontSave;
            s_meshes[key] = m;
            s_items[key] = items.ToArray();
            return m;
        }

        /// <summary>Bindpose mỗi xương = nghịch đảo ma trận nghỉ của xương trong không gian gốc lính.</summary>
        public static Matrix4x4[] RestBindposes(SoldierRig rig)
        {
            var result = new Matrix4x4[SoldierRig.BoneCount];
            Transform root = rig.transform;
            for (int i = 0; i < SoldierRig.BoneCount; i++)
            {
                Matrix4x4 m = Matrix4x4.identity;
                Transform t = rig.GetBone(i);
                while (t != null && t != root)
                {
                    int idx = IndexOf(rig, t);
                    Matrix4x4 local = idx >= 0
                        ? Matrix4x4.TRS(rig.GetRestLocalPosition(idx), rig.GetRestLocalRotation(idx), t.localScale)
                        : Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
                    m = local * m;
                    t = t.parent;
                }
                result[i] = m.inverse;
            }
            return result;
        }

        private static int IndexOf(SoldierRig rig, Transform t)
        {
            for (int i = 0; i < SoldierRig.BoneCount; i++)
                if (rig.GetBone(i) == t) return i;
            return -1;
        }
    }
}
