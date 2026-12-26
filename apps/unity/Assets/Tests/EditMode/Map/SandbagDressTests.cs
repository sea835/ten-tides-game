using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class SandbagDressTests
    {
        private static readonly Vector3[] UnitCorners =
        {
            new Vector3(-0.5f, -0.5f, -0.5f),
            new Vector3(-0.5f, -0.5f,  0.5f),
            new Vector3(-0.5f,  0.5f, -0.5f),
            new Vector3(-0.5f,  0.5f,  0.5f),
            new Vector3( 0.5f, -0.5f, -0.5f),
            new Vector3( 0.5f, -0.5f,  0.5f),
            new Vector3( 0.5f,  0.5f, -0.5f),
            new Vector3( 0.5f,  0.5f,  0.5f),
        };

        private static Material CreateTestMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Hidden/InternalErrorShader");
            return new Material(shader);
        }

        [Test]
        public void Layout_OnlyVisibleShell_SoStandardWallsGetDressed()
        {
            // Đoạn tường chuẩn Pha Đin 4,4 × 0,9 × 0,9 m: đặc là 198 bao (vượt trần cũ 160 → để khối trơn); vỏ 153 bao.
            var wall = new BoxPlacement { w = 4.4f, h = 0.9f, d = 0.9f, mat = "sandbag", solid = true };
            Assert.IsTrue(SandbagDress.ShouldDress(wall, out int count));
            Assert.AreEqual(153, count);

            foreach (var (w, h, d) in new[] { (4.4f, 0.9f, 0.9f), (1.8f, 0.9f, 0.6f), (2.4f, 1f, 1.6f), (7.2f, 0.7f, 5.4f) })
            {
                var b = new BoxPlacement { w = w, h = h, d = d, mat = "sandbag", solid = true };
                SandbagDress.ShouldDress(b, out int n);
                List<SandbagDress.Bag> bags = SandbagDress.Layout(w, h, d, 3);
                Assert.AreEqual(n, bags.Count, $"{w}x{h}x{d}: ShouldDress và Layout phải đếm cùng số bao");
                float halfL = Mathf.Max(w, d) * 0.5f, halfS = Mathf.Min(w, d) * 0.5f, halfH = h * 0.5f;
                foreach (SandbagDress.Bag bag in bags)
                {
                    float u = Mathf.Abs(w >= d ? bag.Center.x : bag.Center.z);
                    float v = Mathf.Abs(w >= d ? bag.Center.z : bag.Center.x);
                    bool shell = v > halfS - SandbagDress.BagWidth * 1.2f || u > halfL - SandbagDress.BagLength * 1.2f
                                 || bag.Center.y > halfH - SandbagDress.BagHeight * 1.5f;
                    Assert.IsTrue(shell, $"{w}x{h}x{d}: bao lõi ở {bag.Center} không bao giờ thấy được");
                }
            }
        }

        [Test]
        public void Layout_FillsBoxWithRunningBond()
        {
            const float w = 1.8f;
            const float h = 0.9f;
            const float d = 0.6f;

            List<SandbagDress.Bag> bags = SandbagDress.Layout(w, h, d, 1);
            Assert.IsNotEmpty(bags);

            float limX = w * 0.5f + w * 0.04f;
            float limY = h * 0.5f + h * 0.04f;
            float limZ = d * 0.5f + d * 0.04f;

            var courses = new HashSet<int>();
            var course0Xs = new List<float>();
            var course1Xs = new List<float>();
            int course0NegZ = 0;
            int course0PosZ = 0;
            float courseH = h / 7f;

            foreach (SandbagDress.Bag bag in bags)
            {
                Quaternion rot = Quaternion.Euler(0f, bag.Yaw, 0f);
                var bagSize = new Vector3(
                    SandbagDress.BagLength * bag.Scale.x,
                    SandbagDress.BagHeight * bag.Scale.y,
                    SandbagDress.BagWidth * bag.Scale.z);

                for (int c = 0; c < UnitCorners.Length; c++)
                {
                    Vector3 corner = bag.Center + rot * Vector3.Scale(UnitCorners[c], bagSize);
                    Assert.That(Mathf.Abs(corner.x), Is.LessThanOrEqualTo(limX), "bao thò quá ±4% theo X");
                    Assert.That(Mathf.Abs(corner.y), Is.LessThanOrEqualTo(limY), "bao thò quá ±4% theo Y");
                    Assert.That(Mathf.Abs(corner.z), Is.LessThanOrEqualTo(limZ), "bao thò quá ±4% theo Z");
                }

                int courseIdx = Mathf.Clamp(Mathf.FloorToInt((bag.Center.y + h * 0.5f) / courseH), 0, 6);
                courses.Add(courseIdx);

                if (courseIdx == 0)
                {
                    course0Xs.Add(bag.Center.x);
                    if (bag.Center.z < 0f) course0NegZ++;
                    else course0PosZ++;
                }
                else if (courseIdx == 1)
                {
                    course1Xs.Add(bag.Center.x);
                }
            }

            Assert.AreEqual(7, courses.Count, "chiều cao 0,9 m phải cho đúng 7 hàng");
            Assert.AreEqual(4, course0NegZ, "hàng chẵn mỗi dãy phải có 4 bao");
            Assert.AreEqual(4, course0PosZ, "bề rộng 0,6 m phải cho đúng 2 dãy");

            // Hàng lẻ dịch nửa bao nên có bao nằm quanh tâm X = 0, còn hàng chẵn thì không.
            bool evenNearZero = course0Xs.Exists(x => Mathf.Abs(x) < 0.05f);
            bool oddNearZero = course1Xs.Exists(x => Mathf.Abs(x) < 0.05f);
            Assert.IsFalse(evenNearZero, "hàng chẵn không có bao nằm giữa tâm X = 0");
            Assert.IsTrue(oddNearZero, "hàng lẻ phải lệch nửa bao nên có bao nằm quanh X = 0");
        }

        [Test]
        public void Layout_IsDeterministic()
        {
            List<SandbagDress.Bag> a = SandbagDress.Layout(1.8f, 0.9f, 0.6f, 42);
            List<SandbagDress.Bag> b = SandbagDress.Layout(1.8f, 0.9f, 0.6f, 42);
            List<SandbagDress.Bag> c = SandbagDress.Layout(1.8f, 0.9f, 0.6f, 43);

            Assert.AreEqual(a.Count, b.Count);
            Assert.AreEqual(a.Count, c.Count);

            bool anyDiff = false;
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].Center, b[i].Center);
                Assert.AreEqual(a[i].Yaw, b[i].Yaw);
                Assert.AreEqual(a[i].Scale, b[i].Scale);

                if (a[i].Center != c[i].Center || !Mathf.Approximately(a[i].Yaw, c[i].Yaw) || a[i].Scale != c[i].Scale)
                {
                    anyDiff = true;
                }
            }
            Assert.IsTrue(anyDiff, "seed khác nhau phải sinh độ lệch ngẫu nhiên khác nhau");
        }

        [Test]
        public void Layout_TinyBoxSkipped_HugeBoxSegmented()
        {
            var root = new GameObject("TestSandbagSkip");
            var loaded = new LoadedMap();
            Material mat = CreateTestMaterial();

            try
            {
                var boxes = new[]
                {
                    new BoxPlacement { x = 0f, y = 0.05f, z = 0f, w = 0.2f, h = 0.1f, d = 0.1f, mat = "sandbag", solid = true },
                    new BoxPlacement { x = 10f, y = 1.5f, z = 0f, w = 40f, h = 3f, d = 3f, mat = "sandbag", solid = true },
                };
                var placed = new bool[boxes.Length];

                Assert.IsFalse(SandbagDress.ShouldDress(boxes[0], out _));
                Assert.IsTrue(SandbagDress.ShouldDress(boxes[1], out int hugeCount));
                Assert.Greater(hugeCount, SandbagDress.MaxBagsPerSegment);

                int dressed = SandbagDress.Place(root.transform, boxes, placed, loaded, mat);
                Assert.AreEqual(1, dressed);
                Assert.IsFalse(placed[0]);
                Assert.IsTrue(placed[1]);

                // 40 m → 14 đoạn dùng chung mesh, với hệ phá huỷ vẫn là một khối.
                DressBatch batch = root.GetComponentInChildren<DressBatch>(true);
                Assert.AreEqual(14, batch.VisibleInstanceCount);
                Assert.LessOrEqual(batch.Lod0MeshCount, 4);
                loaded.SetPropVisible(1, false);
                Assert.AreEqual(0, batch.VisibleInstanceCount);
            }
            finally
            {
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void Place_RegistersGroupSoDestructionHidesIt()
        {
            var root = new GameObject("TestSandbagPlace");
            var loaded = new LoadedMap();
            Material mat = CreateTestMaterial();

            try
            {
                var boxes = new[]
                {
                    new BoxPlacement { x = 3f, y = 0.45f, z = -2f, w = 2.6f, h = 0.9f, d = 0.8f, rot = 0.3f, mat = "sandbag", solid = true },
                    new BoxPlacement { mat = "concrete" },
                    new BoxPlacement { mat = "concrete" },
                    new BoxPlacement { mat = "concrete" },
                    new BoxPlacement { x = 6f, y = 0.45f, z = -2f, w = 2.6f, h = 0.9f, d = 0.8f, rot = 0.3f, mat = "sandbag", solid = true },
                };
                var placed = new bool[boxes.Length];

                int dressed = SandbagDress.Place(root.transform, boxes, placed, loaded, mat);
                Assert.AreEqual(2, dressed);
                Assert.IsTrue(placed[0]);
                Assert.IsTrue(placed[4]);

                Transform sandbagsRoot = root.transform.Find("Sandbags");
                Assert.IsNotNull(sandbagsRoot);
                DressBatch[] batches = sandbagsRoot.GetComponentsInChildren<DressBatch>(true);
                Assert.AreEqual(1, batches.Length, "cùng chunk và vật liệu phải gom thành đúng một DressBatch");

                DressBatch batch = batches[0];
                Assert.AreEqual(1, batch.Lod0MeshCount, "hai khối giống nhau trong batch phải dùng chung một LOD0 mesh");
                Assert.AreEqual(2, batch.VisibleInstanceCount);

                Transform group0 = root.transform.Find("Sandbags/Sandbag_0");
                Transform group4 = root.transform.Find("Sandbags/Sandbag_4");
                Assert.IsNotNull(group0);
                Assert.IsNotNull(group4);
                Assert.IsNull(group0.GetComponent<LODGroup>());
                Assert.IsNull(group4.GetComponent<LODGroup>());

                DressProxy proxy0 = group0.GetComponent<DressProxy>();
                DressProxy proxy4 = group4.GetComponent<DressProxy>();
                Assert.IsNotNull(proxy0);
                Assert.IsNotNull(proxy4);
                Assert.AreSame(batch, proxy0.Batch);
                Assert.AreSame(batch, proxy4.Batch);
                Assert.AreSame(batch.GetSlotLod0Mesh(proxy0.Slot), batch.GetSlotLod0Mesh(proxy4.Slot));

                Mesh lod1Mesh = batch.transform.Find("LOD1").GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(24, lod1Mesh.triangles.Length / 3, "LOD1 phải là 2 hộp đơn × 12 tam giác");

                loaded.SetPropVisible(0, false);
                Assert.IsFalse(group0.gameObject.activeSelf);
                Assert.AreEqual(1, batch.VisibleInstanceCount);
                loaded.SetPropVisible(0, true);
                Assert.IsTrue(group0.gameObject.activeSelf);
                Assert.AreEqual(2, batch.VisibleInstanceCount);
            }
            finally
            {
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void MidStack_SameBagsAndBounds_AtLeast65PercentFewerTriangles()
        {
            var root = new GameObject("TestSandbagMid");
            var loaded = new LoadedMap();
            Material mat = CreateTestMaterial();
            var camGo = new GameObject("TestMidCamera") { tag = "MainCamera" };
            var others = new List<Camera>();
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (c.enabled && c.CompareTag("MainCamera")) { c.enabled = false; others.Add(c); }
            }

            try
            {
                var boxes = new[] { new BoxPlacement { x = 0f, y = 0.45f, z = 0f, w = 2.6f, h = 0.9f, d = 0.8f, mat = "sandbag", solid = true } };
                SandbagDress.Place(root.transform, boxes, new bool[1], loaded, mat);
                DressBatch batch = root.GetComponentInChildren<DressBatch>(true);
                Mesh full = batch.GetLod0Mesh(0);
                Mesh mid = batch.GetMidMesh(0);

                int bags = SandbagDress.Layout(2.6f, 0.9f, 0.8f, 0).Count;
                Assert.AreEqual(bags * SandbagDress.GetPillowMesh().triangles.Length, full.triangles.Length);
                Assert.AreEqual(bags * SandbagDress.GetMidPillowMesh().triangles.Length, mid.triangles.Length);
                Assert.LessOrEqual(mid.triangles.Length, full.triangles.Length * 0.35f);
                Assert.That(Vector3.Distance(mid.bounds.min, full.bounds.min), Is.LessThan(0.03f));
                Assert.That(Vector3.Distance(mid.bounds.max, full.bounds.max), Is.LessThan(0.03f));

                // Mặt hướng ra ngoài (bao lồi quanh gốc).
                Vector3[] v = SandbagDress.GetMidPillowMesh().vertices;
                int[] t = SandbagDress.GetMidPillowMesh().triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 n = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    Assert.Greater(Vector3.Dot(n, v[t[i]] + v[t[i + 1]] + v[t[i + 2]]), 0f);
                }

                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                camGo.transform.position = new Vector3(0f, 1f, -10f);
                batch.Tick();
                Assert.AreEqual(1, batch.LastNearCount);
                Assert.AreEqual(0, batch.LastMidCount);

                camGo.transform.position = new Vector3(0f, 1f, -40f);
                batch.Tick();
                Assert.AreEqual(0, batch.LastNearCount);
                Assert.AreEqual(1, batch.LastMidCount);

                // Ống ngắm: FOV hẹp kéo lại lưới đầy đủ.
                cam.fieldOfView = 20f;
                batch.Tick();
                Assert.AreEqual(1, batch.LastNearCount);
            }
            finally
            {
                foreach (Camera c in others) c.enabled = true;
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void LongWall_TriangleCountPerTier_AndEachSlotInExactlyOneTier()
        {
            var root = new GameObject("TestSandbagTiers");
            var loaded = new LoadedMap();
            Material mat = CreateTestMaterial();
            var camGo = new GameObject("TestTierCamera") { tag = "MainCamera" };
            var others = new List<Camera>();
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if (c.enabled && c.CompareTag("MainCamera")) { c.enabled = false; others.Add(c); }
            }

            try
            {
                var boxes = new[] { new BoxPlacement { x = 0f, y = 0.65f, z = 0f, w = 60f, h = 1.3f, d = 0.6f, mat = "sandbag", solid = true } };
                SandbagDress.Place(root.transform, boxes, new bool[1], loaded, mat);
                DressBatch batch = root.GetComponentInChildren<DressBatch>(true);
                for (int g = 0; g < batch.Lod0MeshCount; g++)
                {
                    int bags = batch.GetLod0Mesh(g).triangles.Length / 3 / 104;
                    Assert.Greater(bags, 0);
                    Assert.AreEqual(bags * 104, batch.GetLod0Mesh(g).triangles.Length / 3);
                    Assert.AreEqual(bags * 32, batch.GetMidMesh(g).triangles.Length / 3);
                    Assert.AreEqual(bags * 12, batch.GetFarMesh(g).triangles.Length / 3);
                }

                // Đứng ở đầu tường nhìn dọc theo nó: đủ cả ba tầng, không khối nào bị đếm hai lần hay bỏ sót.
                Camera cam = camGo.AddComponent<Camera>();
                cam.fieldOfView = 60f;
                camGo.transform.SetPositionAndRotation(new Vector3(-33f, 1.5f, 0f), Quaternion.Euler(0f, 90f, 0f));
                batch.Tick();
                Assert.Greater(batch.LastNearCount, 0);
                Assert.Greater(batch.LastMidCount, 0);
                Assert.Greater(batch.LastFarCount, 0);
                Assert.AreEqual(batch.VisibleInstanceCount, batch.LastNearCount + batch.LastMidCount + batch.LastFarCount);

                // Quay lưng lại: không vẽ hình, vẫn còn bóng.
                camGo.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                batch.Tick();
                Assert.AreEqual(0, batch.LastNearCount + batch.LastMidCount + batch.LastFarCount);
                Assert.Greater(batch.LastShadowCount, 0);
            }
            finally
            {
                foreach (Camera c in others) c.enabled = true;
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void EveryBagTier_HasFacesLookingDown_SoTheUndersideIsNotSeeThrough()
        {
            foreach (Mesh m in new[] { SandbagDress.GetPillowMesh(), SandbagDress.GetMidPillowMesh(), SandbagDress.GetFarPillowMesh() })
            {
                Vector3[] v = m.vertices;
                int[] t = m.triangles;
                float down = 0f, up = 0f;
                for (int i = 0; i < t.Length; i += 3)
                {
                    float y = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).y * 0.5f;
                    if (y < 0f) down -= y; else up += y;
                }
                Assert.That(down, Is.EqualTo(up).Within(up * 0.02f), m.name); // lưới kín: diện tích chiếu xuống bằng chiếu lên
            }
        }

        [Test]
        public void PillowMesh_IsRoundedAndSmall()
        {
            Mesh mesh = SandbagDress.GetPillowMesh();
            Assert.IsNotNull(mesh);

            int triCount = mesh.triangles.Length / 3;
            Assert.That(triCount, Is.InRange(60, 160));

            Vector3 size = mesh.bounds.size;
            Assert.That(size.x, Is.EqualTo(SandbagDress.BagLength).Within(SandbagDress.BagLength * 0.10f));
            Assert.That(size.y, Is.EqualTo(SandbagDress.BagHeight).Within(SandbagDress.BagHeight * 0.10f));
            Assert.That(size.z, Is.EqualTo(SandbagDress.BagWidth).Within(SandbagDress.BagWidth * 0.10f));
        }
    }
}
