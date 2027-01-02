using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Map;
using TenTides.Map.Airfield;
using TenTides.Map.School;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public sealed class SchoolTests
    {
        [Test]
        public void Budget_BoxesTrianglesDrawCalls()
        {
            Assert.LessOrEqual(SchoolPlan.Boxes.Count, 260);
            var root = new GameObject("SchoolBudget");
            try
            {
                GameObject go = SchoolBuilding.Build(root.transform);
                Mesh mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.LessOrEqual(mesh.triangles.Length / 3, SchoolBuilding.MaxTriangles);
                Assert.LessOrEqual(go.GetComponent<MeshRenderer>().sharedMaterials.Length, SchoolBuilding.MaxDrawCalls);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void BotRules_DoorsStairsAndFlag()
        {
            foreach (SchoolPlan.Opening o in SchoolPlan.Openings)
            {
                if (o.Door) Assert.GreaterOrEqual(o.Width, 1.8f);
            }
            Assert.GreaterOrEqual(SchoolPlan.OpeningTop, 2.2f);
            Assert.LessOrEqual(SchoolPlan.SillHeight, 1.05f);
            Assert.LessOrEqual(SchoolPlan.Rise, 0.3001f);

            // Quanh điểm cắm cờ (gốc toạ độ) bán kính 3 m không có gì cao hơn bậc chân ở tầng trệt.
            foreach (BoxPlacement b in SchoolPlan.Boxes)
            {
                if (b.y + b.h / 2 <= 0.3f || b.y - b.h / 2 >= 2f || b.pitch != 0f || b.rot != 0f) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(b.x) - b.w / 2), dz = Mathf.Max(0f, Mathf.Abs(b.z) - b.d / 2);
                Assert.GreaterOrEqual(dx * dx + dz * dz, 9f, $"khối ({b.x}; {b.z}) lấn chỗ cờ");
            }
        }

        [Test]
        public void Footprint_StaysInside()
        {
            foreach (BoxPlacement b in SchoolPlan.Boxes)
            {
                if (b.part == "roof") continue; // mái đua ra ngoài
                Assert.LessOrEqual(Mathf.Abs(b.x) + b.w / 2, SchoolPlan.HalfX + 0.01f, $"x ({b.x}; {b.z})");
                Assert.LessOrEqual(Mathf.Abs(b.z) + b.d / 2, SchoolPlan.HalfZ + 0.01f, $"z ({b.x}; {b.z})");
            }
        }

        [Test]
        public void Place_UsesGivenSurfaceMaterials_ForSchoolAndAirfield()
        {
            const string mark = "TTFake";
            var table = new Dictionary<string, Material>();
            // Đủ mọi vân trong thư viện; vải cột gió sơn từ vân "sign".
            foreach (string key in new[] { "brick", "concrete", "concrete_top", "container", "fence", "hull", "metal", "plaster",
                         "road", "roof", "rust", "sandbag", "sign", "stone", "stone_top", "wood" })
            {
                table[key] = new Material(ShaderLibrary.ResolveLit()) { name = "Fake_" + key };
                table[key].SetOverrideTag(mark, key); // tag theo vật liệu sang mọi bản sao (tint, phong hoá, sơn)
            }

            var airfield = new[]
            {
                (x: -148f, z: 4f, rot: Mathf.PI / 2f, boxes: AirfieldHangar.Boxes),
                (x: -150f, z: -56f, rot: -Mathf.PI / 2f, boxes: AirfieldControlTower.Boxes),
                (x: -146f, z: -72f, rot: 0f, boxes: AirfieldFuelTank.Boxes),
                (x: -130f, z: -4f, rot: 0f, boxes: AirfieldBombCart.Boxes),
                (x: -131f, z: 10f, rot: 0f, boxes: AirfieldCockpitLadder.Boxes),
                (x: -136f, z: -48f, rot: 0f, boxes: AirfieldCrateStack.Boxes),
                (x: -135f, z: 12f, rot: 0f, boxes: AirfieldExtinguisher.Boxes),
            };
            var world = new List<BoxPlacement>(SchoolPlan.Boxes);
            foreach (var item in airfield)
            {
                float c = Mathf.Cos(item.rot), s = Mathf.Sin(item.rot);
                world.AddRange(item.boxes.Select(t => new BoxPlacement
                {
                    x = item.x + t.x * c + t.z * s, y = AirfieldLayout.GroundY + t.y, z = item.z - t.x * s + t.z * c,
                    w = t.w, h = t.h, d = t.d, rot = t.rot + item.rot, pitch = t.pitch, mat = t.mat, part = t.part, solid = true,
                }));
            }

            var root = new GameObject("SurfaceMaterials");
            try
            {
                BoxPlacement[] boxes = world.ToArray();
                var placed = new bool[boxes.Length];
                Assert.AreEqual(airfield.Length, AirfieldLayout.Place(root.transform, "dienbien", boxes, placed, null, table));
                Assert.IsTrue(SchoolLayout.Place(root.transform, boxes, placed, null, table));
                // Vật liệu đặc thù không phải vân bề mặt: kính, đèn phát sáng, quầng đèn, bảng màu bóng đèn.
                var special = new HashSet<string>
                {
                    "Airfield_Glass", "Airfield_WarmWhiteGlow", "Airfield_GreenGlow", "Airfield_RedGlow",
                    "Airfield_RunwayHalo", "Airfield_RunwayBulbPalette",
                };
                foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                foreach (Material m in r.sharedMaterials)
                {
                    if (special.Contains(m.name)) continue;
                    Assert.IsNotEmpty(m.GetTag(mark, false, ""), $"{r.name}: {m.name}");
                }

                // Cánh cửa lùa nhà chứa (mặt ngoài z = 12,275, tâm x = ±8) phải vẽ bằng vân container của bảng.
                MeshFilter hangar = root.GetComponentsInChildren<MeshFilter>(true).Single(f => f.sharedMesh.name == "Airfield_HangarMesh");
                Material[] mats = hangar.GetComponent<MeshRenderer>().sharedMaterials;
                Vector3[] v = hangar.sharedMesh.vertices;
                int doorFaces = 0;
                for (int sub = 0; sub < hangar.sharedMesh.subMeshCount; sub++)
                {
                    int[] t = hangar.sharedMesh.GetTriangles(sub);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        Vector3 p = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f;
                        if (Mathf.Abs(p.z - 12.275f) > 0.001f || Mathf.Abs(Mathf.Abs(p.x) - 8f) > 2.9f || p.y > 6.1f) continue;
                        Assert.AreEqual("container", mats[sub].GetTag(mark, false, ""), mats[sub].name);
                        doorFaces++;
                    }
                }
                Assert.GreaterOrEqual(doorFaces, 4, "không tìm thấy mặt cửa nhà chứa");
            }
            finally
            {
                Object.DestroyImmediate(root);
                foreach (Material m in table.Values) Object.DestroyImmediate(m);
            }
        }

        [Test]
        public void Place_FindsRotatedSiteAndOwnsEveryBox()
        {
            const float rot = Mathf.PI / 2f, x = 30f, y = 5f, z = -17f;
            float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
            BoxPlacement[] world = SchoolPlan.Boxes.Select(t => new BoxPlacement
            {
                x = x + t.x * c + t.z * s, y = y + t.y, z = z - t.x * s + t.z * c,
                w = t.w, h = t.h, d = t.d, rot = t.rot + rot, pitch = t.pitch, mat = t.mat, solid = true,
            }).ToArray();

            Assert.IsTrue(SchoolLayout.FindSite(world, out Vector3 origin, out float found));
            Assert.AreEqual(0f, Vector3.Distance(origin, new Vector3(x, y, z)), 0.01f);
            Assert.AreEqual(rot, found, 0.001f);

            var root = new GameObject("SchoolPlace");
            try
            {
                var placed = new bool[world.Length];
                Assert.IsTrue(SchoolLayout.Place(root.transform, world, placed, null, null));
                Assert.IsTrue(placed.All(p => p));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
