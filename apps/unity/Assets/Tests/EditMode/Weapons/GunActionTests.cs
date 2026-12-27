using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core.Audio;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>Hoạt ảnh súng góc 1: mốc hình khớp mốc tiếng, dài đúng bằng lần nạp, bị ngắt không nhảy tư thế.</summary>
    public sealed class GunActionTests
    {
        private static readonly string[] Guns = { "m416", "akm", "ump45", "sks", "awm", "p92" };
        private const float Dt = 1f / 60f;

        private readonly List<Object> _created = new List<Object>();
        private WeaponViewModel _vm;
        private WeaponDef _def;
        private FireState _fs;
        private double _now, _swapAt, _swapDur;

        [TearDown]
        public void TearDown()
        {
            foreach (Object o in _created)
                if (o != null) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private void Build(string id)
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset");
            var camGo = new GameObject("ActCam");
            var cam = camGo.AddComponent<Camera>();
            var vmGo = new GameObject("ActVM");
            _created.Add(camGo);
            _created.Add(vmGo);
            _vm = vmGo.AddComponent<WeaponViewModel>();
            _vm.SkinOverride = "";
            _vm.Initialize(db, db.Tables, cam);
            _def = db.Tables.Catalog.Weapons[id];
            _fs = new FireState();
            _now = 10000;
            _swapAt = 0;
            _swapDur = 0;
            for (int i = 0; i < 30; i++) Tick(5);
        }

        private void Tick(int mag)
        {
            _now += Dt * 1000.0;
            _vm.UpdateViewModel(_now, Dt, true, true, _def, "", "", mag, _fs, new FireStance { FirstPerson = true }, Vector3.zero, 0f, 0f,
                _swapAt, _swapDur, 0f, false);
        }

        private void StartReload(double seconds)
        {
            _fs.Gun.ReloadDur = seconds;
            _fs.Gun.ReloadUntil = _now + seconds * 1000.0;
        }

        [Test]
        public void ReloadSounds_LandOnVisibleMotion_Within50ms([ValueSource(nameof(Guns))] string id, [Values(0, 5)] int mag)
        {
            Build(id);
            double seconds = _def.Reload;
            var buf = new GunFoleyEvent[GunSoundFoley.MaxEvents];
            ReloadMarks marks = GunActTimeline.Reload(_def.Class, mag == 0, false);
            int n = GunActTimeline.Sounds(in marks, seconds, buf);
            double start = _now, moved = -1, seated = -1;
            bool away = false;
            StartReload(seconds);
            while (_now < start + seconds * 1000.0 - Dt * 1000.0)
            {
                Tick(mag);
                double t = (_now - start) / 1000.0;
                float off = _vm.MagOffset.magnitude;
                if (moved < 0 && off > 1e-5f) moved = t;
                if (off > 0.05f) away = true;
                if (away && seated < 0 && t > seconds * marks.Fresh && off < 1e-5f) seated = t;
            }

            Assert.IsTrue(away, "băng rời súng");
            for (int i = 0; i < n; i++)
            {
                if (buf[i].Kind == GunFoleyKind.MagOut) Assert.AreEqual(buf[i].T, moved, 0.05, id + " rút băng");
                if (buf[i].Kind == GunFoleyKind.MagIn) Assert.AreEqual(buf[i].T, seated, 0.05, id + " lắp băng");
            }

            Tick(mag);
            Tick(mag);
            Assert.Less(Vector3.Distance(_vm.SupportAnchor.localPosition, GunSpecs.SupportOffset(id, "")), 0.005f, "hết giờ nạp là tay đã về");
            Assert.Less(_vm.MagOffset.magnitude, 1e-4f);
        }

        [Test]
        public void Reload_MagAndLeftPalm_AreInFrame([ValueSource(nameof(Guns))] string id, [Values(0, 5)] int mag)
        {
            Build(id);
            Camera cam = _vm.ViewCamera;
            cam.aspect = 16f / 9f;
            Transform magT = null;
            foreach (Transform t in _vm.GunGroup.GetComponentsInChildren<Transform>(true))
                if (t.name == "mag") magT = t;
            Assert.IsNotNull(magT, id + ": mô hình có băng rời");
            Vector3 hipPos = _vm.GunGroup.localPosition;
            Quaternion hipRot = _vm.GunGroup.localRotation;

            double start = _now, seconds = _def.Reload;
            StartReload(seconds);
            foreach (double at in new[] { 0.25, 0.55 })
            {
                while (_now < start + seconds * 1000.0 * at) Tick(mag);
                Renderer[] parts = magT.GetComponentsInChildren<Renderer>();
                Assert.Greater(parts.Length, 0, $"{id} {at}: băng đang hiện");
                Bounds b = parts[0].bounds;
                foreach (Renderer r in parts) b.Encapsulate(r.bounds);
                Vector3 palm = (_vm.ArmsRig.Bone("hand_L").position + _vm.ArmsRig.Bone("middle_01_L").position) * 0.5f;
                Assert.LessOrEqual(Vector3.Distance(palm, b.ClosestPoint(palm)), 0.04f, $"{id} mag={mag} {at}: tay chạm băng");
                foreach (float fov in new[] { 70f, 90f })
                {
                    cam.fieldOfView = GunHold.ViewmodelFov(fov);
                    foreach (Vector3 world in new[] { b.center, palm })
                    {
                        Vector3 v = cam.WorldToViewportPoint(world);
                        string note = $"{id} mag={mag} {at} fov={fov}: {v}";
                        Assert.Greater(v.z, 0f, note);
                        Assert.That(v.x, Is.InRange(0.05f, 0.95f), note);
                        Assert.That(v.y, Is.InRange(0.08f, 0.95f), note);
                    }
                }
            }

            while (_now <= start + seconds * 1000.0 + 500.0) Tick(mag);
            Assert.Less(Vector3.Distance(hipPos, _vm.GunGroup.localPosition), 0.008f, "súng về tư thế hông");
            Assert.Less(Quaternion.Angle(hipRot, _vm.GunGroup.localRotation), 1.5f);
        }

        [Test]
        public void Interrupts_AtTenMoments_NeverJumpMoreThan3cmPerFrame([ValueSource(nameof(Guns))] string id, [Values(false, true)] bool swap)
        {
            for (int k = 0; k < 10; k++)
            {
                Build(id);
                double seconds = _def.Reload;
                StartReload(seconds);
                for (int i = 0; i < (int)(seconds * (k + 0.5) / 10.0 / Dt); i++) Tick(0);
                Vector3 gun = _vm.GunGroup.localPosition, hand = _vm.SupportAnchor.localPosition, mag = _vm.MagOffset;
                _fs.Gun.ReloadUntil = 0;
                if (swap)
                {
                    _swapAt = _now;
                    _swapDur = 0.55;
                }

                for (int i = 0; i < 45; i++)
                {
                    Tick(0);
                    Assert.LessOrEqual(Vector3.Distance(gun, _vm.GunGroup.localPosition), 0.03f, $"{id} súng, mốc {k}, khung {i}");
                    Assert.LessOrEqual(Vector3.Distance(hand, _vm.SupportAnchor.localPosition), 0.03f, $"{id} tay, mốc {k}, khung {i}");
                    Assert.LessOrEqual(Vector3.Distance(mag, _vm.MagOffset), 0.03f, $"{id} băng, mốc {k}, khung {i}");
                    gun = _vm.GunGroup.localPosition;
                    hand = _vm.SupportAnchor.localPosition;
                    mag = _vm.MagOffset;
                }

                TearDown();
            }
        }
    }
}
