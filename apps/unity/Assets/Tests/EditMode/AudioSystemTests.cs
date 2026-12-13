using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode
{
    public class AudioSystemTests
    {
        private const string SampleIndexAssetPath = "Assets/Audio/sample_index.json";
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        private const float Tol = 1e-3f;

        [Test]
        public void DistanceGain_And_LowpassCutoff_MatchFormulas()
        {
            // Distance formula: hypot(dx, dz, (dy * 0.5))
            float dist = AudioMath.Distance(new Vector3(3f, 8f, 4f), Vector3.zero);
            float expectedDist = Mathf.Sqrt(9f + 16f + 16f); // sqrt(3^2 + 4^2 + (8*0.5)^2) = sqrt(41)
            Assert.AreEqual(expectedDist, dist, 1e-5f);

            // Attenuation: pow(1 - d / hearing, 1.7)
            float hearing = 70f;
            Assert.AreEqual(1f, AudioMath.DistanceGain(0f, hearing), 1e-5f);
            Assert.AreEqual(Mathf.Pow(1f - 35f / 70f, 1.7f), AudioMath.DistanceGain(35f, hearing), 1e-5f);
            Assert.AreEqual(Mathf.Pow(1f - 50f / 70f, 1.7f), AudioMath.DistanceGain(50f, hearing), 1e-5f);
            Assert.AreEqual(0f, AudioMath.DistanceGain(70f, hearing), 1e-5f);
            Assert.AreEqual(0f, AudioMath.DistanceGain(120f, hearing), 1e-5f);

            // Lowpass cutoff: max(500, 17000 * exp(-d / 60))
            Assert.AreEqual(17000f, AudioMath.LowpassCutoff(0f), 1e-2f);
            Assert.AreEqual(17000f * Mathf.Exp(-30f / 60f), AudioMath.LowpassCutoff(30f), 1e-2f);
            Assert.AreEqual(17000f * Mathf.Exp(-60f / 60f), AudioMath.LowpassCutoff(60f), 1e-2f);
            Assert.AreEqual(17000f * Mathf.Exp(-150f / 60f), AudioMath.LowpassCutoff(150f), 1e-2f);
            Assert.AreEqual(500f, AudioMath.LowpassCutoff(300f), 1e-2f);

            // Stereo pan
            Assert.AreEqual(0f, AudioMath.StereoPan(new Vector3(0.3f, 0f, 0f), Vector3.zero, Vector3.right), 1e-5f);
            Assert.AreEqual(0.85f, AudioMath.StereoPan(new Vector3(10f, 0f, 0f), Vector3.zero, Vector3.right), 1e-5f);
            Assert.AreEqual(-0.85f, AudioMath.StereoPan(new Vector3(-10f, 0f, 0f), Vector3.zero, Vector3.right), 1e-5f);
        }

        [Test]
        public void SampleIndex_AllFilesHaveAudioClip_AndExpectedImportSettings()
        {
            string fullIndexPath = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", SampleIndexAssetPath);
            Assert.IsTrue(File.Exists(fullIndexPath), $"Missing {SampleIndexAssetPath}");
            string json = File.ReadAllText(fullIndexPath);

            Dictionary<string, List<SampleIndexEntry>> rawIndex = SampleBank.ParseIndex(json);
            Assert.IsNotNull(rawIndex);
            Assert.Greater(rawIndex.Count, 0);

            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            Assert.IsNotNull(library, "SampleLibrary.asset must exist in Assets/Audio/Resources/");
            Assert.IsNotNull(library.sampleIndexJson, "SampleLibrary.sampleIndexJson is null");
            Assert.IsNotNull(library.mixer, "SampleLibrary.mixer is null");

            var bank = new SampleBank(new System.Random(42));
            Assert.IsTrue(bank.LoadFromLibrary(library));
            Assert.AreEqual(rawIndex.Count, bank.GroupCount);

            var checkedFiles = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, List<SampleIndexEntry>> kv in rawIndex)
            {
                string group = kv.Key;
                IReadOnlyList<SampleVariant> bankEntries = bank.GetGroupEntries(group);
                Assert.AreEqual(kv.Value.Count, bankEntries.Count, $"Group '{group}' entry count mismatch");

                for (int i = 0; i < kv.Value.Count; i++)
                {
                    SampleIndexEntry expected = kv.Value[i];
                    SampleVariant actual = bankEntries[i];
                    Assert.AreEqual(expected.file, actual.File);
                    Assert.AreEqual(expected.id, actual.Id);
                    Assert.IsNotNull(actual.Clip, $"Missing AudioClip in SampleLibrary for {group}/{expected.file}");

                    if (!checkedFiles.Add(expected.file))
                    {
                        continue;
                    }

                    string assetPath = $"Assets/Audio/Sfx/{expected.file}";
                    var importer = AssetImporter.GetAtPath(assetPath) as AudioImporter;
                    Assert.IsNotNull(importer, $"Missing AudioImporter for {assetPath}");

                    if (expected.file.StartsWith("ir_", StringComparison.OrdinalIgnoreCase))
                    {
                        Assert.IsFalse(importer.forceToMono, $"IR {expected.file} must keep stereo");
                        Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, importer.defaultSampleSettings.loadType, expected.file);
                    }
                    else if (expected.file.StartsWith("amb_", StringComparison.OrdinalIgnoreCase))
                    {
                        Assert.IsTrue(importer.forceToMono, $"Ambience {expected.file} must force mono");
                        Assert.AreEqual(AudioClipLoadType.Streaming, importer.defaultSampleSettings.loadType, expected.file);
                    }
                    else if (expected.file.StartsWith("eng_", StringComparison.OrdinalIgnoreCase))
                    {
                        Assert.IsTrue(importer.forceToMono, $"Engine {expected.file} must force mono");
                        Assert.AreEqual(AudioClipLoadType.CompressedInMemory, importer.defaultSampleSettings.loadType, expected.file);
                    }
                    else
                    {
                        Assert.IsTrue(importer.forceToMono, $"Short SFX {expected.file} must force mono");
                        Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, importer.defaultSampleSettings.loadType, expected.file);
                    }
                }
            }
        }

        [Test]
        public void SampleBank_AvoidsImmediateRepeats_AndFiltersById()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            Assert.IsNotNull(library);

            var bank = new SampleBank(new System.Random(12345));
            Assert.IsTrue(bank.LoadFromLibrary(library));

            // gun_762 has 4 variants: never pick the exact same clip twice in a row
            AudioClip prev = null;
            for (int i = 0; i < 20; i++)
            {
                AudioClip picked = bank.Pick("gun_762");
                Assert.IsNotNull(picked);
                if (prev != null)
                {
                    Assert.AreNotSame(prev, picked, $"Repeated same clip at iteration {i}");
                }

                prev = picked;
            }

            // Filter by Freesound id
            var filteredIds = new[] { 812210 };
            for (int i = 0; i < 5; i++)
            {
                AudioClip picked = bank.Pick("gun_762", filteredIds);
                Assert.IsNotNull(picked);
                StringAssert.Contains("812210", picked.name);
            }

            Assert.IsNull(bank.Pick("gun_762", new[] { 99999999 }));
            Assert.IsNull(bank.Pick("nonexistent_group"));
        }

        [Test]
        public void Mixer_HasBusHierarchy_AndExposedVolumeParameters()
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(mixer, $"Missing {MixerAssetPath}");

            foreach (Bus bus in Enum.GetValues(typeof(Bus)))
            {
                string groupName = AudioDefaults.GetMixerGroupName(bus);
                AudioMixerGroup[] groups = mixer.FindMatchingGroups(groupName);
                Assert.GreaterOrEqual(groups.Length, 1, $"Missing AudioMixerGroup '{groupName}'");
            }

            string[] expectedParams =
            {
                AudioDefaults.MasterVolumeParam,
                AudioDefaults.SfxVolumeParam,
                AudioDefaults.AmbienceVolumeParam,
                AudioDefaults.MusicVolumeParam,
                AudioDefaults.UiVolumeParam,
            };
            foreach (string param in expectedParams)
            {
                Assert.IsTrue(mixer.GetFloat(param, out _), $"Missing exposed mixer parameter '{param}'");
            }
        }

        [Test]
        public void AudioEngine_Pool_DistanceFilter_Pitch_And_SampleLoop_Work()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            Assert.IsNotNull(mixer);

            var go = new GameObject("TestAudioEngine");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double fakeNow = 10.0;
                engine.Clock = () => fakeNow;
                engine.InitializeForTesting(library, mixer, new System.Random(7));
                engine.SetListener(Vector3.zero, Vector3.right);

                // AUD-FIX: pool 48 nguồn, trần VoiceLimiter 40 (8 nguồn dự phòng để nạn nhân bị cướp mờ dần).
                Assert.AreEqual(AudioEngine.OneShotVoices, engine.PoolSize);
                Assert.AreEqual(AudioEngine.VoiceCap, engine.Voices.Cap);

                // Verify default volume math (AudioMixer.SetFloat only updates DSP graph in PlayMode)
                Assert.AreEqual(AudioMath.LinearToDb(AudioDefaults.BaseSfx * AudioDefaults.DefaultSfxVolume), engine.GetBusDb(Bus.Sfx), 0.05f);
                Assert.AreEqual(AudioMath.LinearToDb(AudioDefaults.BaseMaster * AudioDefaults.DefaultMasterVolume), engine.GetMasterDb(), 0.05f);

                engine.SetBusVolume(Bus.Ambience, 0.5f);
                Assert.AreEqual(AudioMath.LinearToDb(AudioDefaults.BaseAmbience * 0.5f), engine.GetBusDb(Bus.Ambience), 0.05f);

                engine.SetMusicEnabled(false);
                Assert.AreEqual(-80f, engine.GetBusDb(Bus.Music), 0.05f);
                engine.SetMusicEnabled(true);

                if (Application.isPlaying)
                {
                    Assert.IsTrue(mixer.GetFloat(AudioDefaults.AmbienceVolumeParam, out float ambDb));
                    Assert.AreEqual(engine.GetBusDb(Bus.Ambience), ambDb, 0.05f);
                }

                // Play sample at 35m right of listener (hearing = 70m)
                bool played = engine.PlaySample("gun_762", new Vector3(35f, 0f, 0f), volume: 1f, bus: Bus.Sfx, hearing: 70f);
                Assert.IsTrue(played);
                Assert.AreEqual(1, engine.Voices.Count);

                AudioSource activeSrc = null;
                AudioLowPassFilter activeLp = null;
                IReadOnlyList<AudioSource> sources = engine.GetPoolSources();
                for (int i = 0; i < sources.Count; i++)
                {
                    if (sources[i].clip != null)
                    {
                        activeSrc = sources[i];
                        activeLp = sources[i].GetComponent<AudioLowPassFilter>();
                        break;
                    }
                }

                Assert.IsNotNull(activeSrc);
                Assert.IsNotNull(activeLp);
                Assert.GreaterOrEqual(activeSrc.pitch, AudioMath.MinPitchRandom - 1e-4f);
                Assert.LessOrEqual(activeSrc.pitch, AudioMath.MaxPitchRandom + 1e-4f);
                Assert.AreEqual(AudioMath.DistanceGain(35f, 70f), activeSrc.volume, Tol);
                Assert.AreEqual(AudioMath.LowpassCutoff(35f), activeLp.cutoffFrequency, 1f);
                Assert.AreEqual(0.85f, activeSrc.panStereo, Tol);

                // Unknown group returns false
                Assert.IsFalse(engine.PlaySample("no_such_group"));

                // Fill remaining Cap - 1 slots with distant prio 3, then steal with 4 prio 0 shots
                for (int i = 0; i < engine.Voices.Cap - 1; i++)
                {
                    // AUD-P0-FIX: mẫu đệm không thuộc nhóm súng (gun_* nay vào nhóm HeavyBody có trần 4 voice, không còn lấp đầy limiter).
                    Assert.IsTrue(engine.PlaySample("wrench", Vector3.zero, volume: 0.5f, priority: VoicePriority.Distant));
                }

                Assert.AreEqual(engine.Voices.Cap, engine.Voices.Count);

                for (int i = 0; i < 4; i++)
                {
                    Assert.IsTrue(engine.PlaySample("wrench", null, volume: 0.8f, priority: VoicePriority.Self)); // AUD-P0-FIX: gun_9mm nay có trần HeavyBody 4 voice
                }

                Assert.AreEqual(engine.Voices.Cap, engine.Voices.Count);
                Assert.AreEqual(4, engine.Voices.Stolen);

                // SampleLoop test
                SampleLoop loop = engine.CreateLoop("eng_tank", Bus.Sfx);
                Assert.IsNotNull(loop);
                Assert.AreEqual(1, engine.ActiveLoopCount);

                loop.Set(0.8f, 1.5f, new Vector3(30f, 0f, 0f), 120f);
                loop.Snap();
                Assert.AreEqual(0.8f * AudioMath.DistanceGain(30f, 120f), loop.Source.volume, Tol);
                Assert.AreEqual(1.5f, loop.Source.pitch, Tol);
                Assert.AreEqual(AudioMath.LowpassCutoff(30f), loop.LowPass.cutoffFrequency, 1f);
                Assert.AreEqual(0.85f, loop.Source.panStereo, Tol);

                // Rate clamping [0.25, 4] and null position reset
                loop.Set(0.5f, 10f, null);
                loop.Snap();
                Assert.AreEqual(4f, loop.Source.pitch, Tol);
                Assert.AreEqual(AudioMath.UnfilteredCutoffHz, loop.LowPass.cutoffFrequency, 1f);
                Assert.AreEqual(0f, loop.Source.panStereo, Tol);

                loop.Stop();
                engine.Tick(fakeNow + 1.0, 1.0f);
                Assert.IsTrue(loop.IsDisposed);
                Assert.AreEqual(0, engine.ActiveLoopCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AudioEngine_ReadsDefaultGameSettingsOnInit()
        {
            var go = new GameObject("TestAudioEngineSettings");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                engine.EnsureInitialized();

                Assert.AreEqual(AudioDefaults.DefaultMasterVolume, engine.GetMasterVolume(), 1e-4f);
                Assert.AreEqual(AudioDefaults.DefaultSfxVolume, engine.GetBusVolume(Bus.Sfx), 1e-4f);
                Assert.AreEqual(AudioDefaults.DefaultAmbienceVolume, engine.GetBusVolume(Bus.Ambience), 1e-4f);
                Assert.AreEqual(AudioDefaults.DefaultMusicVolume, engine.GetBusVolume(Bus.Music), 1e-4f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
