using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Core.MapGen;
using TenTides.Map;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Vegetation
{
    /// <summary>W27 trees: loài theo chỗ, ba dáng mỗi loài, gốc đúng vị trí dữ liệu, trần tam giác, lau và hố bom.</summary>
    public class TropicalTreeTests
    {
        [Test]
        public void Species_DeterministicByPosition_JungleOnly()
        {
            var seen = new HashSet<TreeSpecies>();
            for (int i = 0; i < 200; i++)
            {
                double x = i * 3.7, z = i * -2.9;
                foreach (string kind in new[] { "broadleaf", "palm" })
                {
                    bool near = i % 2 == 0;
                    TreeSpecies s = MapVegetation.SpeciesFor(kind, x, z, 6.2, true, near);
                    Assert.AreEqual(s, MapVegetation.SpeciesFor(kind, x, z, 6.2, true, near));
                    seen.Add(s);
                    Assert.AreEqual(kind == "palm" ? TreeSpecies.Palm : TreeSpecies.Forest, MapVegetation.SpeciesFor(kind, x, z, 6.2, false, near));
                    if (kind == "broadleaf" && !near) Assert.AreEqual(TreeSpecies.Forest, s, "xa làng/suối là rừng");
                }
            }
            Assert.AreEqual(4, seen.Count);
            Assert.AreEqual(TreeSpecies.Palm, MapVegetation.SpeciesFor("palm", 1, 2, 8.0, true, true), "cao hơn chuối thật thì giữ dừa");
        }

        [Test]
        public void TropicalPose_RootStaysAtDataPosition_TrunkNotThinnerThanCollider()
        {
            var t = new MapTree { Id = "t7", Kind = "broadleaf", X = 12.5, Z = -40.25, Height = 9, Lean = 1.2 };
            foreach (TreeSpecies s in new[] { TreeSpecies.Bamboo, TreeSpecies.Banana })
            {
                Matrix4x4 m = MapVegetation.TropicalPose(t, s, 3f).matrix;
                Assert.AreEqual(-12.5f, m.m03, 1e-4f);
                Assert.AreEqual(3f, m.m13, 1e-4f);
                Assert.AreEqual(-40.25f, m.m23, 1e-4f);
                Assert.That(((Vector3)m.GetColumn(0)).magnitude, Is.GreaterThanOrEqualTo(0.99f));
                Assert.That(((Vector3)m.GetColumn(1)).magnitude, s == TreeSpecies.Banana ? Is.EqualTo(9f).Within(1e-3f) : Is.GreaterThanOrEqualTo(TropicalMeshes.BambooMinHeight));
            }
        }

        [Test]
        public void BambooAndBanana_ThreeShapes_TriangleBudget_LeavesAboveHead()
        {
            // Chiều cao instance thấp nhất: tre 7 m, chuối 6 m (dừa thấp nhất của dữ liệu).
            Check(TropicalMeshes.Bamboo, 956, 260, TropicalMeshes.BambooMinHeight);
            Check(TropicalMeshes.Banana, 680, 140, 6f);
        }

        private static void Check(Func<int, bool, Mesh> build, int nearMax, int farMax, float height)
        {
            var sizes = new HashSet<Vector3>();
            for (int s = 0; s < TropicalMeshes.Shapes; s++)
            {
                Mesh near = build(s, false), far = build(s, true);
                try
                {
                    Assert.That(near.triangles.Length / 3, Is.LessThanOrEqualTo(nearMax), near.name);
                    Assert.That(far.triangles.Length / 3, Is.LessThanOrEqualTo(farMax), far.name);
                    sizes.Add(near.bounds.size);
                    Vector3[] v = near.vertices;
                    // Dưới tầm đầu người chỉ có thân, sát gốc.
                    foreach (Vector3 p in v)
                        if (p.y * height < 2f) Assert.That(new Vector2(p.x, p.z).magnitude, Is.LessThan(0.6f), near.name);
                    if (near.name.StartsWith("VegBanana")) Assert.That(near.bounds.max.y, Is.EqualTo(1f).Within(0.03f), "ngọn chuối chạm đỉnh collider");
                }
                finally
                {
                    Object.DestroyImmediate(near);
                    Object.DestroyImmediate(far);
                }
            }
            Assert.AreEqual(TropicalMeshes.Shapes, sizes.Count);
        }

        [Test]
        public void BambooClump_AsWideAsColliderAtChest_NoSlit()
        {
            for (int s = 0; s < TropicalMeshes.Shapes; s++)
            {
                Mesh m = TropicalMeshes.Bamboo(s, false);
                try
                {
                    Assert.That(OpenShare(m, 1.4f / TropicalMeshes.BambooHeight, 0.32f), Is.LessThan(0.03f), m.name);
                }
                finally { Object.DestroyImmediate(m); }
            }
        }

        // Phần tia ngang ở độ cao y (đơn vị lưới) xuyên qua được khoảng [-half, half], lấy trung bình 36 hướng.
        private static float OpenShare(Mesh m, float y, float half)
        {
            Vector3[] v = m.vertices;
            int[] tris = m.triangles;
            var cut = new List<(Vector2 a, Vector2 b)>();
            for (int i = 0; i < tris.Length; i += 3)
            {
                var hit = new List<Vector2>(2);
                for (int e = 0; e < 3; e++)
                {
                    Vector3 p = v[tris[i + e]], q = v[tris[i + (e + 1) % 3]];
                    if ((p.y < y) == (q.y < y)) continue;
                    Vector3 c = Vector3.Lerp(p, q, (y - p.y) / (q.y - p.y));
                    hit.Add(new Vector2(c.x, c.z));
                }
                if (hit.Count == 2) cut.Add((hit[0], hit[1]));
            }
            int open = 0, total = 0;
            for (int d = 0; d < 36; d++)
            {
                float a = d * Mathf.PI / 36f;
                var side = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                for (float x = -half; x <= half; x += 0.01f, total++)
                {
                    if (!cut.Exists(s => (Vector2.Dot(s.a, side) - x) * (Vector2.Dot(s.b, side) - x) <= 0f)) open++;
                }
            }
            return open / (float)total;
        }

        [Test]
        public void ReedAndStump_LowAndCheap()
        {
            for (int s = 0; s < TropicalMeshes.Shapes; s++)
            {
                Mesh reed = TropicalMeshes.Reed(s), stump = TropicalMeshes.Stump(s);
                try
                {
                    Assert.That(reed.triangles.Length / 3, Is.LessThanOrEqualTo(40));
                    Assert.That(reed.bounds.max.y, Is.LessThanOrEqualTo(TropicalMeshes.ReedHeight));
                    Assert.That(stump.triangles.Length / 3, Is.LessThanOrEqualTo(60));
                    Assert.That(stump.bounds.max.y, Is.LessThanOrEqualTo(TropicalMeshes.StumpMaxHeight));
                }
                finally
                {
                    Object.DestroyImmediate(reed);
                    Object.DestroyImmediate(stump);
                }
            }
        }

        [Test]
        public void ReedSpotsAtShore_CraterCentreInBowl_NotInTrench()
        {
            // Sông ở x < 0, bờ thoải lên; một hố bom tại (30, 0), một hào chạy dọc x = 50.
            Func<double, double, float> h = (x, z) =>
            {
                if (x < 8) return Mathf.Clamp((float)x * 0.25f, -2f, 2f);
                double d = Math.Sqrt((x - 30) * (x - 30) + z * z);
                if (d < 3.5) return 2f - 1.2f * (float)(1 - d / 3.5);
                return Math.Abs(x - 50) < 1.2 ? 0.5f : 2f;
            };
            List<Vector2> reeds = MapVegetation.ReedSpots(h, 60f, 0f);
            Assert.That(reeds.Count, Is.GreaterThan(10));
            foreach (Vector2 p in reeds) Assert.That(h(p.x, p.y), Is.InRange(-0.36f, 0.56f));
            List<Vector2> craters = MapVegetation.CraterCentres(h, 60f, 0f);
            Assert.AreEqual(1, craters.Count);
            Assert.That(Vector2.Distance(craters[0], new Vector2(30f, 0f)), Is.LessThan(2.5f));
        }

        [Test]
        public void FoliageAlbedo_SameBandForEverySpecies()
        {
            var green = new Dictionary<string, float>();
            Color32[][] atlases = { TropicalArt.Bamboo(), TropicalArt.Banana(), TropicalArt.Reed() };
            string[] names = { "bamboo", "banana", "reed" };
            for (int i = 0; i < 3; i++)
            {
                int width = i == 2 ? TropicalArt.Size : TropicalArt.Size * 3 / 4;
                float target = i == 2 ? TropicalArt.ReedGreen : TropicalArt.LeafGreen;
                int fromRow = i == 1 ? TropicalArt.Size / 2 : 0; // chuối: lá xanh ở nửa trên
                Vector4 tint = TropicalArt.Tint(atlases[i], width, target, fromRow);
                Vector3 mean = MeanLinear(atlases[i], TropicalArt.Size, width, fromRow);
                green[names[i]] = mean.y * tint.y;
                if (i < 2) Assert.That(mean.y / mean.x, Is.InRange(1.3f, 2.4f), names[i] + " lục hơn đỏ");
            }

            Texture2D sprigs = LeafSprigAtlas.Build();
            var frond = new Texture2D(2, 2);
            try
            {
                Color32[] s = sprigs.GetPixels32(0);
                green["canopy"] = MeanLinear(s, sprigs.width, sprigs.width).y * MapVegetation.CanopyAlbedo(MapVegetation.CanopyColour("jungle")).y;
                Assert.IsTrue(frond.LoadImage(File.ReadAllBytes("Assets/Textures/Vegetation/palm_frond.png")));
                green["palm"] = MeanLinear(frond.GetPixels32(), frond.width, frond.width).y * MapVegetation.PalmFrondAlbedo.g;
            }
            finally
            {
                Object.DestroyImmediate(sprigs);
                Object.DestroyImmediate(frond);
            }

            float lo = float.MaxValue, hi = 0f;
            foreach (KeyValuePair<string, float> kv in green)
            {
                Assert.That(kv.Value, Is.InRange(0.04f, 0.12f), kv.Key);
                lo = Mathf.Min(lo, kv.Value);
                hi = Mathf.Max(hi, kv.Value);
            }
            Assert.That(hi / lo, Is.LessThanOrEqualTo(2f), string.Join(", ", green));

            // Màu tới GPU = GetColor().linear: đặt albedo đã tuyến tính mà quên đổi gamma thì lá đen (thấy trong bản build 27/12).
            var leaf = new Material(Shader.Find(MapVegetation.ShaderName));
            MapVegetation.SetLinearBase(leaf, MapVegetation.PalmFrondAlbedo);
            float gpuGreen = leaf.GetColor("_BaseColor").linear.g;
            Object.DestroyImmediate(leaf);
            Assert.That(gpuGreen, Is.EqualTo(MapVegetation.PalmFrondAlbedo.g).Within(0.002f));
        }

        // Màu trung bình tuyến tính của phần không trong suốt, chỉ các cột < columns.
        private static Vector3 MeanLinear(Color32[] px, int width, int columns, int fromRow = 0)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            for (int i = fromRow * width; i < px.Length; i++)
            {
                if (i % width >= columns || px[i].a < 128) continue;
                Color c = ((Color)px[i]).linear;
                sum += new Vector3(c.r, c.g, c.b);
                n++;
            }
            return sum / n;
        }

        [Test]
        public void Atlases_PaintedAndMostlyCutOut()
        {
            foreach (Color32[] px in new[] { TropicalArt.Bamboo(), TropicalArt.Banana(), TropicalArt.Reed() })
            {
                Assert.AreEqual(TropicalArt.Size * TropicalArt.Size, px.Length);
                int n = 0;
                foreach (Color32 c in px) if (c.a > 127) n++;
                Assert.That(n / (float)px.Length, Is.InRange(0.08f, 0.8f));
            }
        }
    }
}
