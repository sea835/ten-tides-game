using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Map;
using TenTides.Map.Airfield;
using TenTides.Map.Harbour;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class HarbourTests
    {
        private const float Eye = 1.7f;

        private static List<Rect> Footprints(float y0, float y1) => HarbourLayout.Boxes
            .Where(b => b.y - b.h * 0.5f < y1 && b.y + b.h * 0.5f > y0)
            .Select(b => new Rect(b.x - b.w * 0.5f, b.z - b.d * 0.5f, b.w, b.d)).ToList();

        [Test]
        public void Boxes_StayWithinBudget_AndNeverCoverThePierBeyondTheYard()
        {
            Assert.LessOrEqual(HarbourLayout.Boxes.Count, 260);
            foreach (BoxPlacement b in HarbourLayout.Boxes)
            {
                Assert.IsTrue(b.w > 0f && b.h > 0f && b.d > 0f);
                Assert.IsTrue(ColorUtility.TryParseHtmlString(b.tint, out _), b.tint);
                Assert.LessOrEqual(Mathf.Abs(b.x) + b.w * 0.5f, HarbourLayout.HalfU + 0.3f);
                // Ngoài nền chỉ có bích neo trên cầu tàu.
                if (Mathf.Abs(b.z) + b.d * 0.5f > HarbourLayout.HalfV + 0.3f) Assert.Less(b.w, 1f);
            }
        }

        [Test]
        public void Visual_StaysWithinTriangleAndDrawCallBudgets()
        {
            var root = new GameObject("HarbourBudget");
            var loaded = new LoadedMap();
            try
            {
                GameObject go = HarbourMeshes.Build(root.transform, loaded);
                GameObject yard = HarbourYard.Build(root.transform, loaded);
                Mesh mesh = go.GetComponentInChildren<MeshFilter>().sharedMesh;
                Mesh floor = yard.GetComponentInChildren<MeshFilter>().sharedMesh;
                Assert.LessOrEqual((mesh.triangles.Length + floor.triangles.Length) / 3, HarbourMeshes.MaxTriangles);
                Assert.LessOrEqual(HarbourMeshes.LastCraneTriangles, HarbourMeshes.MaxCraneTriangles);
                Assert.LessOrEqual(root.GetComponentsInChildren<MeshRenderer>().Sum(r => r.sharedMaterials.Length), 8);
                Assert.AreEqual(0, go.GetComponentsInChildren<Collider>().Length);
            }
            finally
            {
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }

        [Test]
        public void NoStraightSightLineAtEyeHeight_Exceeds30m_InsideTheYard()
        {
            List<Rect> solid = Footprints(Eye, Eye + 0.01f);
            Rect yard = Rect.MinMaxRect(-26.5f, -16.5f, 26.5f, 16.5f); // mép nền giáp sa mạc trống, không tính
            var hits = new List<Vector2>();
            float longest = 0f;
            for (float angle = 0.13f; angle < 180f; angle += 1f)
            {
                var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                var normal = new Vector2(-dir.y, dir.x);
                for (float off = -34f; off <= 34f; off += 0.3f)
                {
                    Vector2 p = normal * off;
                    if (!Slab(yard, p, dir, out float from, out float to)) continue;
                    hits.Clear();
                    foreach (Rect r in solid)
                        if (Slab(r, p, dir, out float a, out float b) && b > from && a < to) hits.Add(new Vector2(a, b));
                    hits.Sort((l, r) => l.x.CompareTo(r.x));
                    float at = from;
                    foreach (Vector2 h in hits)
                    {
                        longest = Mathf.Max(longest, h.x - at);
                        at = Mathf.Max(at, h.y);
                    }
                    longest = Mathf.Max(longest, to - at);
                }
            }
            Assert.LessOrEqual(longest, 30f);
        }

        private static bool Slab(Rect r, Vector2 p, Vector2 d, out float near, out float far)
        {
            float ax = (r.xMin - p.x) / d.x, bx = (r.xMax - p.x) / d.x;
            float ay = (r.yMin - p.y) / d.y, by = (r.yMax - p.y) / d.y;
            near = Mathf.Max(Mathf.Min(ax, bx), Mathf.Min(ay, by));
            far = Mathf.Min(Mathf.Max(ax, bx), Mathf.Max(ay, by));
            return near < far;
        }

        [Test]
        public void Containers_LeaveAisles26m_AndFlagHas3mClear()
        {
            var rects = HarbourLayout.Containers.Select(c =>
            {
                float w = c.AlongV ? HarbourLayout.ContainerWidth : c.Length, d = c.AlongV ? c.Length : HarbourLayout.ContainerWidth;
                return new Rect(c.U - w * 0.5f, c.V - d * 0.5f, w, d);
            }).ToList();
            rects.Add(HarbourLayout.Warehouse);
            rects.Add(HarbourLayout.Office);
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    Rect a = rects[i], b = rects[j];
                    float gap = new Vector2(Mathf.Max(0f, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax)),
                        Mathf.Max(0f, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax))).magnitude;
                    Assert.IsTrue(gap < 0.05f || gap >= 2.6f, $"khe {gap:F2} m giữa khối {i} và {j}");
                }
            var flag = new Vector2(HarbourLayout.FlagU, HarbourLayout.FlagV);
            foreach (Rect r in Footprints(0.31f, 1.8f))
            {
                var closest = new Vector2(Mathf.Clamp(flag.x, r.xMin, r.xMax), Mathf.Clamp(flag.y, r.yMin, r.yMax));
                Assert.GreaterOrEqual(Vector2.Distance(flag, closest), 3f);
            }
        }

        [Test]
        public void OpenContainers_HaveBothEndsClear()
        {
            List<Rect> solid = Footprints(0.31f, 1.8f);
            foreach (HarbourLayout.Container c in HarbourLayout.Containers.Where(c => c.Open))
                foreach (float end in new[] { -1f, 1f })
                {
                    float at = end * (c.Length * 0.5f + 0.8f);
                    var p = new Vector2(c.U + (c.AlongV ? 0f : at), c.V + (c.AlongV ? at : 0f));
                    var mouth = new Rect(p.x - 0.6f, p.y - 0.6f, 1.2f, 1.2f);
                    Assert.IsFalse(solid.Any(r => r.Overlaps(mouth)), $"đầu container ({c.U}, {c.V}) bị bịt");
                }
        }

        [Test]
        public void Flag_IsReachableOnFoot_FromAllFourSides_AndBothHousesAreEnterable()
        {
            // Loang từ cờ trên lưới 0,25 m; người bán kính 0,4 m, bậc ≤ 0,3 m không chắn.
            const float cell = 0.25f, radius = 0.4f;
            List<Rect> solid = Footprints(0.31f, 1.8f).Select(r => Rect.MinMaxRect(r.xMin - radius, r.yMin - radius, r.xMax + radius, r.yMax + radius)).ToList();
            var seen = new HashSet<Vector2Int>();
            var queue = new Queue<Vector2Int>();
            var start = new Vector2Int(Mathf.RoundToInt(HarbourLayout.FlagU / cell), Mathf.RoundToInt(HarbourLayout.FlagV / cell));
            queue.Enqueue(start);
            seen.Add(start);
            while (queue.Count > 0)
            {
                Vector2Int at = queue.Dequeue();
                foreach (var step in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                {
                    Vector2Int next = at + step;
                    var p = (Vector2)next * cell;
                    if (Mathf.Abs(p.x) > 31f || Mathf.Abs(p.y) > 21f || seen.Contains(next) || solid.Any(r => r.Contains(p))) continue;
                    seen.Add(next);
                    queue.Enqueue(next);
                }
            }
            foreach (var target in new[]
            {
                new Vector2(-30f, 0f), new Vector2(30f, 0f), new Vector2(0f, -20f), new Vector2(0f, 20f),
                HarbourLayout.Warehouse.center, HarbourLayout.Office.center,
            })
                Assert.IsTrue(seen.Contains(Vector2Int.RoundToInt(target / cell)), $"không tới được {target}");
        }

        [Test]
        public void Stairs_RiseNoMoreThan30cm_FromGroundToDeck_OnBothSides()
        {
            Assert.LessOrEqual(HarbourLayout.StairRise, 0.3001f);
            foreach (int side in new[] { -1, 1 })
            {
                Assert.AreEqual(HarbourLayout.DeckY, HarbourLayout.StairStep(side, 0).y, 0.001f);
                Assert.LessOrEqual(HarbourLayout.StairStep(side, HarbourLayout.StairSteps - 1).y, 0.3001f);
                // Không khối nào chắn đầu người đang leo.
                for (int i = 0; i < HarbourLayout.StairSteps; i++)
                {
                    Vector3 s = HarbourLayout.StairStep(side, i);
                    foreach (BoxPlacement b in HarbourLayout.Boxes)
                    {
                        bool over = Mathf.Abs(b.x - s.x) < b.w * 0.5f && Mathf.Abs(b.z - s.z) < b.d * 0.5f;
                        if (over) Assert.IsFalse(b.y - b.h * 0.5f < s.y + 1.8f && b.y + b.h * 0.5f > s.y + 0.65f, $"vướng đầu tại bậc {i} phía {side}");
                    }
                }
            }
        }

        [Test]
        public void Place_UsesGivenSurfaceMaterials()
        {
            const string mark = "TTFake";
            var table = new Dictionary<string, Material>();
            foreach (string key in new[] { "brick", "concrete", "concrete_top", "container", "fence", "hull", "metal", "plaster",
                         "road", "roof", "rust", "sandbag", "sign", "stone", "stone_top", "wood" })
            {
                table[key] = new Material(ShaderLibrary.ResolveLit()) { name = "Fake_" + key };
                table[key].SetOverrideTag(mark, key); // tag theo vật liệu sang mọi bản sao
            }
            var root = new GameObject("HarbourSurfaces");
            try
            {
                BoxPlacement[] world = WorldBoxes();
                Assert.IsTrue(HarbourLayout.Place(root.transform, HarbourLayout.MapId, world, new bool[world.Length], null, table));
                foreach (Material m in root.GetComponentsInChildren<MeshRenderer>().SelectMany(r => r.sharedMaterials))
                    if (m.name != "Airfield_Glass")
                        Assert.AreNotEqual(string.Empty, m.GetTag(mark, false, string.Empty), $"{m.name} không lấy từ bảng truyền vào");
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Material m in table.Values) Object.DestroyImmediate(m);
            }
        }

        private static BoxPlacement[] WorldBoxes() => HarbourLayout.Boxes.Select(b => AirfieldMeshBuilder.Box(HarbourLayout.SiteX + b.x,
            AirfieldLayout.GroundY + b.y, HarbourLayout.SiteZ + b.z, b.w, b.h, b.d, b.mat, b.tint, part: b.part)).ToArray();

        [Test]
        public void Place_MatchesEveryBoxFromContentPlacements_AndHidesBrokenContainers()
        {
            var root = new GameObject("HarbourPlace");
            var loaded = new LoadedMap();
            try
            {
                BoxPlacement[] world = WorldBoxes();
                var placed = new bool[world.Length];
                Assert.IsTrue(HarbourLayout.Place(root.transform, HarbourLayout.MapId, world, placed, loaded));
                Assert.IsTrue(placed.All(p => p));
                var structure = root.GetComponentInChildren<AirfieldStructure>();
                int before = structure.VisibleTriangles;
                loaded.SetPropVisible(0, false);
                structure.Flush();
                Assert.Less(structure.VisibleTriangles, before);
                Assert.IsFalse(HarbourLayout.Place(root.transform, "dienbien", world, new bool[world.Length], loaded));
            }
            finally
            {
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }
    }
}
