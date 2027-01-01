using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TenTides.Core.Fire;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>
    /// Mọi khẩu × mọi phụ kiện (ống ngắm, đầu nòng) phải nằm sát thân súng: không lơ lửng (khe ≤ 1 cm), không chui hẳn vào trong,
    /// ống thẳng trục nòng, đầu nòng nối đúng đầu nòng. Dựng viewmodel thật (GLB hoặc thủ tục) rồi đo hộp bao trong toạ độ nhóm súng.
    /// </summary>
    public sealed class GunAttachmentFitTests
    {
        private static readonly string[] Guns = { "akm", "m416", "scar", "awm", "sks", "ump45", "vector", "kar98k", "m249", "dp28", "s686", "s1897" };
        private static readonly string[] Sights = { "reddot", "holo", "x2", "x4", "x8", "x15", "x20" };
        private static readonly string[] Muzzles = { "comp", "flashhider", "suppressor", "choke" };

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

        private WeaponViewModel Build(string gun, string sight, string atts)
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var camGo = new GameObject("FitCam");
            var cam = camGo.AddComponent<Camera>();
            _created.Add(camGo);
            var vmGo = new GameObject("FitVM");
            _created.Add(vmGo);
            var vm = vmGo.AddComponent<WeaponViewModel>();
            vm.SkinOverride = "";
            vm.Initialize(db, db.Tables, cam);
            vm.UpdateViewModel(5000.0, 0.016f, true, true, db.Tables.Catalog.Weapons[gun], sight, atts, 5, new FireState(), new FireStance { FirstPerson = true },
                Vector3.zero, 0f, 0f, 0.0, 0.0, 0f, false);
            return vm;
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform f = FindDeep(t.GetChild(i), name);
                if (f != null) return f;
            }

            return null;
        }

        private static bool Under(Transform t, Transform ancestor)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (p == ancestor) return true;
            }

            return false;
        }

        /// <summary>Hộp bao (toạ độ <paramref name="space"/>) của các renderer dưới <paramref name="root"/> thoả <paramref name="keep"/>.</summary>
        private static bool BoundsIn(Transform space, Transform root, System.Func<Renderer, bool> keep, out Bounds result)
        {
            bool any = false;
            result = new Bounds();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (!keep(r)) continue;
                Bounds lb = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 p = space.InverseTransformPoint(r.transform.TransformPoint(c));
                    if (!any)
                    {
                        result = new Bounds(p, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        result.Encapsulate(p);
                    }
                }
            }

            return any;
        }

        [Test]
        public void EverySight_SitsOnTheRail_NoFloatingNoBurying_Centered()
        {
            var bad = new List<string>();
            foreach (string gun in Guns)
            {
                GunSpecs.RailSeat seat = GunSpecs.RailSeatOf(gun);
                foreach (string sight in Sights)
                {
                    WeaponViewModel vm = Build(gun, sight, "");
                    Transform space = vm.GunGroup;
                    Transform gunRoot = FindDeep(space, "Gun_" + gun);
                    Transform sightRoot = gunRoot != null ? FindDeep(gunRoot, "Sight_" + sight) : null;
                    if (sightRoot == null) { bad.Add($"{gun}+{sight}: không dựng ống ngắm"); continue; }

                    if (!BoundsIn(space, sightRoot, r => true, out Bounds s)) { bad.Add($"{gun}+{sight}: ống ngắm không có renderer"); continue; }
                    // Băng đạn bị loại: DP-28 có đĩa đạn đặt trên nắp thân, không phải ray.
                    bool hasBody = BoundsIn(space, gunRoot, r => !Under(r.transform, sightRoot) && FindUpName(r.transform, "optic") == null && r.name != "ads" && r.name != "dot" && FindUpName(r.transform, "MuzzleAtt_") == null && FindUpName(r.transform, "mag") == null && r.name != "ReticleDot", out Bounds body);

                    float gap = s.min.y - seat.Y;
                    if (gap > 0.01f) bad.Add($"{gun}+{sight}: lơ lửng {gap * 100f:F1} cm trên ray");
                    if (gap < -0.004f) bad.Add($"{gun}+{sight}: chìm {-gap * 100f:F1} cm dưới đỉnh ray");
                    if (s.max.y < seat.Y + 0.02f) bad.Add($"{gun}+{sight}: ống thấp hơn 2 cm trên ray (bị lấp)");
                    if (Mathf.Abs(s.center.x) > 0.015f) bad.Add($"{gun}+{sight}: lệch trục nòng {s.center.x * 100f:F1} cm");
                    if (s.center.z < seat.ZMin - 0.02f || s.center.z > seat.ZMax + 0.02f) bad.Add($"{gun}+{sight}: tâm ống z={s.center.z:F3} ngoài đoạn ray [{seat.ZMin:F2}, {seat.ZMax:F2}]");
                    if (hasBody && (body.max.y < seat.Y - 0.002f || body.max.y - seat.Y > 0.065f)) bad.Add($"{gun}: đỉnh ray {seat.Y:F3} lệch thân (đỉnh thân {body.max.y:F3})");

                    DestroyAll(vm);
                }
            }

            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        [Test]
        public void EveryMuzzleDevice_JoinsTheBarrelTip()
        {
            var bad = new List<string>();
            foreach (string gun in Guns)
            {
                foreach (string dev in Muzzles)
                {
                    WeaponViewModel vm = Build(gun, "", dev);
                    Transform space = vm.GunGroup;
                    Transform gunRoot = FindDeep(space, "Gun_" + gun);
                    Transform devRoot = gunRoot != null ? FindDeep(gunRoot, "MuzzleAtt_" + dev) : null;
                    if (devRoot == null) { bad.Add($"{gun}+{dev}: không dựng đầu nòng"); continue; }
                    if (!BoundsIn(space, devRoot, r => true, out Bounds d)) { bad.Add($"{gun}+{dev}: đầu nòng không có renderer"); continue; }

                    Vector3 tip = vm.MuzzleAnchor.localPosition;
                    float baseZ = tip.z - GunSpecs.MuzzleExtra(gun, dev);
                    if (Mathf.Abs(d.min.z - baseZ) > 0.012f) bad.Add($"{gun}+{dev}: rời nòng {(d.min.z - baseZ) * 100f:F1} cm (gốc z={baseZ:F3}, đầu nòng z={d.min.z:F3})");
                    if (Mathf.Abs(d.max.z - tip.z) > 0.015f) bad.Add($"{gun}+{dev}: dài {d.max.z:F3} ≠ điểm lửa {tip.z:F3}");
                    if (Mathf.Abs(d.center.y - tip.y) > 0.015f || Mathf.Abs(d.center.x - tip.x) > 0.015f) bad.Add($"{gun}+{dev}: lệch trục nòng ({d.center.x:F3}, {d.center.y:F3}) so ({tip.x:F3}, {tip.y:F3})");
                    DestroyAll(vm);
                }
            }

            Assert.IsEmpty(bad, string.Join("\n", bad));
        }

        // W29: ba ống phóng có GLB riêng nên đo trên lưới thật (trước đây là nắp hộp thủ tục Muzzle.y + 0,011).
        [Test]
        public void LauncherGuns_IronSightsAndRailSitOnTheTube()
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            foreach (string gun in new[] { "rpg7", "igla", "tow" })
            {
                GunSpecs.Spec spec = GunSpecs.Get(gun);
                GunSpecs.RailSeat seat = GunSpecs.RailSeatOf(gun);
                GameObject go = Object.Instantiate(db.GetGunPrefab(gun));
                _created.Add(go);

                float tube = float.NegativeInfinity;
                for (int i = 0; i <= 20; i++) tube = Mathf.Max(tube, TopAt(go, Mathf.Lerp(seat.ZMin, seat.ZMax, i / 20f)));
                Assert.AreEqual(tube, seat.Y, 1e-4f, $"{gun}: ray = lưng ống");
                Assert.That(spec.Sight - seat.Y, Is.InRange(0.005f, 0.04f), $"{gun}: đường ngắm sắt chỉ cao hơn ống vài cm, không lơ lửng");

                float frontZ = (float)JObject.Parse(File.ReadAllText("Assets/Models/Guns/manifest.json"))["models"]["gun_" + gun]["anchors"]["sight"][2];
                Assert.AreEqual(spec.Sight, TopAt(go, frontZ), 1e-4f, $"{gun}: đỉnh đầu ruồi đúng đường ngắm");
            }
        }

        // Điểm cao nhất của lưới trên đường thẳng đứng tại (x ≈ 0, z): tia chiếu xuống, cắt từng tam giác.
        private static float TopAt(GameObject go, float z)
        {
            var at = new Vector2(1e-4f, z);
            float top = float.NegativeInfinity;
            foreach (MeshFilter f in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Vector3[] v = f.sharedMesh.vertices;
                int[] t = f.sharedMesh.triangles;
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = f.transform.TransformPoint(v[t[i]]), b = f.transform.TransformPoint(v[t[i + 1]]), c = f.transform.TransformPoint(v[t[i + 2]]);
                    Vector2 e1 = new Vector2(b.x - a.x, b.z - a.z), e2 = new Vector2(c.x - a.x, c.z - a.z), p = at - new Vector2(a.x, a.z);
                    float d = e1.x * e2.y - e1.y * e2.x;
                    if (Mathf.Abs(d) < 1e-10f) continue;
                    float u = (p.x * e2.y - p.y * e2.x) / d, w = (e1.x * p.y - e1.y * p.x) / d;
                    if (u >= 0f && w >= 0f && u + w <= 1f) top = Mathf.Max(top, a.y + u * (b.y - a.y) + w * (c.y - a.y));
                }
            }

            return top;
        }

        [Test]
        public void RailSeat_ClampsLongScopesIntoTheRail_AndCentresOnesLongerThanIt()
        {
            // M416: ray z 0,10–0,45. Ống 8x dài 0,33 (±0,165) không được lòi quá đầu ray.
            Vector3 p8 = GunSpecs.SightParent("m416", new Vector3(-0.038f, 0.013f, -0.165f), new Vector3(0.027f, 0.077f, 0.165f));
            Assert.LessOrEqual(p8.z + 0.165f, 0.45f + 1e-4f);
            Assert.GreaterOrEqual(p8.z - 0.165f, 0.10f - 1e-4f);
            // AWM: ray (W29: z 0,06–0,25, cao 0,126) chỉ dài 0,19 mà ống 20x dài 0,44: đặt giữa ray.
            Vector3 p20 = GunSpecs.SightParent("awm", new Vector3(-0.059f, 0.015f, -0.222f), new Vector3(0.043f, 0.151f, 0.222f));
            Assert.AreEqual(0.155f, p20.z, 1e-4f);
            Assert.AreEqual(0.126f, p20.y, 1e-4f);
        }

        private static Transform FindUpName(Transform t, string prefix)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                if (p.name.StartsWith(prefix)) return p;
            }

            return null;
        }

        private void DestroyAll(WeaponViewModel vm)
        {
            if (vm == null) return;
            Object.DestroyImmediate(vm.gameObject);
        }
    }
}
