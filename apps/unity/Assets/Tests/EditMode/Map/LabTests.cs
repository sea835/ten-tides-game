using System.Linq;
using NUnit.Framework;
using TenTides.Map;
using TenTides.Map.Lab;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class LabTests
    {
        /// <summary>Có khối nào đè lên hộp kiểm (toạ độ nội dung, y0..y1) không.</summary>
        private static bool Blocked(float x0, float x1, float z0, float z1, float y0 = 0.35f, float y1 = 2.2f) =>
            LabBoxes.Boxes.Any(b =>
                b.x - b.w * 0.5f < x1 - 0.01f && b.x + b.w * 0.5f > x0 + 0.01f &&
                b.y - b.h * 0.5f < y1 - 0.01f && b.y + b.h * 0.5f > y0 + 0.01f &&
                b.z - b.d * 0.5f < z1 - 0.01f && b.z + b.d * 0.5f > z0 + 0.01f);

        [Test]
        public void Boxes_FitBudgetAndSite()
        {
            Assert.LessOrEqual(LabBoxes.Boxes.Count, 230);
            foreach (BoxPlacement b in LabBoxes.Boxes)
            {
                Assert.Greater(Mathf.Min(b.w, b.h, b.d), 0f);
                Assert.LessOrEqual(Mathf.Abs(b.x) + b.w * 0.5f, 24f);
                Assert.LessOrEqual(Mathf.Abs(b.z) + b.d * 0.5f, 20f);
            }
        }

        [Test]
        public void EntrancesDoorsCorridorsAndFlag_AreClear()
        {
            // Ba lối vào, hai phía.
            Assert.IsFalse(Blocked(-13.1f, -10.1f, -14f, -11f), "lối -z trái");
            Assert.IsFalse(Blocked(-1.5f, 1.5f, -14f, -6f), "lối -z giữa");
            Assert.IsFalse(Blocked(10.1f, 13.1f, 11f, 14f), "lối +z");
            // Cửa trong: khoảng 0,6 m hai bên tường cũng phải trống.
            foreach ((float x, float a, float b) in new[]
                     {
                         (-13.35f, -8.2f, -5.8f), (-13.35f, 5.8f, 8.2f), (13.35f, -5f, -2.6f), (13.35f, 5.8f, 8.2f),
                         (-9.85f, -9f, -6.6f), (-9.85f, -4.5f, -1.5f), (-9.85f, 7.8f, 10.2f), (9.85f, -10f, -7.6f),
                         (9.85f, 1.5f, 4.5f), (-6.15f, -4.5f, -1.5f), (6.15f, 1.5f, 4.5f),
                     })
                Assert.IsFalse(Blocked(x - 0.6f, x + 0.6f, a, b), $"cửa x={x} z={a}..{b}");
            // Hành lang còn lọt ≥ 2,6 m: khoảng trống lớn nhất giữa các khối cắt ngang từng lát.
            foreach (float s in new[] { -1f, 1f })
                for (float z = -11.5f; z < 11.5f; z += 0.25f)
                {
                    float cursor = 10f, best = 0f;
                    foreach ((float a, float b) in LabBoxes.Boxes
                                 .Where(k => k.y - k.h * 0.5f < 2.2f && k.y + k.h * 0.5f > 0.35f && Mathf.Abs(k.z - z) < k.d * 0.5f)
                                 .Select(k => (s * k.x - k.w * 0.5f, s * k.x + k.w * 0.5f))
                                 .Where(k => k.Item2 > 10f && k.Item1 < 13.2f)
                                 .OrderBy(k => k.Item1))
                    {
                        best = Mathf.Max(best, a - cursor);
                        cursor = Mathf.Max(cursor, b);
                    }
                    Assert.GreaterOrEqual(Mathf.Max(best, 13.2f - cursor), 2.59f, $"hành lang x={s * 11.6f} z={z}");
                }
            // Cờ ở giữa, trống bán kính 3 m, thông tầng tới mái.
            Assert.IsFalse(Blocked(-3f, 3f, -3f, 3f, 0.35f, LabBoxes.RoofY));
        }

        [Test]
        public void Steps_AreAtMost30cm()
        {
            var tops = LabBoxes.Boxes.Where(b => b.part == "base" && b.y > 0f && b.h < 3.7f && b.w <= 2.01f)
                .Select(b => Mathf.Round((b.y + b.h * 0.5f) * 100f) / 100f).Distinct().OrderBy(y => y).ToList();
            Assert.AreEqual(LabBoxes.UpperY, tops.Last(), 0.01f);
            float prev = 0f;
            foreach (float y in tops) { Assert.LessOrEqual(y - prev, 0.301f); prev = y; }
        }

        [Test]
        public void Materials_ComeFromThePassedTable()
        {
            // _Cutoff là dấu: bản sao nào của vật liệu trong bảng cũng giữ nó.
            var source = new Material(TenTides.Settings.ShaderLibrary.ResolveLit());
            source.SetFloat("_Cutoff", 0.123f);
            var table = new[] { "plaster", "metal", "concrete", "rust" }.ToDictionary(k => k, k => source);
            var root = new GameObject("LabMaterialTest");
            var loaded = new LoadedMap();
            try
            {
                BoxPlacement[] boxes = LabLayout.Placed(0f, 0f, 0f, 0f);
                LabLayout.Place(root.transform, boxes, new bool[boxes.Length], loaded, table);
                var lit = root.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials)
                    .Where(m => m.HasProperty("_Cutoff") && m.HasProperty("_Smoothness") && m.renderQueue < 3000).Distinct().ToList();
                Assert.GreaterOrEqual(lit.Count, 6);
                foreach (Material m in lit) Assert.AreEqual(0.123f, m.GetFloat("_Cutoff"), 1e-4f, m.name);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(source);
                loaded.Dispose();
            }
        }

        [Test]
        public void Place_FindsRotatedSite_WithinBudget_AndPowerToggles()
        {
            var root = new GameObject("LabTest");
            var loaded = new LoadedMap();
            try
            {
                BoxPlacement[] boxes = LabLayout.Placed(30f, 2f, -45f, Mathf.PI / 2f);
                var placed = new bool[boxes.Length];
                LabStructure lab = LabLayout.Place(root.transform, boxes, placed, loaded, null);
                Assert.IsNotNull(lab);
                Assert.IsTrue(placed.All(p => p), "mọi khối phải có hình");
                Assert.AreEqual(0, root.GetComponentsInChildren<MeshCollider>(true).Length);

                Light[] lights = lab.GetComponentsInChildren<Light>(true);
                Assert.LessOrEqual(lights.Length, 4);
                Assert.IsTrue(lights.All(l => l.shadows == LightShadows.None));

                MeshFilter[] live = lab.GetComponentsInChildren<MeshFilter>(false);
                Assert.LessOrEqual(live.Sum(f => f.sharedMesh.triangles.Length / 3), LabBuilding.MaxTriangles);
                Assert.LessOrEqual(live.Sum(f => f.sharedMesh.subMeshCount), LabBuilding.MaxDrawCalls);

                float on = lights[0].intensity;
                lab.SetPower(false);
                Assert.IsFalse(lab.Powered);
                Assert.Less(lights[0].intensity, on);
                Assert.Greater(lights[0].color.r, lights[0].color.g * 3f, "đèn khẩn đỏ");
                Assert.IsNotNull(lab.transform.Find("LabGeneratorBroken"));
                Assert.IsTrue(lab.transform.Find("LabGeneratorBroken").gameObject.activeSelf);
                Assert.IsFalse(lab.transform.Find("LabGenerator").gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(root);
                loaded.Dispose();
            }
        }
    }
}
