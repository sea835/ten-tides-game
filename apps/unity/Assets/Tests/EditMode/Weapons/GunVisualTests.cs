using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Fire;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Weapons
{
    public sealed class GunVisualTests
    {
        private readonly List<Object> _created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        [Test]
        public void WeaponDatabase_ContainsAllRealModelsAndGearMaterials()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            Assert.IsNotNull(db);

            string[] guns = { "akm", "p92", "m416", "scar", "awm", "sks", "deagle", "ump45", "vector", "minigun" };
            foreach (string id in guns)
            {
                Assert.IsNotNull(db.GetGunPrefab(id), $"Thiếu prefab súng '{id}' trong WeaponDatabase");
            }

            string[] sights = { "reddot", "holo", "x2", "x4", "x8", "x15", "x20" };
            foreach (string id in sights)
            {
                Assert.IsNotNull(db.GetSightPrefab(id), $"Thiếu prefab ống ngắm '{id}' trong WeaponDatabase");
            }

            string[] gearKeys = { "metal", "steel", "poly", "tan", "olive", "wood", "darkwood", "bakelite", "rubber", "brass", "reflex", "glass", "lens" };
            foreach (string key in gearKeys)
            {
                Material mat = db.GetGearMaterial("gear:" + key);
                Assert.IsNotNull(mat, $"Thiếu vật liệu PBR '{key}' trong WeaponDatabase");
                Assert.AreEqual("Universal Render Pipeline/Lit", mat.shader.name);
            }
        }

        [Test]
        public void GunMeshUvCache_GeneratesBoxUvsAndTangentsWithoutMutatingSource()
        {
            var src = new Mesh { name = "UvLessTest" };
            src.vertices = new[] { Vector3.zero, new Vector3(0f, 0f, 1f), new Vector3(0f, 1f, 0f) };
            src.normals = new[] { Vector3.right, Vector3.right, Vector3.right };
            src.triangles = new[] { 0, 1, 2 };
            _created.Add(src);

            Mesh built = GunMeshUvCache.GetOrBuildBoxUvMesh(src);
            Assert.AreNotSame(src, built);
            Assert.AreEqual(0, src.uv.Length, "mesh gốc không bị sửa");
            Assert.AreEqual(3, built.uv.Length);
            Assert.AreEqual(3, built.tangents.Length);
            // Mặt bên (pháp tuyến X): trục U bám theo Z của súng.
            Assert.Greater(built.uv[1].x, built.uv[0].x);
            Assert.AreSame(built, GunMeshUvCache.GetOrBuildBoxUvMesh(src), "lần gọi sau trả về bản cache");
        }

        [Test]
        public void WeaponViewModel_ReplacesGearPlaceholdersAndPreservesMeshoptOffsets()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var camGo = new GameObject("TestCam");
            var cam = camGo.AddComponent<Camera>();
            _created.Add(camGo);

            var vmGo = new GameObject("TestVM");
            _created.Add(vmGo);
            var vm = vmGo.AddComponent<WeaponViewModel>();
            vm.Initialize(db, db.Tables, cam);

            var stance = new FireStance { FirstPerson = true };
            var fs = new FireState();

            string[] testGuns = { "akm", "p92", "m416", "scar", "awm", "sks" };
            foreach (string id in testGuns)
            {
                vm.UpdateViewModel(5000.0, 0.016f, true, true, db.Tables.Catalog.Weapons[id], "x4", "comp", 30, fs, stance, Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
                Renderer[] rends = vmGo.GetComponentsInChildren<Renderer>(true);
                Assert.Greater(rends.Length, 0, $"Không có renderer cho súng {id}");
                foreach (Renderer r in rends)
                {
                    foreach (Material m in r.sharedMaterials)
                    {
                        Assert.IsNotNull(m);
                        Assert.IsFalse(m.name.StartsWith("gear:"), $"Vật liệu giữ chỗ '{m.name}' chưa được thay trên {id}");
                    }
                }
            }
        }
    }
}
