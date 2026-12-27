using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Protocol;
using TenTides.Core.Water;
using TenTides.VehiclesView;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace TenTides.Tests.EditMode.Fx
{
    public class WaterFxTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            WaterEvents.HasWater = true;
            WaterEvents.SurfaceY = 0f;
            WaterImpact.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            WaterEvents.HasWater = false;
            foreach (GameObject go in _created) Object.DestroyImmediate(go);
            _created.Clear();
        }

        private T New<T>() where T : Component
        {
            var go = new GameObject(typeof(T).Name);
            _created.Add(go);
            return go.AddComponent<T>();
        }

        private WeaponFxPool Pool()
        {
            var pool = New<WeaponFxPool>();
            pool.Prewarm();
            return pool;
        }

        [Test]
        public void ShallowBlast_WaterOnly_NoFireNoScorch()
        {
            WeaponFxPool water = Pool();
            var vehicles = New<VehicleFxPool>();
            var cfx = TenTides.WreckSmoke.CombatFx.Instance;
            int booms = cfx.ExplosionCount;
            vehicles.HandleBoom(new BoomMessage { kind = "frag", x = 0, y = -1, z = 0 }, 1f);
            Assert.AreEqual(booms, cfx.ExplosionCount, "nổ nông không được sinh lửa/bụi");
            Assert.Greater(water.WaterDropsPs.particleCount, 0);
            Assert.AreEqual(0, water.DustParticleSystem.particleCount);
            // Bọt chỉ có khi cột nước đổ xuống lại, không có sẵn lúc nổ.
            Assert.AreEqual(0, water.WaterFoamPs.particleCount);
            for (int i = 0; i < 60; i++) water.Step(i * 0.05f, 0.05f, Vector3.up * 10f, ~0);
            Assert.Greater(water.WaterFoamPs.particleCount, 0);
        }

        [Test]
        public void Bullet_RaisesOneSizedEvent_AndUnderwaterOnlyBubbles()
        {
            WeaponFxPool pool = Pool();
            var hits = new List<WaterHit>();
            void Add(WaterHit h) => hits.Add(h);
            WaterEvents.Hit += Add;
            try
            {
                pool.SpawnWaterBullet(Vector3.zero, new Vector3(0f, -1f, 1f), 2.5f);
                Assert.AreEqual(1, hits.Count);
                Assert.AreEqual(WaterHitKind.Bullet, hits[0].Kind);
                Assert.AreEqual(0.08f, hits[0].Strength, 1e-4f);
                int drops = pool.WaterDropsPs.particleCount;
                pool.SpawnWaterBullet(new Vector3(0f, -2f, 0f), Vector3.forward, 1.3f);
                Assert.AreEqual(1, hits.Count);
                Assert.AreEqual(drops, pool.WaterDropsPs.particleCount);
                Assert.Greater(pool.WaterBubblesPs.particleCount, 0);
            }
            finally
            {
                WaterEvents.Hit -= Add;
            }
        }

        [Test]
        public void WaterFx_NoGcAfterWarmup()
        {
            WeaponFxPool pool = Pool();
            void Fire()
            {
                pool.SpawnWaterBullet(Vector3.zero, new Vector3(0f, -1f, 1f), 1.3f);
                WaterEvents.Raise(new WaterHit(5f, -1f, 0f, 5f, 0.5f, WaterHitKind.Blast));
                pool.Step(1f, 0.05f, Vector3.up * 10f, ~0);
            }
            Fire();
            Assert.That(() => Fire(), Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void TenBlasts_StayUnderCaps()
        {
            WeaponFxPool pool = Pool();
            for (int i = 0; i < 10; i++) WaterEvents.Raise(new WaterHit(i * 20f, -1f, 0f, 9f, 0.9f, WaterHitKind.Blast));
            Assert.LessOrEqual(pool.SplashParticleSystem.particleCount, WeaponFxPool.MaxWaterColumn);
            Assert.LessOrEqual(pool.WaterDropsPs.particleCount, WeaponFxPool.MaxWaterDrops);
            Assert.LessOrEqual(WeaponFxPool.WaterMaxParticles, 2000);
        }
    }
}
