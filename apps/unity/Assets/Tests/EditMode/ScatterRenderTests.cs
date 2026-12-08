using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.MapGen;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Core/MapGen rải theo seed 1 phải khớp placements.json; vẽ cây, cỏ, đồ vặt theo seed bất kỳ.</summary>
    public class ScatterRenderTests
    {
        private static readonly string[] ScatterMapIds =
        {
            "frontier",
            "dienbien",
            "normandy",
            "verdun",
            "stalingrad",
            "alamein",
            "phadin",
            "island",
        };

        private const float MatchRadiusMetres = 0.05f;
        private const double MinMatchRate = 0.99;

        [TestCaseSource(nameof(ScatterMapIds))]
        public void Seed1_CoreScatter_MatchesPlacementsWithinFiveCm(string mapId)
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles(mapId, out _, out MapPlacements p, out _, out string err), err);
            Assert.IsTrue(MapScatter.TryGenerate(mapId, 1u, p, out ScatterResult result), $"[{mapId}] no scatter for seed 1");

            var treesExpected = new List<Vector2>();
            if (p.trees != null) foreach (TreePlacement t in p.trees) treesExpected.Add(new Vector2(t.x, t.z));
            var treesActual = new List<Vector2>();
            foreach (MapTree t in result.Trees) treesActual.Add(new Vector2((float)t.X, (float)t.Z));

            var grassExpected = new List<Vector2>();
            if (p.tallGrass != null) foreach (GrassPlacement g in p.tallGrass) grassExpected.Add(new Vector2(g.x, g.z));
            var grassActual = new List<Vector2>();
            foreach (GrassPatch g in result.TallGrass) grassActual.Add(new Vector2((float)g.X, (float)g.Z));

            var clutterExpected = new List<Vector2>();
            var clutterActual = new List<Vector2>();
            int clutterPropMismatch = 0;
            if (p.clutter != null)
            {
                foreach (ClutterPlacement c in p.clutter) clutterExpected.Add(new Vector2(c.x, c.z));
            }
            foreach (ClutterItem c in result.Clutter) clutterActual.Add(new Vector2((float)c.X, (float)c.Z));
            if (p.clutter != null && result.Clutter.Count == p.clutter.Length)
            {
                for (int i = 0; i < p.clutter.Length; i++)
                {
                    if (p.clutter[i].prop != result.Clutter[i].Prop) clutterPropMismatch++;
                }
            }

            double treeRate = MatchRate(treesExpected, treesActual, MatchRadiusMetres);
            double grassRate = MatchRate(grassExpected, grassActual, MatchRadiusMetres);
            double clutterRate = MatchRate(clutterExpected, clutterActual, MatchRadiusMetres);

            Debug.Log($"[ScatterSeed1] {mapId}: trees {treesActual.Count}/{treesExpected.Count} rate={treeRate:P2}, " +
                      $"grass {grassActual.Count}/{grassExpected.Count} rate={grassRate:P2}, " +
                      $"clutter {clutterActual.Count}/{clutterExpected.Count} rate={clutterRate:P2} propMismatch={clutterPropMismatch}");

            Assert.That(treeRate, Is.GreaterThanOrEqualTo(MinMatchRate), $"[{mapId}] tree match rate");
            Assert.That(grassRate, Is.GreaterThanOrEqualTo(MinMatchRate), $"[{mapId}] tall grass match rate");
            Assert.That(clutterRate, Is.GreaterThanOrEqualTo(MinMatchRate), $"[{mapId}] clutter match rate");
            Assert.AreEqual(0, clutterPropMismatch, $"[{mapId}] clutter prop kinds differ from placements");
        }

        [Test]
        public void Load_OtherSeed_BuildsTreesGrassClutterAndTrunkColliders()
        {
            using (LoadedMap loaded = MapLoader.Load("verdun", 98765u))
            {
                MapVegetation veg = loaded.Vegetation;
                Assert.IsNotNull(veg, "vegetation must be built for a war map at any seed");
                Assert.Greater(loaded.TreeCount, 0);
                Assert.Greater(loaded.TallGrassCount, 0);
                Assert.Greater(loaded.ClutterCount, 0);
                Assert.AreEqual(loaded.TreeCount, loaded.TreeColliderCount);

                CapsuleCollider[] trunks = loaded.Root.GetComponentsInChildren<CapsuleCollider>(true);
                Assert.AreEqual(loaded.TreeColliderCount, trunks.Length);
                int worldLayer = LayerMask.NameToLayer("World");
                if (worldLayer >= 0)
                {
                    foreach (CapsuleCollider c in trunks)
                    {
                        Assert.AreEqual(worldLayer, c.gameObject.layer);
                    }
                }

                Assert.Greater(veg.DrawBatchCount, 0);
                Assert.Greater(veg.InstanceCount, loaded.TreeCount + loaded.TallGrassCount);
            }
        }

        [Test]
        public void Submit_FarCamera_CullsGrassButKeepsTrees()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier", 98765u))
            {
                MapVegetation veg = loaded.Vegetation;
                veg.Submit(new Vector3(1e6f, 0f, 1e6f));
                int farVisible = veg.VisibleBatchesLastCamera;
                Assert.Less(farVisible, veg.DrawBatchCount, "grass batches beyond the draw distance must be culled");
                Assert.Greater(farVisible, 0, "trees and clutter are never culled");
            }
        }

        [Test]
        public void Submit_PerFrame_DoesNotAllocateManagedMemory()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier", 98765u))
            {
                MapVegetation veg = loaded.Vegetation;
                veg.Submit(Vector3.zero);

                long before = System.GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 100; i++)
                {
                    veg.Submit(new Vector3(i * 0.5f, 2f, -i * 0.5f));
                }
                long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

                Assert.Less(allocated, 4096L, $"Submit allocated {allocated} bytes over 100 frames");
            }
        }

        /// <summary>Tỷ lệ phần tử kỳ vọng có một phần tử thực tế trong bán kính (XZ).</summary>
        private static double MatchRate(List<Vector2> expected, List<Vector2> actual, float radius)
        {
            if (expected.Count == 0) return actual.Count == 0 ? 1.0 : 0.0;

            float r2 = radius * radius;
            int matched = 0;
            foreach (Vector2 e in expected)
            {
                foreach (Vector2 a in actual)
                {
                    if ((a - e).sqrMagnitude <= r2)
                    {
                        matched++;
                        break;
                    }
                }
            }
            return matched / (double)expected.Count;
        }
    }
}
