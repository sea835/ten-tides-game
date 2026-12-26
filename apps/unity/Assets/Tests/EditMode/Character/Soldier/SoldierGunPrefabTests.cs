using System.Linq;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Lính nhìn từ ngoài cầm đúng GLB của từng khẩu trong WeaponDatabase, không rơi vào dự phòng (AKM từng hiện M416).</summary>
    public sealed class SoldierGunPrefabTests
    {
        [Test]
        public void EveryGunWithModel_ShowsItsOwnPrefab()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var soldier = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            Assert.Greater(db.gunPrefabs.Count, 0);
            foreach (var entry in db.gunPrefabs)
            {
                GameObject go = Object.Instantiate(soldier);
                try
                {
                    var a = go.GetComponent<SoldierAnimator>();
                    a.EnsureInitialized();
                    a.SetGroundProbeSettings(0, false);
                    var m = new RemoteSoldierMotion { Hp = 100f, Weapon = entry.id, Reload = -1f };
                    a.ApplyMotion(in m);
                    a.Step(1f / 60f, 1.0);
                    Transform gun = a.Rig.Body.Find("Weapon_" + entry.id);
                    Assert.IsNotNull(gun, entry.id);
                    Assert.AreEqual(Shape(entry.prefab.transform), Shape(gun), entry.id);
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        // Tên lưới + số đỉnh: bền với bản sao UV hộp (chỉ thêm hậu tố "_BoxUV").
        private static string Shape(Transform t) => string.Join(",", t.GetComponentsInChildren<MeshFilter>(true)
            .Select(f => f.sharedMesh.name.Replace("_BoxUV", "") + ":" + f.sharedMesh.vertexCount).OrderBy(s => s));
    }
}
