using System;
using System.IO;
using NUnit.Framework;
using TenTides.Input;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class GameSettingsTests
    {
        private const string TestPrefsKey = "tentides.settings.editmode_test";
        private const float Tol = 1e-5f;

        [Serializable]
        private class RangeDto
        {
            public float min;
            public float max;
        }

        [Serializable]
        private class WebSettingsDto
        {
            public float sensitivity;
            public float adsSensitivity;
            public float scopeSensitivity;
            public bool invertY;
            public bool toggleAim;
            public float fov;
            public float smoothing;
            public float headBob;
        }

        [Serializable]
        private class WebVolumeDto
        {
            public float master;
            public float sfx;
            public float ambience;
            public float music;
            public float ui;
        }

        [Serializable]
        private class BoundsDto
        {
            public RangeDto sensitivity;
            public RangeDto adsSensitivity;
            public RangeDto scopeSensitivity;
            public RangeDto fov;
            public RangeDto smoothing;
            public RangeDto headBob;
            public RangeDto volume;
        }

        [Serializable]
        private class SensitivitySampleDto
        {
            public float aimZoom;
            public float scale;
        }

        [Serializable]
        private class SmoothingSampleDto
        {
            public float smoothing;
            public float tau;
        }

        [Serializable]
        private class VectorFileDto
        {
            public WebSettingsDto defaultSettings;
            public WebVolumeDto defaultVolume;
            public BoundsDto bounds;
            public SensitivitySampleDto[] sensitivityScaleSamples;
            public SmoothingSampleDto[] smoothingTauSamples;
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(TestPrefsKey);
            PlayerPrefs.Save();
        }

        private static VectorFileDto LoadVectors()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Data/settings.json");
            Assert.IsTrue(File.Exists(path), $"Missing test vectors file at {path}");
            string json = File.ReadAllText(path);
            VectorFileDto data = JsonUtility.FromJson<VectorFileDto>(json);
            Assert.IsNotNull(data, "Failed to deserialize settings.json");
            Assert.IsNotNull(data.defaultSettings, "defaultSettings is null");
            Assert.IsNotNull(data.defaultVolume, "defaultVolume is null");
            Assert.IsNotNull(data.bounds, "bounds is null");
            return data;
        }

        [Test]
        public void Defaults_MatchWebSettingsAndVolumeVectors()
        {
            VectorFileDto v = LoadVectors();
            GameSettingsData d = GameSettingsData.CreateDefault();

            Assert.AreEqual(v.defaultSettings.sensitivity, d.sensitivity, Tol);
            Assert.AreEqual(v.defaultSettings.adsSensitivity, d.adsSensitivity, Tol);
            Assert.AreEqual(v.defaultSettings.scopeSensitivity, d.scopeSensitivity, Tol);
            Assert.AreEqual(v.defaultSettings.invertY, d.invertY);
            Assert.AreEqual(v.defaultSettings.toggleAim, d.toggleAim);
            Assert.AreEqual(v.defaultSettings.fov, d.fov, Tol);
            Assert.AreEqual(v.defaultSettings.smoothing, d.smoothing, Tol);
            Assert.AreEqual(v.defaultSettings.headBob, d.headBob, Tol);

            Assert.AreEqual(v.defaultVolume.master, d.masterVolume, Tol);
            Assert.AreEqual(v.defaultVolume.sfx, d.sfxVolume, Tol);
            Assert.AreEqual(v.defaultVolume.ambience, d.ambienceVolume, Tol);
            Assert.AreEqual(v.defaultVolume.music, d.musicVolume, Tol);
            Assert.AreEqual(v.defaultVolume.ui, d.uiVolume, Tol);

            Assert.IsFalse(d.muted);
            Assert.IsTrue(d.musicEnabled);
            Assert.AreEqual(GraphicsQuality.Medium, d.quality);
            Assert.AreEqual(60, d.fpsCap);
            Assert.IsFalse(d.vsync);
        }

        [Test]
        public void SensitivityScale_AndSmoothingTau_MatchWebFormulas()
        {
            VectorFileDto v = LoadVectors();
            GameSettingsData d = GameSettingsData.CreateDefault();

            Assert.Greater(v.sensitivityScaleSamples.Length, 0);
            foreach (SensitivitySampleDto sample in v.sensitivityScaleSamples)
            {
                float actual = GameSettings.ComputeSensitivityScale(in d, sample.aimZoom);
                Assert.AreEqual(sample.scale, actual, Tol, $"aimZoom={sample.aimZoom}");
            }

            Assert.Greater(v.smoothingTauSamples.Length, 0);
            foreach (SmoothingSampleDto sample in v.smoothingTauSamples)
            {
                float actual = GameSettings.ComputeSmoothingTau(sample.smoothing);
                Assert.AreEqual(sample.tau, actual, Tol, $"smoothing={sample.smoothing}");
            }
        }

        [Test]
        public void SaveAndLoad_PlayerPrefs_RoundTripsAllFields_AndFiresChanged()
        {
            int eventCount = 0;
            GameSettingsData lastFromEvent = default;
            Action<GameSettingsData> handler = data =>
            {
                eventCount++;
                lastFromEvent = data;
            };

            GameSettings.Changed += handler;
            try
            {
                GameSettingsData custom = new GameSettingsData
                {
                    sensitivity = 1.75f,
                    adsSensitivity = 1.25f,
                    scopeSensitivity = 2.4f,
                    invertY = true,
                    toggleAim = true,
                    fov = 88f,
                    smoothing = 0.65f,
                    headBob = 0.25f,
                    muted = true,
                    musicEnabled = false,
                    masterVolume = 0.45f,
                    sfxVolume = 0.9f,
                    ambienceVolume = 0.35f,
                    musicVolume = 0.15f,
                    uiVolume = 0.8f,
                    quality = GraphicsQuality.High,
                    fullscreenMode = FullScreenMode.Windowed,
                    resolutionWidth = 1920,
                    resolutionHeight = 1080,
                    vsync = true,
                    fpsCap = 120,
                };

                GameSettings.SaveToPrefs(TestPrefsKey, custom, writePrefs: true, applyToEngine: false);
                Assert.AreEqual(1, eventCount);
                Assert.IsTrue(custom.Equals(lastFromEvent));

                // Saving identical data should not re-fire Changed
                GameSettings.SaveToPrefs(TestPrefsKey, custom, writePrefs: true, applyToEngine: false);
                Assert.AreEqual(1, eventCount);

                // Reset in-memory state by loading missing key, then reload saved key
                GameSettings.LoadFromPrefs(TestPrefsKey + ".missing", applyToEngine: false, notify: false);
                GameSettingsData reloaded = GameSettings.LoadFromPrefs(TestPrefsKey, applyToEngine: false, notify: true);

                Assert.AreEqual(2, eventCount);
                Assert.IsTrue(custom.Equals(reloaded), "Reloaded settings did not match saved settings");

                // Partial JSON keeps default values for missing fields
                PlayerPrefs.SetString(TestPrefsKey, "{\"sensitivity\":2.25,\"invertY\":true}");
                PlayerPrefs.Save();
                GameSettingsData partial = GameSettings.LoadFromPrefs(TestPrefsKey, applyToEngine: false, notify: false);
                Assert.AreEqual(2.25f, partial.sensitivity, Tol);
                Assert.IsTrue(partial.invertY);
                Assert.AreEqual(GameSettings.DefaultFov, partial.fov, Tol);
                Assert.AreEqual(GameSettings.DefaultMasterVolume, partial.masterVolume, Tol);
                Assert.AreEqual(GameSettings.DefaultFpsCap, partial.fpsCap);
            }
            finally
            {
                GameSettings.Changed -= handler;
            }
        }

        [Test]
        public void Values_AreClampedToWebBounds()
        {
            VectorFileDto v = LoadVectors();

            GameSettingsData low = new GameSettingsData
            {
                sensitivity = -5f,
                adsSensitivity = 0f,
                scopeSensitivity = -1f,
                fov = 10f,
                smoothing = -0.5f,
                headBob = -1f,
                masterVolume = -0.2f,
                sfxVolume = -1f,
                ambienceVolume = -2f,
                musicVolume = -3f,
                uiVolume = -4f,
                quality = (GraphicsQuality)999,
                fullscreenMode = (FullScreenMode)999,
                resolutionWidth = -100,
                resolutionHeight = 100,
                fpsCap = 5,
            }.Clamped();

            Assert.AreEqual(v.bounds.sensitivity.min, low.sensitivity, Tol);
            Assert.AreEqual(v.bounds.adsSensitivity.min, low.adsSensitivity, Tol);
            Assert.AreEqual(v.bounds.scopeSensitivity.min, low.scopeSensitivity, Tol);
            Assert.AreEqual(v.bounds.fov.min, low.fov, Tol);
            Assert.AreEqual(v.bounds.smoothing.min, low.smoothing, Tol);
            Assert.AreEqual(v.bounds.headBob.min, low.headBob, Tol);
            Assert.AreEqual(v.bounds.volume.min, low.masterVolume, Tol);
            Assert.AreEqual(v.bounds.volume.min, low.sfxVolume, Tol);
            Assert.AreEqual(v.bounds.volume.min, low.ambienceVolume, Tol);
            Assert.AreEqual(v.bounds.volume.min, low.musicVolume, Tol);
            Assert.AreEqual(v.bounds.volume.min, low.uiVolume, Tol);
            Assert.AreEqual(GraphicsQuality.Medium, low.quality);
            Assert.AreEqual(FullScreenMode.FullScreenWindow, low.fullscreenMode);
            Assert.AreEqual(0, low.resolutionWidth);
            Assert.AreEqual(GameSettings.MinResolutionHeight, low.resolutionHeight);
            Assert.AreEqual(GameSettings.MinFpsCap, low.fpsCap);

            GameSettingsData high = new GameSettingsData
            {
                sensitivity = 99f,
                adsSensitivity = 99f,
                scopeSensitivity = 99f,
                fov = 200f,
                smoothing = 5f,
                headBob = 5f,
                masterVolume = 2f,
                sfxVolume = 2f,
                ambienceVolume = 2f,
                musicVolume = 2f,
                uiVolume = 2f,
                quality = GraphicsQuality.Low,
                fullscreenMode = FullScreenMode.ExclusiveFullScreen,
                resolutionWidth = 99999,
                resolutionHeight = 99999,
                fpsCap = 9999,
            }.Clamped();

            Assert.AreEqual(v.bounds.sensitivity.max, high.sensitivity, Tol);
            Assert.AreEqual(v.bounds.adsSensitivity.max, high.adsSensitivity, Tol);
            Assert.AreEqual(v.bounds.scopeSensitivity.max, high.scopeSensitivity, Tol);
            Assert.AreEqual(v.bounds.fov.max, high.fov, Tol);
            Assert.AreEqual(v.bounds.smoothing.max, high.smoothing, Tol);
            Assert.AreEqual(v.bounds.headBob.max, high.headBob, Tol);
            Assert.AreEqual(v.bounds.volume.max, high.masterVolume, Tol);
            Assert.AreEqual(v.bounds.volume.max, high.sfxVolume, Tol);
            Assert.AreEqual(v.bounds.volume.max, high.ambienceVolume, Tol);
            Assert.AreEqual(v.bounds.volume.max, high.musicVolume, Tol);
            Assert.AreEqual(v.bounds.volume.max, high.uiVolume, Tol);
            Assert.AreEqual(GameSettings.MaxResolutionWidth, high.resolutionWidth);
            Assert.AreEqual(GameSettings.MaxResolutionHeight, high.resolutionHeight);
            Assert.AreEqual(GameSettings.MaxFpsCap, high.fpsCap);
        }

        [Test]
        public void TenTidesInput_HasExpectedPlayerAndUiActions()
        {
            var input = new TenTidesInput();
            try
            {
                Assert.IsNotNull(input.asset.FindActionMap("Player"));
                Assert.IsNotNull(input.asset.FindActionMap("UI"));

                string[] requiredPlayerActions =
                {
                    "Move", "Look", "Fire", "Aim", "Reload", "Jump", "Sprint", "Crouch", "Prone", "Lean",
                    "Interact", "Inspect", "Drop", "Melee", "Holster", "CycleWeapon", "NextWeapon",
                    "Slot1", "Slot2", "Slot3", "Slot4", "Slot5", "Slot6", "Slot7", "Slot8", "Slot9",
                    "Gadget", "ZeroUp", "ZeroDown", "CameraView", "BuyMenu", "StreakMenu",
                    "Ping", "RadioWheel", "PushToTalk", "RadioTalk", "Map", "Scoreboard", "Chat", "Pause"
                };

                foreach (string name in requiredPlayerActions)
                {
                    Assert.IsNotNull(input.Player.Get().FindAction(name), $"Missing Player action: {name}");
                }

                Assert.IsNotNull(input.UI.Get().FindAction("Navigate"));
                Assert.IsNotNull(input.UI.Get().FindAction("Submit"));
                Assert.IsNotNull(input.UI.Get().FindAction("Cancel"));
                Assert.IsNotNull(input.UI.Get().FindAction("Point"));
                Assert.IsNotNull(input.UI.Get().FindAction("Click"));
            }
            finally
            {
                if (Application.isPlaying)
                {
                    input.Dispose();
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(input.asset);
                }
            }
        }

        [Test]
        public void LookController_AppliesSensitivity_InvertY_Zoom_Smoothing_AndSpikeFilter()
        {
            var go = new GameObject("LookControllerTest");
            try
            {
                var look = go.AddComponent<LookController>();
                GameSettingsData s = GameSettingsData.CreateDefault();
                s.smoothing = 0f;
                s.invertY = false;

                look.SetAngles(0f, 0f, snap: true);
                look.SetAimZoom(1f);
                look.ApplyLookStep(new Vector2(100f, 50f), isGamepad: false, dt: 0.016f, in s);

                float expectedYaw = 100f * LookController.WebMouseSensitivityDeg;
                float expectedPitch = -50f * LookController.WebMouseSensitivityDeg;
                Assert.AreEqual(expectedYaw, look.RawYawDeg, 1e-3f);
                Assert.AreEqual(expectedPitch, look.RawPitchDeg, 1e-3f);
                Assert.AreEqual(expectedYaw, look.SmoothedYawDeg, 1e-3f);

                // Invert Y flips vertical pitch sign
                s.invertY = true;
                look.SetAngles(0f, 0f, snap: true);
                look.ApplyLookStep(new Vector2(0f, 50f), isGamepad: false, dt: 0.016f, in s);
                Assert.AreEqual(50f * LookController.WebMouseSensitivityDeg, look.RawPitchDeg, 1e-3f);

                // Scope zoom 4x scales by scopeSensitivity / 4
                s.invertY = false;
                look.SetAngles(0f, 0f, snap: true);
                look.SetAimZoom(4f);
                look.ApplyLookStep(new Vector2(100f, 0f), isGamepad: false, dt: 0.016f, in s);
                Assert.AreEqual(100f * LookController.WebMouseSensitivityDeg * (s.scopeSensitivity / 4f), look.RawYawDeg, 1e-3f);

                // Spike > 600 px ignored
                float yawBeforeSpike = look.RawYawDeg;
                look.ApplyLookStep(new Vector2(700f, 0f), isGamepad: false, dt: 0.016f, in s);
                Assert.AreEqual(yawBeforeSpike, look.RawYawDeg, 1e-5f);

                // Smoothing > 0 lags behind raw
                s.smoothing = 0.5f;
                look.SetAngles(0f, 0f, snap: true);
                look.SetAimZoom(1f);
                look.ApplyLookStep(new Vector2(100f, 0f), isGamepad: false, dt: 0.01f, in s);
                Assert.Greater(look.SmoothedYawDeg, 0f);
                Assert.Less(look.SmoothedYawDeg, look.RawYawDeg);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void QualitySettings_HasLowMediumHigh_AndApplyUpdatesEngine()
        {
            string[] names = QualitySettings.names;
            Assert.GreaterOrEqual(names.Length, 3, "Expected 3 QualitySettings levels (Low, Medium, High)");
            Assert.AreEqual("Low", names[0]);
            Assert.AreEqual("Medium", names[1]);
            Assert.AreEqual("High", names[2]);

            int prevQuality = QualitySettings.GetQualityLevel();
            int prevVSync = QualitySettings.vSyncCount;
            int prevTargetFps = Application.targetFrameRate;

            try
            {
                GameSettingsData d = GameSettingsData.CreateDefault();
                d.quality = GraphicsQuality.Low;
                d.vsync = false;
                d.fpsCap = 90;
                GameSettings.ApplyGraphicsAndDisplay(in d);
                Assert.AreEqual(0, QualitySettings.GetQualityLevel());
                Assert.AreEqual(0, QualitySettings.vSyncCount);
                Assert.AreEqual(90, Application.targetFrameRate);

                d.quality = GraphicsQuality.High;
                d.vsync = true;
                d.fpsCap = 0;
                GameSettings.ApplyGraphicsAndDisplay(in d);
                Assert.AreEqual(2, QualitySettings.GetQualityLevel());
                Assert.AreEqual(1, QualitySettings.vSyncCount);
                Assert.AreEqual(-1, Application.targetFrameRate);
            }
            finally
            {
                QualitySettings.SetQualityLevel(prevQuality, false);
                QualitySettings.vSyncCount = prevVSync;
                Application.targetFrameRate = prevTargetFps;
            }
        }
    }
}
