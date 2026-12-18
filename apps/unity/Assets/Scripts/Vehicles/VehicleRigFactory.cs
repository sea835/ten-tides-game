using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Gắn <see cref="VehicleRig"/> vào mô hình do <see cref="VehicleModelBuilder"/> dựng (không sửa builder):
    /// jeep dùng sẵn 4 WheelPivots; xe tăng được thay phần thân bằng bản không bánh/xích và thêm bộ chạy có xương
    /// (mỗi bánh chịu lực là một xương, dải xích cuộn UV). Sở hữu lưới, texture và vật liệu dùng chung; Dispose khi bỏ.
    /// </summary>
    public sealed class VehicleRigFactory : IDisposable
    {
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private TankRunningGearMeshes _gear;
        private Mesh _hullBody;
        private Material _treadMat;
        private bool _disposed;

        public Material TreadMaterial => _treadMat;
        public float TreadTile => _gear != null ? _gear.TileLength : 0.68f;

        // Dựng sẵn lưới bộ chạy, thân xe tăng và texture xích trong lúc màn tải còn hiện, tránh khung ~19 MB đầu trận.
        public void Prewarm()
        {
            if (_disposed) return;
            EnsureTankAssets();
        }

        /// <summary>Tạo rig cho xe vừa dựng. Thuyền và ụ súng chỉ có phần khói/lửa hư hại (không treo, không xích).</summary>
        public VehicleRig Create(VehicleVisualRefs refs, string id)
        {
            if (_disposed || refs == null || refs.HullRoot == null) return null;
            switch (refs.Kind)
            {
                case "jeep": return CreateJeep(refs);
                case "tank": return CreateTank(refs, id);
                default: return new VehicleRig(refs.Kind, refs, 0);
            }
        }

        private static VehicleRig CreateJeep(VehicleVisualRefs refs)
        {
            var rig = new VehicleRig("jeep", refs, 0);
            int n = refs.WheelPivots.Count;
            var hubs = new Transform[n];
            var radius = new float[n];
            var weight = new float[n];
            for (int i = 0; i < n; i++)
            {
                hubs[i] = refs.WheelPivots[i];
                radius[i] = 0.45f;
                // Bánh_0..1 là bánh trước (z = +1,5), 2..3 bánh sau: bụi chủ yếu từ bánh sau.
                weight[i] = hubs[i].localPosition.z > 0f ? 0.5f : 1f;
            }
            rig.SetHubs(hubs, radius, weight);
            return rig;
        }

        private VehicleRig CreateTank(VehicleVisualRefs refs, string id)
        {
            EnsureTankAssets();
            int brokenSide = (id != null ? id.GetHashCode() : 0) & 1;
            var rig = new VehicleRig("tank", refs, brokenSide);

            // Thay thân bằng bản không bánh/xích (bộ chạy có xương dựng riêng bên dưới).
            Transform hullPart = refs.HullRoot.Find("Hull");
            Material bodyMat = null;
            Renderer bodyRef = null;
            if (hullPart != null)
            {
                var mf = hullPart.GetComponent<MeshFilter>();
                var mr = hullPart.GetComponent<MeshRenderer>();
                if (mf != null) mf.sharedMesh = _hullBody;
                if (mr != null)
                {
                    bodyMat = mr.sharedMaterial;
                    bodyRef = mr;
                }
            }
            if (bodyMat == null && refs.BodyRenderers.Count > 0)
            {
                bodyRef = refs.BodyRenderers[0];
                bodyMat = bodyRef.sharedMaterial;
            }
            rig.BodyReference = bodyRef;

            var hubs = new List<Transform>();
            var radius = new List<float>();
            for (int s = 0; s < 2; s++)
            {
                int side = s == 0 ? -1 : 1;
                var go = new GameObject(s == 0 ? "RunningGear_L" : "RunningGear_R");
                go.transform.SetParent(refs.HullRoot, false);
                var bones = new Transform[TankRunningGearMeshes.BoneCount];
                for (int b = 0; b < bones.Length; b++)
                {
                    var bone = new GameObject($"Bone_{b}").transform;
                    if (b >= TankRunningGearMeshes.FirstRollBone)
                    {
                        // Xương quay là con của xương treo cùng bánh: đi theo lò xo nhưng quay độc lập.
                        bone.SetParent(bones[b - (TankRunningGearMeshes.FirstRollBone - TankRunningGearMeshes.FirstRoadBone)], false);
                        bone.localPosition = Vector3.zero;
                    }
                    else
                    {
                        bone.SetParent(go.transform, false);
                        bone.localPosition = TankRunningGearMeshes.BoneRestPosition(b, side);
                    }
                    bones[b] = bone;
                }

                var smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = s == 0 ? _gear.Left : _gear.Right;
                smr.bones = bones;
                smr.rootBone = bones[TankRunningGearMeshes.AnchorBone];
                smr.sharedMaterials = new[] { bodyMat, _treadMat };
                smr.updateWhenOffscreen = false;
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.receiveShadows = true;
                if (go.layer != refs.Root.layer) go.layer = refs.Root.layer;

                rig.Gear[s] = smr;
                rig.Bones[s] = bones;
                rig.TreadBlocks[s] = new MaterialPropertyBlock();
                for (int i = 0; i < TankRunningGearMeshes.RoadWheelCount; i++)
                {
                    hubs.Add(bones[TankRunningGearMeshes.FirstRoadBone + i]);
                    radius.Add(TankRunningGearMeshes.RoadWheelRadius);
                }
            }

            rig.TreadMaterial = _treadMat;
            rig.TreadTile = _gear.TileLength;
            rig.SetHubs(hubs.ToArray(), radius.ToArray(), new float[hubs.Count]);
            return rig;
        }

        private void EnsureTankAssets()
        {
            if (_gear != null) return;
            _gear = TankRunningGearBuilder.Create(_owned);
            _hullBody = GroundVehicleMeshes.CreateTankHull(_owned, includeRunningGear: false, "Tank_HullBody");

            TreadTextures.CreateTrack(_owned, out Texture2D albedo, out Texture2D normal);
            Shader lit = ShaderLibrary.ResolveLit();
            _treadMat = new Material(lit) { name = "Tank_Tread", enableInstancing = false };
            if (_treadMat.HasProperty("_BaseMap")) _treadMat.SetTexture("_BaseMap", albedo);
            if (_treadMat.HasProperty("_MainTex")) _treadMat.SetTexture("_MainTex", albedo);
            if (_treadMat.HasProperty("_BaseColor")) _treadMat.SetColor("_BaseColor", Color.white);
            if (_treadMat.HasProperty("_BumpMap"))
            {
                _treadMat.SetTexture("_BumpMap", normal);
                _treadMat.SetFloat("_BumpScale", 1.2f);
                _treadMat.EnableKeyword("_NORMALMAP");
            }
            if (_treadMat.HasProperty("_Smoothness")) _treadMat.SetFloat("_Smoothness", 0.18f);
            if (_treadMat.HasProperty("_Metallic")) _treadMat.SetFloat("_Metallic", 0.15f);
            _owned.Add(_treadMat);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _owned.Count - 1; i >= 0; i--)
            {
                if (_owned[i] == null) continue;
                if (Application.isPlaying) UnityEngine.Object.Destroy(_owned[i]);
                else UnityEngine.Object.DestroyImmediate(_owned[i]);
            }
            _owned.Clear();
            _gear = null;
            _hullBody = null;
            _treadMat = null;
        }
    }
}
