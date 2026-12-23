using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.CameraSystem;
using TenTides.Core.Audio;
using TenTides.Core.Vehicles;
using TenTides.Settings;
using TenTides.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Vehicles
{
    /// <summary>Đại liên gắn xe / trực thăng / ụ súng: tiếng riêng "hmg" cho cả mình bắn và người khác bắn, rung camera, màu thanh nhiệt.</summary>
    public sealed class MountGunFeelTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            Assert.IsNotNull(library);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            _go = new GameObject("MountGunFeelTests");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(7));
            _engine.SetWorldProbe(null);
            _engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
            _engine.GunEnvironmentOverride = Acoustic.Open;
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
            _go = null;
        }

        private bool AnyVoiceWithClip(string prefix)
        {
            foreach (AudioSource s in _engine.GetAllVoiceSources())
            {
                if (s != null && s.gameObject.activeSelf && s.clip != null && s.clip.name.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        [Test]
        public void Hmg_HasOwnSample_NotTheLmgOne()
        {
            GunSampleChoice hmg = AudioEngine.SampleChoiceFor(AudioEngine.MountWeaponId, "lmg");
            GunSampleChoice m249 = AudioEngine.SampleChoiceFor("m249", "lmg");
            Assert.AreNotEqual(m249.BodyClip, hmg.BodyClip);
            Assert.AreEqual("hmg", hmg.WeaponId);
        }

        [Test]
        public void LocalMountShot_PlaysBodyOfOwnSample_AsLmgClass()
        {
            Assert.IsTrue(_engine.PlayMountGunshot(null, true));
            GunShotReport r = _engine.LastGunShot;
            Assert.AreEqual("hmg", r.WeaponId);
            Assert.AreEqual("lmg", r.Cls);
            Assert.IsTrue(r.Body, "thân súng");
            Assert.IsTrue(r.Thump, "thump nặng (súng mình)");
            Assert.IsTrue(AnyVoiceWithClip(AudioEngine.SampleChoiceFor("hmg", "lmg").BodyClip));
        }

        [Test]
        public void RemoteMountShot_IsAudibleNearAndFar_ButNotBeyondHearing()
        {
            Assert.IsTrue(_engine.PlayMountGunshot(new Vector3(0f, 0f, 40f), false));
            Assert.IsTrue(_engine.LastGunShot.Body);
            Assert.AreEqual("hmg", _engine.LastGunShot.WeaponId);
            int serial = _engine.LastGunShot.Serial;
            Advance(10);
            Assert.IsTrue(_engine.PlayMountGunshot(new Vector3(0f, 0f, 300f), false));
            Assert.Greater(_engine.LastGunShot.Serial, serial, "300 m vẫn nghe (tầng xa)");
            serial = _engine.LastGunShot.Serial;
            _engine.PlayMountGunshot(new Vector3(0f, 0f, 5000f), false);
            Assert.AreEqual(serial, _engine.LastGunShot.Serial, "quá tầm nghe thì bỏ");
            Assert.IsFalse(_engine.PlayMountGunshot(null, false), "người khác phải có vị trí");
        }

        private void Advance(double seconds)
        {
            _now += seconds;
            _engine.Tick(_now, (float)seconds);
        }

        [Test]
        public void MountShake_OnlyWhenEnabled_StrongerWhenMovingAndOverheating()
        {
            var on = new GameSettingsData { screenShakeDisabled = false };
            var off = new GameSettingsData { screenShakeDisabled = true };
            Assert.AreEqual(0f, MountShake.Strength(1f, true, in off));
            float still = MountShake.Strength(0f, false, in on);
            float fast = MountShake.Strength(1f, false, in on);
            Assert.Greater(still, 0f);
            Assert.Greater(fast, still);
            Assert.Greater(MountShake.Strength(0f, true, in on), fast);
        }

        [Test]
        public void HeatBarColor_GoesGreenToRed()
        {
            Color cold = HudView.MountHeatColor(0f);
            Color hot = HudView.MountHeatColor(1f);
            Assert.Greater(cold.g, cold.r);
            Assert.Greater(hot.r, hot.g * 3f);
        }
    }
}
