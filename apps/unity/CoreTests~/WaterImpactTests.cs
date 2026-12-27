using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.Water;

namespace TenTides.Core.Tests
{
    [TestFixture]
    public class WaterImpactTests
    {
        private readonly List<WaterHit> _hits = new List<WaterHit>();
        private void Add(WaterHit h) => _hits.Add(h);

        [SetUp]
        public void SetUp()
        {
            WaterEvents.HasWater = true;
            WaterEvents.SurfaceY = 0f;
            WaterEvents.Hit += Add;
            WaterImpact.Reset();
            _hits.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            WaterEvents.Hit -= Add;
            WaterEvents.HasWater = false;
        }

        [TestCase(-6f, WaterBlastClass.None)]
        [TestCase(-1f, WaterBlastClass.Above)]
        [TestCase(0f, WaterBlastClass.Above)]
        [TestCase(1f, WaterBlastClass.Shallow)]
        [TestCase(7f, WaterBlastClass.Deep)]
        public void ClassifyByDepth(float depth, WaterBlastClass want) => Assert.AreEqual(want, WaterImpact.Classify(depth, 5f));

        [Test]
        public void ColumnHeights_MatchWeaponSize()
        {
            Assert.That(WaterImpact.ColumnHeight(WaterImpact.BlastRadius("frag"), 0f), Is.InRange(4f, 7f));
            Assert.That(WaterImpact.ColumnHeight(WaterImpact.BlastRadius("shell"), 0f), Is.InRange(10f, 25f));
            Assert.AreEqual(0.5f, WaterImpact.BulletColumn("pistol"));
            Assert.That(WaterImpact.BulletColumn("ar"), Is.InRange(1f, 1.5f));
            Assert.That(WaterImpact.BulletColumn("sniper"), Is.InRange(2f, 3f));
        }

        [Test]
        public void TryBlast_SuppressesFireOnlyUnderWater_AndRaisesOncePerBoom()
        {
            Assert.IsFalse(WaterImpact.TryBlast(0f, 1f, 0f, 5f), "trên mặt nước: vẫn có lửa");
            Assert.IsTrue(WaterImpact.TryBlast(20f, -1f, 0f, 5f));
            Assert.IsTrue(WaterImpact.TryBlast(20f, -1f, 0f, 5f), "pool thứ hai cũng phải bỏ lửa");
            Assert.IsFalse(WaterImpact.TryBlast(40f, 30f, 0f, 5f));
            Assert.AreEqual(2, _hits.Count);
            Assert.AreEqual(WaterHitKind.Blast, _hits[1].Kind);
            Assert.AreEqual(0.5f, _hits[1].Strength, 1e-5f);
            WaterEvents.HasWater = false;
            Assert.IsFalse(WaterImpact.TryBlast(60f, -1f, 0f, 5f));
        }

        [Test]
        public void BulletPath_ObliqueAndUnderwater()
        {
            Assert.IsTrue(WaterImpact.BulletPath(1f, -3f, 0f, out float t));
            Assert.AreEqual(0.25f, t, 1e-5f);
            Assert.IsTrue(WaterImpact.BulletPath(-0.5f, 2f, 0f, out t), "bắn từ dưới nước");
            Assert.AreEqual(0f, t);
            Assert.IsFalse(WaterImpact.BulletPath(2f, 1f, 0f, out _));
        }

        [Test]
        public void Body_EntryThenWake_NoEventOnSpawn()
        {
            var s = new WaterBodyState();
            Assert.AreEqual(WaterBodyEvent.None, WaterImpact.Body(ref s, 0f, 0.5f, 0f, 0.05f, false, 0.0));
            Assert.AreEqual(WaterBodyEvent.Entry, WaterImpact.Body(ref s, 0f, -0.3f, 0f, 0.1f, false, 0.1));
            Assert.AreEqual(WaterBodyEvent.Wake, WaterImpact.Body(ref s, 0.3f, -0.3f, 0f, 0.1f, false, 0.2));
            Assert.AreEqual(WaterBodyEvent.None, WaterImpact.Body(ref s, 0.6f, -0.3f, 0f, 0.1f, false, 0.3), "4 lần/giây");
            Assert.AreEqual(2, _hits.Count);

            Assert.IsTrue(WaterImpact.RaiseEntry(0.1f, 0f, -0.1f, 0f, 0.1f, 0.12f));
            Assert.IsFalse(WaterImpact.RaiseEntry(-0.1f, 0f, -0.2f, 0f, 0.1f, 0.12f));
        }

        [Test]
        public void Atlas_TransparentBorders_ErodesOverColumns()
        {
            const int c = 32;
            foreach (WaterSprite kind in (WaterSprite[])Enum.GetValues(typeof(WaterSprite)))
            {
                byte[] a = WaterImpactAtlas.Bake(kind, c);
                int w = c * WaterImpactAtlas.Columns;
                long first = 0, last = 0;
                for (int y = 0; y < c; y++)
                {
                    for (int x = 0; x < c; x++)
                    {
                        first += a[y * w + x];
                        last += a[y * w + (WaterImpactAtlas.Columns - 1) * c + x];
                        if (x == 0 || y == 0 || x == c - 1 || y == c - 1) Assert.AreEqual(0, a[y * w + x], kind + " viền");
                    }
                }
                Assert.Greater(first, c * c * 8, kind + " phải có hình");
                Assert.Less(last, first, kind + " phải xói dần");
            }
        }

        [Test]
        public void WakeTracker_FindsHeadingAndSpeed()
        {
            var t = new WaterWakeTracker();
            Assert.IsFalse(t.Step(0f, 0f, 1.0, out _, out _, out _));
            Assert.IsFalse(t.Step(10f, 0f, 1.0, out _, out _, out _));
            Assert.IsTrue(t.Step(0.5f, 0f, 1.25, out float dx, out float dz, out float speed));
            Assert.AreEqual(1f, dx, 1e-4f);
            Assert.AreEqual(0f, dz, 1e-4f);
            Assert.AreEqual(2f, speed, 1e-4f);
        }
    }
}
