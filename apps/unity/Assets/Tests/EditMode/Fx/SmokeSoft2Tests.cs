using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.DestructionView;
using TenTides.FxEditor;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using TenTides.VFX.Editor;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Fx
{
    /// <summary>
    /// B-VIS-10 phần còn lại (SMOKE-2): khói của StreakWorld, AirModelBuilder, VehicleModelBuilder dùng cùng vật liệu khói mềm
    /// Mat_Fx_SmokeLit như wave D (billboard, flipbook 4×4, normal map, soft particles), không còn khối cầu, số hạt tối đa
    /// không tăng quá 10%; và <c>FxAssetGenerator.UpgradeSmokeMaterialsToLit</c> chạy lại không làm mất khói mềm.
    /// </summary>
    public class SmokeSoft2Tests
    {
        private const string LitShader = "Universal Render Pipeline/Particles/Lit";
        private readonly List<Object> _created = new List<Object>();
        private AirModelBuilder _air;
        private VehicleModelBuilder _vehicles;

        [SetUp]
        public void SetUp()
        {
            _air = new AirModelBuilder();
            _vehicles = new VehicleModelBuilder();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            _created.Clear();
            _air.Dispose();
            _vehicles.Dispose();
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        private static Material SmokeLit()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.MatPath);
            Assert.NotNull(m, SmokeLitGenerator.MatPath);
            return m;
        }

        /// <summary>Cùng shader, cùng atlas khói và normal map với Mat_Fx_SmokeLit, bật soft particles/flipbook/normal map.</summary>
        private static void AssertSameAsSmokeLit(Material m, string what)
        {
            Material lit = SmokeLit();
            Assert.NotNull(m, what);
            Assert.AreEqual(LitShader, m.shader.name, what + " shader");
            Assert.AreEqual(lit.shader, m.shader, what + " cùng shader với Mat_Fx_SmokeLit");
            Assert.AreEqual(lit.GetTexture("_BaseMap"), m.GetTexture("_BaseMap"), what + " cùng atlas khói");
            Assert.AreEqual(lit.GetTexture("_BumpMap"), m.GetTexture("_BumpMap"), what + " cùng normal map");
            Assert.IsTrue(m.IsKeywordEnabled("_SOFTPARTICLES_ON"), what + " soft particles");
            Assert.IsTrue(m.IsKeywordEnabled("_FLIPBOOKBLENDING_ON"), what + " flipbook");
            Assert.IsTrue(m.IsKeywordEnabled("_NORMALMAP"), what + " normal map");
        }

        private static void AssertBillboardSmoke(ParticleSystem ps, string what)
        {
            Assert.NotNull(ps, what + " thiếu hệ hạt khói");
            var psr = ps.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, psr.renderMode, what);
            AssertSameAsSmokeLit(psr.sharedMaterial, what);
            Assert.AreSame(Resources.Load<Material>(SmokeLitGenerator.ResourceName), psr.sharedMaterial, what + " nạp qua Resources");
            var streams = new List<ParticleSystemVertexStream>();
            psr.GetActiveVertexStreams(streams);
            Assert.Contains(ParticleSystemVertexStream.Tangent, streams, what + " thiếu luồng Tangent cho normal map");
            Assert.Contains(ParticleSystemVertexStream.AnimBlend, streams, what + " thiếu AnimBlend cho flipbook");
            Assert.IsTrue(ps.textureSheetAnimation.enabled);
            Assert.AreEqual(4, ps.textureSheetAnimation.numTilesX);
            Assert.AreEqual(4, ps.textureSheetAnimation.numTilesY);
        }

        /// <summary>Không còn hình khối nào dùng làm khói: không MeshFilter mesh "Sphere", không renderer lưới tên Smoke.</summary>
        private static void AssertNoSphereSmoke(GameObject root, string what)
        {
            foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Assert.IsFalse(mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Sphere"), what + ": khối cầu ở " + mf.name);
                Assert.IsFalse(mf.name.StartsWith("Smoke"), what + ": khói bằng lưới ở " + mf.name);
            }
            foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Assert.IsFalse(mr.name.StartsWith("Smoke"), what + ": MeshRenderer khói ở " + mr.name);
            }
        }

        private static int MaxAllowed(int before) => Mathf.FloorToInt(before * 1.1f);

        private static void AssertWreckSmokeAnimates(ParticleSystem ps, System.Action<double> animate, string what)
        {
            animate(10.0);
            Assert.AreEqual(11, ps.particleCount, what + " số hạt khi cháy");
            var buf = new ParticleSystem.Particle[ps.main.maxParticles];
            int n = ps.GetParticles(buf);
            Assert.AreEqual(11, n);
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Assert.Greater(buf[i].GetCurrentSize(ps), 0f, what + " hạt kích thước 0");
                minY = Mathf.Min(minY, buf[i].position.y);
                maxY = Mathf.Max(maxY, buf[i].position.y);
            }
            Assert.Greater(maxY - minY, 1f, what + " các cụm khói phải rải theo chiều cao như bản khối cầu");
        }

        // ------------------------------------------------------------------ Air

        [Test]
        public void AirWreckSmoke_Heli_UsesSmokeLitBillboards_NotSpheres()
        {
            AirVisualRefs refs = _air.BuildHeli("h_smoke", "blue", wreck: false);
            Track(refs.Root);

            AssertBillboardSmoke(refs.SmokePs, "Heli");
            AssertNoSphereSmoke(refs.Root, "Heli");
            Assert.AreEqual(11, AirModelBuilder.WreckPuffCount, "trước: 11 khối cầu");
            Assert.LessOrEqual(refs.SmokePs.main.maxParticles, MaxAllowed(11));
            Assert.IsFalse(refs.WreckFireRoot.activeSelf, "khói chỉ hiện khi xác cháy");
            AssertWreckSmokeAnimates(refs.SmokePs, t => AirModelBuilder.AnimateWreckFire(refs, true, 0.85f, 2.2f, t), "Heli");
            Assert.IsTrue(refs.WreckFireRoot.activeSelf);
            AirModelBuilder.AnimateWreckFire(refs, false, 0.85f, 2.2f, 11.0);
            Assert.IsFalse(refs.WreckFireRoot.activeSelf);
        }

        [Test]
        public void AirWreckSmoke_AaEmplacement_UsesSmokeLitBillboards_NotSpheres()
        {
            AirVisualRefs refs = _air.BuildAaEmplacement("aa_smoke", "red", wreck: false);
            Track(refs.Root);

            AssertBillboardSmoke(refs.SmokePs, "AA");
            AssertNoSphereSmoke(refs.Root, "AA");
            Assert.LessOrEqual(refs.SmokePs.main.maxParticles, MaxAllowed(11));
            AssertWreckSmokeAnimates(refs.SmokePs, t => AirModelBuilder.AnimateWreckFire(refs, true, 0.55f, 1.2f, t), "AA");
        }

        // ------------------------------------------------------------------ Vehicles

        [TestCase("tank")]
        [TestCase("jeep")]
        [TestCase("boat")]
        [TestCase("rhib")]
        [TestCase("hmg_nest")]
        [TestCase("mortar")]
        public void VehicleWreckSmoke_UsesSmokeLitBillboards_NotSpheres(string kind)
        {
            VehicleVisualRefs refs = _vehicles.Build("smoke_" + kind, kind, "blue", wreck: false);
            Track(refs.Root);

            AssertBillboardSmoke(refs.SmokePs, kind);
            AssertNoSphereSmoke(refs.Root, kind);
            Assert.AreEqual(11, VehicleModelBuilder.WreckPuffCount, "trước: 11 khối cầu");
            Assert.LessOrEqual(refs.SmokePs.main.maxParticles, MaxAllowed(11));
            Assert.IsFalse(refs.WreckFireRoot.activeSelf);
            AssertWreckSmokeAnimates(refs.SmokePs, t => VehicleModelBuilder.AnimateWreckFire(refs, true, 1f, 2f, t), kind);
        }

        [Test]
        public void WreckSmoke_SkipsWork_WhenFxPoolDisabledItsRenderer()
        {
            // VehicleFxPool tắt mọi Renderer dưới WreckFireRoot để dùng khói Shuriken: hệ hạt này không nên dựng hạt vô ích.
            VehicleVisualRefs refs = _vehicles.Build("smoke_off", "jeep", "blue", wreck: false);
            Track(refs.Root);
            refs.SmokePs.GetComponent<ParticleSystemRenderer>().enabled = false;
            VehicleModelBuilder.AnimateWreckFire(refs, true, 1f, 2f, 10.0);
            Assert.AreEqual(0, refs.SmokePs.particleCount);
        }

        // ------------------------------------------------------------------ StreakWorld

        [Test]
        public void StreakWorld_ArtilleryAndTowSmoke_GoThroughSoftDebrisDust_AndRatesUnchanged()
        {
            Assert.AreEqual(7f, StreakWorld.ArtillerySmokeRate, "trước: 7 hạt/s");
            Assert.AreEqual(24f, StreakWorld.TowSmokeRate, "trước: 24 hạt/s");

            var pool = Track(new GameObject("StreakPool")).AddComponent<DebrisPool>();
            pool.Prewarm();
            var sw = Track(new GameObject("StreakWorldSmoke")).AddComponent<StreakWorld>();
            sw.SetReferences(null, pool);

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            state.traps["arty1"] = new TrapState { defId = "artillery", team = "blue", x = 40, y = 2, z = -30, hp = 10 };
            state.projectiles["tow1"] = new ProjectileState { itemId = "tow", x = 5, y = 12, z = 25 };
            sw.ReconcileState(state);
            Assert.AreEqual(0, pool.ActiveDustCount);

            // 0,2 s mô phỏng (4 bước 0,05 s): cọc pháo 7 hạt/s ra 1 hạt, TOW 24 hạt/s ra 4 hạt.
            for (int i = 0; i < 4; i++) sw.StepVisuals(state, 0.05f, 10.0 + i * 0.05);
            pool.Step(0f);
            Assert.AreEqual(5, pool.ActiveDustCount);
            Assert.AreEqual(5, pool.DustParticleSystem.particleCount);

            // Hạt khói là billboard Mat_Fx_SmokeLit, không còn khối cầu trong cây của StreakWorld lẫn DebrisPool.
            AssertBillboardSmoke(pool.DustParticleSystem, "Streak dust");
            AssertSameAsSmokeLit(pool.DustMaterial, "Streak DebrisPool");
            AssertNoSphereSmoke(sw.gameObject, "StreakWorld");
            AssertNoSphereSmoke(pool.gameObject, "DebrisPool");
            Assert.LessOrEqual(DebrisPool.MaxDust, MaxAllowed(160), "trần hạt khói dùng chung không tăng");
        }

        // ------------------------------------------------------------------ Mã nguồn

        [TestCase("Scripts/Destruction/StreakWorld.cs")]
        [TestCase("Scripts/Air/AirModelBuilder.cs")]
        [TestCase("Scripts/Vehicles/VehicleModelBuilder.cs")]
        public void SourceFiles_NoSphereMeshesAndNoUnlitSmokeMaterials(string rel)
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, rel));
            Assert.IsFalse(text.Contains("PrimitiveType.Sphere"), rel + " còn tạo khối cầu");
            Assert.IsFalse(text.Contains("CreateUnlitTransparent(\"Air_Smoke") || text.Contains("CreateUnlitTransparent(\"Veh_Smoke"), rel + " còn vật liệu khói unlit");
            Assert.IsFalse(text.Contains("Shader.Find"), rel + " Shader.Find lúc chạy");
        }

        // ------------------------------------------------------------------ FxAssetGenerator

        [Test]
        public void FxAssetGenerator_TexturePathsMatchSmokeLitGenerator()
        {
            Assert.AreEqual(SmokeLitGenerator.TexPath, FxAssetGenerator.SoftSmokeTexPath);
            Assert.AreEqual(SmokeLitGenerator.NormalPath, FxAssetGenerator.SoftSmokeNormalPath);
        }

        [Test]
        public void IsSoftSmokeMaterial_TrueForSoftSmoke_FalseForOthers()
        {
            Assert.IsTrue(FxAssetGenerator.IsSoftSmokeMaterial(SmokeLit()));
            Assert.IsTrue(FxAssetGenerator.IsSoftSmokeMaterial(AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.SmokeMatPath)));
            Assert.IsTrue(FxAssetGenerator.IsSoftSmokeMaterial(AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.DustMatPath)));
            Assert.IsFalse(FxAssetGenerator.IsSoftSmokeMaterial(AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Fx/Mat_Fx_Fire.mat")));
            Assert.IsFalse(FxAssetGenerator.IsSoftSmokeMaterial(null));
            var plain = Track(new Material(SmokeLit().shader));
            Assert.IsFalse(FxAssetGenerator.IsSoftSmokeMaterial(plain));
        }

        [Test]
        public void UpgradeSmokeMaterialsToLit_RunAgain_KeepsSoftSmokeMaterials()
        {
            Material lit = SmokeLit();
            Material smoke = AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.SmokeMatPath);
            Material dust = AssetDatabase.LoadAssetAtPath<Material>(SmokeLitGenerator.DustMatPath);
            Texture tex = lit.GetTexture("_BaseMap");
            Texture nrm = lit.GetTexture("_BumpMap");
            Assert.NotNull(tex);
            Assert.NotNull(nrm);
            string before = SnapshotText(smoke) + SnapshotText(dust) + SnapshotText(lit);

            try
            {
                FxAssetGenerator.UpgradeSmokeMaterialsToLit();
                FxAssetGenerator.UpgradeSmokeMaterialsToLit();

                foreach (Material m in new[] { lit, smoke, dust })
                {
                    AssertSameAsSmokeLit(m, m.name);
                    Assert.AreEqual(tex, m.GetTexture("_BaseMap"), m.name + " mất atlas khói");
                    Assert.AreEqual(nrm, m.GetTexture("_BumpMap"), m.name + " mất normal map");
                    Assert.AreEqual(1f, m.GetFloat("_SoftParticlesEnabled"), m.name);
                    Assert.AreEqual(1f, m.GetFloat("_FlipbookBlending"), m.name);
                }
                Assert.AreEqual(0.7f, smoke.GetFloat("_SoftParticlesFarFadeDistance"), 1e-4f, "vùng soft của khói súng không bị đặt lại 0,85");
                Assert.AreEqual(0.45f, dust.GetFloat("_SoftParticlesFarFadeDistance"), 1e-4f, "vùng soft của bụi không bị đặt lại 0,85");
                Assert.AreEqual(before, SnapshotText(smoke) + SnapshotText(dust) + SnapshotText(lit), "chạy lại không đổi thuộc tính nào");
            }
            finally
            {
                // Nếu có hồi quy làm hỏng vật liệu thì trả về khói mềm để không để lại diff asset sau test.
                if (!FxAssetGenerator.IsSoftSmokeMaterial(smoke) || !FxAssetGenerator.IsSoftSmokeMaterial(dust))
                {
                    SmokeLitGenerator.ApplySoftToWeaponMaterials();
                    AssetDatabase.SaveAssets();
                }
            }
        }

        private static string SnapshotText(Material m)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(m.name).Append('|').Append(m.shader.name).Append('|').Append(m.renderQueue);
            foreach (string k in m.shaderKeywords) sb.Append('|').Append(k);
            foreach (string p in new[] { "_SoftParticlesNearFadeDistance", "_SoftParticlesFarFadeDistance", "_CameraNearFadeDistance", "_CameraFarFadeDistance", "_BumpScale", "_Cull", "_ZWrite" })
                sb.Append('|').Append(p).Append('=').Append(m.GetFloat(p));
            sb.Append('|').Append(m.GetColor("_BaseColor"));
            return sb.ToString();
        }
    }
}
