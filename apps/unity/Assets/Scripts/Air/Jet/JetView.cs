using System;
using System.Collections.Generic;
using TenTides.Audio;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>
    /// Thành phần hiển thị tiêm kích phản lực: <see cref="Build"/> dựng thân gộp ≤ 3 draw call khi đỗ,
    /// <see cref="Apply"/> cập nhật tư thế, bề mặt điều khiển, càng đáp thu gọn, vũ khí treo, khoang lái, hiệu ứng và tiếng.
    /// </summary>
    public sealed class JetView : MonoBehaviour
    {
        private const float MaxAileronDeg = 22f;
        private const float MaxElevonDeg = 20f;
        private const float MaxRudderDeg = 22f;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();

        private JetMeshes _meshes;
        private JetTextureAtlas.MaterialPack _mats;
        private SkinnedMeshRenderer _bodyRenderer;
        private MeshRenderer _glassRenderer;
        private MeshRenderer _teamStripeRenderer;
        private Transform[] _bones;
        private JetCockpit _cockpit;
        private JetEffects _effects;
        private JetAudioDriver _audio;
        private string _team;
        private bool _cockpitActive;
        private bool _disposed;

        public JetMeshes Meshes => _meshes;
        public SkinnedMeshRenderer BodyRenderer => _bodyRenderer;
        public MeshRenderer GlassRenderer => _glassRenderer;
        public MeshRenderer TeamStripeRenderer => _teamStripeRenderer;
        public JetCockpit Cockpit => _cockpit;
        public JetEffects Effects => _effects;
        public bool IsCockpitActive => _cockpitActive;
        public int TotalTriangles => _meshes != null ? _meshes.TotalTriangles : 0;

        public Transform HullBone => _bones != null ? _bones[JetMeshes.BoneHull] : null;
        public Transform AileronLeft => _bones != null ? _bones[JetMeshes.BoneAileronLeft] : null;
        public Transform AileronRight => _bones != null ? _bones[JetMeshes.BoneAileronRight] : null;
        public Transform ElevonLeft => _bones != null ? _bones[JetMeshes.BoneElevonLeft] : null;
        public Transform ElevonRight => _bones != null ? _bones[JetMeshes.BoneElevonRight] : null;
        public Transform Rudder => _bones != null ? _bones[JetMeshes.BoneRudder] : null;
        public Transform NoseGear => _bones != null ? _bones[JetMeshes.BoneNoseGear] : null;
        public Transform LeftMainGear => _bones != null ? _bones[JetMeshes.BoneLeftGear] : null;
        public Transform RightMainGear => _bones != null ? _bones[JetMeshes.BoneRightGear] : null;
        public Transform MissileLeft => _bones != null ? _bones[JetMeshes.BoneMissileLeft] : null;
        public Transform MissileRight => _bones != null ? _bones[JetMeshes.BoneMissileRight] : null;
        public Transform BombLeft => _bones != null ? _bones[JetMeshes.BoneBombLeft] : null;
        public Transform BombRight => _bones != null ? _bones[JetMeshes.BoneBombRight] : null;

        public static JetView Build(string team, int seed)
        {
            string safeTeam = string.IsNullOrEmpty(team) ? "blue" : team;
            var root = new GameObject($"Air_jet_{safeTeam}_{seed}");
            int worldLayer = LayerMask.NameToLayer("World");
            if (worldLayer >= 0) root.layer = worldLayer;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0f, 0f);
            col.size = new Vector3(2.4f, 1.8f, 14.8f);

            var view = root.AddComponent<JetView>();
            view.Initialize(safeTeam);
            return view;
        }

        private void Initialize(string team)
        {
            _team = team;
            Shader litShader = ShaderLibrary.ResolveLit();
            Shader unlitShader = ShaderLibrary.ResolveUnlit();

            _mats = JetTextureAtlas.Shared(litShader, unlitShader);
            _meshes = JetMeshes.Create(_ownedAssets);

            var hullRoot = new GameObject("HullRoot").transform;
            hullRoot.SetParent(transform, false);

            // Tạo cây xương khớp với JetMeshes.BoneNames.
            _bones = new Transform[JetMeshes.BoneCount];
            var hullGo = new GameObject(JetMeshes.BoneNames[JetMeshes.BoneHull]);
            hullGo.transform.SetParent(hullRoot, false);
            _bones[JetMeshes.BoneHull] = hullGo.transform;

            for (int i = 1; i < JetMeshes.BoneCount; i++)
            {
                var boneGo = new GameObject(JetMeshes.BoneNames[i]);
                boneGo.transform.SetParent(_bones[JetMeshes.BoneHull], false);
                boneGo.transform.localPosition = JetMeshes.BoneRestPositions[i];
                _bones[i] = boneGo.transform;
            }

            // 1. Thân chính có xương (1 draw call cho toàn bộ thân, cánh, bề mặt lái, càng đáp và vũ khí treo).
            var bodyGo = new GameObject("JetBody");
            bodyGo.transform.SetParent(hullRoot, false);
            _bodyRenderer = bodyGo.AddComponent<SkinnedMeshRenderer>();
            _bodyRenderer.sharedMesh = _meshes.BodySkinned;
            _bodyRenderer.bones = _bones;
            _bodyRenderer.rootBone = _bones[JetMeshes.BoneHull];
            _bodyRenderer.localBounds = _meshes.BodySkinned.bounds;
            _bodyRenderer.updateWhenOffscreen = false;
            _bodyRenderer.shadowCastingMode = ShadowCastingMode.On;
            _bodyRenderer.receiveShadows = true;

            // 2. Nắp kính trong suốt.
            var glassGo = new GameObject("CanopyGlass");
            glassGo.transform.SetParent(hullRoot, false);
            glassGo.AddComponent<MeshFilter>().sharedMesh = _meshes.CanopyGlass;
            _glassRenderer = glassGo.AddComponent<MeshRenderer>();
            _glassRenderer.sharedMaterial = _mats.GlassMat;
            _glassRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _glassRenderer.receiveShadows = true;

            // 3. Dải nhận phe rõ từ 300 m.
            var stripeGo = new GameObject("TeamStripe");
            stripeGo.transform.SetParent(hullRoot, false);
            stripeGo.AddComponent<MeshFilter>().sharedMesh = _meshes.TeamStripe;
            _teamStripeRenderer = stripeGo.AddComponent<MeshRenderer>();
            _teamStripeRenderer.shadowCastingMode = ShadowCastingMode.On;
            _teamStripeRenderer.receiveShadows = true;

            SetTeam(team);

            _cockpit = JetCockpit.Build(hullRoot, _mats, unlitShader, _ownedAssets);
            _effects = JetEffects.Build(hullRoot, _meshes, unlitShader, _ownedAssets);
            _audio = new JetAudioDriver();

            // Khởi tạo ở tư thế đỗ (càng hạ hết, đủ 2 bom + 2 tên lửa, tắt hiệu ứng & khoang lái).
            var parked = new JetPose
            {
                Position = Vector3.zero,
                Rotation = Quaternion.identity,
                Speed = 0f,
                Throttle = 0f,
                Afterburner = false,
                Gear = 1f,
                Bombs = 2,
                Missiles = 2,
                Health = 1f,
                EngineOff = true,
            };
            Apply(in parked, 0f);
        }

        public void SetTeam(string team)
        {
            _team = string.IsNullOrEmpty(team) ? "blue" : team;
            bool red = JetTextureAtlas.IsRedTeam(_team);
            if (_bodyRenderer != null) _bodyRenderer.sharedMaterial = red ? _mats.RedBodyMat : _mats.BlueBodyMat;
            if (_teamStripeRenderer != null) _teamStripeRenderer.sharedMaterial = red ? _mats.RedTeamMat : _mats.BlueTeamMat;
        }

        public void SetCockpitActive(bool active)
        {
            _cockpitActive = active;
            _cockpit?.SetActive(active);
            // Nắp kính và thân ngoài sẽ cắt ngang khoang nên đổi sang lưới chỉ còn cánh, đuôi, vũ khí.
            if (_glassRenderer != null) _glassRenderer.enabled = !active;
            if (_bodyRenderer != null) _bodyRenderer.sharedMesh = active ? _meshes.BodyCockpit : _meshes.BodySkinned;
        }

        public void Apply(in JetPose p, float dt)
        {
            if (_disposed) return;

            Quaternion safeRot = (p.Rotation.x * p.Rotation.x + p.Rotation.y * p.Rotation.y + p.Rotation.z * p.Rotation.z + p.Rotation.w * p.Rotation.w) > 1e-6f
                ? p.Rotation
                : Quaternion.identity;
            transform.SetPositionAndRotation(p.Position, safeRot);

            ApplyControlSurfaces(p.Roll, p.Pitch, p.Yaw);
            ApplyLandingGear(Mathf.Clamp01(p.Gear));
            ApplyOrdnance(p.Missiles, p.Bombs);

            if (_cockpitActive)
            {
                _cockpit?.Apply(in p);
            }

            _effects?.Apply(transform, in p, dt);

            if (p.EngineOff) Silence();
            else if (Application.isPlaying && AudioEngine.Instance != null)
            {
                _audio?.Step(in p, dt, _cockpitActive, AudioEngine.Instance);
            }
        }

        public void Silence() => _audio?.Stop();

        /// <summary>Đếm số renderer đang bật (để kiểm tra ngưỡng ≤ 3 draw call khi đỗ).</summary>
        public int CountActiveRenderers()
        {
            int count = 0;
            Renderer[] all = GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].enabled) count++;
            }
            return count;
        }

        /// <summary>Hộp bao tổng hợp của toàn bộ mô hình ở tư thế hiện tại (dùng SkinnedMeshRenderer.BakeMesh để chính xác theo xương).</summary>
        public Bounds ComputeBounds()
        {
            if (_bodyRenderer == null || _bodyRenderer.sharedMesh == null) return new Bounds(transform.position, Vector3.zero);
            var baked = new Mesh();
            _bodyRenderer.BakeMesh(baked, true);
            Vector3[] verts = baked.vertices;
            if (verts == null || verts.Length == 0)
            {
                if (Application.isPlaying) Destroy(baked);
                else DestroyImmediate(baked);
                return new Bounds(transform.position, Vector3.zero);
            }
            Bounds b = new Bounds(transform.TransformPoint(verts[0]), Vector3.zero);
            for (int i = 1; i < verts.Length; i++)
            {
                b.Encapsulate(transform.TransformPoint(verts[i]));
            }
            if (Application.isPlaying) Destroy(baked);
            else DestroyImmediate(baked);
            return b;
        }

        private void ApplyControlSurfaces(float roll, float pitch, float yaw)
        {
            float r = Mathf.Clamp(roll, -1f, 1f);
            float pt = Mathf.Clamp(pitch, -1f, 1f);
            float yw = Mathf.Clamp(yaw, -1f, 1f);

            if (_bones[JetMeshes.BoneAileronLeft] != null)
                _bones[JetMeshes.BoneAileronLeft].localRotation = Quaternion.Euler(r * MaxAileronDeg, 0f, 0f);
            if (_bones[JetMeshes.BoneAileronRight] != null)
                _bones[JetMeshes.BoneAileronRight].localRotation = Quaternion.Euler(-r * MaxAileronDeg, 0f, 0f);

            if (_bones[JetMeshes.BoneElevonLeft] != null)
                _bones[JetMeshes.BoneElevonLeft].localRotation = Quaternion.Euler(pt * MaxElevonDeg, 0f, 0f);
            if (_bones[JetMeshes.BoneElevonRight] != null)
                _bones[JetMeshes.BoneElevonRight].localRotation = Quaternion.Euler(pt * MaxElevonDeg, 0f, 0f);

            if (_bones[JetMeshes.BoneRudder] != null)
                _bones[JetMeshes.BoneRudder].localRotation = Quaternion.AngleAxis(-yw * MaxRudderDeg, JetMeshes.RudderHingeAxis);
        }

        private void ApplyLandingGear(float gear)
        {
            // gear = 1: hạ hết (identity); gear = 0: thu gọn hoàn toàn vào trong thân.
            if (_bones[JetMeshes.BoneNoseGear] != null)
                _bones[JetMeshes.BoneNoseGear].localRotation = Quaternion.Slerp(Quaternion.Euler(92f, 0f, 0f), Quaternion.identity, gear);
            if (_bones[JetMeshes.BoneLeftGear] != null)
                _bones[JetMeshes.BoneLeftGear].localRotation = Quaternion.Slerp(Quaternion.Euler(-92f, 0f, 14f), Quaternion.identity, gear);
            if (_bones[JetMeshes.BoneRightGear] != null)
                _bones[JetMeshes.BoneRightGear].localRotation = Quaternion.Slerp(Quaternion.Euler(-92f, 0f, -14f), Quaternion.identity, gear);

            // Khoang càng không khoét thật: thu xong thì ẩn hẳn càng và cửa.
            Vector3 size = gear > 0.01f ? Vector3.one : Vector3.zero;
            _bones[JetMeshes.BoneNoseGear].localScale = size;
            _bones[JetMeshes.BoneLeftGear].localScale = size;
            _bones[JetMeshes.BoneRightGear].localScale = size;
        }

        private void ApplyOrdnance(int missiles, int bombs)
        {
            SetBoneVisible(_bones[JetMeshes.BoneMissileLeft], missiles >= 1);
            SetBoneVisible(_bones[JetMeshes.BoneMissileRight], missiles >= 2);
            SetBoneVisible(_bones[JetMeshes.BoneBombLeft], bombs >= 1);
            SetBoneVisible(_bones[JetMeshes.BoneBombRight], bombs >= 2);
        }

        private static void SetBoneVisible(Transform bone, bool visible)
        {
            if (bone == null) return;
            Vector3 wantScale = visible ? Vector3.one : Vector3.zero;
            if (bone.localScale != wantScale) bone.localScale = wantScale;
            if (bone.gameObject.activeSelf != visible) bone.gameObject.SetActive(visible);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _audio?.Stop();
            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) Destroy(obj);
                    else DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
        }

        private void OnDestroy()
        {
            Dispose();
        }
    }
}
