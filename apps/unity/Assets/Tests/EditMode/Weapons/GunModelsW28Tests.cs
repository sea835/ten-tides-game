using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>W28: năm khẩu từng mượn hình nay có lưới riêng, đủ điểm neo, dài đúng cỡ; kính dựng sẵn tháo ra khi lắp ống ngắm.</summary>
    public sealed class GunModelsW28Tests
    {
        private static WeaponDatabase Db => AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");

        // Chiều dài thật (m): M249, DP-28, Kar98k, Beretta 686 nòng 28", Winchester 1897 bản chiến hào.
        [TestCase("m249", 1.04f, true)]
        [TestCase("dp28", 1.27f, true)]
        [TestCase("kar98k", 1.11f, false)]
        [TestCase("s686", 1.14f, false)]
        [TestCase("s1897", 1.00f, false)]
        public void NewGun_HasParts_Anchors_RealLength_AndBudget(string id, float length, bool hasMag)
        {
            GameObject prefab = Db.GetGunPrefab(id);
            Assert.IsNotNull(prefab, id);
            var names = prefab.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToList();
            CollectionAssert.Contains(names, "body");
            CollectionAssert.Contains(names, "action");
            Assert.AreEqual(hasMag, names.Contains("mag"), "băng đạn tách rời");
            Assert.AreEqual(hasMag, GunSpecs.Get(id).HasMag);

            MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            Assert.LessOrEqual(filters.Sum(f => f.sharedMesh.triangles.Length / 3), 15000);
            float min = filters.Min(f => f.sharedMesh.vertices.Min(v => f.transform.TransformPoint(v).z));
            float max = filters.Max(f => f.sharedMesh.vertices.Max(v => f.transform.TransformPoint(v).z));
            Assert.AreEqual(length, max - min, length * 0.05f, "dài thật ±5%");

            JToken anchors = JObject.Parse(File.ReadAllText("Assets/Models/Guns/manifest.json"))["models"]["gun_" + id]["anchors"];
            GunSpecs.Spec spec = GunSpecs.Get(id);
            Assert.AreEqual(spec.Muzzle.y, (float)anchors["muzzle"][1], 0.001f);
            Assert.AreEqual(spec.Muzzle.z, (float)anchors["muzzle"][2], 0.001f);
            Assert.AreEqual(spec.Muzzle.z, max, 0.01f, "đầu nòng ở mút lưới");
            Assert.AreEqual(spec.Sight, (float)anchors["sight"][1], 0.001f);
            Assert.AreEqual(GunSpecs.RailSeatOf(id).Y, (float)anchors["rail"][1], 0.001f);
            Assert.AreEqual(spec.Sight, WeaponMetrics.GetSpec(id).SightHeight, 0.001f, "góc nhìn ba cùng đường ngắm");
            Assert.AreEqual(id, WeaponMetrics.ResolveFallbackPrefabId(id), "không mượn hình khẩu khác");
            Assert.IsNotNull(Resources.Load<Material>("GunMats/gun_" + id));
        }

        [Test]
        public void NoTwoGuns_ShareAMesh()
        {
            var seen = new Dictionary<Mesh, string>();
            var shapes = new Dictionary<string, string>();
            foreach (string id in new[] { "m249", "dp28", "kar98k", "s686", "s1897", "m416", "sks", "awm" })
            {
                MeshFilter[] filters = Db.GetGunPrefab(id).GetComponentsInChildren<MeshFilter>(true);
                foreach (MeshFilter f in filters)
                {
                    Assert.IsFalse(seen.ContainsKey(f.sharedMesh), $"{id} dùng chung lưới với {(seen.TryGetValue(f.sharedMesh, out string o) ? o : "")}");
                    seen[f.sharedMesh] = id;
                }

                string shape = string.Join(",", filters.Select(f => f.sharedMesh.vertexCount).OrderBy(n => n));
                Assert.IsFalse(shapes.ContainsKey(shape), id + " trùng hình");
                shapes[shape] = id;
            }
        }

        // Toạ độ súng: mắt khi ngắm ở (0, đường ngắm, −AdsForward).
        [TestCase("m416")]
        [TestCase("ump45")]
        [TestCase("scar")]
        public void RedDot_IsFramed_AndTheLineOfSightIsClear(string id)
        {
            GameObject gun = Object.Instantiate(Db.GetGunPrefab(id));
            try
            {
                Transform dot = gun.GetComponentsInChildren<Transform>(true).First(t => t.name == "dot");
                Vector3 centre = dot.GetComponent<Renderer>().bounds.center;
                Assert.AreEqual(GunSpecs.Get(id).Sight, centre.y, 0.001f, "chấm nằm đúng đường ngắm");
                var eye = new Vector3(0f, GunSpecs.Get(id).Sight, -WeaponViewModel.AdsForward(id, id == "ump45" ? "smg" : "ar"));
                Vector3[] tris = gun.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name != "dot")
                    .SelectMany(f => f.sharedMesh.triangles.Select(i => f.transform.TransformPoint(f.sharedMesh.vertices[i]))).ToArray();
                Assert.IsFalse(Hit(tris, eye, centre - eye, 1f), "thân súng cắt đường mắt → chấm");
                foreach (Vector3 dir in new[] { Vector3.left, Vector3.right, Vector3.up, Vector3.down })
                    Assert.IsTrue(Hit(tris, centre, dir * 0.03f, 1f), "thiếu khung kính phía " + dir);
            }
            finally { Object.DestroyImmediate(gun); }
        }

        [Test]
        public void Reticle_IsRound_InsideItsQuad()
        {
            foreach (string path in new[] { "Assets/Materials/Fx/Fx_Reticle.mat", "Assets/Materials/Guns/Resources/GunMats/gun_reticle.mat" })
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.AreEqual("TenTides/Reticle", m.shader.name, path);
                float core = m.GetFloat("_CoreMrad"), halo = m.GetFloat("_HaloMrad");
                Assert.That(core, Is.InRange(0.5f, 1.6f), "chấm không che đầu người ở 50 m (≈ 5 mrad)");
                Assert.Greater(halo, core);
                // Quầng tắt trước mép quad 4,5 mm ở xa mắt nhất (0,35 m): bốn góc trong suốt nên hình là tròn, không vuông.
                Assert.Less(halo * 0.001f * 0.35f, 0.0045f * 0.5f);
            }
        }

        // Möller–Trumbore: tia from + t·dir có cắt tam giác nào với t trong (0, maxT) không.
        private static bool Hit(Vector3[] tris, Vector3 from, Vector3 dir, float maxT)
        {
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 e1 = tris[i + 1] - tris[i], e2 = tris[i + 2] - tris[i], h = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, h);
                if (Mathf.Abs(det) < 1e-12f) continue;
                Vector3 s = from - tris[i], q = Vector3.Cross(s, e1);
                float u = Vector3.Dot(s, h) / det, v = Vector3.Dot(dir, q) / det, t = Vector3.Dot(e2, q) / det;
                if (u >= 0f && v >= 0f && u + v <= 1f && t > 1e-4f && t < maxT) return true;
            }

            return false;
        }

        [TestCase("m416")]
        [TestCase("ump45")]
        [TestCase("scar")]
        [TestCase("sks")]
        [TestCase("m249")]
        public void BuiltinOptic_IsRemoved_WhenASightIsMounted(string id)
        {
            var root = new GameObject("Root");
            try
            {
                GameObject gun = Object.Instantiate(Db.GetGunPrefab(id), root.transform, false);
                GunSpecs.ApplyBakedMaterial(gun.transform, id);
                Transform[] builtin = gun.GetComponentsInChildren<Transform>(true).Where(t => t.name == "optic" || t.name == "dot").ToArray();
                Assert.IsNotEmpty(builtin);
                foreach (Transform t in builtin)
                {
                    Assert.IsTrue(t.gameObject.activeSelf);
                    if (t.name == "dot") Assert.AreEqual("gun_reticle", t.GetComponent<Renderer>().sharedMaterial.name);
                }

                var sight = new GameObject("Sight_x4").transform;
                sight.SetParent(root.transform, false);
                GunSpecs.BuildSightMount(sight, Vector3.zero, Vector3.one * 0.05f, null, Color.black, false);
                foreach (Transform t in builtin) Assert.IsFalse(t.gameObject.activeSelf, t.name);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
