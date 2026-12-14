using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Audio;
using TenTides.Core.Protocol;
using TenTides.FxGuards;
using TenTides.Settings;
using TenTides.VehiclesView;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Fx
{
    public class FxPoolTests
    {
        private readonly List<Object> _created = new List<Object>();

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
        }

        private T Track<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }

        [Test]
        public void WeaponFxPool_CapsAndReusesSlots_WithZeroInstantiateAcross1000Shots()
        {
            var go = Track(new GameObject("WeaponFxPoolCapTest"));
            var pool = go.AddComponent<WeaponFxPool>();
            pool.Prewarm();

            int pooledBefore = pool.TotalPooledObjectCount;
            int childTreeBefore = go.GetComponentsInChildren<Transform>(true).Length;
            Assert.Greater(pooledBefore, 0);

            string[] classes = { "pistol", "ar", "sniper" };
            WeaponImpactSurface[] surfaces =
            {
                WeaponImpactSurface.Concrete,
                WeaponImpactSurface.Wood,
                WeaponImpactSurface.Metal,
                WeaponImpactSurface.Dirt,
                WeaponImpactSurface.Water,
            };

            for (int i = 0; i < 1000; i++)
            {
                float t = i * 0.005f;
                Vector3 o = new Vector3(0f, 1.6f, 0f);
                Vector3 e = new Vector3((i % 7) * 0.4f, 1.4f, 35f);
                pool.SpawnMuzzleFx(o, Vector3.forward, classes[i % classes.Length], firstPerson: (i % 2) == 0, flashless: false, t);
                pool.SpawnTracer(o, e, 850f, t, mine: true);
                pool.SpawnDecal(e, Vector3.back, 0.14f, (DecalKind)(i % 4));
                pool.SpawnSurfaceImpact(e, Vector3.up, surfaces[i % surfaces.Length]);
                pool.SpawnCasing(o, Vector3.right, Vector3.forward, 0f, 1f, t);
                pool.Step(t, 0.005f, o, ~0);
            }

            Assert.AreEqual(pooledBefore, pool.TotalPooledObjectCount, "TotalPooledObjectCount must not grow");
            Assert.AreEqual(childTreeBefore, go.GetComponentsInChildren<Transform>(true).Length, "No Instantiate during emission");
            Assert.LessOrEqual(pool.ActiveTracerCount, WeaponFxPool.MaxTracers);
            Assert.LessOrEqual(pool.ActiveCasingCount, WeaponFxPool.MaxCasings);
            Assert.LessOrEqual(pool.ActiveWorldFlashCount, WeaponFxPool.MaxWorldFlashes);
            Assert.LessOrEqual(pool.ActiveDecalCount, WeaponFxPool.MaxDecals);
        }

        [Test]
        public void WeaponFxPool_SelectsCorrectEffectAndAudioGroupPerMaterial()
        {
            Assert.AreEqual(WeaponImpactSurface.Concrete, WeaponFxPool.SurfaceForMat("concrete"));
            Assert.AreEqual(WeaponImpactSurface.Concrete, WeaponFxPool.SurfaceForMat("brick"));
            Assert.AreEqual(WeaponImpactSurface.Concrete, WeaponFxPool.SurfaceForMat("stone"));
            Assert.AreEqual(WeaponImpactSurface.Wood, WeaponFxPool.SurfaceForMat("wood"));
            Assert.AreEqual(WeaponImpactSurface.Wood, WeaponFxPool.SurfaceForMat("fence"));
            Assert.AreEqual(WeaponImpactSurface.Metal, WeaponFxPool.SurfaceForMat("metal"));
            Assert.AreEqual(WeaponImpactSurface.Metal, WeaponFxPool.SurfaceForMat("container"));
            Assert.AreEqual(WeaponImpactSurface.Metal, WeaponFxPool.SurfaceForMat("hull"));
            Assert.AreEqual(WeaponImpactSurface.Dirt, WeaponFxPool.SurfaceForMat("sandbag"));
            Assert.AreEqual(WeaponImpactSurface.Water, WeaponFxPool.SurfaceForMat("water"));

            Assert.AreEqual("impact_concrete", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Concrete));
            Assert.AreEqual("impact_wood", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Wood));
            Assert.AreEqual("impact_metal", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Metal));
            Assert.AreEqual("impact_dirt", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Dirt));
            Assert.AreEqual("impact_water", WeaponFxPool.AudioGroupForSurface(WeaponImpactSurface.Water));

            var go = Track(new GameObject("WeaponFxPoolMatTest"));
            var pool = go.AddComponent<WeaponFxPool>();
            pool.Prewarm();

            pool.SpawnSurfaceImpact(Vector3.zero, Vector3.up, WeaponImpactSurface.Metal);
            Assert.AreEqual(WeaponImpactSurface.Metal, pool.LastImpactSurface);
            Assert.Greater(pool.SparksParticleSystem.particleCount, 0, "Metal impact must emit sparks");

            pool.SpawnSurfaceImpact(Vector3.zero, Vector3.up, WeaponImpactSurface.Wood);
            Assert.AreEqual(WeaponImpactSurface.Wood, pool.LastImpactSurface);
            Assert.Greater(pool.SplinterParticleSystem.particleCount, 0, "Wood impact must emit splinters");

            pool.SpawnSurfaceImpact(Vector3.zero, Vector3.up, WeaponImpactSurface.Concrete);
            Assert.AreEqual(WeaponImpactSurface.Concrete, pool.LastImpactSurface);
            Assert.Greater(pool.DebrisParticleSystem.particleCount, 0, "Concrete impact must emit debris");
            Assert.Greater(pool.DustParticleSystem.particleCount, 0, "Concrete impact must emit dust");

            pool.SpawnSurfaceImpact(Vector3.zero, Vector3.up, WeaponImpactSurface.Water);
            Assert.AreEqual(WeaponImpactSurface.Water, pool.LastImpactSurface);
            Assert.Greater(pool.SplashParticleSystem.particleCount, 0, "Water impact must emit splash");

            // Kiểm tra GPU instancing bật trên mesh particle.
            var debrisRenderer = pool.DebrisParticleSystem.GetComponent<ParticleSystemRenderer>();
            var splinterRenderer = pool.SplinterParticleSystem.GetComponent<ParticleSystemRenderer>();
            Assert.AreEqual(ParticleSystemRenderMode.Mesh, debrisRenderer.renderMode);
            Assert.IsTrue(debrisRenderer.enableGPUInstancing, "Debris mesh particles must use GPU instancing");
            Assert.AreEqual(ParticleSystemRenderMode.Mesh, splinterRenderer.renderMode);
            Assert.IsTrue(splinterRenderer.enableGPUInstancing, "Splinter mesh particles must use GPU instancing");
        }

        [Test]
        public void VehicleAndAirFxPools_EnforceCapsAndEnableGpuInstancing()
        {
            var vGo = Track(new GameObject("VehicleFxCapTest"));
            var vPool = vGo.AddComponent<VehicleFxPool>();
            vPool.Prewarm();
            int vChildrenBefore = vGo.GetComponentsInChildren<Transform>(true).Length;

            for (int i = 0; i < 64; i++)
            {
                float t = i * 0.02f;
                vPool.SpawnFlash(new Vector3(i, 1f, 0f), t, 0.7f, 0.2f);
                vPool.SpawnTracer(Vector3.zero, new Vector3(0f, 1f, 80f), 400f, 0.08f, t);
                vPool.HandleBoom(new BoomMessage { kind = BoomMessage.KindValues.Shell, x = i, y = 0.5, z = 5 }, t);
            }

            Assert.AreEqual(vChildrenBefore, vGo.GetComponentsInChildren<Transform>(true).Length, "VehicleFxPool must not Instantiate during emission");
            Assert.LessOrEqual(vPool.ActiveFlashCount, VehicleFxPool.MaxFlashes);
            Assert.LessOrEqual(vPool.ActiveTracerCount, VehicleFxPool.MaxTracers);
            Assert.LessOrEqual(vPool.ActiveBoomCount, VehicleFxPool.MaxBooms);
            Assert.IsTrue(vPool.DebrisParticleSystem.GetComponent<ParticleSystemRenderer>().enableGPUInstancing);

            var aGo = Track(new GameObject("AirFxCapTest"));
            var aPool = aGo.AddComponent<AirFxPool>();
            aPool.Prewarm();
            int aChildrenBefore = aGo.GetComponentsInChildren<Transform>(true).Length;

            for (int i = 0; i < 64; i++)
            {
                float t = i * 0.02f;
                aPool.HandleAirFx(new AirFxMessage { kind = AirFxMessage.KindValues.Flare, id = "h1", x = i, y = 30, z = 0 }, t);
                aPool.HandleAirFx(new AirFxMessage { kind = AirFxMessage.KindValues.End, id = "m1", x = i, y = 20, z = 10, px = i, py = 10, pz = 0, speed = 150 }, t);
            }

            Assert.AreEqual(aChildrenBefore, aGo.GetComponentsInChildren<Transform>(true).Length, "AirFxPool must not Instantiate during emission");
            Assert.LessOrEqual(aPool.ActiveFlareCount, AirFxPool.MaxFlares);
            Assert.LessOrEqual(aPool.ActiveBoomCount, AirFxPool.MaxBooms);
            Assert.LessOrEqual(aPool.ActiveTracerCount, AirFxPool.MaxTracers);
            Assert.IsTrue(aPool.DebrisParticleSystem.GetComponent<ParticleSystemRenderer>().enableGPUInstancing);
        }

        [Test]
        public void TracerPools_RejectNonFiniteOriginsBeforeActivatingSlots()
        {
            FxRenderGuard.ResetCounters();

            var weaponGo = Track(new GameObject("WeaponFxInvalidTracerTest"));
            WeaponFxPool weapon = weaponGo.AddComponent<WeaponFxPool>();
            weapon.SpawnTracer(new Vector3(float.NaN, 0f, 0f), Vector3.forward, 850f, 0f, mine: true);
            Assert.AreEqual(0, weapon.ActiveTracerCount);
            Assert.AreEqual(1, FxRenderGuard.RejectedCount(FxGuardSource.WeaponTracer));

            var airGo = Track(new GameObject("AirFxInvalidTracerTest"));
            AirFxPool air = airGo.AddComponent<AirFxPool>();
            air.SpawnTracer(new Vector3(0f, 0f, 0f), new Vector3(float.PositiveInfinity, 0f, 1f), 150f, 0.18f, 0f);
            Assert.AreEqual(0, air.ActiveTracerCount);
            Assert.AreEqual(1, FxRenderGuard.RejectedCount(FxGuardSource.AirTracer));

            var vehicleGo = Track(new GameObject("VehicleFxInvalidTracerTest"));
            VehicleFxPool vehicle = vehicleGo.AddComponent<VehicleFxPool>();
            vehicle.SpawnTracer(Vector3.zero, Vector3.forward, float.PositiveInfinity, 0.08f, 0f);
            Assert.AreEqual(0, vehicle.ActiveTracerCount);
            Assert.AreEqual(1, FxRenderGuard.RejectedCount(FxGuardSource.VehicleTracer));
        }

        [Test]
        public void BulletWhizMath_DetectsSupersonicFlyby_AndIgnoresSuppressedOrSubsonic()
        {
            Vector3 origin = new Vector3(0f, 1.6f, 0f);
            Vector3 end = new Vector3(0f, 1.6f, 100f);
            Vector3 listenerNear = new Vector3(2.5f, 1.6f, 40f);

            // Supersonic (880 m/s), unsuppressed, passing 2.5m away -> crack!
            bool whiz = WeaponController.TryComputeWhiz(origin, end, listenerNear, 880f, suppressed: false, out Vector3 closest, out float miss, out float delay);
            Assert.IsTrue(whiz);
            Assert.AreEqual(2.5f, miss, 1e-3f);
            Assert.AreEqual(40f, closest.z, 1e-3f);
            float expectedReportDelay = Vector3.Distance(origin, listenerNear) / AudioMath.SpeedOfSound;
            Assert.Less(delay, expectedReportDelay, "Supersonic crack must arrive before muzzle report");

            // Suppressed -> no crack.
            Assert.IsFalse(WeaponController.TryComputeWhiz(origin, end, listenerNear, 880f, suppressed: true, out _, out _, out _));

            // Subsonic (280 m/s) -> no crack.
            Assert.IsFalse(WeaponController.TryComputeWhiz(origin, end, listenerNear, 280f, suppressed: false, out _, out _, out _));

            // Too far (> 12 m) -> no crack.
            Assert.IsFalse(WeaponController.TryComputeWhiz(origin, end, new Vector3(15f, 1.6f, 40f), 880f, suppressed: false, out _, out _, out _));

            // Direct hit on listener (< 0.9 m from end) -> no flyby crack.
            Assert.IsFalse(WeaponController.TryComputeWhiz(origin, new Vector3(2.5f, 1.6f, 40.2f), listenerNear, 880f, suppressed: false, out _, out _, out _));
        }

        [Test]
        public void GeneratedFxAssets_ExistAndEnableInstancing()
        {
            string[] mats =
            {
                "Assets/Materials/Fx/Mat_Fx_Smoke.mat",
                "Assets/Materials/Fx/Mat_Fx_Dust.mat",
                "Assets/Materials/Fx/Mat_Fx_Fire.mat",
                "Assets/Materials/Fx/Mat_Fx_MuzzleStar.mat",
                "Assets/Materials/Fx/Mat_Fx_Spark.mat",
                "Assets/Materials/Fx/Mat_Fx_Splash.mat",
                "Assets/Materials/Fx/Mat_Fx_BloodMist.mat",
                "Assets/Materials/Fx/Mat_Fx_Shockwave.mat",
                "Assets/Materials/Fx/Mat_Fx_DebrisLit.mat",
                "Assets/Materials/Fx/Mat_Fx_VehicleTracer.mat",
            };

            foreach (string path in mats)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(m, $"Missing FX material: {path}");
                Assert.IsTrue(m.enableInstancing, $"Material must enable GPU instancing: {path}");
            }

            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Mesh>("Assets/VFX/Meshes/Mesh_DebrisChunk.asset"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Mesh>("Assets/VFX/Meshes/Mesh_WoodSplinter.asset"));
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Mesh>("Assets/VFX/Meshes/Mesh_Casing.asset"));
        }
    }
}
