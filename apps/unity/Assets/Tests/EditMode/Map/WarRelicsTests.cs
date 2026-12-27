using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.MapGen;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class WarRelicsTests
    {
        private static MapPlacements Placements()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("dienbien", out _, out MapPlacements p, out _, out string err), err);
            return p;
        }

        private static List<WarRelics.Item> Layout(MapPlacements p, List<Vector2> pois)
        {
            Assert.IsTrue(MapScatter.TryGenerate("dienbien", 1u, p, out ScatterResult scatter));
            return WarRelics.Layout(p, (x, z) => (float)DienBienMap.Height(x, z), scatter.Trees, pois);
        }

        [Test]
        public void AlongMainRoutes_MedianDistanceToFeatureIsWithin15m()
        {
            var pois = new List<Vector2>();
            Layout(Placements(), pois);
            var distances = new List<float>();
            foreach (Vector2[] route in WarRelics.Routes)
                foreach ((Vector2 at, Vector2 _) in WarRelics.Walk(route, 2f))
                {
                    float best = float.MaxValue;
                    foreach (Vector2 o in pois) best = Mathf.Min(best, Vector2.Distance(at, o));
                    distances.Add(best);
                }
            distances.Sort();
            Assert.LessOrEqual(distances[distances.Count / 2], WarRelics.Spacing);
        }

        [Test]
        public void NothingInsideBuildings_OnFlags_OrSpawns()
        {
            MapPlacements p = Placements();
            List<WarRelics.Item> items = Layout(p, new List<Vector2>());
            Assert.Greater(items.Count, 100);
            foreach (WarRelics.Item it in items)
            {
                foreach (FlagPlacement f in p.flags)
                    Assert.Greater(Vector2.Distance(new Vector2(it.X, it.Z), new Vector2(f.x, f.z)), f.r + 6f, it.Kind);
                foreach (BasePlacement b in new[] { p.bases.blue, p.bases.red })
                    Assert.Greater(Vector2.Distance(new Vector2(it.X, it.Z), new Vector2(b.x + 38f * Mathf.Sin(b.face), b.z + 38f * Mathf.Cos(b.face))), 16f, it.Kind);
                foreach (BoxPlacement b in p.boxes)
                {
                    float dx = it.X - b.x, dz = it.Z - b.z, c = Mathf.Cos(b.rot), s = Mathf.Sin(b.rot);
                    Assert.IsFalse(Mathf.Abs(dx * c - dz * s) < b.w * 0.5f && Mathf.Abs(dx * s + dz * c) < b.d * 0.5f, $"{it.Kind} trong khối tại {b.x},{b.z}");
                }
            }
        }

        [Test]
        public void GroundRelics_AreTooLowToLookLikeCover()
        {
            Dictionary<string, Mesh> meshes = WarRelics.LoadMeshes(null);
            var kinds = new HashSet<string>();
            foreach (WarRelics.Item it in Layout(Placements(), new List<Vector2>())) kinds.Add(it.Kind);
            foreach (string kind in kinds)
            {
                Assert.IsTrue(meshes.ContainsKey(kind), kind);
                if (kind != "chute_tree") Assert.LessOrEqual(meshes[kind].bounds.max.y * 1.1f, 0.52f, kind);
            }
            foreach (Mesh m in meshes.Values) Object.DestroyImmediate(m);
        }

        [Test]
        public void CraterRims_SitOnRealTerrainCraters()
        {
            List<Crater> craters = WarRelics.Craters();
            int real = craters.FindAll(c => DienBienMap.Height(c.X, c.Z) - DienBienMap.Ground(c.X, c.Z) < -c.D * 0.5).Count;
            Assert.GreaterOrEqual(real, craters.Count * 95 / 100);
        }

        [Test]
        public void Load_DienBien_ReplacesM24AndTable_AndHidesWithBox()
        {
            using (LoadedMap loaded = MapLoader.Load("dienbien", 1u))
            {
                Transform root = loaded.Root.transform.Find("WarRelics");
                Assert.IsNotNull(root);
                var drawer = root.GetComponent<WarRelicDrawer>();
                Assert.Greater(drawer.InstanceCount, 100);
                BoxPlacement[] boxes = loaded.Placements.boxes;
                int models = 0;
                for (int i = 0; i < boxes.Length; i++)
                {
                    string model = WarRelics.ModelFor(boxes[i]);
                    if (model == null) continue;
                    Transform t = root.Find($"{model}_{i}");
                    Assert.IsNotNull(t, model);
                    loaded.SetPropVisible(i, false);
                    Assert.IsFalse(t.gameObject.activeSelf);
                    models++;
                }
                Assert.AreEqual(4, models);
            }
        }

        [Test]
        public void SnowTallGrass_IsDryStraw()
        {
            Color snow = MapVegetation.TallGrassColour("snow");
            Assert.Greater(snow.r, snow.g);
            Assert.Greater(MapVegetation.TallGrassColour("jungle").g, MapVegetation.TallGrassColour("jungle").r);
        }
    }
}
