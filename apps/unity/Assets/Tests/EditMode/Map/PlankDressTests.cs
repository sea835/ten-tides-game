using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class PlankDressTests
    {
        private static Material CreateTestMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Hidden/InternalErrorShader");
            return new Material(shader);
        }

        [Test]
        public void ShouldDress_FiltersWoodPanelsFromPostsDoorsCratesAndOtherMaterials()
        {
            Assert.IsTrue(PlankDress.ShouldDress(new BoxPlacement { w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood" }));
            Assert.IsTrue(PlankDress.ShouldDress(new BoxPlacement { w = 0.2f, h = 1.0f, d = 2.0f, mat = "wood" }));

            Assert.IsFalse(PlankDress.ShouldDress(new BoxPlacement { w = 0.1f, h = 1.0f, d = 0.1f, mat = "wood" }));
            Assert.IsFalse(PlankDress.ShouldDress(new BoxPlacement { w = 1.8f, h = 3.0f, d = 0.2f, mat = "wood" }));
            Assert.IsFalse(PlankDress.ShouldDress(new BoxPlacement { w = 1.0f, h = 1.0f, d = 1.0f, mat = "wood" }));
            Assert.IsFalse(PlankDress.ShouldDress(new BoxPlacement { w = 2.0f, h = 1.0f, d = 0.2f, mat = "sandbag" }));
            Assert.IsFalse(PlankDress.ShouldDress(new BoxPlacement { w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", pitch = 0.2f }));
            Assert.IsFalse(PlankDress.ShouldDress(null));
        }

        [Test]
        public void Layout_CoversHeightWithoutOverlapAndWithValidGaps()
        {
            float[] heights = { 0.6f, 1.0f, 1.35f, 1.8f };
            for (int hi = 0; hi < heights.Length; hi++)
            {
                float h = heights[hi];
                for (int seed = 0; seed < 8; seed++)
                {
                    List<PlankDress.Plank> planks = PlankDress.Layout(2.0f, h, 0.2f, seed);
                    Assert.IsNotEmpty(planks);
                    Assert.That(planks[0].Bottom, Is.EqualTo(0f).Within(0.01f));
                    Assert.That(planks[planks.Count - 1].Top, Is.EqualTo(h).Within(0.01f));

                    for (int i = 0; i < planks.Count; i++)
                    {
                        Assert.That(planks[i].Length, Is.LessThanOrEqualTo(2.04f));
                        Assert.That(planks[i].OffsetZ, Is.InRange(-0.012f - 1e-5f, 0.012f + 1e-5f));
                        Assert.That(planks[i].RollDeg, Is.InRange(-1.5f - 1e-4f, 1.5f + 1e-4f));

                        if (i + 1 < planks.Count)
                        {
                            float gap = planks[i + 1].Bottom - planks[i].Top;
                            Assert.That(gap, Is.GreaterThanOrEqualTo(0f));
                            Assert.That(gap, Is.InRange(0.008f - 1e-5f, 0.020f + 1e-5f));
                        }
                    }
                }
            }
        }

        [Test]
        public void Layout_IsDeterministicForSameSeedAndVariesAcrossSeeds()
        {
            List<PlankDress.Plank> a = PlankDress.Layout(2.0f, 1.0f, 0.2f, 42);
            List<PlankDress.Plank> b = PlankDress.Layout(2.0f, 1.0f, 0.2f, 42);
            List<PlankDress.Plank> c = PlankDress.Layout(2.0f, 1.0f, 0.2f, 43);

            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Bottom, b[i].Bottom);
                Assert.AreEqual(a[i].Height, b[i].Height);
                Assert.AreEqual(a[i].CenterX, b[i].CenterX);
                Assert.AreEqual(a[i].Length, b[i].Length);
                Assert.AreEqual(a[i].OffsetZ, b[i].OffsetZ);
                Assert.AreEqual(a[i].RollDeg, b[i].RollDeg);
            }

            bool anyDiff = a.Count != c.Count;
            int minCount = Mathf.Min(a.Count, c.Count);
            for (int i = 0; i < minCount && !anyDiff; i++)
            {
                if (!Mathf.Approximately(a[i].Height, c[i].Height)
                    || !Mathf.Approximately(a[i].Length, c[i].Length)
                    || !Mathf.Approximately(a[i].OffsetZ, c[i].OffsetZ)
                    || !Mathf.Approximately(a[i].RollDeg, c[i].RollDeg))
                {
                    anyDiff = true;
                }
            }
            Assert.IsTrue(anyDiff, "seed khác nhau phải cho bố cục ván khác nhau");
        }

        [Test]
        public void LayoutPosts_PlacesTwoTallerPostsInsideWallLength()
        {
            const float len = 2.0f;
            const float h = 1.0f;
            const float thick = 0.2f;

            List<PlankDress.Post> posts = PlankDress.LayoutPosts(len, h, thick, 5);
            Assert.AreEqual(2, posts.Count);

            for (int i = 0; i < posts.Count; i++)
            {
                PlankDress.Post post = posts[i];
                Assert.Greater(post.Height, h);
                Assert.That(post.Height, Is.InRange(h + 0.12f - 1e-4f, h + 0.25f + 1e-4f));
                Assert.That(Mathf.Abs(post.X), Is.LessThan(len * 0.5f));
                Assert.That(post.Radius, Is.InRange(0.06f - 1e-5f, 0.075f + 1e-5f));
                Assert.Less(post.Z, 0f);
            }
        }

        [Test]
        public void Place_DressesMatchingBoxesCreatesLodsAndSharesCachedMeshes()
        {
            var root = new GameObject("TestPlankPlace");
            var loaded = new LoadedMap();
            Material mat = CreateTestMaterial();

            try
            {
                var boxes = new[]
                {
                    new BoxPlacement { x = 0f, y = 0.5f, z = 0f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", solid = true },
                    new BoxPlacement { x = 3f, y = 0.5f, z = 0f, w = 1.0f, h = 1.0f, d = 1.0f, mat = "wood", solid = true },
                    new BoxPlacement { x = 6f, y = 0.5f, z = 0f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "sandbag", solid = true },
                    new BoxPlacement { x = 9f, y = 0.6f, z = 0f, w = 0.2f, h = 1.2f, d = 2.0f, rot = 0.2f, mat = "wood", solid = true },
                    new BoxPlacement { x = 12f, y = 0.5f, z = 0f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", solid = true },
                    new BoxPlacement { x = 15f, y = 0.5f, z = 0f, w = 0.1f, h = 1.0f, d = 0.1f, mat = "wood", solid = true },
                    new BoxPlacement { x = 16f, y = 0.5f, z = 0f, w = 0.1f, h = 1.0f, d = 0.1f, mat = "wood", solid = true },
                    new BoxPlacement { x = 17f, y = 0.5f, z = 0f, w = 0.1f, h = 1.0f, d = 0.1f, mat = "wood", solid = true },
                    new BoxPlacement { x = -20f, y = 0.5f, z = 0f, w = 2.0f, h = 1.0f, d = 0.2f, mat = "wood", solid = true },
                    new BoxPlacement { x = 24f, y = 1.5f, z = 0f, w = 1.8f, h = 3.0f, d = 0.2f, mat = "wood", solid = true },
                };
                var placed = new bool[boxes.Length];
                placed[4] = true;

                int dressed = PlankDress.Place(root.transform, boxes, placed, loaded, mat);
                Assert.AreEqual(3, dressed);

                Assert.IsTrue(placed[0]);
                Assert.IsFalse(placed[1]);
                Assert.IsFalse(placed[2]);
                Assert.IsTrue(placed[3]);
                Assert.IsTrue(placed[4]);
                Assert.IsFalse(placed[5]);
                Assert.IsFalse(placed[6]);
                Assert.IsFalse(placed[7]);
                Assert.IsTrue(placed[8]);
                Assert.IsFalse(placed[9]);

                Assert.IsNull(root.transform.Find("Planks/Plank_4"));

                Transform planksRoot = root.transform.Find("Planks");
                Assert.IsNotNull(planksRoot);
                DressBatch[] batches = planksRoot.GetComponentsInChildren<DressBatch>(true);
                Assert.AreEqual(2, batches.Length, "2 chunk khác nhau phải tạo đúng 2 DressBatch");

                int[] dressedIndices = { 0, 3, 8 };
                foreach (int idx in dressedIndices)
                {
                    Transform group = root.transform.Find($"Planks/Plank_{idx}");
                    Assert.IsNotNull(group);
                    Assert.IsNull(group.GetComponentInChildren<Collider>(), "không tự thêm collider lên mô hình ván");
                    Assert.IsNull(group.GetComponent<LODGroup>());

                    DressProxy proxy = group.GetComponent<DressProxy>();
                    Assert.IsNotNull(proxy);
                    Assert.IsNotNull(proxy.Batch);
                }

                DressProxy p0 = root.transform.Find("Planks/Plank_0").GetComponent<DressProxy>();
                DressProxy p3 = root.transform.Find("Planks/Plank_3").GetComponent<DressProxy>();
                DressProxy p8 = root.transform.Find("Planks/Plank_8").GetComponent<DressProxy>();

                Assert.AreSame(p0.Batch, p8.Batch, "cùng chunk và vật liệu phải dùng chung một DressBatch");
                Assert.AreNotSame(p0.Batch, p3.Batch, "chunk khác nhau phải tạo DressBatch riêng");
                Assert.AreEqual(1, p0.Batch.Lod0MeshCount, "hai vách giống nhau trong cùng batch dùng chung LOD0 mesh");
                Assert.AreEqual(2, p0.Batch.VisibleInstanceCount);
                Assert.AreSame(p0.Batch.GetSlotLod0Mesh(p0.Slot), p8.Batch.GetSlotLod0Mesh(p8.Slot));

                Mesh lod1Batch0 = p0.Batch.transform.Find("LOD1").GetComponent<MeshFilter>().sharedMesh;
                Mesh lod1Batch3 = p3.Batch.transform.Find("LOD1").GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(24, lod1Batch0.triangles.Length / 3);
                Assert.AreEqual(12, lod1Batch3.triangles.Length / 3);

                loaded.SetPropVisible(0, false);
                Assert.IsFalse(p0.gameObject.activeSelf);
                Assert.AreEqual(1, p0.Batch.VisibleInstanceCount);
                loaded.SetPropVisible(0, true);
                Assert.IsTrue(p0.gameObject.activeSelf);
                Assert.AreEqual(2, p0.Batch.VisibleInstanceCount);
            }
            finally
            {
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }
    }
}
