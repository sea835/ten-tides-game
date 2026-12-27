using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Net;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class SoldierHandsTests
    {
        private const float Dt = 1f / 60f;
        private readonly List<GameObject> _created = new List<GameObject>();
        private double _now = 1.0;

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _created)
                if (go != null) Object.DestroyImmediate(go);
            _created.Clear();
        }

        private SoldierAnimator Spawn()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            GameObject go = Object.Instantiate(prefab);
            _created.Add(go);
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(0, false);
            return a;
        }

        private void Run(SoldierAnimator a, RemoteSoldierMotion m, int frames, float speed = 0f)
        {
            a.ApplyMotion(in m);
            for (int i = 0; i < frames; i++)
            {
                _now += Dt;
                a.transform.position += a.transform.forward * (speed * Dt);
                a.Step(Dt, _now);
            }
        }

        private static RemoteSoldierMotion Gun(string id) => new RemoteSoldierMotion { Hp = 100f, Weapon = id, Reload = -1f };

        private static void AssertPalms(SoldierAnimator a, string context)
        {
            Assert.Less(Vector3.Distance(a.Rig.HandL.TransformPoint(SoldierAnimator.PalmL), a.SupportGripWorld), 0.015f, context + " tay trái");
            Assert.Less(Vector3.Distance(a.Rig.HandR.TransformPoint(SoldierAnimator.PalmR), a.TriggerGripWorld), 0.015f, context + " tay phải");
        }

        [Test]
        public void Palms_StayOnGripPoints_SixGunsFourPostures()
        {
            foreach (string gun in new[] { "m416", "akm", "ump45", "sks", "awm", "p92" })
                foreach (string pose in new[] { "aim", "run", "crouch", "prone" })
                {
                    SoldierAnimator a = Spawn();
                    RemoteSoldierMotion m = Gun(gun);
                    bool run = pose == "run";
                    m.Aiming = pose == "aim";
                    m.Crouching = pose == "crouch";
                    m.Prone = pose == "prone";
                    m.Moving = m.Running = run;
                    m.Speed = run ? 7f : 0f;
                    Run(a, m, 90, run ? 7f : 0f);
                    AssertPalms(a, gun + " " + pose);
                }
        }

        [Test]
        public void Reload_LastsAsLongAsWeaponTable()
        {
            foreach (var (gun, seconds) in new[] { ("m416", 2.3f), ("akm", 2.5f), ("p92", 1.6f), ("awm", 4.2f) })
            {
                SoldierAnimator a = Spawn();
                RemoteSoldierMotion m = Gun(gun);
                Run(a, m, 10);
                m.Reload = 0f;
                Run(a, m, 1);
                Assert.AreEqual(seconds, a.ReloadSeconds, 0.001f, gun);
                Run(a, m, Mathf.RoundToInt(seconds * 0.5f / Dt));
                Assert.AreEqual(0.5f, a.ReloadProgress, 0.02f, gun);
            }
        }

        [Test]
        public void ReloadCancelled_ReturnsHandAndMagazine()
        {
            SoldierAnimator a = Spawn();
            RemoteSoldierMotion m = Gun("m416");
            Run(a, m, 30);
            Transform mag = null;
            foreach (Transform t in a.GetComponentsInChildren<Transform>(true))
                if (t.name == "mag") mag = t;
            Assert.IsNotNull(mag);
            Vector3 home = mag.localPosition;
            m.Reload = 0f;
            Run(a, m, 36); // ~0,26 lần nạp: băng đang rời súng
            Assert.Greater(Vector3.Distance(mag.localPosition, home), 0.05f);
            m.Reload = -1f;
            Run(a, m, 30);
            Assert.AreEqual(0f, a.ReloadWeight);
            Assert.Less(Vector3.Distance(mag.localPosition, home), 1e-4f);
            Assert.IsTrue(mag.gameObject.activeSelf);
            AssertPalms(a, "sau khi huỷ");
        }

        [Test]
        public void Death_FirstFrameKeepsPose()
        {
            foreach (bool crouch in new[] { false, true })
            {
                SoldierAnimator a = Spawn();
                RemoteSoldierMotion m = Gun("m416");
                m.Crouching = crouch;
                Run(a, m, 60);
                var before = new Vector3[SoldierRig.BoneCount];
                for (int i = 0; i < before.Length; i++) before[i] = a.Rig.GetBone(i).position;
                m.Dead = true;
                m.Hp = 0f;
                Run(a, m, 1);
                for (int i = 0; i < before.Length; i++)
                    Assert.Less(Vector3.Distance(before[i], a.Rig.GetBone(i).position), 0.03f, a.Rig.GetBone(i).name + (crouch ? " ngồi" : " đứng"));
                Assert.IsTrue(a.IsRagdollActive);
            }
        }
    }
}
