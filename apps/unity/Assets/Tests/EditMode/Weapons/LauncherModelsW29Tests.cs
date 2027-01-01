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
    /// <summary>W29: ba ống phóng có mô hình riêng; kính ngắm liền của AWM không chắn đường ngắm.</summary>
    public sealed class LauncherModelsW29Tests
    {
        private static WeaponDatabase Db => AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");

        // Dài cả đầu đạn (m): RPG-7 ống 0,95 + PG-7V lộ; Igla 1,57; TOW ống 1,17 + mũi đạn.
        [TestCase("rpg7", 1.315f)]
        [TestCase("igla", 1.57f)]
        [TestCase("tow", 1.195f)]
        public void Launcher_HasWarhead_Anchors_RealLength_AndBudget(string id, float length)
        {
            GameObject prefab = Db.GetGunPrefab(id);
            Assert.IsNotNull(prefab, id);
            Assert.IsTrue(prefab.GetComponentsInChildren<Transform>(true).Any(t => t.name == "mag"), "đầu đạn tách rời");
            MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
            Assert.LessOrEqual(filters.Sum(f => f.sharedMesh.triangles.Length / 3), 25000);
            float[] z = filters.SelectMany(f => f.sharedMesh.vertices.Select(v => f.transform.TransformPoint(v).z)).ToArray();
            Assert.AreEqual(length, z.Max() - z.Min(), length * 0.03f);

            JToken anchors = JObject.Parse(File.ReadAllText("Assets/Models/Guns/manifest.json"))["models"]["gun_" + id]["anchors"];
            GunSpecs.Spec spec = GunSpecs.Get(id);
            Assert.AreEqual(spec.Muzzle.y, (float)anchors["muzzle"][1], 0.001f);
            Assert.AreEqual(spec.Muzzle.z, (float)anchors["muzzle"][2], 0.001f);
            Assert.AreEqual(spec.Eject.z, (float)anchors["backblast"][2], 0.001f);
            Assert.AreEqual(spec.Eject.z, z.Min(), 0.01f, "miệng phụt sau ở mút lưới");
            Assert.AreEqual(spec.Sight, (float)anchors["sight"][1], 0.001f);
            Assert.AreEqual(spec.Sight, WeaponMetrics.GetSpec(id).SightHeight, 0.001f);
            Assert.AreEqual(id, WeaponMetrics.ResolveFallbackPrefabId(id), "không mượn hình khẩu khác");
            Assert.IsNotNull(Resources.Load<Material>("GunMats/gun_" + id));
        }

        [Test]
        public void Tow_TripodHidden_WhileCarried()
        {
            GameObject gun = Object.Instantiate(Db.GetGunPrefab("tow"));
            try
            {
                GunSpecs.ApplyBakedMaterial(gun.transform, "tow");
                Assert.IsFalse(gun.GetComponentsInChildren<Transform>(true).First(t => t.name == "tripod").gameObject.activeSelf);
            }
            finally { Object.DestroyImmediate(gun); }
        }

        [Test]
        public void AwmScope_HasSightPicture_OffUntilAiming_AndRemovedWithASight()
        {
            var root = new GameObject("Root");
            try
            {
                GameObject gun = Object.Instantiate(Db.GetGunPrefab("awm"), root.transform, false);
                Transform Part(string n) => gun.GetComponentsInChildren<Transform>(true).First(t => t.name == n);
                GunSpecs.ApplyBakedMaterial(gun.transform, "awm");
                Assert.IsTrue(Part("optic").gameObject.activeSelf);
                Assert.IsFalse(Part("ads").gameObject.activeSelf);
                Assert.AreEqual(GunSpecs.Get("awm").Sight, Part("dot").GetComponent<Renderer>().bounds.center.y, 0.001f);

                var sight = new GameObject("Sight_x8").transform;
                sight.SetParent(root.transform, false);
                GunSpecs.BuildSightMount(sight, Vector3.zero, Vector3.one * 0.05f, null, Color.black, false);
                foreach (string n in new[] { "optic", "ads", "dot" }) Assert.IsFalse(Part(n).gameObject.activeSelf, n);
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
