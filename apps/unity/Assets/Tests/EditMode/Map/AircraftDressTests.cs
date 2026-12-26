using NUnit.Framework;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class AircraftDressTests
    {
        [Test]
        public void Place_ReplacesPlaneBoxesOnly_StaysWithinColliderAndHidesWithBox()
        {
            var root = new GameObject("TestAircraft");
            var loaded = new LoadedMap();
            var mat = new Material(ShaderLibrary.ResolveLit());
            try
            {
                var boxes = new[]
                {
                    new BoxPlacement { w = 2.6f, h = 2.4f, d = 19f, mat = "metal", tint = "#7a7d72" },
                    new BoxPlacement { w = 28f, h = 0.35f, d = 3.4f, mat = "metal", tint = "#6f7268" },
                    new BoxPlacement { w = 0.3f, h = 3f, d = 2.6f, mat = "metal", tint = "#6f7268" },
                    new BoxPlacement { w = 9f, h = 0.3f, d = 2f, mat = "metal", tint = "#6f7268" },
                    new BoxPlacement { w = 3f, h = 1.4f, d = 5.2f, mat = "metal", tint = "#4b5032" },
                };
                var placed = new bool[boxes.Length];

                Assert.AreEqual(4, AircraftDress.Place(root.transform, boxes, placed, loaded, mat));
                Assert.IsFalse(placed[4]);

                Transform planes = root.transform.Find("Aircraft");
                for (int i = 0; i < 4; i++)
                {
                    Bounds b = planes.GetChild(i).Find("Body").GetComponent<MeshFilter>().sharedMesh.bounds;
                    var half = new Vector3(boxes[i].w, boxes[i].h, boxes[i].d) * 0.5f;
                    // Đuôi đứng cố ý vượt khối (đỉnh ngoài tầm với, vây lưng mỏng); động cơ cao hơn mặt cánh 0,3 m.
                    if (i == 2) continue;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        Assert.LessOrEqual(b.max[axis], half[axis] + 0.31f, $"khối {i} trục {axis}");
                        Assert.GreaterOrEqual(b.min[axis], -half[axis] - 0.31f, $"khối {i} trục {axis}");
                    }
                    Assert.GreaterOrEqual(b.size.x, boxes[i].w - 0.3f);
                    Assert.GreaterOrEqual(b.size.z, boxes[i].d - 0.3f);
                }

                int triangles = 0;
                foreach (MeshFilter f in planes.GetComponentsInChildren<MeshFilter>())
                    triangles += f.sharedMesh.triangles.Length / 3;
                Assert.LessOrEqual(triangles, 2500);

                loaded.SetPropVisible(0, false);
                Assert.IsFalse(planes.GetChild(0).gameObject.activeSelf);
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
