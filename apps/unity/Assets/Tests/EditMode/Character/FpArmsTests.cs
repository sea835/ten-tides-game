using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>Tay góc 1 (W27): đầu ống tay áo không bao giờ vào khung, đủ xương, đủ vật liệu, báng không chắn khung hình.</summary>
    public class FpArmsTests
    {
        private static readonly (string id, string cls)[] Guns =
            { ("m416", "ar"), ("akm", "ar"), ("ump45", "smg"), ("sks", "dmr"), ("awm", "sniper"), ("p92", "pistol") };

        private static WeaponDatabase Db => AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");

        [Test]
        public void SleeveEnds_StayOutOfView_AtEveryFov_HipAndAds()
        {
            WeaponDatabase db = Db;
            foreach ((string id, string cls) in Guns)
            {
                var root = new GameObject("ViewRoot").transform;
                try
                {
                    var gunG = new GameObject("GunGroup").transform;
                    gunG.SetParent(root, false);
                    var leftG = new GameObject("LeftHandSupport").transform;
                    leftG.SetParent(gunG, false);
                    leftG.localPosition = GunSpecs.SupportOffset(id, "");
                    var rig = new ViewArmsRig(db.soldierArmsPrefab, gunG, leftG, 0);
                    rig.ApplyPose(cls, "", true, id);
                    var smr = rig.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    Vector3[] rest = smr.sharedMesh.vertices;
                    float top = rest.Max(p => p.y);
                    int[] ends = Enumerable.Range(0, rest.Length).Where(i => rest[i].y > top - 0.008f).ToArray();
                    Assert.Greater(ends.Length, 20, "không tìm thấy đầu ống tay áo");

                    for (int aim = 0; aim <= 1; aim++)
                    {
                        GunHoldPose hold = GunHold.For(cls);
                        gunG.localPosition = aim == 1
                            ? new Vector3(0f, -GunSpecs.Get(id).Sight, WeaponViewModel.AdsForward(id, cls))
                            : new Vector3(hold.X, -hold.Down, WeaponViewModel.HipForward(cls));
                        rig.SetStance(aim, 0f);
                        rig.AimShoulders(root);

                        var baked = new Mesh();
                        smr.BakeMesh(baked, true);
                        Vector3[] now = baked.vertices;
                        foreach (float fov in new[] { 70f, 90f, 110f })
                        {
                            float tan = Mathf.Tan(GunHold.ViewmodelFov(fov) * 0.5f * Mathf.Deg2Rad);
                            foreach (int i in ends)
                            {
                                Vector3 p = root.InverseTransformPoint(smr.transform.TransformPoint(now[i]));
                                bool seen = p.z > 0.03f && Mathf.Abs(p.y) < p.z * tan && Mathf.Abs(p.x) < p.z * tan * 16f / 9f;
                                Assert.IsFalse(seen, $"{id} aim={aim} fov={fov}: đầu tay áo trong khung {p}");
                            }
                        }
                        Object.DestroyImmediate(baked);
                    }
                    rig.Destroy();
                }
                finally
                {
                    Object.DestroyImmediate(root.gameObject);
                }
            }
        }

        [Test]
        public void Arms_HaveAllBones_Materials_AndTriangleBudget()
        {
            var smr = Db.soldierArmsPrefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var bones = new HashSet<string>(smr.bones.Select(b => b.name));
            foreach (string s in new[] { "L", "R" })
            {
                foreach (string b in new[] { "fore", "upper", "hand" }) Assert.Contains($"{b}_{s}", bones.ToList());
                foreach (string f in new[] { "thumb", "index", "middle", "ring", "pinky" })
                    for (int j = 1; j <= 3; j++) Assert.IsTrue(bones.Contains($"{f}_0{j}_{s}"), $"{f}_0{j}_{s}");
            }
            Assert.LessOrEqual(smr.sharedMesh.triangles.Length / 3, 14000);
            foreach (Material m in smr.sharedMaterials) Assert.IsNotNull(m);
            foreach (string key in new[] { "blue", "red" })
            {
                Material glove = WeaponViewModel.GloveMaterial(key);
                Assert.IsNotNull(glove, key);
                Assert.IsNotNull(glove.GetTexture("_BaseMap"), key);
                Assert.IsNotNull(glove.GetTexture("_BumpMap"), key);
                Assert.IsNotNull(glove.GetTexture("_MetallicGlossMap"), key);
            }
        }

        // (súng, lớp, z bắt đầu phần báng, z thước ngắm sau, khoảng mắt–thước cho phép) trong toạ độ mesh súng.
        // AKM, SKS: thước ngắm nằm trước hộp khoá nên xa mắt hơn. AWM ngắm qua ống nên không xét thước.
        private static readonly (string id, string cls, float stock, float rear, float near, float far)[] Sights =
        {
            ("m416", "ar", -0.07f, 0.02f, 0.10f, 0.20f), ("akm", "ar", -0.07f, 0.17f, 0.10f, 0.35f),
            ("ump45", "smg", -0.08f, -0.01f, 0.10f, 0.20f), ("sks", "dmr", -0.06f, 0.14f, 0.10f, 0.35f),
            ("awm", "sniper", -0.05f, float.NaN, 0f, 0f), ("p92", "pistol", float.NaN, float.NaN, 0f, 0f),
        };

        /// <summary>
        /// Chiếu lưới súng và tay lên màn hình. Phép đo cũ (đuôi báng nằm sau mắt) không bắt được lỗi: nó chỉ xét một đỉnh cuối,
        /// phần báng từ đó tới cò vẫn có thể nằm trước mắt và chắn giữa khung.
        /// </summary>
        [Test]
        public void Gun_ScreenArea_StockAndArms_AtEveryFov()
        {
            WeaponDatabase db = Db;
            foreach ((string id, string cls, float stock, float rear, float near, float far) in Sights)
            {
                float ads = WeaponViewModel.AdsForward(id, cls);
                if (!float.IsNaN(rear)) Assert.That(rear + ads, Is.InRange(near, far), id + ": mắt tới thước ngắm sau");

                var root = new GameObject("ViewRoot").transform;
                try
                {
                    var gunG = new GameObject("GunGroup").transform;
                    gunG.SetParent(root, false);
                    var leftG = new GameObject("LeftHandSupport").transform;
                    leftG.SetParent(gunG, false);
                    leftG.localPosition = GunSpecs.SupportOffset(id, "");
                    Transform gun = Object.Instantiate(db.GetGunPrefab(id), gunG, false).transform;
                    MeshFilter[] filters = gun.GetComponentsInChildren<MeshFilter>();
                    var rig = new ViewArmsRig(db.soldierArmsPrefab, gunG, leftG, 0);
                    rig.ApplyPose(cls, "", true, id);
                    var smr = rig.Root.GetComponentInChildren<SkinnedMeshRenderer>(true);

                    for (int aim = 0; aim <= 1; aim++)
                    {
                        GunHoldPose hold = GunHold.For(cls);
                        gunG.localPosition = aim == 1
                            ? new Vector3(0f, -GunSpecs.Get(id).Sight, ads)
                            : new Vector3(hold.X, -hold.Down, WeaponViewModel.HipForward(cls));
                        gunG.localRotation = aim == 1
                            ? Quaternion.identity
                            : Quaternion.AngleAxis(-hold.CantPitch * Mathf.Rad2Deg, Vector3.right)
                              * Quaternion.AngleAxis(-hold.CantYaw * Mathf.Rad2Deg, Vector3.up)
                              * Quaternion.AngleAxis(hold.CantRoll * Mathf.Rad2Deg, Vector3.forward);
                        rig.SetStance(aim, 0f);
                        rig.AimShoulders(root);
                        var baked = new Mesh();
                        smr.BakeMesh(baked, true);

                        foreach (float fov in new[] { 70f, 90f, 110f })
                        {
                            float tan = Mathf.Tan(GunHold.ViewmodelFov(fov) * 0.5f * Mathf.Deg2Rad);
                            var all = new bool[W * H];
                            var butt = new bool[W * H];
                            foreach (MeshFilter mf in filters)
                            {
                                Vector3[] v = mf.sharedMesh.vertices;
                                int[] t = mf.sharedMesh.triangles;
                                for (int i = 0; i < t.Length; i += 3)
                                {
                                    Vector3 a = mf.transform.TransformPoint(v[t[i]]), b = mf.transform.TransformPoint(v[t[i + 1]]),
                                        c = mf.transform.TransformPoint(v[t[i + 2]]);
                                    Raster(all, root.InverseTransformPoint(a), root.InverseTransformPoint(b), root.InverseTransformPoint(c), tan);
                                    if (gunG.InverseTransformPoint((a + b + c) / 3f).z < stock) // NaN: luôn sai
                                        Raster(butt, root.InverseTransformPoint(a), root.InverseTransformPoint(b), root.InverseTransformPoint(c), tan);
                                }
                            }

                            Vector3[] p = baked.vertices.Select(x => root.InverseTransformPoint(smr.transform.TransformPoint(x))).ToArray();
                            int[] at = baked.triangles;
                            for (int i = 0; i < at.Length; i += 3) Raster(all, p[at[i]], p[at[i + 1]], p[at[i + 2]], tan);

                            float total = all.Count(x => x) / (float)all.Length, back = butt.Count(x => x) / (float)butt.Length;
                            string at_ = $"{id} aim={aim} fov={fov}";
                            // Hàng 0 là đáy màn hình: nửa sau của mảng là nửa trên.
                            if (aim == 1) Assert.LessOrEqual(all.Skip(W * H / 2).Count(x => x) / (W * H / 2f), 0.05f, at_ + ": súng che nửa trên khi ngắm");
                            Assert.LessOrEqual(back, aim == 1 ? 0.02f : 0.035f, at_ + ": phần báng chiếm khung");
                            if (aim == 0) Assert.LessOrEqual(total, 0.15f, at_ + ": súng + tay chiếm khung");
                        }
                        Object.DestroyImmediate(baked);
                    }
                    rig.Destroy();
                }
                finally
                {
                    Object.DestroyImmediate(root.gameObject);
                }
            }
        }

        private const int W = 192, H = 108;

        /// <summary>Tô một tam giác (toạ độ camera) lên lưới, cắt theo mặt phẳng gần 0.03 m.</summary>
        private static void Raster(bool[] mask, Vector3 a, Vector3 b, Vector3 c, float tan)
        {
            const float near = 0.03f;
            var tri = new[] { a, b, c };
            var poly = new List<Vector2>(4);
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = tri[i], q = tri[(i + 1) % 3];
                if (p.z > near) poly.Add(Screen(p, tan));
                if ((p.z > near) != (q.z > near)) poly.Add(Screen(Vector3.Lerp(p, q, (near - p.z) / (q.z - p.z)), tan));
            }

            for (int k = 1; k + 1 < poly.Count; k++)
            {
                Vector2 u = poly[0], v = poly[k], w = poly[k + 1];
                float d = (v.x - u.x) * (w.y - u.y) - (v.y - u.y) * (w.x - u.x);
                if (Mathf.Abs(d) < 1e-9f) continue;
                int x0 = (int)Mathf.Clamp(Mathf.Min(u.x, v.x, w.x), 0, W), x1 = (int)Mathf.Clamp(Mathf.Max(u.x, v.x, w.x) + 2, 0, W);
                int y0 = (int)Mathf.Clamp(Mathf.Min(u.y, v.y, w.y), 0, H), y1 = (int)Mathf.Clamp(Mathf.Max(u.y, v.y, w.y) + 2, 0, H);
                for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    float px = x + 0.5f - u.x, py = y + 0.5f - u.y;
                    float l1 = (px * (w.y - u.y) - py * (w.x - u.x)) / d;
                    float l2 = ((v.x - u.x) * py - (v.y - u.y) * px) / d;
                    if (l1 >= 0f && l2 >= 0f && l1 + l2 <= 1f) mask[y * W + x] = true;
                }
            }
        }

        private static Vector2 Screen(Vector3 p, float tan) =>
            new Vector2((p.x / (p.z * tan * 16f / 9f) + 1f) * 0.5f * W, (p.y / (p.z * tan) + 1f) * 0.5f * H);
    }
}
