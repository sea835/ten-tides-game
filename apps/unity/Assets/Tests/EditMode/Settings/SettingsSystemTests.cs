using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Input;
using TenTides.Settings;
using TenTides.UI;
using TenTides.UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Settings
{
    public class SettingsSystemTests
    {
        private const string TestSettingsKey = "tentides.settings.g5_test";
        private const string TestInputKey = "tentides.input.overrides.g5_test";
        private const float Tol = 1e-4f;

        private string _savedRealSettingsJson;
        private bool _hadRealSettingsKey;
        private string _savedRealInputJson;
        private bool _hadRealInputKey;

        [SetUp]
        public void SetUp()
        {
            _hadRealSettingsKey = PlayerPrefs.HasKey(GameSettings.PlayerPrefsKey);
            _savedRealSettingsJson = _hadRealSettingsKey ? PlayerPrefs.GetString(GameSettings.PlayerPrefsKey) : null;
            _hadRealInputKey = PlayerPrefs.HasKey(InputRebindStore.PlayerPrefsKey);
            _savedRealInputJson = _hadRealInputKey ? PlayerPrefs.GetString(InputRebindStore.PlayerPrefsKey) : null;
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(TestSettingsKey);
            PlayerPrefs.DeleteKey(TestInputKey);

            if (_hadRealSettingsKey)
            {
                PlayerPrefs.SetString(GameSettings.PlayerPrefsKey, _savedRealSettingsJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(GameSettings.PlayerPrefsKey);
            }

            if (_hadRealInputKey)
            {
                PlayerPrefs.SetString(InputRebindStore.PlayerPrefsKey, _savedRealInputJson);
            }
            else
            {
                PlayerPrefs.DeleteKey(InputRebindStore.PlayerPrefsKey);
            }

            PlayerPrefs.Save();
            GameSettings.Reload(applyToEngine: false, notify: false);
            SettingsMenuBridge.IsOpen = false;
            SettingsMenuBridge.IsRebinding = false;
        }

        [Test]
        public void SaveAndLoad_AccessibilityAndAllSettings_RoundTripAndClamp()
        {
            GameSettingsData custom = GameSettingsData.CreateDefault();
            custom.sensitivity = 1.65f;
            custom.adsSensitivity = 1.15f;
            custom.scopeSensitivity = 2.25f;
            custom.invertY = true;
            custom.toggleAim = true;
            custom.fov = 92f;
            custom.smoothing = 0.55f;
            custom.headBob = 0.3f;
            custom.muted = true;
            custom.musicEnabled = false;
            custom.masterVolume = 0.4f;
            custom.sfxVolume = 0.75f;
            custom.ambienceVolume = 0.5f;
            custom.musicVolume = 0.25f;
            custom.uiVolume = 0.9f;
            custom.quality = GraphicsQuality.High;
            custom.fullscreenMode = FullScreenMode.Windowed;
            custom.resolutionWidth = 1920;
            custom.resolutionHeight = 1080;
            custom.vsync = true;
            custom.fpsCap = 144;
            custom.renderScale = 0.75f;
            custom.stpUpscaling = true;
            custom.colorblindMode = true;
            custom.hudFontScale = 1.25f;
            custom.screenShakeDisabled = true;

            int eventCount = 0;
            GameSettingsData fromEvent = default;
            void Handler(GameSettingsData d)
            {
                eventCount++;
                fromEvent = d;
            }

            GameSettings.Changed += Handler;
            try
            {
                GameSettings.SaveToPrefs(TestSettingsKey, custom, writePrefs: true, applyToEngine: false);
                Assert.AreEqual(1, eventCount);
                Assert.IsTrue(custom.Equals(fromEvent));

                GameSettings.LoadFromPrefs(TestSettingsKey + ".missing", applyToEngine: false, notify: false);
                GameSettingsData reloaded = GameSettings.LoadFromPrefs(TestSettingsKey, applyToEngine: false, notify: false);
                Assert.IsTrue(custom.Equals(reloaded));

                // Clamping & effective accessibility helpers
                GameSettingsData extreme = GameSettingsData.CreateDefault();
                extreme.hudFontScale = 5f;
                extreme.screenShakeDisabled = true;
                extreme.headBob = 0.8f;
                GameSettingsData clamped = extreme.Clamped();
                Assert.AreEqual(GameSettings.MaxHudFontScale, GameSettings.GetEffectiveHudFontScale(in clamped), Tol);
                Assert.AreEqual(0f, GameSettings.GetEffectiveHeadBob(in clamped), Tol);
                Assert.IsFalse(GameSettings.IsScreenShakeEnabled(in clamped));

                extreme.hudFontScale = 0.2f;
                clamped = extreme.Clamped();
                Assert.AreEqual(GameSettings.MinHudFontScale, GameSettings.GetEffectiveHudFontScale(in clamped), Tol);
            }
            finally
            {
                GameSettings.Changed -= Handler;
            }
        }

        [Test]
        public void AudioMixerVolume_LinearToDb_AndMixerApplication_MatchSpec()
        {
            Assert.AreEqual(0f, AudioMixerVolume.LinearToDb(1f), Tol);
            Assert.AreEqual(20f * Mathf.Log10(0.5f), AudioMixerVolume.LinearToDb(0.5f), Tol);
            Assert.AreEqual(-20f, AudioMixerVolume.LinearToDb(0.1f), Tol);
            Assert.AreEqual(AudioMixerVolume.MinDb, AudioMixerVolume.LinearToDb(AudioMixerVolume.MuteThreshold), Tol);
            Assert.AreEqual(AudioMixerVolume.MinDb, AudioMixerVolume.LinearToDb(0f), Tol);
            Assert.AreEqual(AudioMixerVolume.MinDb, AudioMixerVolume.LinearToDb(-0.5f), Tol);
            Assert.AreEqual(AudioMixerVolume.MinDb, AudioMixerVolume.LinearToDb(float.NaN), Tol);

            Assert.AreEqual(AudioMixerVolume.MinDb, AudioMixerVolume.ComputeBusDb(0.8f, 1f, enabled: false), Tol);
            Assert.AreEqual(20f * Mathf.Log10(0.7f * GameSettings.BaseMasterGain),
                AudioMixerVolume.ComputeBusDb(0.7f, GameSettings.BaseMasterGain, enabled: true), Tol);

            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>("Assets/Audio/TenTides.mixer");
            Assert.IsNotNull(mixer, "Missing Assets/Audio/TenTides.mixer");

            GameSettingsData settings = GameSettingsData.CreateDefault();
            Assert.DoesNotThrow(() => AudioMixerVolume.ApplyToMixer(mixer, in settings));

            string[] exposedParams =
            {
                AudioMixerVolume.MasterParam,
                AudioMixerVolume.SfxParam,
                AudioMixerVolume.WeaponsParam,
                AudioMixerVolume.VoiceParam,
                AudioMixerVolume.AmbienceParam,
                AudioMixerVolume.MusicParam,
                AudioMixerVolume.UiParam
            };
            foreach (string param in exposedParams)
            {
                Assert.IsTrue(mixer.GetFloat(param, out _), $"Expected exposed parameter '{param}' on TenTides.mixer");
            }
        }

        [Test]
        public void InputRebindStore_SaveLoadAndResetOverrides_PersistAcrossInstances()
        {
            var first = new TenTidesInput();
            var second = new TenTidesInput();
            var liveA = new TenTidesInput();
            var liveB = new TenTidesInput();
            try
            {
                first.Player.Jump.ApplyBindingOverride(0, "<Keyboard>/k");
                int upIdx = SettingsCatalog.FindBindingIndex(first.Player.Move, wantGamepad: false, "up");
                Assert.GreaterOrEqual(upIdx, 0);
                first.Player.Move.ApplyBindingOverride(upIdx, "<Keyboard>/i");

                string json = InputRebindStore.SaveOverrides(first.asset, TestInputKey);
                Assert.IsFalse(string.IsNullOrEmpty(json));

                InputRebindStore.ApplySavedOverrides(second, TestInputKey, trackLive: false);
                Assert.AreEqual("<Keyboard>/k", second.Player.Jump.bindings[0].effectivePath);
                Assert.AreEqual("<Keyboard>/i", second.Player.Move.bindings[upIdx].effectivePath);

                // Live propagation via default key
                InputRebindStore.ApplySavedOverrides(liveA);
                InputRebindStore.ApplySavedOverrides(liveB);
                liveA.Player.Reload.ApplyBindingOverride(0, "<Keyboard>/t");
                InputRebindStore.SaveOverrides(liveA.asset, InputRebindStore.PlayerPrefsKey);
                Assert.AreEqual("<Keyboard>/t", liveB.Player.Reload.bindings[0].effectivePath);

                InputRebindStore.ResetAllOverrides(liveA.asset, InputRebindStore.PlayerPrefsKey);
                Assert.AreEqual("<Keyboard>/r", liveB.Player.Reload.bindings[0].effectivePath);

                // Reset single and all on test key
                InputRebindStore.ResetBindingOverride(first.Player.Jump, 0, first.asset, TestInputKey);
                Assert.AreEqual("<Keyboard>/space", first.Player.Jump.bindings[0].effectivePath);
                Assert.IsTrue(InputRebindStore.HasOverride(first.Player.Move, upIdx));

                InputRebindStore.ResetAllOverrides(first.asset, TestInputKey);
                Assert.IsFalse(PlayerPrefs.HasKey(TestInputKey));
                Assert.AreEqual("<Keyboard>/w", first.Player.Move.bindings[upIdx].effectivePath);
            }
            finally
            {
                Object.DestroyImmediate(first.asset);
                Object.DestroyImmediate(second.asset);
                Object.DestroyImmediate(liveA.asset);
                Object.DestroyImmediate(liveB.asset);
            }
        }

        [Test]
        public void InputRebindStore_DetectsBindingConflicts_InSameMapAndNormalizedPaths()
        {
            var input = new TenTidesInput();
            try
            {
                // Binding Jump to Reload's default key (<Keyboard>/r) must detect Reload
                List<BindingConflict> conflicts = InputRebindStore.FindConflicts(
                    input.asset,
                    input.Player.Jump,
                    0,
                    "<keyboard>/R",
                    sameMapOnly: true);

                Assert.AreEqual(1, conflicts.Count);
                Assert.AreEqual("Player", conflicts[0].ActionMapName);
                Assert.AreEqual("Reload", conflicts[0].ActionName);

                // Keeping Jump's own key (<Keyboard>/space) must not report Jump itself
                List<BindingConflict> selfCheck = InputRebindStore.FindConflictsForBinding(input.Player.Jump, 0);
                Assert.AreEqual(0, selfCheck.Count);

                // Unused key reports zero conflicts
                List<BindingConflict> freeKey = InputRebindStore.FindConflicts(
                    input.asset,
                    input.Player.Jump,
                    0,
                    "<Keyboard>/semicolon",
                    sameMapOnly: true);
                Assert.AreEqual(0, freeKey.Count);
            }
            finally
            {
                Object.DestroyImmediate(input.asset);
            }
        }

        [Test]
        public void HudAccessibility_ColorblindToggle_AddsAndRemovesRootUssClass_AndScalesFonts()
        {
            VisualTreeAsset battleUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
            StyleSheet accUss = AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/UI/Settings/HudAccessibility.uss");
            Assert.IsNotNull(battleUxml, "Missing BattleHud.uxml");
            Assert.IsNotNull(accUss, "Missing HudAccessibility.uss");

            var root = new VisualElement { name = "test-doc-root" };
            battleUxml.CloneTree(root);

            var go = new GameObject("TestHudAccessibility");
            try
            {
                var hudView = go.AddComponent<HudView>();
                hudView.BindRoot(root, new HudModel());

                VisualElement hudRoot = root.Q<VisualElement>("hud-root");
                VisualElement matchRoot = root.Q<VisualElement>("match-root");
                Assert.IsNotNull(hudRoot);
                Assert.IsNotNull(matchRoot);

                // Pause menu and Lobby buttons exist
                Assert.IsNotNull(root.Q<Button>("pause-settings"), "BattleHud.uxml missing pause-settings button");

                GameSettingsData data = GameSettingsData.CreateDefault();
                data.colorblindMode = true;
                HudAccessibilityApplier.ApplyToRoot(root, in data, accUss, scaleFonts: false);

                Assert.IsTrue(root.ClassListContains(HudAccessibilityApplier.ColorblindClass));
                Assert.IsTrue(hudRoot.ClassListContains(HudAccessibilityApplier.ColorblindClass));
                Assert.IsTrue(matchRoot.ClassListContains(HudAccessibilityApplier.ColorblindClass));
                Assert.IsTrue(root.styleSheets.Contains(accUss));

                data.colorblindMode = false;
                HudAccessibilityApplier.ApplyToRoot(root, in data, accUss, scaleFonts: false);
                Assert.IsFalse(root.ClassListContains(HudAccessibilityApplier.ColorblindClass));
                Assert.IsFalse(hudRoot.ClassListContains(HudAccessibilityApplier.ColorblindClass));
                Assert.IsFalse(matchRoot.ClassListContains(HudAccessibilityApplier.ColorblindClass));

                // Font scaling on explicit-size TextElement
                var sampleLabel = new Label("Sample") { style = { fontSize = 20f } };
                // Simulate resolved style via UIDocument-less explicit fontSize: resolvedStyle is 0 without panel,
                // so verify with a temporary UIDocument panel or verify when panel is attached.
                PanelSettings basePs = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/Hud/BattleHudPanelSettings.asset");
                PanelSettings tempPs = Object.Instantiate(basePs);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = tempPs;
                doc.visualTreeAsset = battleUxml;
                try
                {
                    Label ticketsVal = doc.rootVisualElement.Q<Label>("tickets-blue-val");
                    Assert.IsNotNull(ticketsVal);

                    // Force layout resolution on the panel
                    var panelProp = typeof(PanelSettings).GetProperty("panel",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    object panel = panelProp?.GetValue(tempPs);
                    panel?.GetType().GetMethod("UpdateForRepaint",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                        ?.Invoke(panel, null);

                    float baseSize = ticketsVal.resolvedStyle.fontSize;
                    Assert.Greater(baseSize, 1f);

                    data.hudFontScale = 1.25f;
                    HudAccessibilityApplier.ApplyToRoot(doc.rootVisualElement, in data, accUss, scaleFonts: true);
                    Assert.AreEqual(baseSize * 1.25f, ticketsVal.style.fontSize.value.value, 0.1f);

                    // Repeated application does not compound
                    data.hudFontScale = 1.10f;
                    HudAccessibilityApplier.ApplyToRoot(doc.rootVisualElement, in data, accUss, scaleFonts: true);
                    Assert.AreEqual(baseSize * 1.10f, ticketsVal.style.fontSize.value.value, 0.1f);

                    data.hudFontScale = 1.0f;
                    HudAccessibilityApplier.ApplyToRoot(doc.rootVisualElement, in data, accUss, scaleFonts: true);
                    Assert.AreEqual(StyleKeyword.Null, ticketsVal.style.fontSize.keyword);
                }
                finally
                {
                    Object.DestroyImmediate(tempPs);
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SettingsMenuController_BindsAllTabs_UpdatesSettings_AndLobbyButtonsExist()
        {
            VisualTreeAsset settingsUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Settings/SettingsMenu.uxml");
            VisualTreeAsset lobbyUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Lobby/Lobby.uxml");
            Assert.IsNotNull(settingsUxml, "Missing Assets/UI/Settings/SettingsMenu.uxml");
            Assert.IsNotNull(lobbyUxml, "Missing Assets/UI/Lobby/Lobby.uxml");

            var lobbyRoot = new VisualElement();
            lobbyUxml.CloneTree(lobbyRoot);
            Assert.IsNotNull(lobbyRoot.Q<Button>("lobby-entry-settings"), "Lobby.uxml missing lobby-entry-settings");
            Assert.IsNotNull(lobbyRoot.Q<Button>("lobby-room-settings"), "Lobby.uxml missing lobby-room-settings");

            PanelSettings basePs = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/Hud/BattleHudPanelSettings.asset");
            PanelSettings tempPs = Object.Instantiate(basePs);
            var go = new GameObject("TestSettingsController");
            var input = new TenTidesInput();
            try
            {
                GameSettings.ResetToDefaults(save: false, applyToEngine: false);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = tempPs;
                doc.visualTreeAsset = settingsUxml;
                VisualElement settingsRoot = doc.rootVisualElement;

                var ctrl = go.AddComponent<SettingsMenuController>();
                ctrl.BindRoot(settingsRoot, input);

                ctrl.Open();
                Assert.IsTrue(ctrl.IsOpen);
                Assert.IsTrue(SettingsMenuBridge.IsOpen);

                ctrl.SelectTab(SettingsTab.Accessibility);
                Assert.AreEqual(SettingsTab.Accessibility, ctrl.ActiveTab);
                Assert.IsTrue(settingsRoot.Q<VisualElement>("page-accessibility").ClassListContains("on"));

                Toggle cbToggle = settingsRoot.Q<Toggle>("acc-colorblind");
                Assert.IsNotNull(cbToggle);
                cbToggle.value = true;
                Assert.IsTrue(GameSettings.Current.colorblindMode);

                Slider sensSlider = settingsRoot.Q<Slider>("ctrl-sensitivity");
                Assert.IsNotNull(sensSlider);
                sensSlider.value = 2.0f;
                Assert.AreEqual(2.0f, GameSettings.Current.sensitivity, Tol);

                VisualElement keysList = settingsRoot.Q<VisualElement>("keys-list");
                Assert.IsNotNull(keysList);
                Assert.Greater(keysList.childCount, 10, "Keybindings tab should populate action rows");

                ctrl.ResetAllDefaults();
                Assert.IsFalse(GameSettings.Current.colorblindMode);
                Assert.AreEqual(GameSettings.DefaultSensitivity, GameSettings.Current.sensitivity, Tol);

                ctrl.Close();
                Assert.IsFalse(ctrl.IsOpen);
                Assert.IsFalse(SettingsMenuBridge.IsOpen);
            }
            finally
            {
                input.UI.Disable();
                Object.DestroyImmediate(input.asset);
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(tempPs);
            }
        }
    }
}
