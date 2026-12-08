using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.TerrainView;

namespace TenTides.Tests.EditMode.Terrain
{
    public sealed class TerrainSplatRulesTests
    {
        private static readonly TerrainRuleKind[] AllKinds =
        {
            TerrainRuleKind.Generic,
            TerrainRuleKind.Sandy,
            TerrainRuleKind.Mud,
        };

        [Test]
        public void BiomeSets_PickExpectedLayersPerBiome()
        {
            CollectionAssert.AreEqual(
                new[] { "terrain_sand", "terrain_meadow", "terrain_rock", "terrain_forest_floor" },
                TerrainBiomeSets.For("temperate"));
            CollectionAssert.AreEqual(
                new[] { "terrain_sand", "terrain_burned", "terrain_rock", "terrain_mud" },
                TerrainBiomeSets.For("mud"));
            CollectionAssert.AreEqual(
                new[] { "terrain_snow", null, "terrain_rock", "terrain_gravel" },
                TerrainBiomeSets.For("snow"));
            CollectionAssert.AreEqual(
                new[] { "terrain_sand", null, "terrain_sandstone", "terrain_dry_rocks" },
                TerrainBiomeSets.For("DESERT"));
            // Biome lạ hoặc rỗng rơi về bộ mặc định như web (TERRAIN_SETS.default).
            CollectionAssert.AreEqual(
                new[] { "terrain_sand", "terrain_grass", "terrain_rock", "terrain_path" },
                TerrainBiomeSets.For(null));
            CollectionAssert.AreEqual(TerrainBiomeSets.For(null), TerrainBiomeSets.For("island"));

            Assert.AreEqual(TerrainRuleKind.Sandy, TerrainBiomeSets.RuleKindFor("desert"));
            Assert.AreEqual(TerrainRuleKind.Sandy, TerrainBiomeSets.RuleKindFor("snow"));
            Assert.AreEqual(TerrainRuleKind.Mud, TerrainBiomeSets.RuleKindFor("mud"));
            Assert.AreEqual(TerrainRuleKind.Generic, TerrainBiomeSets.RuleKindFor("temperate"));
        }

        [Test]
        public void EveryBiomeUsesAtMostFourLayers()
        {
            // URP Terrain Lit chỉ trộn theo độ cao tới 4 lớp.
            foreach (string biome in new[] { "temperate", "jungle", "desert", "snow", "mud", "default" })
            {
                Assert.LessOrEqual(TerrainBiomeSets.For(biome).Length, TerrainBiomeSets.Channels, biome);
            }
        }

        [Test]
        public void Weights_AreNonNegativeAndSumToOne_OnEveryCell()
        {
            float[,] h = RollingHeights(48, 48, 3f, 14f);
            foreach (TerrainRuleKind kind in AllKinds)
            {
                float[,,] w = TerrainSplatRules.Compute(h, 2f, new List<TerrainHub>(), kind);
                for (int j = 0; j < 48; j++)
                {
                    for (int i = 0; i < 48; i++)
                    {
                        float sum = 0f;
                        for (int k = 0; k < TerrainBiomeSets.Channels; k++)
                        {
                            float v = w[j, i, k];
                            Assert.GreaterOrEqual(v, 0f);
                            Assert.LessOrEqual(v, 1f + 1e-5f);
                            sum += v;
                        }
                        Assert.AreEqual(1f, sum, 1e-4f, $"{kind} ô ({i},{j})");
                    }
                }
            }
        }

        [Test]
        public void SteepSlope_AboveWater_IsRockDominated()
        {
            // Dốc 3 m mỗi m (đủ đứng theo ngưỡng web), cao hơn 2 m so với mặt nước.
            const int n = 40;
            var h = new float[n, n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    h[j, i] = 10f + 3f * i;

            float[,,] w = TerrainSplatRules.Compute(h, 1f, new List<TerrainHub>(), TerrainRuleKind.Generic);
            for (int i = 3; i < n - 3; i++)
            {
                Assert.Greater(w[10, i, 2], 0.9f, $"đá ở ô {i}");
            }
        }

        [Test]
        public void ShoreAndWetGround_AreSand()
        {
            // Nước ở bên trái (cao −5 m), bờ phẳng 0.1 m trên mặt nước ở cột 10 và 11.
            const int n = 40;
            var h = new float[n, n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    h[j, i] = i < 10 ? -5f : (i < 12 ? 0.1f : 0.1f + 0.5f * (i - 12));

            foreach (TerrainRuleKind kind in AllKinds)
            {
                float[,,] w = TerrainSplatRules.Compute(h, 1f, new List<TerrainHub>(), kind);
                Assert.Greater(w[20, 10, 0], 0.5f, $"{kind}: bờ nước phải là cát");
                Assert.Greater(w[20, 11, 0], 0.5f, $"{kind}: bờ nước phải là cát");
            }
        }

        [Test]
        public void River_GetsNarrowBank_ButSeaKeepsWideBeach()
        {
            // Biển rộng 80 m ở bên trái, sông rộng 8 m ở cột 150..157 nối ra biển qua kênh hàng 0..5; đất phẳng 1 m.
            const int n = 240;
            var h = new float[n, n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    h[j, i] = i < 80 || (i >= 150 && i < 158) || (j < 6 && i >= 80) ? -3f : 1f;

            float[,,] w = TerrainSplatRules.Compute(h, 1f, new List<TerrainHub>(), TerrainRuleKind.Generic);
            Assert.Greater(w[120, 88, 0], 0.9f, "cách biển 8 m vẫn là bãi cát");
            Assert.Greater(w[120, 166, 1], 0.9f, "cách sông 8 m đã là cỏ");
            Assert.Greater(w[120, 158, 0] + w[120, 158, 3], 0.9f, "sát mép sông là cát lẫn bùn");
            Assert.Greater(w[120, 158, 3], 0.2f, "bờ sông có bùn, không chỉ cát");
        }

        [Test]
        public void Hub_PullsGroundTowardsPackedDirt()
        {
            // Đất phẳng 5 m trên mặt nước, cứ điểm ở giữa: đất nện (kênh đất) lấn vào quanh tâm.
            const int n = 200;
            var h = new float[n, n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    h[j, i] = 5f;

            var hubs = new List<TerrainHub> { new TerrainHub(100f, 100f, 14f, 0.8f) };
            float[,,] w = TerrainSplatRules.Compute(h, 1f, hubs, TerrainRuleKind.Generic);
            float center = w[100, 100, 3];
            float far = w[100, 160, 3];
            Assert.GreaterOrEqual(center, 0.4f, "đất nện ở tâm cứ điểm");
            Assert.Greater(center, far + 0.05f, "đất nện giảm dần ra xa cứ điểm");
        }

        [Test]
        public void LargestMap_SplatComputesUnderBudget()
        {
            // Naval: 2000 m, lưới alphamap 512 (cạnh ô ≈ 3.9 m), 400 điểm cứ điểm.
            const int n = 512;
            float cell = 2000f / (n - 1);
            var h = new float[n, n];
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    h[j, i] = 20f * (float)Math.Sin(i * cell / 120f) * (float)Math.Cos(j * cell / 90f) + 5f;

            var rng = new Random(7);
            var hubs = new List<TerrainHub>();
            for (int k = 0; k < 400; k++)
            {
                hubs.Add(new TerrainHub((float)rng.NextDouble() * 2000f, (float)rng.NextDouble() * 2000f, 6f, 0.6f));
            }

            TerrainSplatRules.Compute(h, cell, hubs, TerrainRuleKind.Generic);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            float[,,] w = TerrainSplatRules.Compute(h, cell, hubs, TerrainRuleKind.Generic);
            sw.Stop();
            Assert.Less(sw.ElapsedMilliseconds, 1500L, "tính splat map lớn nhất quá 1,5 s");
            Assert.AreEqual(n, w.GetLength(0));
        }

        private static float[,] RollingHeights(int rows, int cols, float amplitude, float wavelength)
        {
            var h = new float[rows, cols];
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < cols; i++)
                    h[j, i] = amplitude * (float)Math.Sin(i * 2f / wavelength) + amplitude * (float)Math.Cos(j * 2f / wavelength) - 1f;
            return h;
        }
    }
}
