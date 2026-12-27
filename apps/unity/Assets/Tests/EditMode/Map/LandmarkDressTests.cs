using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Map;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class LandmarkDressTests
    {
        private LoadedMap _map;
        private Transform _root;

        [OneTimeSetUp]
        public void Load()
        {
            _map = MapLoader.Load("dienbien", 1u);
            _root = _map.Root.transform.Find("Landmarks");
        }

        [OneTimeTearDown]
        public void Unload() => _map.Dispose();

        // Khoảng cách phần nhô ra ngoài khối (0 nếu nằm trong).
        private float Outside(BoxPlacement b, Vector3 world)
        {
            Vector3 p = Quaternion.Inverse(MapLoader.BoxRotation(b)) * (world - new Vector3(-b.x, b.y, b.z));
            var d = new Vector3(Mathf.Abs(p.x) - b.w * 0.5f, Mathf.Abs(p.y) - b.h * 0.5f, Mathf.Abs(p.z) - b.d * 0.5f);
            return Vector3.Max(d, Vector3.zero).magnitude;
        }

        private static IEnumerable<Vector3> WorldVerts(MeshFilter f)
        {
            foreach (Vector3 v in f.sharedMesh.vertices) yield return f.transform.TransformPoint(v);
        }

        private float Ground(Vector3 p) => _map.Terrain.SampleHeight(p) + _map.Terrain.transform.position.y;

        [Test]
        public void BoxBodies_StayWithin15cmOfTheirCollider()
        {
            BoxPlacement[] boxes = _map.Placements.boxes;
            int bunker = 0, drums = 0;
            for (int i = 0; i < boxes.Length; i++)
            {
                string name = LandmarkDress.Classify(boxes[i]);
                if (name == null) continue;
                if (name.StartsWith("tin")) bunker++;
                else drums++;
                var body = _root.Find($"{name}_{i}/Body").GetComponent<MeshFilter>();
                foreach (Vector3 v in WorldVerts(body))
                {
                    Assert.LessOrEqual(Outside(boxes[i], v), 0.151f, $"{name}_{i} {v}");
                }
                Bounds bounds = body.sharedMesh.bounds;
                Assert.GreaterOrEqual(bounds.size.x, boxes[i].w - 0.3f, name);
                Assert.GreaterOrEqual(bounds.size.z, boxes[i].d - 0.3f, name);
            }
            Assert.AreEqual(7, bunker);
            Assert.AreEqual(6, drums);
        }

        [Test]
        public void Surfaces_UseTheirPainting_NotPlainWhite()
        {
            // Bản build đầu tiên của W28: ảnh không lên, cả ba địa danh trắng toát mà test vẫn xanh.
            int painted = 0;
            foreach (MeshRenderer r in _root.GetComponentsInChildren<MeshRenderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    string kind = m.name.Substring("Landmark_".Length);
                    if (kind == "dark" || kind == "wood" || kind == "earth") continue;
                    painted++;
                    Texture map = m.GetTexture("_BaseMap");
                    Assert.IsNotNull(map, m.name);
                    Assert.AreEqual(kind, map.name);
                }
            }
            Assert.Greater(painted, 10);
        }

        [Test]
        public void Extras_HugWallsAndLeaveBunkerDoorOpen()
        {
            BoxPlacement[] boxes = _map.Placements.boxes;
            var bunker = new List<BoxPlacement>();
            var door = new List<BoxPlacement>();
            foreach (BoxPlacement b in boxes)
            {
                string name = LandmarkDress.Classify(b);
                if (name == null || !name.StartsWith("tin")) continue;
                bunker.Add(b);
                if (name == "tin_700_300_80") door.Add(b);
            }
            Vector3 mid = new Vector3(-(door[0].x + door[1].x) * 0.5f, door[0].y - 1.5f, door[0].z);
            int extras = 0;
            foreach (MeshFilter f in _root.GetComponentsInChildren<MeshFilter>())
            {
                bool extra = f.transform.parent.name == "Extra";
                if (extra) extras++;
                foreach (Vector3 v in WorldVerts(f))
                {
                    Vector3 p = v - mid;
                    Assert.IsFalse(Mathf.Abs(p.x) < 1.95f && p.y > 0.2f && p.y < 2.6f && Mathf.Abs(p.z) < 1f, $"{f.name} chặn cửa hầm {p}");
                    if (!extra) continue;
                    float nearest = float.MaxValue;
                    foreach (BoxPlacement b in bunker) nearest = Mathf.Min(nearest, Outside(b, v));
                    Assert.LessOrEqual(nearest, 0.151f, $"{f.name} {v}");
                }
            }
            Assert.AreEqual(3, extras);
        }

        [Test]
        public void GroundPieces_LieWithin15cmOfTerrain_AndCraterSitsInStoneRing()
        {
            foreach (string path in new[] { "HillA1/Soil", "Airfield/Psp", "Airfield/Scorch", "Airfield/Planks" })
            {
                Mesh mesh = _root.Find(path).GetComponent<MeshFilter>().sharedMesh;
                Vector3[] v = mesh.vertices;
                foreach (int i in mesh.triangles)
                    Assert.That(v[i].y - Ground(v[i]), Is.InRange(-0.02f, 0.17f), $"{path} {v[i]}");
            }
            // Chỗ đất hất cao nhất quanh tâm vành đá là vành hố bộc phá (bán kính ≈ 7 m).
            var centre = Vector2.zero;
            int stones = 0;
            foreach (BoxPlacement b in _map.Placements.boxes)
                if (b.tint == "#6d6152") { centre += new Vector2(-b.x, b.z); stones++; }
            centre /= stones;
            float rim = 0f, middle = 0f;
            int nRim = 0, nMiddle = 0;
            foreach (Vector3 v in _root.Find("HillA1/Soil").GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                float r = Vector2.Distance(new Vector2(v.x, v.z), centre);
                if (Mathf.Abs(r - 7f) < 0.5f) { rim += v.y - Ground(v); nRim++; }
                else if (r < 3f) { middle += v.y - Ground(v); nMiddle++; }
            }
            Assert.Greater(rim / nRim, middle / nMiddle + 0.04f);
        }

        [Test]
        public void TrianglesPerLandmark_Under150k()
        {
            var centres = new[] { new Vector2(30f, 10f), new Vector2(-70f, -15f), new Vector2(120f, -30f) };
            var total = new int[centres.Length];
            foreach (MeshFilter f in _root.GetComponentsInChildren<MeshFilter>())
            {
                Vector3 c = f.GetComponent<Renderer>().bounds.center;
                int best = 0;
                for (int i = 1; i < centres.Length; i++)
                    if (Vector2.Distance(new Vector2(c.x, c.z), centres[i]) < Vector2.Distance(new Vector2(c.x, c.z), centres[best])) best = i;
                total[best] += f.sharedMesh.triangles.Length / 3;
            }
            foreach (int t in total) Assert.That(t, Is.InRange(1000, 150000));
        }
    }
}
