using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Mix;
using TenTides.CameraSystem;
using TenTides.Input;
using TenTides.Settings;
using TenTides.UI.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Glue
{
    /// <summary>GLUE 3, 5, 7, 8, 9: công tắc ù tai, rung camera xe, băng bó một nơi đọc phím, che khuất số thực, cấu hình duck của mixer.</summary>
    public sealed class GlueMiscTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        // ------------------------------------------------------------------ 3. Ù tai trong tab Âm thanh

        [Test]
        public void SettingsMenu_TinnitusToggle_WritesTheMixPref_AndResetRestoresIt()
        {
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Settings/SettingsMenu.uxml");
            Assert.IsNotNull(uxml);
            PanelSettings basePs = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/Hud/BattleHudPanelSettings.asset");
            PanelSettings tempPs = Object.Instantiate(basePs);
            var go = new GameObject("GlueSettings");
            var input = new TenTidesInput();
            bool hadKey = PlayerPrefs.HasKey(AudioMixPrefs.TinnitusKey);
            int savedValue = PlayerPrefs.GetInt(AudioMixPrefs.TinnitusKey, 1);
            GameSettingsData savedSettings = GameSettings.Current;
            try
            {
                AudioMixPrefs.OverrideForTesting(true);
                GameSettings.ResetToDefaults(save: false, applyToEngine: false);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = tempPs;
                doc.visualTreeAsset = uxml;
                VisualElement root = doc.rootVisualElement;
                var ctrl = go.AddComponent<SettingsMenuController>();
                ctrl.BindRoot(root, input);
                ctrl.Open();
                ctrl.SelectTab(SettingsTab.Audio);

                Toggle toggle = root.Q<Toggle>("aud-tinnitus");
                Label state = root.Q<Label>("aud-tinnitus-val");
                Assert.IsNotNull(toggle, "thiếu công tắc aud-tinnitus");
                Assert.IsNotNull(state);
                Assert.IsTrue(toggle.value, "mặc định bật");

                toggle.value = false;
                Assert.IsFalse(AudioMixPrefs.Tinnitus);
                Assert.AreEqual("Tắt", state.text);
                toggle.value = true;
                Assert.IsTrue(AudioMixPrefs.Tinnitus);
                Assert.AreEqual("Bật", state.text);

                toggle.value = false;
                ctrl.ResetCurrentTab();
                Assert.IsTrue(AudioMixPrefs.Tinnitus, "Mặc định tab này đưa ù tai về bật");
                Assert.IsTrue(toggle.value);

                toggle.value = false;
                ctrl.ResetAllDefaults();
                Assert.IsTrue(AudioMixPrefs.Tinnitus, "Mặc định tất cả đưa ù tai về bật");
            }
            finally
            {
                input.UI.Disable();
                Object.DestroyImmediate(input.asset);
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(tempPs);
                GameSettings.Set(savedSettings, save: false, applyToEngine: false);
                if (hadKey) PlayerPrefs.SetInt(AudioMixPrefs.TinnitusKey, savedValue);
                else PlayerPrefs.DeleteKey(AudioMixPrefs.TinnitusKey);
                AudioMixPrefs.OverrideForTesting(null);
                SettingsMenuBridge.IsOpen = false;
            }
        }

        [Test]
        public void ProjectSettings_MicrophoneUsageDescription_IsFilledInBothLanguages()
        {
            string text = PlayerSettings.macOS.microphoneUsageDescription;
            Assert.IsFalse(string.IsNullOrWhiteSpace(text), "macOS cần NSMicrophoneUsageDescription");
            StringAssert.Contains("micro", text);
            StringAssert.Contains("microphone", text);
        }

        // ------------------------------------------------------------------ 5. Rung camera khi xe va chạm

        [Test]
        public void VehicleImpactShake_HasItsOwnCurve()
        {
            GameSettingsData on = GameSettingsData.CreateDefault();
            on.screenShakeDisabled = false;
            GameSettingsData off = on;
            off.screenShakeDisabled = true;

            Assert.AreEqual(0f, VehicleImpactShake.Strength(2.0, in on));
            Assert.AreEqual(0f, VehicleImpactShake.Strength(VehicleImpactShake.MinSpeed, in on));
            Assert.AreEqual(0f, VehicleImpactShake.Strength(double.NaN, in on));
            Assert.AreEqual(0f, VehicleImpactShake.Strength(30.0, in off), "tắt rung màn hình");

            float prev = 0f;
            for (double v = 3.5; v <= 20.0; v += 0.5)
            {
                float s = VehicleImpactShake.Strength(v, in on);
                Assert.GreaterOrEqual(s, prev, "tăng dần theo tốc độ tại " + v);
                Assert.LessOrEqual(s, VehicleImpactShake.MaxStrength + 1e-5f);
                prev = s;
            }

            Assert.AreEqual(VehicleImpactShake.MaxStrength, VehicleImpactShake.Strength(60.0, in on), 1e-5f, "trần ở tốc độ lớn");
            Assert.Less(VehicleImpactShake.Strength(5.0, in on), CameraImpulseLogic.ComputeHeliImpactStrength(5.0, in on) + 0.2f);
            Assert.Greater(Mathf.Abs(CameraImpulseLogic.ComputeHeliImpactStrength(10.0, in on) - VehicleImpactShake.Strength(10.0, in on)), 1e-3f,
                "đường cong khác đường cong trực thăng");
        }

        [Test]
        public void CameraDirector_EmitVehicleImpact_CountsOnlyAudibleImpacts_AndRespectsShakeSetting()
        {
            GameSettingsData saved = GameSettings.Current;
            var camGo = new GameObject("GlueCam");
            var dirGo = new GameObject("GlueDirector");
            try
            {
                var cam = camGo.AddComponent<UnityEngine.Camera>();
                var director = dirGo.AddComponent<CameraDirector>();
                director.SetReferences(cam, null);
                director.EnsureSetup(activateForRuntime: true);

                GameSettingsData s = GameSettingsData.CreateDefault();
                s.screenShakeDisabled = false;
                GameSettings.Set(s, save: false, applyToEngine: false);

                int before = director.ImpulseCount;
                director.EmitVehicleImpact(Vector3.zero, 1.0);
                Assert.AreEqual(before, director.ImpulseCount, "va chạm nhẹ không rung");
                director.EmitVehicleImpact(Vector3.zero, 12.0);
                Assert.AreEqual(before + 1, director.ImpulseCount);

                s.screenShakeDisabled = true;
                GameSettings.Set(s, save: false, applyToEngine: false);
                director.EmitVehicleImpact(Vector3.zero, 12.0);
                Assert.AreEqual(before + 1, director.ImpulseCount, "tắt rung thì không phát");
            }
            finally
            {
                GameSettings.Set(saved, save: false, applyToEngine: false);
                Object.DestroyImmediate(dirGo);
                Object.DestroyImmediate(camGo);
            }
        }

        // ------------------------------------------------------------------ 7. Băng bó: một nơi đọc phím

        [Test]
        public void WeaponController_BeginHeal_StartsTheHealClock_ForValidCasesOnly()
        {
            var go = new GameObject("GlueWeapon");
            try
            {
                var weapon = go.AddComponent<WeaponController>();
                Assert.IsFalse(weapon.IsHealing);
                Assert.IsFalse(weapon.BeginHeal("bandage", alive: true, inVehicle: false, have: 3, hp: 100), "đầy máu thì không băng");
                Assert.IsFalse(weapon.BeginHeal("bandage", true, false, 0, 40), "hết băng gạc");
                Assert.IsFalse(weapon.BeginHeal("bandage", true, true, 3, 40), "ngồi xe");
                Assert.IsFalse(weapon.IsHealing);
                Assert.IsTrue(weapon.BeginHeal("bandage", true, false, 3, 40));
                Assert.IsTrue(weapon.IsHealing);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HealKeys_AreReadInExactlyOnePlace()
        {
            string scripts = Application.dataPath + "/Scripts";
            var readers = new List<string>();
            foreach (string file in System.IO.Directory.GetFiles(scripts, "*.cs", System.IO.SearchOption.AllDirectories))
            {
                string name = System.IO.Path.GetFileName(file);
                if (name == "TenTidesInput.cs") continue;
                string text = System.IO.File.ReadAllText(file);
                if (text.Contains("Slot8.WasPressedThisFrame") || text.Contains("Slot9.WasPressedThisFrame")) readers.Add(name);
            }

            CollectionAssert.AreEqual(new[] { "BattleShopController.cs" }, readers);
        }

        // ------------------------------------------------------------------ 8. Che khuất theo số thực

        [Test]
        public void AudioMath_Occlusion_IsContinuousAndMatchesTheIntegerVersionOnWholeWalls()
        {
            for (int n = 0; n <= 5; n++)
            {
                Assert.AreEqual(AudioMath.OcclusionGain(n), AudioMath.OcclusionGain((float)n), 1e-6f, "gain " + n);
                Assert.AreEqual(AudioMath.OcclusionCutoffFactor(n), AudioMath.OcclusionCutoffFactor((float)n), 1e-6f, "cutoff " + n);
                Assert.AreEqual(AudioMath.CombinedCutoffHz(15f, 1f, 0f, n), AudioMath.CombinedCutoffHz(15f, 1f, 0f, (float)n), 1e-3f, "combined " + n);
            }

            float g0 = AudioMath.OcclusionGain(0f);
            float gWood = AudioMath.OcclusionGain(0.45f);
            float g1 = AudioMath.OcclusionGain(1f);
            Assert.AreEqual(1f, g0);
            Assert.Less(gWood, g0);
            Assert.Greater(gWood, g1, "gỗ mỏng nhẹ hơn một bức tường đầy");
            Assert.AreEqual(Mathf.Pow(AudioMath.OcclusionGainPerWall, 0.45f), gWood, 1e-5f);

            float prev = 1f;
            for (float loss = 0f; loss <= 4.5f; loss += 0.1f)
            {
                float g = AudioMath.OcclusionGain(loss);
                Assert.LessOrEqual(g, prev + 1e-6f, "gain không tăng khi che nhiều hơn tại " + loss);
                prev = g;
            }

            Assert.AreEqual(AudioMath.OcclusionGain(AudioMath.MaxOcclusionWalls), AudioMath.OcclusionGain(9.5f), 1e-6f, "kẹp ở tối đa");
            Assert.Less(AudioMath.CombinedCutoffHz(15f, 1f, 0f, 0.45f), AudioMath.CombinedCutoffHz(15f, 1f, 0f, 0f));
            Assert.Greater(AudioMath.CombinedCutoffHz(15f, 1f, 0f, 0.45f), AudioMath.CombinedCutoffHz(15f, 1f, 0f, 1f));
            Assert.AreEqual(AudioMath.CombinedCutoffHz(15f, 1f, 0f, 0f), AudioMath.CombinedCutoffHz(15f, 1f, 0f, AudioMath.OcclusionEpsilon * 0.5f), 1e-3f);
        }

        private sealed class LossProbe : IAudioWorldProbe
        {
            public float RightSideLoss;

            public int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos) => sourcePos.x > 0f ? Mathf.RoundToInt(RightSideLoss) : 0;

            public float MeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos) => sourcePos.x > 0f ? RightSideLoss : 0f;

            public AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance) => AcousticEnvironment.Outdoor;
        }

        [Test]
        public void AudioEngine_Loops_UseTheFractionalLossNotTheRoundedWallCount()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            var go = new GameObject("GlueOcclusionEngine");
            try
            {
                double now = 900.0;
                var engine = go.AddComponent<AudioEngine>();
                engine.Clock = () => now;
                engine.InitializeForTesting(library, mixer, new System.Random(3));
                engine.SetListener(new Vector3(0f, 1.5f, 0f), Vector3.forward, Vector3.right, Vector3.up);
                var probe = new LossProbe { RightSideLoss = 0.45f };
                engine.SetWorldProbe(probe);

                SampleLoop open = engine.CreateLoop("eng_tank", Bus.Sfx);
                SampleLoop wood = engine.CreateLoop("eng_tank", Bus.Sfx);
                Assert.IsNotNull(open);
                Assert.IsNotNull(wood);
                open.Set(0.7f, 1f, new Vector3(-5f, 1.5f, 20f), 120f);
                wood.Set(0.7f, 1f, new Vector3(5f, 1.5f, 20f), 120f);

                for (int i = 0; i < 6; i++)
                {
                    now += 0.02;
                    engine.Tick(now, 0.02f);
                }

                Assert.AreEqual(0f, open.OcclusionLoss, 1e-6f);
                Assert.AreEqual(0.45f, wood.OcclusionLoss, 1e-6f, "loop phải nhận độ mất số thực");
                Assert.AreEqual(OcclusionMath.ToWallCount(0.45f), wood.OcclusionWalls);
                float ratio = wood.TargetGain / open.TargetGain;
                Assert.AreEqual(Mathf.Pow(AudioMath.OcclusionGainPerWall, 0.45f), ratio, 0.02f, "gain theo 0,55^0,45 chứ không 0,55^1");
                Assert.Less(wood.TargetCutoff, open.TargetCutoff);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void BudgetedProbe_ReportsTheSampleLossForTheEngine()
        {
            IAudioWorldProbe probe = new BudgetedOcclusionProbe(new PhysicsAudioWorldProbe(), () => 1, () => 1.0);
            // Không có vật cản trong cảnh trống: 0 cả hai đường.
            Assert.AreEqual(0f, probe.MeasureOcclusionLoss(new Vector3(0f, 5000f, 0f), new Vector3(0f, 5000f, 30f)));
            IAudioWorldProbe plain = new PhysicsAudioWorldProbe();
            Assert.AreEqual((float)plain.CountWallBlockers(new Vector3(0f, 5000f, 0f), new Vector3(0f, 5000f, 30f)),
                plain.MeasureOcclusionLoss(new Vector3(0f, 5000f, 0f), new Vector3(0f, 5000f, 30f)), "bản mặc định = số tường");
        }

        // ------------------------------------------------------------------ 9. Duck Volume: Ambience lùi theo Weapons

        [Test]
        public void Mixer_AmbienceIsDuckedByWeapons_WithTheAgreedSettings()
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(mixer);
            AudioMixerGroup ambience = mixer.FindMatchingGroups("Ambience")[0];
            AudioMixerGroup envDuck = mixer.FindMatchingGroups(AudioDefaults.AmbienceDuckGroupName)[0];
            Assert.IsNotNull(ambience);
            Assert.IsNotNull(envDuck);

            // Bus Ambience nằm dưới nhóm EnvDuck (có Duck Volume), Weapons và SFX gửi tín hiệu vào Duck Volume.
            string path = AssetDatabase.GetAssetPath(mixer);
            string yaml = System.IO.File.ReadAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath) ?? ".", path));
            Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(yaml, @"m_Name: EnvDuck[\s\S]{0,400}m_Children:\s*\n\s*- \{fileID: 2021091316120936079\}"),
                "Ambience phải là con của EnvDuck");
            Assert.IsTrue(yaml.Contains("m_EffectName: Duck Volume"));
            int sendsToDuck = System.Text.RegularExpressions.Regex.Matches(yaml, @"m_EffectName: Send[\s\S]{0,260}m_SendTarget: \{fileID: -142324135162318073\}").Count;
            Assert.GreaterOrEqual(sendsToDuck, 2, "Weapons và SFX đều gửi vào Duck Volume");

            // Duck Volume không được phép nằm im: ngưỡng, tỉ lệ, bắt/nhả khớp AudioMixBuilder trong mọi snapshot.
            int snapshots = System.Text.RegularExpressions.Regex.Matches(yaml, @"AudioMixerSnapshotController:").Count;
            Assert.GreaterOrEqual(snapshots, 14);
            Assert.AreEqual(snapshots, System.Text.RegularExpressions.Regex.Matches(yaml, @"b31ea5f4e95ad40fa9c47512f88c61fd: -24\n").Count, "ngưỡng −24 dB ở mọi snapshot");
            Assert.AreEqual(snapshots, System.Text.RegularExpressions.Regex.Matches(yaml, @"32156349f3e1947538b88bfec6ed05bb: 2\.5\n").Count, "tỉ lệ 2,5:1");
            Assert.AreEqual(snapshots, System.Text.RegularExpressions.Regex.Matches(yaml, @"14d8744e4d381431499947ff1549d40a: 1\n").Count, "sidechain mix = 1");
            Assert.AreEqual(snapshots, System.Text.RegularExpressions.Regex.Matches(yaml, @"8e6f375ab00534fe6846be6171635d0e: 0\n").Count, "Weapons gửi 0 dB");
        }
    }
}
