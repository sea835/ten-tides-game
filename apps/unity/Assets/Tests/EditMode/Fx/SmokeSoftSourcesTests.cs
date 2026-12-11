using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.DestructionView;
using TenTides.FxEditor;
using TenTides.GadgetsView;
using TenTides.NavalView;
using TenTides.VehiclesView;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Fx
{
    /// <summary>
    /// B-VIS-10: mọi nguồn khói lớn dùng cùng cách vẽ (URP Particles/Lit + texture khói mềm + soft particles) và số hạt
    /// tối đa không tăng quá 10% so với trước khi đổi.
    /// </summary>
    public class SmokeSoftSourcesTests
    {
        private const string LitShader = "Universal Render Pipeline/Particles/Lit";
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--) if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            _created.Clear();
        }

        private T Track<T>(T o) where T : Object
        {
            _created.Add(o);
            return o;
        }

        private static Material Mat(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            Assert.NotNull(m, path);
            return m;
        }

        private static void Wire(Object target, string prop, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(prop);
            Assert.NotNull(p, prop);
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Material RendererMat(ParticleSystem ps)
        {
            Assert.NotNull(ps);
            return ps.GetComponent<ParticleSystemRenderer>().sharedMaterial;
        }

        private static void AssertSoftLit(Material m, string what)
        {
            Assert.NotNull(m, what);
            Assert.AreEqual(LitShader, m.shader.name, what);
            Assert.IsTrue(m.IsKeywordEnabled("_SOFTPARTICLES_ON"), what + " soft particles");
            Assert.IsTrue(m.IsKeywordEnabled("_FLIPBOOKBLENDING_ON"), what + " flipbook");
            Assert.IsTrue(m.IsKeywordEnabled("_NORMALMAP"), what + " normal map");
            Assert.AreEqual(Mat(SmokeLitGenerator.MatPath).GetTexture("_BaseMap"), m.GetTexture("_BaseMap"), what + " cùng texture khói mềm");
            Assert.AreEqual(Mat(SmokeLitGenerator.MatPath).GetTexture("_BumpMap"), m.GetTexture("_BumpMap"), what + " cùng normal map");
        }

        private static void AssertHasTangent(ParticleSystem ps, string what)
        {
            var streams = new List<ParticleSystemVertexStream>();
            ps.GetComponent<ParticleSystemRenderer>().GetActiveVertexStreams(streams);
            Assert.Contains(ParticleSystemVertexStream.Tangent, streams, what + " thiếu luồng Tangent cho normal map");
        }

        [Test]
        public void SmokeLitMaterial_IsInResources_AndSharedWithLibrary()
        {
            var res = Resources.Load<Material>(SmokeLitGenerator.ResourceName);
            Assert.NotNull(res, "Mat_Fx_SmokeLit phải nằm trong Resources (Gadget/Naval/Debris nạp bằng tên)");
            Assert.AreEqual(Mat(SmokeLitGenerator.MatPath), res);
            Assert.AreEqual(res, DestructionFxLibrary.Load().SmokeLit);
            AssertSoftLit(res, "SmokeLit");
            Assert.IsTrue(res.IsKeywordEnabled("_FADING_ON"), "mờ khi sát camera");
        }

        [Test]
        public void WeaponVehicleAirMaterials_UseSameShaderAndTexture_AsSmokeLit()
        {
            AssertSoftLit(Mat(SmokeLitGenerator.SmokeMatPath), "Mat_Fx_Smoke");
            AssertSoftLit(Mat(SmokeLitGenerator.DustMatPath), "Mat_Fx_Dust");
        }

        [Test]
        public void SmokeFx_UsesSmokeLit()
        {
            var fx = Track(new GameObject("SmokeFxSrc")).AddComponent<SmokeFx>();
            Assert.IsTrue(fx.EnsureBuilt());
            AssertSoftLit(fx.SharedMaterial, "SmokeFx");
            AssertSoftLit(RendererMat(fx.Dense), "SmokeFx.Dense");
            AssertSoftLit(RendererMat(fx.Blast), "SmokeFx.Blast");
            AssertSoftLit(RendererMat(fx.Billow), "SmokeFx.Billow");
            // FX-BLACK-FIX (wave M): trần hạt hạ 900 → 660 (200 + 300 + 160) để cắt dữ liệu đỉnh động mỗi khung.
            Assert.AreEqual(SmokeFx.MaxBlast + SmokeFx.MaxDense + SmokeFx.MaxBillow, 660, "tổng trần hạt SmokeFx");
        }

        [Test]
        public void DebrisPool_DustIsBillboardSmoke_NotSpheres_AndCapUnchanged()
        {
            var pool = Track(new GameObject("DebrisPoolSrc")).AddComponent<DebrisPool>();
            pool.Prewarm();
            AssertSoftLit(pool.DustMaterial, "DebrisPool");
            AssertSoftLit(RendererMat(pool.DustParticleSystem), "DebrisPool.PS");
            AssertHasTangent(pool.DustParticleSystem, "DebrisPool");
            Assert.AreEqual(160, DebrisPool.MaxDust, "trước: 160 khối cầu");
            Assert.LessOrEqual(pool.DustParticleSystem.main.maxParticles, 176);

            for (int i = 0; i < 400; i++) pool.SpawnDust(i, 1, i, 2f, 3f, 0.4f, new Color(0.7f, 0.65f, 0.58f, 0.5f));
            pool.Step(0.1f);
            Assert.AreEqual(DebrisPool.MaxDust, pool.ActiveDustCount);
            Assert.AreEqual(DebrisPool.MaxDust, pool.DustParticleSystem.particleCount);
            Assert.AreEqual(0, pool.transform.Find("Pool_DestructionDust").GetComponentsInChildren<MeshFilter>(true).Length, "không còn khối cầu bụi");
            pool.ClearAll();
            Assert.AreEqual(0, pool.ActiveDustCount);
        }

        [Test]
        public void WeaponPool_MuzzleSmokeAndDust_UseSoftLit_AndCapUnchanged()
        {
            var pool = Track(new GameObject("WeaponPoolSrc")).AddComponent<WeaponFxPool>();
            Wire(pool, "smokeMat", Mat(SmokeLitGenerator.SmokeMatPath));
            Wire(pool, "dustMat", Mat(SmokeLitGenerator.DustMatPath));
            pool.Prewarm();
            AssertSoftLit(pool.MuzzleSmokeMaterial, "Weapon.muzzle");
            AssertSoftLit(RendererMat(pool.DustParticleSystem), "Weapon.dust");
            AssertHasTangent(pool.MuzzleSmokeParticleSystem, "Weapon.muzzle");
            AssertHasTangent(pool.DustParticleSystem, "Weapon.dust");
            Assert.AreEqual(128 + 384, pool.SmokeMaxParticles, "số hạt trước SMOKE: 128 + 384");
        }

        [Test]
        public void VehicleAndAirPools_SmokeUseSoftLit_AndCapUnchanged()
        {
            var v = Track(new GameObject("VehPoolSrc")).AddComponent<VehicleFxPool>();
            Wire(v, "smokeMat", Mat(SmokeLitGenerator.SmokeMatPath));
            Wire(v, "dustMat", Mat(SmokeLitGenerator.DustMatPath));
            v.Prewarm();
            AssertSoftLit(RendererMat(v.SmokeParticleSystem), "Vehicle.smoke");
            AssertSoftLit(RendererMat(v.DamageSmokeParticleSystem), "Vehicle.damage");
            AssertSoftLit(RendererMat(v.WheelDustParticleSystem), "Vehicle.wheelDust");
            AssertHasTangent(v.SmokeParticleSystem, "Vehicle.smoke");
            AssertHasTangent(v.DamageSmokeParticleSystem, "Vehicle.damage");
            AssertHasTangent(v.WheelDustParticleSystem, "Vehicle.wheelDust");
            Assert.AreEqual(512, v.SmokeParticleSystem.main.maxParticles);
            Assert.AreEqual(384, v.DamageSmokeParticleSystem.main.maxParticles);
            Assert.AreEqual(384, v.WheelDustParticleSystem.main.maxParticles);

            var a = Track(new GameObject("AirPoolSrc")).AddComponent<AirFxPool>();
            Wire(a, "smokeMat", Mat(SmokeLitGenerator.SmokeMatPath));
            a.Prewarm();
            AssertSoftLit(RendererMat(a.SmokeParticleSystem), "Air.smoke");
            AssertHasTangent(a.SmokeParticleSystem, "Air.smoke");
            Assert.AreEqual(512, a.SmokeParticleSystem.main.maxParticles);
        }

        [Test]
        public void GadgetPool_DustUsesSmokeLit_AndCapUnchanged()
        {
            var g = Track(new GameObject("GadgetPoolSrc")).AddComponent<GadgetFxPool>();
            g.Prewarm();
            AssertSoftLit(g.DustMaterial, "Gadget.dust");
            AssertHasTangent(g.DustParticleSystem, "Gadget.dust");
            Assert.AreEqual(256, g.DustParticleSystem.main.maxParticles);
        }

        [Test]
        public void NavalPool_SmokeIsBillboardSmokeLit_AndCapUnchanged()
        {
            var n = Track(new GameObject("NavalPoolSrc")).AddComponent<NavalFxPool>();
            n.Prewarm();
            AssertSoftLit(n.SmokeMaterial, "Naval.smoke");
            AssertHasTangent(n.SmokeParticleSystem, "Naval.smoke");
            Assert.AreEqual(NavalFxPool.MaxFires + NavalFxPool.MaxHullPlumes * NavalFxPool.PuffsPerPlume, NavalFxPool.MaxSmokeParticles,
                "trước: một khối cầu mỗi lửa + mỗi cụm khói thân (64)");
            Assert.AreEqual(64, NavalFxPool.MaxSmokeParticles);
            Assert.AreEqual(64, n.SmokeParticleSystem.main.maxParticles);
        }
    }
}
