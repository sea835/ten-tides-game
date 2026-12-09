using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>B-MOV-6: bàn tay trái ôm sát báng P92 (không hở) như tay phải.</summary>
    public class P92ArmsTests
    {
        private const string WeaponDbPath = "Assets/Prefabs/Weapons/WeaponDatabase.asset";

        private static void HandVertices(SkinnedMeshRenderer smr, List<Vector3> left, List<Vector3> right)
        {
            var baked = new Mesh();
            smr.BakeMesh(baked, true);
            var verts = new List<Vector3>();
            baked.GetVertices(verts);
            BoneWeight[] bw = smr.sharedMesh.boneWeights;
            Transform[] bones = smr.bones;
            for (int i = 0; i < verts.Count; i++)
            {
                int bi = bw[i].boneIndex0;
                string n = bi >= 0 && bi < bones.Length && bones[bi] != null ? bones[bi].name : "";
                bool hand = n.StartsWith("hand_") || n.StartsWith("thumb") || n.StartsWith("index") || n.StartsWith("middle") || n.StartsWith("ring") || n.StartsWith("pinky");
                if (!hand) continue;
                (n.EndsWith("_L") ? left : right).Add(smr.transform.TransformPoint(verts[i]));
            }
            Object.DestroyImmediate(baked);
        }

        private static float Mean30(List<Vector3> hand, List<Vector3> gun)
        {
            var d = new List<float>();
            foreach (Vector3 h in hand)
            {
                float best = float.MaxValue;
                foreach (Vector3 g in gun) best = Mathf.Min(best, (h - g).sqrMagnitude);
                d.Add(Mathf.Sqrt(best));
            }
            d.Sort();
            float sum = 0f;
            for (int i = 0; i < 30; i++) sum += d[i];
            return sum / 30f;
        }

        [Test]
        public void LeftHand_HugsPistolGrip_AsCloseAsRightHand()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(WeaponDbPath);
            Assert.IsNotNull(db);
            GameObject gunPrefab = db.GetGunPrefab("p92");
            Assert.IsNotNull(gunPrefab, "cần gun_p92.glb");

            var root = new GameObject("P92Root");
            try
            {
                var gunG = new GameObject("GunGroup").transform;
                gunG.SetParent(root.transform, false);
                var leftG = new GameObject("LeftHandSupport").transform;
                leftG.SetParent(gunG, false);
                leftG.localPosition = GunSpecs.SupportOffset("p92", "");
                var gunRoot = new GameObject("Gun").transform;
                gunRoot.SetParent(gunG, false);
                Object.Instantiate(gunPrefab, gunRoot, false);

                var rig = new ViewArmsRig(db.soldierArmsPrefab, gunG, leftG, 0);
                rig.ApplyPose("pistol", "", true);
                var smr = rig.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);

                var gun = new List<Vector3>();
                foreach (MeshFilter mf in gunRoot.GetComponentsInChildren<MeshFilter>())
                    foreach (Vector3 v in mf.sharedMesh.vertices) gun.Add(mf.transform.TransformPoint(v));
                Assert.Greater(gun.Count, 100);

                var l = new List<Vector3>();
                var r = new List<Vector3>();
                HandVertices(smr, l, r);
                Assert.Greater(l.Count, 100);
                float dl = Mean30(l, gun);
                float dr = Mean30(r, gun);
                // Trước khi sửa: trái 0,72 cm, phải 0,19 cm. Sau: ≈ bằng nhau.
                Assert.Less(dl, 0.004f, $"tay trái cách báng {dl * 100f:F2} cm (tay phải {dr * 100f:F2} cm)");
                rig.Destroy();
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}
