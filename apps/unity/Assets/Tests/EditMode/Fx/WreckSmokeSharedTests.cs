using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.FxEditor;
using TenTides.VehiclesView;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Fx
{
    /// <summary>
    /// Kiểm lớp dùng chung <see cref="WreckSmokeParticles"/> (hệ hạt khói xác của xe và máy bay sau khi gom mã):
    /// cấu hình dựng, giới hạn giá trị mỗi khung, và SmokePs của hai builder vẫn có cùng cấu hình như trước khi gom.
    /// </summary>
    public class WreckSmokeSharedTests
    {
        private const int Count = 11;
        private const float QuadScale = 1.5f;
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
            var m = Resources.Load<Material>(SmokeLitGenerator.ResourceName);
            Assert.NotNull(m, SmokeLitGenerator.ResourceName);
            return m;
        }

        private static ParticleSystem.Particle[] NewBuffer() => new ParticleSystem.Particle[Count];

        private static float[] Seeds()
        {
            var seeds = new float[Count];
            for (int i = 0; i < Count; i++) seeds[i] = ((i * 73 + 19) % 97) / 97f;
            return seeds;
        }

        /// <summary>Kiểm cấu hình then chốt của hệ hạt khói (giống hệt bản trước khi gom mã).</summary>
        private static void AssertSmokeConfig(ParticleSystem ps, string what)
        {
            Assert.NotNull(ps, what + " thiếu hệ hạt");
            var psr = ps.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(Count, ps.main.maxParticles, what + " maxParticles");
            Assert.AreEqual(ParticleSystemRenderMode.Billboard, psr.renderMode, what + " renderMode");
            Assert.AreEqual(4, ps.textureSheetAnimation.numTilesX, what + " tsa X");
            Assert.AreEqual(4, ps.textureSheetAnimation.numTilesY, what + " tsa Y");
            // FX-BLACK-FIX (wave M): 4 → 1 (bằng màn hình); khói sát camera mờ dần bằng _CameraFading.
            Assert.AreEqual(1f, psr.maxParticleSize, what + " maxParticleSize");
            Assert.IsFalse(ps.emission.enabled, what + " emission tắt");
            Assert.AreEqual(ParticleSystemSimulationSpace.Local, ps.main.simulationSpace, what + " simulationSpace");
            Assert.AreEqual(ShadowCastingMode.Off, psr.shadowCastingMode, what + " shadowCastingMode");
        }

        // ------------------------------------------------------------------ Build

        [Test]
        public void Build_NullMaterial_ReturnsNull_AndAddsNothing()
        {
            var go = Track(new GameObject("NullMat"));
            Assert.IsNull(WreckSmokeParticles.Build(go, null, Count));
            Assert.IsNull(go.GetComponent<ParticleSystem>());
        }

        [Test]
        public void Build_RealMaterial_AppliesSharedSmokeConfig()
        {
            var go = Track(new GameObject("SmokeBuild"));
            ParticleSystem ps = WreckSmokeParticles.Build(go, SmokeLit(), Count);

            AssertSmokeConfig(ps, "Build");
            Assert.AreSame(SmokeLit(), ps.GetComponent<ParticleSystemRenderer>().sharedMaterial, "vật liệu Mat_Fx_SmokeLit");
            Assert.IsTrue(ps.textureSheetAnimation.enabled, "flipbook bật");
            Assert.AreEqual(ParticleSystemAnimationType.WholeSheet, ps.textureSheetAnimation.animation);
            var streams = new List<ParticleSystemVertexStream>();
            ps.GetComponent<ParticleSystemRenderer>().GetActiveVertexStreams(streams);
            Assert.Contains(ParticleSystemVertexStream.Tangent, streams);
            Assert.Contains(ParticleSystemVertexStream.AnimBlend, streams);
        }

        // ------------------------------------------------------------------ Step

        [Test]
        public void Step_ElevenParticles_LifetimeAlphaAndHeightWithinBounds()
        {
            var go = Track(new GameObject("SmokeStep"));
            ParticleSystem ps = WreckSmokeParticles.Build(go, SmokeLit(), Count);
            var arr = NewBuffer();
            float[] seeds = Seeds();
            const float size = 1.3f;
            const float top = 2.5f;

            for (int frame = 0; frame < 60; frame++)
            {
                WreckSmokeParticles.Step(ps, arr, seeds, size, top, 0.9f, 3.0f + frame * 0.1f, QuadScale);
                for (int i = 0; i < Count; i++)
                {
                    Assert.AreEqual(1000f, arr[i].remainingLifetime, 1e-3f, "vòng đời hạt " + i);
                    float alpha = arr[i].startColor.a / 255f;
                    Assert.GreaterOrEqual(alpha, 0f, "alpha hạt " + i);
                    Assert.LessOrEqual(alpha, 0.75f + 1e-3f, "alpha hạt " + i + " không vượt màu gốc 0.75");
                    Assert.GreaterOrEqual(arr[i].position.y, top, "y hạt " + i + " không xuống dưới đáy khói");
                }
            }
        }

        [Test]
        public void Step_NullParticleSystemOrArray_DoesNothing()
        {
            var arr = NewBuffer();
            Assert.DoesNotThrow(() => WreckSmokeParticles.Step(null, arr, Seeds(), 1f, 0f, 1f, 1f, QuadScale));
            var go = Track(new GameObject("SmokeNullArr"));
            ParticleSystem ps = WreckSmokeParticles.Build(go, SmokeLit(), Count);
            Assert.DoesNotThrow(() => WreckSmokeParticles.Step(ps, null, Seeds(), 1f, 0f, 1f, 1f, QuadScale));
        }

        // ------------------------------------------------------------------ Builders

        [Test]
        public void Vehicle_WreckSmokePs_KeepsSharedConfig()
        {
            VehicleVisualRefs refs = _vehicles.Build("shared_jeep", "jeep", "blue", wreck: false);
            Track(refs.Root);

            AssertSmokeConfig(refs.SmokePs, "Xe");
            Assert.AreEqual(Count, refs.SmokeParticles.Length, "Xe mảng hạt");
            Assert.GreaterOrEqual(refs.WreckSeeds.Length, Count, "Xe seeds đủ 11");
        }

        [Test]
        public void Air_WreckSmokePs_KeepsSharedConfig_AndNamedWreckSmoke()
        {
            AirVisualRefs refs = _air.BuildHeli("shared_heli", "blue", wreck: false);
            Track(refs.Root);

            AssertSmokeConfig(refs.SmokePs, "Máy bay");
            Assert.AreEqual("WreckSmoke", refs.SmokePs.gameObject.name, "tên GameObject khói");
            Assert.IsTrue(refs.SmokePs.transform.IsChildOf(refs.Root.transform), "khói nằm trong máy bay");
            Assert.AreEqual(Count, refs.SmokeParticles.Length, "Máy bay mảng hạt");
        }

        [Test]
        public void Vehicle_AndAir_StepThroughSharedHelper_WithoutSpheres()
        {
            VehicleVisualRefs v = _vehicles.Build("shared_tank", "tank", "blue", wreck: false);
            Track(v.Root);
            VehicleModelBuilder.AnimateWreckFire(v, true, 1f, 2f, 10.0);
            Assert.AreEqual(Count, v.SmokePs.particleCount, "xe: số hạt khi cháy");

            AirVisualRefs a = _air.BuildAaEmplacement("shared_aa", "red", wreck: false);
            Track(a.Root);
            AirModelBuilder.AnimateWreckFire(a, true, 0.55f, 1.2f, 10.0);
            Assert.AreEqual(Count, a.SmokePs.particleCount, "máy bay: số hạt khi cháy");
        }
    }
}
