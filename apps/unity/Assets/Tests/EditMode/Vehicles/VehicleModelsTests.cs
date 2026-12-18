using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.VehiclesView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Vehicles
{
    /// <summary>
    /// Kiểm tra các mô hình xe cơ giới, thuyền, ụ súng và trực thăng dựng bằng code:
    /// đủ điểm gắn/pivot cho controller, giữ nguyên collider footprint, vật liệu PBR đầy đủ và số draw call nằm trong giới hạn.
    /// </summary>
    public class VehicleModelsTests
    {
        private readonly List<Object> _created = new List<Object>();
        private VehicleModelBuilder _vehicleBuilder;
        private AirModelBuilder _airBuilder;

        [SetUp]
        public void SetUp()
        {
            _vehicleBuilder = new VehicleModelBuilder();
            _airBuilder = new AirModelBuilder();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
            _vehicleBuilder?.Dispose();
            _vehicleBuilder = null;
            _airBuilder?.Dispose();
            _airBuilder = null;
        }

        private GameObject TrackRoot(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        [TestCase("tank", 0, 0)]
        [TestCase("jeep", 4, 4)]
        [TestCase("boat", 0, 5)]
        [TestCase("rhib", 0, 4)]
        [TestCase("hmg_nest", 0, 1)]
        [TestCase("mortar", 0, 1)]
        public void GroundAndNavalVehicles_KeepRequiredPivotsCollidersAndRiderSlots(
            string kind,
            int expectedWheels,
            int expectedRiders)
        {
            VehicleVisualRefs refs = _vehicleBuilder.Build($"test_{kind}", kind, "blue", wreck: false);
            TrackRoot(refs.Root);

            Assert.IsNotNull(refs.Root);
            Assert.IsNotNull(refs.HullRoot);
            Assert.IsNotNull(refs.PrimaryCollider);
            Assert.AreEqual(1, refs.Root.GetComponentsInChildren<Collider>(true).Length, $"{kind} phải chỉ có 1 BoxCollider");

            int worldLayer = LayerMask.NameToLayer("World");
            if (worldLayer >= 0)
            {
                Assert.AreEqual(worldLayer, refs.Root.layer);
            }

            double[] half = VehicleSpecs.Of(kind).Half;
            Assert.That(Vector3.Distance(refs.PrimaryCollider.size, new Vector3((float)(half[0] * 2), (float)(half[1] * 2), (float)(half[2] * 2))), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(refs.PrimaryCollider.center, new Vector3(0f, (float)half[1], 0f)), Is.LessThan(1e-4f));

            Assert.IsNotNull(refs.TurretPivot, $"{kind} thiếu TurretPivot");
            Assert.IsNotNull(refs.GunPivot, $"{kind} thiếu GunPivot");
            Assert.IsNotNull(refs.RecoilGroup, $"{kind} thiếu RecoilGroup");

            if (kind == "tank")
            {
                float gunWorldLocalY = refs.TurretPivot.localPosition.y + refs.GunPivot.localPosition.y;
                Assert.AreEqual((float)TankSpec.GunY, gunWorldLocalY, 1e-3f, "Độ cao nòng pháo xe tăng phải khớp TankSpec.GunY");
            }

            Assert.AreEqual(expectedWheels, refs.WheelPivots.Count, $"{kind} sai số bánh xe");
            for (int i = 0; i < expectedWheels; i++)
            {
                Assert.AreEqual($"Wheel_{i}", refs.WheelPivots[i].name);
            }

            Assert.AreEqual(expectedRiders, refs.RiderSlots.Count, $"{kind} sai số ghế lính");
            for (int i = 0; i < expectedRiders; i++)
            {
                Assert.IsNotNull(refs.RiderSlots[i].Root);
                Assert.IsNotNull(refs.RiderSlots[i].TorsoRenderer);
                Assert.IsFalse(refs.RiderSlots[i].Root.activeSelf);
            }

            if (kind == "mortar")
            {
                Assert.IsNotNull(refs.BipodPivot, "Cối phải có BipodPivot");
                var mf = refs.BipodPivot.GetComponentInChildren<MeshFilter>();
                Assert.IsNotNull(mf);
                Assert.LessOrEqual(mf.sharedMesh.bounds.min.y, -0.90f, "Chân giá hai chân cối phải chạm -1m cục bộ để scale theo độ cao");
            }

            Assert.IsNotNull(refs.WreckFireRoot);
            Assert.IsFalse(refs.WreckFireRoot.activeSelf);
            AssertAllActiveMeshesValid(refs.Root);
        }

        [TestCase("tank", 6, 5)]
        [TestCase("jeep", 8, 5)]
        [TestCase("boat", 6, 4)]
        [TestCase("rhib", 6, 4)]
        [TestCase("hmg_nest", 6, 2)]
        [TestCase("mortar", 6, 3)]
        public void GroundAndNavalVehicles_StayWithinDrawCallAndBatchBudget(
            string kind,
            int maxRenderers,
            int maxUniqueBatches)
        {
            VehicleVisualRefs refs = _vehicleBuilder.Build($"dc_{kind}", kind, "red", wreck: false);
            TrackRoot(refs.Root);

            MeasureActiveDrawCalls(refs.Root, out int submeshCalls, out int uniqueBatches);
            Assert.LessOrEqual(submeshCalls, maxRenderers, $"{kind} vượt ngưỡng renderer/draw call: {submeshCalls} > {maxRenderers}");
            Assert.LessOrEqual(uniqueBatches, maxUniqueBatches, $"{kind} vượt ngưỡng unique instanced batch: {uniqueBatches} > {maxUniqueBatches}");
        }

        [Test]
        public void HeliAndAaEmplacement_KeepPivotsCollidersAndDrawCallBudget()
        {
            AirVisualRefs heli = _airBuilder.BuildHeli("h_test", "blue", wreck: false);
            TrackRoot(heli.Root);

            Assert.IsNotNull(heli.PrimaryCollider);
            Assert.AreEqual(1, heli.Root.GetComponentsInChildren<Collider>(true).Length);
            Assert.IsNotNull(heli.MainRotorPivot);
            Assert.IsNotNull(heli.TailRotorPivot);
            Assert.IsNotNull(heli.RotorDiscRenderer);
            Assert.IsNotNull(heli.RotorDiscMaterial);
            Assert.IsNotNull(heli.Gun1YawPivot);
            Assert.IsNotNull(heli.Gun1PitchPivot);
            Assert.IsNotNull(heli.Gun2YawPivot);
            Assert.IsNotNull(heli.Gun2PitchPivot);
            Assert.AreEqual(4, heli.RiderSlots.Count);
            AssertAllActiveMeshesValid(heli.Root);

            MeasureActiveDrawCalls(heli.Root, out int heliCalls, out int heliBatches);
            Assert.LessOrEqual(heliCalls, 7, $"Heli renderers quá cao: {heliCalls}");
            Assert.LessOrEqual(heliBatches, 6, $"Heli unique batches phải <= 6, hiện tại {heliBatches}");

            AirVisualRefs aa = _airBuilder.BuildAaEmplacement("aa_test", "red", wreck: false);
            TrackRoot(aa.Root);

            Assert.IsNotNull(aa.PrimaryCollider);
            Assert.AreEqual(1, aa.Root.GetComponentsInChildren<Collider>(true).Length);
            Assert.IsNotNull(aa.TurretPivot);
            Assert.IsNotNull(aa.GunPivot);
            Assert.AreEqual(1, aa.RiderSlots.Count);
            AssertAllActiveMeshesValid(aa.Root);

            MeasureActiveDrawCalls(aa.Root, out int aaCalls, out int aaBatches);
            Assert.LessOrEqual(aaCalls, 6, $"AA draw calls phải <= 6, hiện tại {aaCalls}");
            Assert.LessOrEqual(aaBatches, 5);
        }

        [Test]
        public void WreckAndTeamChange_UpdatesMaterialsAndTogglesStripesAndFire()
        {
            VehicleVisualRefs tank = _vehicleBuilder.Build("t_wreck", "tank", "blue", wreck: false);
            TrackRoot(tank.Root);

            Material aliveMat = tank.BodyRenderers[0].sharedMaterial;
            Assert.IsTrue(tank.TeamStripeRenderers[0].enabled);
            Assert.IsFalse(tank.WreckFireRoot.activeSelf);

            _vehicleBuilder.ApplyWreckAndTeam(tank, wreck: true, team: "blue");
            Assert.AreNotSame(aliveMat, tank.BodyRenderers[0].sharedMaterial);
            Assert.IsFalse(tank.TeamStripeRenderers[0].enabled);
            Assert.IsTrue(tank.WreckFireRoot.activeSelf);

            _vehicleBuilder.ApplyWreckAndTeam(tank, wreck: false, team: "red");
            Assert.AreSame(aliveMat, tank.BodyRenderers[0].sharedMaterial);
            Assert.IsTrue(tank.TeamStripeRenderers[0].enabled);
            Assert.IsFalse(tank.WreckFireRoot.activeSelf);

            AirVisualRefs heli = _airBuilder.BuildHeli("h_wreck", "blue", wreck: false);
            TrackRoot(heli.Root);
            Material heliAlive = heli.BodyRenderers[0].sharedMaterial;
            _airBuilder.ApplyWreckAndTeam(heli, wreck: true, team: "blue");
            Assert.AreNotSame(heliAlive, heli.BodyRenderers[0].sharedMaterial);
            Assert.IsFalse(heli.TeamStripeRenderers[0].enabled);
            Assert.IsTrue(heli.WreckFireRoot.activeSelf);
        }

        [Test]
        public void VehiclePbrAtlasMaterials_HaveNormalMetallicOcclusionDetailAndValidUvs()
        {
            VehicleVisualRefs tank = _vehicleBuilder.Build("t_pbr", "tank", "blue", wreck: false);
            TrackRoot(tank.Root);
            AssertMaterialHasPbrMaps(tank.BodyRenderers[0].sharedMaterial, "Tank");
            AssertValidMeshUvs(tank.BodyRenderers[0].GetComponent<MeshFilter>().sharedMesh, "TankHull");

            VehicleVisualRefs boat = _vehicleBuilder.Build("b_pbr", "boat", "blue", wreck: false);
            TrackRoot(boat.Root);
            AssertMaterialHasPbrMaps(boat.BodyRenderers[0].sharedMaterial, "Boat");

            AirVisualRefs heli = _airBuilder.BuildHeli("h_pbr", "blue", wreck: false);
            TrackRoot(heli.Root);
            AssertMaterialHasPbrMaps(heli.BodyRenderers[0].sharedMaterial, "Heli");
            AssertValidMeshUvs(heli.BodyRenderers[0].GetComponent<MeshFilter>().sharedMesh, "HeliHull");
        }

        private static void AssertMaterialHasPbrMaps(Material mat, string label)
        {
            Assert.IsNotNull(mat, label);
            Assert.AreEqual("Universal Render Pipeline/Lit", mat.shader.name, label);
            Assert.IsTrue(mat.enableInstancing, label);
            Assert.IsNotNull(mat.GetTexture("_BaseMap"), $"{label} thiếu _BaseMap");
            Assert.IsNotNull(mat.GetTexture("_BumpMap"), $"{label} thiếu _BumpMap");
            Assert.IsNotNull(mat.GetTexture("_MetallicGlossMap"), $"{label} thiếu _MetallicGlossMap");
            Assert.IsNotNull(mat.GetTexture("_OcclusionMap"), $"{label} thiếu _OcclusionMap");
            Assert.IsNotNull(mat.GetTexture("_DetailAlbedoMap"), $"{label} thiếu _DetailAlbedoMap");
        }

        private static void AssertValidMeshUvs(Mesh mesh, string label)
        {
            Assert.IsNotNull(mesh, label);
            Vector2[] uvs = mesh.uv;
            Assert.AreEqual(mesh.vertexCount, uvs.Length, $"{label} UV count mismatch");
            for (int i = 0; i < uvs.Length; i++)
            {
                Assert.IsFalse(float.IsNaN(uvs[i].x) || float.IsNaN(uvs[i].y), $"{label} NaN UV");
                Assert.GreaterOrEqual(uvs[i].x, -0.01f, $"{label} UV.x < 0");
                Assert.LessOrEqual(uvs[i].x, 1.01f, $"{label} UV.x > 1");
                Assert.GreaterOrEqual(uvs[i].y, -0.01f, $"{label} UV.y < 0");
                Assert.LessOrEqual(uvs[i].y, 1.01f, $"{label} UV.y > 1");
            }
        }

        private static void AssertAllActiveMeshesValid(GameObject root)
        {
            MeshRenderer[] mrs = root.GetComponentsInChildren<MeshRenderer>(false);
            Assert.Greater(mrs.Length, 0);
            foreach (MeshRenderer mr in mrs)
            {
                if (!mr.enabled) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                Assert.IsNotNull(mf, mr.name);
                Assert.IsNotNull(mf.sharedMesh, mr.name);
                Assert.Greater(mf.sharedMesh.vertexCount, 0, mr.name);
                Assert.AreEqual(mf.sharedMesh.subMeshCount, mr.sharedMaterials.Length, mr.name);
            }
        }

        private static void MeasureActiveDrawCalls(GameObject root, out int submeshCalls, out int uniqueBatches)
        {
            submeshCalls = 0;
            var batches = new HashSet<(Mesh mesh, Material mat)>();
            MeshRenderer[] mrs = root.GetComponentsInChildren<MeshRenderer>(false);
            foreach (MeshRenderer mr in mrs)
            {
                if (!mr.enabled) continue;
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                int subs = Mathf.Min(mf.sharedMesh.subMeshCount, mr.sharedMaterials != null ? mr.sharedMaterials.Length : 1);
                submeshCalls += subs;
                for (int s = 0; s < subs; s++)
                {
                    Material m = mr.sharedMaterials != null && s < mr.sharedMaterials.Length ? mr.sharedMaterials[s] : null;
                    batches.Add((mf.sharedMesh, m));
                }
            }
            uniqueBatches = batches.Count;
        }

        private static T GetPrivateField<T>(object target, string fieldName)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Không tìm thấy field {fieldName}");
            return (T)field.GetValue(target);
        }

        [Test]
        public void VehicleModelBuilder_PrewarmTwice_DoesNotCreateMoreAssets_AndReusesMaterials()
        {
            var owned = GetPrivateField<List<Object>>(_vehicleBuilder, "_ownedAssets");
            Assert.AreEqual(0, owned.Count);

            _vehicleBuilder.Prewarm();
            int afterFirst = owned.Count;
            Assert.Greater(afterFirst, 0, "Prewarm phải sinh atlas vật liệu xe");

            Material groundMat = GetPrivateField<Material>(_vehicleBuilder, "_groundMat");
            Material navalMat = GetPrivateField<Material>(_vehicleBuilder, "_navalMat");
            Material glassMat = GetPrivateField<Material>(_vehicleBuilder, "_glassMat");
            Assert.IsNotNull(groundMat);
            Assert.IsNotNull(navalMat);
            Assert.IsNotNull(glassMat);
            Texture groundTex = groundMat.GetTexture("_BaseMap");
            Assert.IsNotNull(groundTex);

            _vehicleBuilder.Prewarm();
            Assert.AreEqual(afterFirst, owned.Count, "Gọi Prewarm lần hai không được tạo thêm asset");
            Assert.AreSame(groundMat, GetPrivateField<Material>(_vehicleBuilder, "_groundMat"));
            Assert.AreSame(groundTex, GetPrivateField<Material>(_vehicleBuilder, "_groundMat").GetTexture("_BaseMap"));

            VehicleVisualRefs tank = _vehicleBuilder.Build("prewarm_t1", "tank", "blue", wreck: false);
            TrackRoot(tank.Root);
            Assert.AreSame(groundMat, tank.BodyRenderers[0].sharedMaterial, "Xe đầu tiên sau Prewarm phải dùng lại đúng material");
            Assert.AreSame(groundTex, tank.BodyRenderers[0].sharedMaterial.GetTexture("_BaseMap"));

            VehicleVisualRefs jeep = _vehicleBuilder.Build("prewarm_j1", "jeep", "blue", wreck: false);
            TrackRoot(jeep.Root);
            Assert.AreSame(glassMat, jeep.GlassRenderers[0].sharedMaterial);
        }

        [Test]
        public void AirModelBuilder_PrewarmTwice_DoesNotCreateMoreAssets_AndReusesMaterials()
        {
            var owned = GetPrivateField<List<Object>>(_airBuilder, "_ownedAssets");
            Assert.AreEqual(0, owned.Count);

            _airBuilder.Prewarm();
            int afterFirst = owned.Count;
            Assert.Greater(afterFirst, 0, "Prewarm phải sinh atlas vật liệu máy bay");

            Material bodyMat = GetPrivateField<Material>(_airBuilder, "_bodyMat");
            Material glassMat = GetPrivateField<Material>(_airBuilder, "_glassMat");
            Assert.IsNotNull(bodyMat);
            Assert.IsNotNull(glassMat);
            Texture bodyTex = bodyMat.GetTexture("_BaseMap");
            Assert.IsNotNull(bodyTex);

            _airBuilder.Prewarm();
            Assert.AreEqual(afterFirst, owned.Count, "Gọi Prewarm lần hai không được tạo thêm asset");
            Assert.AreSame(bodyMat, GetPrivateField<Material>(_airBuilder, "_bodyMat"));
            Assert.AreSame(bodyTex, GetPrivateField<Material>(_airBuilder, "_bodyMat").GetTexture("_BaseMap"));

            AirVisualRefs heli = _airBuilder.BuildHeli("prewarm_h1", "blue", wreck: false);
            TrackRoot(heli.Root);
            Assert.AreSame(bodyMat, heli.BodyRenderers[0].sharedMaterial, "Trực thăng đầu tiên sau Prewarm phải dùng lại đúng material");
            Assert.AreSame(bodyTex, heli.BodyRenderers[0].sharedMaterial.GetTexture("_BaseMap"));
            Assert.AreSame(glassMat, heli.GlassRenderers[0].sharedMaterial);
        }
    }
}
