using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>B-GUN-6: chớp kính ống của lính địch theo góc nòng so với camera (< 10°).</summary>
    public class ScopeGlintTests
    {
        private const string SoldierPrefabPath = "Assets/Prefabs/Soldier.prefab";
        private readonly List<GameObject> _created = new List<GameObject>();
        private double _now = 1.0;

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] == null) continue;
                var anim = _created[i].GetComponent<SoldierAnimator>();
                if (anim != null) anim.ResetAnimatorState();
                Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
        }

        // ---------------------------------------------------------------- hàm thuần

        [Test]
        public void Intensity_ZeroDegrees_IsOne()
        {
            Assert.AreEqual(1f, GlintMath.Intensity(0f), 1e-6f);
        }

        [Test]
        public void Intensity_JustUnderTen_IsPositive_AtTenAndAbove_IsZero()
        {
            Assert.Greater(GlintMath.Intensity(9.9f), 0f);
            Assert.AreEqual(0f, GlintMath.Intensity(10f));
            Assert.AreEqual(0f, GlintMath.Intensity(15f));
            Assert.AreEqual(0f, GlintMath.Intensity(180f));
        }

        [Test]
        public void Intensity_FallsMonotonically_AndIsAboutHalfAtFiveDegrees()
        {
            float prev = 2f;
            for (float a = 0f; a <= 10f; a += 0.5f)
            {
                float k = GlintMath.Intensity(a);
                Assert.LessOrEqual(k, prev + 1e-6f, "góc " + a);
                prev = k;
            }

            Assert.AreEqual(0.5f, GlintMath.Intensity(5f), 0.05f);
        }

        [Test]
        public void Intensity_Ally_NotAiming_OrNoMagnifiedScope_IsZero()
        {
            Assert.AreEqual(0f, GlintMath.Intensity(0f, isEnemy: false));
            Assert.AreEqual(0f, GlintMath.Intensity(0f, aiming: false));
            Assert.AreEqual(0f, GlintMath.Intensity(0f, magnified: false));
        }

        [Test]
        public void Intensity_NegativeAngle_ActsLikePositive()
        {
            Assert.AreEqual(GlintMath.Intensity(4f), GlintMath.Intensity(-4f), 1e-6f);
        }

        [Test]
        public void Flicker_StaysInBand_AndActuallyVaries()
        {
            float lo = 2f, hi = -1f;
            for (int i = 0; i < 400; i++)
            {
                float f = GlintMath.Flicker(i * 0.013f, 1.3f);
                lo = Mathf.Min(lo, f);
                hi = Mathf.Max(hi, f);
            }

            Assert.GreaterOrEqual(lo, 1f - GlintMath.FlickerDepth - 1e-4f);
            Assert.LessOrEqual(hi, 1f + 1e-4f);
            Assert.Greater(hi - lo, 0.08f, "nhấp nháy thấy được");
        }

        [Test]
        public void SightZoom_ParsesMagnifiedIds_AndRejectsOthers()
        {
            Assert.AreEqual(4f, GlintMath.SightZoom("x4"));
            Assert.AreEqual(15f, GlintMath.SightZoom("x15"));
            Assert.AreEqual(1f, GlintMath.SightZoom("reddot"));
            Assert.AreEqual(1f, GlintMath.SightZoom(""));
            Assert.AreEqual(1f, GlintMath.SightZoom(null));
            Assert.IsFalse(GlintMath.HasMagnifiedScope("m416", "x2"), "2x không chớp");
            Assert.IsFalse(GlintMath.HasMagnifiedScope("m416", "holo"));
            Assert.IsTrue(GlintMath.HasMagnifiedScope("m416", "x4"));
            Assert.IsTrue(GlintMath.HasMagnifiedScope("awm", ""), "súng tỉa liền ống");
        }

        [Test]
        public void SniperWeaponIds_MatchWeaponsTable()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            var fromTable = new HashSet<string>();
            foreach (var kv in tables.Catalog.Weapons)
            {
                if (kv.Value.Class == "sniper") fromTable.Add(kv.Key);
            }

            Assert.IsNotEmpty(fromTable);
            CollectionAssert.AreEquivalent(fromTable, new HashSet<string>(GlintMath.SniperWeaponIds));
        }

        [Test]
        public void SizeMeters_VisibleFarAway_AndClamped()
        {
            Assert.GreaterOrEqual(GlintMath.SizeMeters(300f), 2f, "ở 300 m chớp đủ to để thấy");
            Assert.AreEqual(GlintMath.MinSizeMeters, GlintMath.SizeMeters(1f), 1e-6f);
            Assert.AreEqual(GlintMath.MaxSizeMeters, GlintMath.SizeMeters(5000f), 1e-6f);
        }

        [Test]
        public void AngleDeg_MeasuresBarrelAgainstDirectionToCamera()
        {
            Vector3 lens = new Vector3(0f, 1.5f, 0f);
            Assert.AreEqual(0f, GlintMath.AngleDeg(Vector3.forward, lens, lens + Vector3.forward * 150f), 1e-3f);
            Vector3 cam5 = lens + Quaternion.Euler(0f, 5f, 0f) * Vector3.forward * 150f;
            Assert.AreEqual(5f, GlintMath.AngleDeg(Vector3.forward, lens, cam5), 1e-3f);
            Assert.AreEqual(180f, GlintMath.AngleDeg(Vector3.zero, lens, cam5));
        }

        // ---------------------------------------------------------------- trên lính thật

        private SoldierAnimator Aim(string weapon, string sight, out ScopeGlint glint, out Transform gun)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SoldierPrefabPath);
            Assert.IsNotNull(prefab, SoldierPrefabPath);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(400f, 1f, 400f);
            _created.Add(ground);
            Physics.SyncTransforms();

            GameObject go = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _created.Add(go);
            var anim = go.GetComponent<SoldierAnimator>();
            anim.EnsureInitialized();
            anim.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
            Run(anim, weapon, sight, aiming: true, dead: false, frames: 90);
            // Hook trong SoldierAnimator.Step tự thêm ScopeGlint vào lính.
            glint = go.GetComponent<ScopeGlint>();
            Assert.IsNotNull(glint, "SoldierAnimator.Step phải gắn ScopeGlint");
            glint.EnemyOverride = true;
            glint.TimeOverride = 0.5f;
            gun = FindChild(go.transform, "Weapon_" + weapon);
            Assert.IsNotNull(gun, "súng đã dựng");
            return anim;
        }

        private void Run(SoldierAnimator a, string weapon, string sight, bool aiming, bool dead, int frames)
        {
            var m = new RemoteSoldierMotion { Speed = 0f, Hp = 100f, Weapon = weapon, Sight = sight, Aiming = aiming, Dead = dead };
            a.ApplyMotion(in m);
            for (int f = 0; f < frames; f++)
            {
                _now += 1.0 / 60.0;
                a.Step(1f / 60f, _now);
            }
        }

        private static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name) return t;
            }

            return null;
        }

        private Camera MakeCamera(Vector3 pos)
        {
            var go = new GameObject("GlintCam");
            _created.Add(go);
            go.transform.position = pos;
            return go.AddComponent<Camera>();
        }

        /// <summary>Vị trí camera cách mặt kính <paramref name="dist"/> m, lệch <paramref name="angleDeg"/>° quanh trục đứng của súng so với hướng nòng.</summary>
        private static Vector3 CamAt(Transform gun, float dist, float angleDeg)
        {
            Vector3 lens = gun.TransformPoint(new Vector3(0f, WeaponMetrics.GetSpec("awm").SightHeight + ScopeGlint.LensHeightAboveSight, ScopeGlint.LensForward));
            return lens + Quaternion.AngleAxis(angleDeg, gun.up) * gun.forward * dist;
        }

        [Test]
        public void GunModel_BarrelPointsAlongLocalForward()
        {
            Aim("awm", "", out _, out Transform gun);
            // Nòng nằm ở phía +Z của mô hình súng: lưới đỉnh trải dài về +Z hơn về -Z (muzzle z≈0,78, báng z≈-0,30).
            float zMin = float.MaxValue, zMax = float.MinValue;
            foreach (MeshFilter mf in gun.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                foreach (Vector3 v in mf.sharedMesh.vertices)
                {
                    float z = gun.InverseTransformPoint(mf.transform.TransformPoint(v)).z;
                    zMin = Mathf.Min(zMin, z);
                    zMax = Mathf.Max(zMax, z);
                }
            }

            Assert.Greater(zMax, 0.6f, "đầu nòng ở +Z");
            Assert.Greater(zMax, -zMin, "nòng dài hơn báng về phía +Z");
        }

        [Test]
        public void EnemySniperAiming_AtCamera_ZeroDegrees_FlashesStrong_FarAway()
        {
            SoldierAnimator a = Aim("awm", "", out ScopeGlint g, out Transform gun);
            g.CameraOverride = MakeCamera(CamAt(gun, 320f, 0f));
            Run(a, "awm", "", true, false, 2);
            Assert.Less(g.AngleDeg, 0.5f);
            Assert.Greater(g.Intensity, 0.75f);
            Assert.Greater(g.SizeMeters, 2f, "320 m vẫn đủ to");
        }

        [Test]
        public void EnemySniper_FiveDegrees_Medium_FifteenDegrees_Off()
        {
            SoldierAnimator a = Aim("awm", "", out ScopeGlint g, out Transform gun);
            Camera cam = MakeCamera(CamAt(gun, 150f, 5f));
            g.CameraOverride = cam;
            Run(a, "awm", "", true, false, 2);
            Assert.AreEqual(5f, g.AngleDeg, 0.6f);
            Assert.Greater(g.Intensity, 0.2f);
            Assert.Less(g.Intensity, 0.7f);

            cam.transform.position = CamAt(gun, 150f, 15f);
            Run(a, "awm", "", true, false, 2);
            Assert.AreEqual(0f, g.Intensity);
        }

        [Test]
        public void Ally_NoGlint_EvenAtZeroDegrees()
        {
            SoldierAnimator a = Aim("awm", "", out ScopeGlint g, out Transform gun);
            g.CameraOverride = MakeCamera(CamAt(gun, 150f, 0f));
            g.EnemyOverride = false;
            Run(a, "awm", "", true, false, 2);
            Assert.AreEqual(0f, g.Intensity);
        }

        [Test]
        public void NotAiming_Dead_OrLowZoomSight_NoGlint()
        {
            SoldierAnimator a = Aim("awm", "", out ScopeGlint g, out Transform gun);
            g.CameraOverride = MakeCamera(CamAt(gun, 150f, 0f));
            Run(a, "awm", "", true, false, 2);
            Assert.Greater(g.Intensity, 0.5f, "điều kiện đối chứng");

            Run(a, "awm", "", false, false, 2);
            Assert.AreEqual(0f, g.Intensity, "không ngắm");

            Run(a, "awm", "", true, false, 2);
            Assert.Greater(g.Intensity, 0.5f);
            Run(a, "awm", "", true, true, 2);
            g.CheckStale(Time.frameCount + 5);
            Assert.AreEqual(0f, g.Intensity, "chết");
        }

        [Test]
        public void RifleWithRedDotOrTwoX_NoGlint_ButFourX_Glints()
        {
            SoldierAnimator a = Aim("m416", "x2", out ScopeGlint g, out Transform gun);
            g.CameraOverride = MakeCamera(CamAt(gun, 150f, 0f));
            Run(a, "m416", "x2", true, false, 2);
            Assert.AreEqual(0f, g.Intensity, "2x không chớp");
            Run(a, "m416", "x4", true, false, 2);
            Assert.Greater(g.Intensity, 0.5f, "4x chớp");
        }

        [Test]
        public void StaleFeed_HidesGlint()
        {
            SoldierAnimator a = Aim("awm", "", out ScopeGlint g, out Transform gun);
            g.CameraOverride = MakeCamera(CamAt(gun, 150f, 0f));
            Run(a, "awm", "", true, false, 2);
            Assert.Greater(g.Intensity, 0.5f);
            g.CheckStale(Time.frameCount);
            Assert.Greater(g.Intensity, 0.5f, "vừa được cấp dữ liệu thì giữ");
            g.CheckStale(Time.frameCount + 2);
            Assert.AreEqual(0f, g.Intensity, "hai khung không có dữ liệu thì tắt");
        }
    }
}
