using NUnit.Framework;
using TenTides.Core.Combat;

namespace TenTides.Core.Tests
{
    /// <summary>W24 gore: ngân sách decal, tầm văng, vũng loang, rỉ máu, vệt mép màn hình, hình decal.</summary>
    public class GoreTests
    {
        [Test]
        public void Budget_ReachAndPuddle()
        {
            Assert.AreEqual(96, GoreMath.MaxDecals);
            Assert.LessOrEqual(GoreMath.Reach(false, 999), GoreMath.BodyReachMax);
            Assert.Greater(GoreMath.Reach(true, 90), GoreMath.Reach(false, 90));
            Assert.Greater(GoreMath.SplatterSize(true, 50), GoreMath.SplatterSize(false, 50));
            Assert.Less(GoreMath.PuddleRadius(1f, 0f), 0.1f);
            Assert.Less(GoreMath.PuddleRadius(1f, 1f), GoreMath.PuddleRadius(1f, 3f));
            Assert.AreEqual(1f, GoreMath.PuddleRadius(1f, GoreMath.PuddleGrowSeconds), 1e-5f);
            Assert.AreEqual(0f, GoreMath.PuddleOpacity(GoreMath.PuddleLifeSeconds), 1e-5f);
        }

        [Test]
        public void Bleed_And_EdgeSmear()
        {
            Assert.IsTrue(GoreMath.IsBleeding(20, 100));
            Assert.IsFalse(GoreMath.IsBleeding(80, 100));
            Assert.IsFalse(GoreMath.IsBleeding(0, 100));
            Assert.Less(GoreMath.DripInterval(0.05f), GoreMath.DripInterval(0.3f));
            Assert.Greater(GoreMath.EdgePeak(30, false, GoreMath.Lowness(10, 100)), GoreMath.EdgePeak(30, false, GoreMath.Lowness(100, 100)));
            GoreMath.EdgeAnchor(0f, out float x, out float y);
            Assert.AreEqual(50f, x, 1e-3f);
            Assert.AreEqual(0f, y, 1e-3f, "bị bắn từ trước mặt: vệt ở mép trên, không ở giữa");
            GoreMath.EdgeAnchor(90f, out x, out y);
            Assert.AreEqual(100f, x, 1e-3f);
        }

        [Test]
        public void Shapes_OpaqueCore_ClearBorder()
        {
            for (int v = 0; v < GoreShapes.Variants; v++)
            {
                const int n = 128;
                float[] spatter = GoreShapes.Raster(GoreShape.Splatter, n, v);
                Assert.Greater(spatter[(int)(n * 0.275f) * n + n / 2], 0.9f, "lõi đặc");
                Assert.Greater(GoreShapes.Raster(GoreShape.Floor, n, v)[n / 2 * n + n / 2], 0.9f);
                Assert.Greater(GoreShapes.PuddleAlpha(0.5f, 0.5f, v), 0.9f);
                foreach (GoreShape shape in new[] { GoreShape.Splatter, GoreShape.Puddle, GoreShape.Floor, GoreShape.Drip })
                {
                    float[] a = GoreShapes.Raster(shape, n, v);
                    for (int i = 0; i < n; i++)
                        Assert.AreEqual(0f, a[i] + a[(n - 1) * n + i] + a[i * n] + a[i * n + n - 1], $"{shape} chạm viền ô");
                }
                for (int i = 0; i <= 20; i++) Assert.AreEqual(0f, GoreShapes.EdgeSmearAlpha(1f, i / 20f, v));
            }
        }
    }
}
