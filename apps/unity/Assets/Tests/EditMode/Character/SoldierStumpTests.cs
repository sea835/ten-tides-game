using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Weapons.Impacts;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class SoldierStumpTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created) if (go != null) Object.DestroyImmediate(go);
            _created.Clear();
        }

        private SoldierWounds Soldier()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            GameObject go = Object.Instantiate(prefab);
            _created.Add(go);
            go.GetComponent<SoldierAnimator>().EnsureInitialized();
            return SoldierWounds.For(go);
        }

        private GameObject Stump(SoldierWounds w, int limb)
        {
            Transform cut = w.Rig.GetBone(TenTides.Core.Combat.WoundMarks.LimbBone[limb]);
            return SoldierStump.Attach(w, limb, cut, true, true);
        }

        [Test]
        public void Stump_IsOneRendererSharedMesh_GarrotNotSoaked([Values(0, 1, 2, 3)] int limb)
        {
            GameObject a = Stump(Soldier(), limb), b = Stump(Soldier(), limb);
            MeshRenderer[] rs = a.GetComponentsInChildren<MeshRenderer>();
            Assert.AreEqual(1, rs.Length);
            Assert.AreEqual(2, rs[0].sharedMaterials.Length);
            Assert.AreEqual(2, a.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
            Assert.AreSame(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh);
            // Dây garô không được dùng shader vết thương (shader đó nhuộm máu lên dây).
            Assert.AreNotEqual(SoldierWoundMaterials.ShaderName, rs[0].sharedMaterials[1].shader.name);
        }

        [Test]
        public void Severed_IsOneRenderer([Values(0, 2)] int limb)
        {
            SoldierWounds w = Soldier();
            GameObject piece = SoldierStump.Severed(w, limb, true);
            _created.Add(piece);
            Assert.AreEqual(1, piece.GetComponentsInChildren<MeshRenderer>().Length);
            Assert.AreEqual(3, piece.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
        }

        [Test]
        public void GroundBlood_IsDarkRedBrown_AndDriesDarker()
        {
            Color32 wet = GoreAssets.Shade(1f, 0f, false), dry = GoreAssets.Shade(1f, 0f, true);
            Assert.Less(wet.r, 100, "không đỏ tươi");
            Assert.Greater(wet.r, wet.g * 3, "vẫn là đỏ");
            Assert.Less(dry.r, wet.r);
        }
    }
}
