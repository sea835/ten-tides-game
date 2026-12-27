using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio
{
    public class Audio3DTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        private sealed class CountingProbe : IAudioWorldProbe
        {
            public int WallChecksThisProbe;
            public int EnvChecksThisProbe;
            public readonly Dictionary<Vector3, int> CheckedPositions = new Dictionary<Vector3, int>();
            public int FixedWalls = 1;
            public AcousticEnvironment FixedEnv = AcousticEnvironment.Outdoor;

            public int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos)
            {
                WallChecksThisProbe++;
                CheckedPositions.TryGetValue(sourcePos, out int prev);
                CheckedPositions[sourcePos] = prev + 1;
                return FixedWalls;
            }

            public AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance)
            {
                EnvChecksThisProbe++;
                return FixedEnv;
            }
        }

        [Test]
        public void DirectionalMath_BehindAndBelow_AttenuatesCutoffAndGain_AndItdIsAntisymmetric()
        {
            Vector3 listener = Vector3.zero;
            Vector3 fwd = Vector3.forward;
            Vector3 right = Vector3.right;
            Vector3 up = Vector3.up;

            // Front (0, 0, 20)
            AudioMath.ComputeDirectionalDots(new Vector3(0f, 0f, 20f), listener, fwd, right, up, out float fFront, out float rFront, out float uFront);
            Assert.AreEqual(1f, fFront, 1e-4f);
            Assert.AreEqual(0f, rFront, 1e-4f);
            Assert.AreEqual(0f, uFront, 1e-4f);
            Assert.AreEqual(1f, AudioMath.DirectionalCutoffFactor(fFront, uFront), 1e-4f);
            Assert.AreEqual(1f, AudioMath.DirectionalGainFactor(fFront, uFront), 1e-4f);
            Assert.AreEqual(0f, AudioMath.ComputeItdSeconds(rFront), 1e-6f);

            // Side right (35, 0, 0) - matches legacy neutral test point
            AudioMath.ComputeDirectionalDots(new Vector3(35f, 0f, 0f), listener, fwd, right, up, out float fSide, out float rSide, out float uSide);
            Assert.AreEqual(0f, fSide, 1e-4f);
            Assert.AreEqual(1f, rSide, 1e-4f);
            Assert.AreEqual(0f, uSide, 1e-4f);
            Assert.AreEqual(1f, AudioMath.DirectionalCutoffFactor(fSide, uSide), 1e-4f);
            Assert.AreEqual(1f, AudioMath.DirectionalGainFactor(fSide, uSide), 1e-4f);

            float itdRight = AudioMath.ComputeItdSeconds(rSide);
            float itdLeft = AudioMath.ComputeItdSeconds(-rSide);
            Assert.Greater(itdRight, 0.0005f);
            Assert.Less(itdRight, 0.0008f);
            Assert.AreEqual(-itdRight, itdLeft, 1e-6f);

            // Behind (0, 0, -20)
            AudioMath.ComputeDirectionalDots(new Vector3(0f, 0f, -20f), listener, fwd, right, up, out float fBack, out float rBack, out float uBack);
            Assert.AreEqual(-1f, fBack, 1e-4f);
            Assert.Less(AudioMath.DirectionalCutoffFactor(fBack, uBack), 0.55f);
            Assert.Less(AudioMath.DirectionalGainFactor(fBack, uBack), 0.90f);

            // Below (0, -20, 0)
            AudioMath.ComputeDirectionalDots(new Vector3(0f, -20f, 0f), listener, fwd, right, up, out float fDown, out float rDown, out float uDown);
            Assert.AreEqual(-1f, uDown, 1e-4f);
            Assert.Less(AudioMath.DirectionalCutoffFactor(fDown, uDown), 0.80f);
            Assert.Less(AudioMath.DirectionalGainFactor(fDown, uDown), 0.95f);

            // Above (0, 20, 0)
            AudioMath.ComputeDirectionalDots(new Vector3(0f, 20f, 0f), listener, fwd, right, up, out float fUp, out float _, out float uUp);
            Assert.AreEqual(1f, uUp, 1e-4f);
            Assert.AreEqual(1f, AudioMath.DirectionalCutoffFactor(fUp, uUp), 1e-4f);
            Assert.Greater(AudioMath.DirectionalResonanceQ(uUp), 1.2f);
        }

        [Test]
        public void OcclusionMath_MoreWalls_ProgressivelyDarkensAndAttenuates()
        {
            float g0 = AudioMath.OcclusionGain(0);
            float g1 = AudioMath.OcclusionGain(1);
            float g2 = AudioMath.OcclusionGain(2);
            float g3 = AudioMath.OcclusionGain(3);

            Assert.AreEqual(1f, g0, 1e-5f);
            Assert.Greater(g0, g1);
            Assert.Greater(g1, g2);
            Assert.Greater(g2, g3);

            float c0 = AudioMath.CombinedCutoffHz(15f, 1f, 0f, 0);
            float c1 = AudioMath.CombinedCutoffHz(15f, 1f, 0f, 1);
            float c2 = AudioMath.CombinedCutoffHz(15f, 1f, 0f, 2);
            float c3 = AudioMath.CombinedCutoffHz(15f, 1f, 0f, 3);

            Assert.Greater(c0, c1);
            Assert.Greater(c1, c2);
            Assert.GreaterOrEqual(c2, c3);
            Assert.Less(c1, 4500f);
        }

        [Test]
        public void SpeedOfSoundDelay_And_GunshotAttenuation_MatchPhysics()
        {
            Assert.AreEqual(0f, AudioMath.SpeedOfSoundDelay(0f), 1e-5f);
            Assert.AreEqual(0.5f, AudioMath.SpeedOfSoundDelay(171.5f), 1e-3f);
            Assert.AreEqual(1.0f, AudioMath.SpeedOfSoundDelay(343f), 1e-3f);
            Assert.AreEqual(AudioMath.MaxSoundDelaySeconds, AudioMath.SpeedOfSoundDelay(900f), 1e-5f);

            float gNear = AudioMath.GunshotDistanceGain(10f, 400f);
            float gMid = AudioMath.GunshotDistanceGain(150f, 400f);
            float gFar = AudioMath.GunshotDistanceGain(350f, 400f);
            float gOut = AudioMath.GunshotDistanceGain(400f, 400f);
            Assert.Greater(gNear, gMid);
            Assert.Greater(gMid, gFar);
            Assert.Greater(gFar, 0f);
            Assert.AreEqual(0f, gOut, 1e-5f);
        }

        [Test]
        public void EnvironmentClassification_And_SnapshotSelection_FollowRules()
        {
            Assert.AreEqual(AcousticEnvironment.Outdoor, AudioMath.ClassifyListenerEnvironment(false, float.PositiveInfinity, 2, false, 6f));
            Assert.AreEqual(AcousticEnvironment.Indoor, AudioMath.ClassifyListenerEnvironment(true, 8f, 4, true, 6f));
            Assert.AreEqual(AcousticEnvironment.Indoor, AudioMath.ClassifyListenerEnvironment(true, 4f, 1, false, 4f));
            Assert.AreEqual(AcousticEnvironment.Tunnel, AudioMath.ClassifyListenerEnvironment(true, 3.2f, 2, true, 4f));
            Assert.AreEqual(AcousticEnvironment.Tunnel, AudioMath.ClassifyListenerEnvironment(true, 4.0f, 3, true, 4.2f));

            // Priority: Underwater > Stunned > (Env + ADS)
            Assert.AreEqual(AudioSnapshotKind.Underwater, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Tunnel, true, true, true));
            Assert.AreEqual(AudioSnapshotKind.Stunned, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Indoor, true, true, false));
            Assert.AreEqual(AudioSnapshotKind.TunnelAds, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Tunnel, true, false, false));
            Assert.AreEqual(AudioSnapshotKind.IndoorAds, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Indoor, true, false, false));
            Assert.AreEqual(AudioSnapshotKind.OutdoorAds, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Outdoor, true, false, false));
            Assert.AreEqual(AudioSnapshotKind.Tunnel, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Tunnel, false, false, false));
            Assert.AreEqual(AudioSnapshotKind.Indoor, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Indoor, false, false, false));
            Assert.AreEqual(AudioSnapshotKind.Outdoor, AudioMath.SelectMixerSnapshot(AcousticEnvironment.Outdoor, false, false, false));
        }

        [Test]
        public void PhysicsProbe_DetectsWalls_And_ListenerEnvironments()
        {
            int worldLayer = LayerMask.NameToLayer("World");
            Assert.GreaterOrEqual(worldLayer, 0, "Project must define 'World' layer");

            var created = new List<GameObject>();
            try
            {
                // Place 2 walls between (0, 1.5, 0) and (0, 1.5, 20)
                created.Add(CreateWorldBox("Wall1", new Vector3(0f, 1.5f, 6f), new Vector3(10f, 6f, 0.5f), worldLayer));
                created.Add(CreateWorldBox("Wall2", new Vector3(0f, 1.5f, 12f), new Vector3(10f, 6f, 0.5f), worldLayer));
                Physics.SyncTransforms();

                var probe = new PhysicsAudioWorldProbe();
                Assert.AreEqual(0, probe.CountWallBlockers(new Vector3(0f, 1.5f, 0f), new Vector3(0f, 1.5f, 4f)));
                Assert.AreEqual(1, probe.CountWallBlockers(new Vector3(0f, 1.5f, 0f), new Vector3(0f, 1.5f, 9f)));
                Assert.AreEqual(2, probe.CountWallBlockers(new Vector3(0f, 1.5f, 0f), new Vector3(0f, 1.5f, 20f)));

                // Outdoor probe at (100, 1.5, 100)
                Assert.AreEqual(AcousticEnvironment.Outdoor, probe.ProbeEnvironment(new Vector3(100f, 1.5f, 100f), 14f, 12f));

                // Indoor probe: high roof (y = 9.5 -> 8m above listener at y=1.5)
                created.Add(CreateWorldBox("IndoorRoof", new Vector3(200f, 9.5f, 200f), new Vector3(16f, 0.5f, 16f), worldLayer));
                Physics.SyncTransforms();
                Assert.AreEqual(AcousticEnvironment.Indoor, probe.ProbeEnvironment(new Vector3(200f, 1.5f, 200f), 14f, 12f));

                // Tunnel probe: low roof (y = 4.5 -> 3m above) + narrow opposite walls (+/- 2.5m)
                created.Add(CreateWorldBox("TunnelRoof", new Vector3(300f, 4.5f, 300f), new Vector3(8f, 0.5f, 30f), worldLayer));
                created.Add(CreateWorldBox("TunnelLeft", new Vector3(297.5f, 2.0f, 300f), new Vector3(0.5f, 5f, 30f), worldLayer));
                created.Add(CreateWorldBox("TunnelRight", new Vector3(302.5f, 2.0f, 300f), new Vector3(0.5f, 5f, 30f), worldLayer));
                Physics.SyncTransforms();
                Assert.AreEqual(AcousticEnvironment.Tunnel, probe.ProbeEnvironment(new Vector3(300f, 1.5f, 300f), 14f, 12f));
            }
            finally
            {
                for (int i = 0; i < created.Count; i++)
                {
                    if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
                }
                Physics.SyncTransforms();
            }
        }

        [Test]
        public void RaycastBudget_NeverExceedsCap_And_RotatesAcross40Sources()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            Assert.IsNotNull(mixer);

            var go = new GameObject("TestBudgetEngine");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double fakeNow = 10.0;
                engine.Clock = () => fakeNow;
                engine.InitializeForTesting(library, mixer, new System.Random(11));
                engine.MaxRaycastsPerFrame = 16;

                var probe = new CountingProbe { FixedWalls = 1, FixedEnv = AcousticEnvironment.Outdoor };
                engine.SetWorldProbe(probe);
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);

                // Spawn 28 one-shots + 12 loops = 40 distinct positional sources
                for (int i = 0; i < 28; i++)
                {
                    Vector3 pos = new Vector3(10f + i * 0.5f, 0f, 15f);
                    // Không dùng gun_*: nhóm đó có trần 4 voice nên không bao giờ đủ 28 nguồn thật sự đang phát.
                    Assert.IsTrue(engine.PlaySample("wrench", pos, 0.8f, Bus.Weapons, hearing: 120f));
                }

                for (int i = 0; i < 12; i++)
                {
                    SampleLoop loop = engine.CreateLoop("eng_tank", Bus.Sfx);
                    Assert.IsNotNull(loop);
                    loop.Set(0.7f, 1f, new Vector3(-10f - i * 0.5f, 0f, 15f), 120f);
                }

                probe.CheckedPositions.Clear();
                // Run 5 ticks: each tick must stay <= 16 raycasts, and after 5 ticks all 40 positions should be visited
                for (int f = 0; f < 5; f++)
                {
                    probe.WallChecksThisProbe = 0;
                    probe.EnvChecksThisProbe = 0;
                    fakeNow += 0.02;
                    engine.Tick(fakeNow, 0.02f);

                    Assert.LessOrEqual(engine.LastTickRaycastCount, 16, $"Tick {f} exceeded raycast cap");
                    Assert.LessOrEqual(probe.WallChecksThisProbe + probe.EnvChecksThisProbe * 5, 16, $"Probe exceeded cap on tick {f}");
                }

                Assert.AreEqual(40, probe.CheckedPositions.Count, "Round-robin should visit all 40 active sources");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void DistantGunshot_And_ExplosionEchoTail_And_SnapshotTransitions_Work()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);

            var go = new GameObject("TestCombatEngine");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double fakeNow = 50.0;
                engine.Clock = () => fakeNow;
                engine.InitializeForTesting(library, mixer, new System.Random(21));
                engine.SetWorldProbe(null);
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);

                // Distant gunshot at 200 m (> 150 m) -> uses gun_distant + echo tail, delayed ~200/343s
                bool fired = engine.PlayGunshot("akm", new Vector3(0f, 0f, 200f), isLocal: false, suppressed: false, weaponClass: "ar");
                Assert.IsTrue(fired);
                Assert.GreaterOrEqual(engine.Voices.Count, 2, "Expected distant shot + echo tail");

                IReadOnlyList<AudioSource> pool = engine.GetPoolSources();
                bool foundDistant = false;
                for (int i = 0; i < pool.Count; i++)
                {
                    if (pool[i].clip != null && pool[i].clip.name.StartsWith("gun_distant", StringComparison.OrdinalIgnoreCase))
                    {
                        foundDistant = true;
                        Assert.AreEqual(1f, pool[i].spatialBlend, 1e-4f);
                        Assert.AreEqual("Weapons", pool[i].outputAudioMixerGroup.name);
                        break;
                    }
                }
                Assert.IsTrue(foundDistant, "Gunshot > 150 m should select gun_distant sample");

                // Explosion at 100 m -> main blast + echo tail
                int beforeVoices = engine.Voices.Count;
                bool boom = engine.PlayExplosion(new Vector3(100f, 0f, 0f), "frag");
                Assert.IsTrue(boom);
                Assert.GreaterOrEqual(engine.Voices.Count - beforeVoices, 2, "Explosion should spawn blast + echo tail");

                // Mixer snapshot transitions
                engine.SetEnvironmentOverride(AcousticEnvironment.Indoor);
                Assert.AreEqual(AudioSnapshotKind.Indoor, engine.CurrentSnapshot);

                engine.SetAiming(true);
                Assert.AreEqual(AudioSnapshotKind.IndoorAds, engine.CurrentSnapshot);

                engine.TriggerStun(2.0f, 1.0f);
                Assert.AreEqual(AudioSnapshotKind.Stunned, engine.CurrentSnapshot);
                Assert.IsTrue(engine.IsStunned);

                engine.SetUnderwater(true);
                Assert.AreEqual(AudioSnapshotKind.Underwater, engine.CurrentSnapshot);

                engine.SetUnderwater(false);
                Assert.AreEqual(AudioSnapshotKind.Stunned, engine.CurrentSnapshot);

                fakeNow += 3.0;
                engine.Tick(fakeNow, 0.05f);
                Assert.IsFalse(engine.IsStunned);
                Assert.AreEqual(AudioSnapshotKind.IndoorAds, engine.CurrentSnapshot);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Pool_ZeroInstantiate_And_40SourcesWithinCpuBudget()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);

            var go = new GameObject("TestPerfEngine");
            var walls = new List<GameObject>();
            try
            {
                int worldLayer = LayerMask.NameToLayer("World");
                walls.Add(CreateWorldBox("PerfWall", new Vector3(0f, 1.5f, 10f), new Vector3(40f, 8f, 0.5f), worldLayer));
                Physics.SyncTransforms();

                var engine = go.AddComponent<AudioEngine>();
                double fakeNow = 100.0;
                engine.Clock = () => fakeNow;
                engine.InitializeForTesting(library, mixer, new System.Random(99));
                engine.SetWorldProbe(new PhysicsAudioWorldProbe());
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);

                int initialChildren = go.transform.childCount;
                // AUD-P0-FIX: +1 nút con SelfGunChannel (14 nguồn cố định của súng mình nằm dưới nút này, không phải con trực tiếp của engine).
                Assert.AreEqual(AudioEngine.OneShotVoices + AudioEngine.DefaultLoopPoolSize + 1 + 1, initialChildren);
                Assert.AreEqual(initialChildren - 1, engine.TotalPooledAudioSources); // AUD-P0-FIX: trừ nút SelfGunChannel

                // Activate 32 one-shots + 8 loops = 40 concurrent positional sources
                for (int i = 0; i < 32; i++)
                {
                    Vector3 pos = new Vector3((i - 16) * 1.5f, (i % 3) - 1f, 20f);
                    Assert.IsTrue(engine.PlaySample("gun_556", pos, 0.8f, Bus.Weapons, hearing: 150f));
                }

                var loops = new List<SampleLoop>(8);
                for (int i = 0; i < 8; i++)
                {
                    SampleLoop loop = engine.CreateLoop("eng_tank", Bus.Sfx);
                    Assert.IsNotNull(loop);
                    loop.Set(0.6f, 1.1f, new Vector3((i - 4) * 4f, 0f, 18f), 120f);
                    loops.Add(loop);
                }

                // Zero Instantiate check
                Assert.AreEqual(initialChildren, go.transform.childCount, "No GameObjects may be instantiated during play/loop creation");

                // Warmup JIT
                for (int w = 0; w < 5; w++)
                {
                    fakeNow += 0.016;
                    engine.Tick(fakeNow, 0.016f);
                }

                // Measure 200 frames of Tick with 40 active sources & real Physics raycasts
                const int frames = 200;
                var sw = Stopwatch.StartNew();
                for (int f = 0; f < frames; f++)
                {
                    fakeNow += 0.016;
                    engine.Tick(fakeNow, 0.016f);
                }
                sw.Stop();

                double avgMs = sw.Elapsed.TotalMilliseconds / frames;
                UnityEngine.Debug.Log($"[Audio3D Perf] 40 active sources avg Tick = {avgMs:F4} ms/frame (budget <= 0.50 ms)");
                Assert.LessOrEqual(avgMs, 0.50, $"Audio Tick exceeded 0.5 ms budget: {avgMs:F4} ms");

                // Zero managed allocations during Tick
                long allocBefore = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                int gcBefore = GC.CollectionCount(0);
                for (int f = 0; f < 20; f++)
                {
                    fakeNow += 0.016;
                    engine.Tick(fakeNow, 0.016f);
                }
                long allocAfter = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                int gcAfter = GC.CollectionCount(0);
                Assert.AreEqual(gcBefore, gcAfter, "AudioEngine.Tick should not trigger GC");
                Assert.LessOrEqual(allocAfter - allocBefore, 4096L, "AudioEngine.Tick should not allocate per frame");

                for (int i = 0; i < loops.Count; i++)
                {
                    loops[i].Stop();
                }
                fakeNow += 1.0;
                engine.Tick(fakeNow, 1.0f);
                Assert.AreEqual(0, engine.ActiveLoopCount);
                Assert.AreEqual(initialChildren, go.transform.childCount);
            }
            finally
            {
                for (int i = 0; i < walls.Count; i++)
                {
                    if (walls[i] != null) UnityEngine.Object.DestroyImmediate(walls[i]);
                }
                Physics.SyncTransforms();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void AudioEngine_RealWallOcclusion_LowersVolumeAndCutoff_And_DistantFallbackWorks()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);

            int worldLayer = LayerMask.NameToLayer("World");
            var created = new List<GameObject>();
            var go = new GameObject("TestOcclusionEngine");
            SampleLibrary noDistantLib = null;
            TextAsset customJson = null;

            try
            {
                created.Add(CreateWorldBox("OccWall", new Vector3(0f, 1.5f, 8f), new Vector3(12f, 6f, 0.5f), worldLayer));
                Physics.SyncTransforms();

                var engine = go.AddComponent<AudioEngine>();
                engine.Clock = () => 10.0;
                engine.InitializeForTesting(library, mixer, new System.Random(55));
                engine.SetWorldProbe(new PhysicsAudioWorldProbe());
                engine.SetListener(new Vector3(0f, 1.5f, 0f), Vector3.forward, Vector3.right, Vector3.up);

                // Unoccluded shot in front at 15 m (x = +15 or z = -? no, z = +15 is behind OccWall; z = +5 is unoccluded)
                Assert.IsTrue(engine.PlaySample("gun_762", new Vector3(0f, 1.5f, 5f), 1f, Bus.Weapons, hearing: 70f));
                // Occluded shot at (0, 1.5, 15) behind OccWall
                Assert.IsTrue(engine.PlaySample("gun_762", new Vector3(0f, 1.5f, 15f), 1f, Bus.Weapons, hearing: 70f));

                AudioSource clearSrc = null;
                AudioSource occSrc = null;
                IReadOnlyList<AudioSource> sources = engine.GetPoolSources();
                for (int i = 0; i < sources.Count; i++)
                {
                    if (sources[i].clip == null) continue;
                    if (Mathf.Abs(sources[i].transform.position.z - 5f) < 0.1f) clearSrc = sources[i];
                    else if (Mathf.Abs(sources[i].transform.position.z - 15f) < 0.1f) occSrc = sources[i];
                }

                Assert.IsNotNull(clearSrc);
                Assert.IsNotNull(occSrc);
                Assert.Less(occSrc.volume, clearSrc.volume);
                Assert.Less(occSrc.GetComponent<AudioLowPassFilter>().cutoffFrequency, 4500f);

                // Distant gunshot fallback when gun_distant sample group is absent
                AudioClip akClip = engine.Bank.Pick("gun_762");
                Assert.IsNotNull(akClip);
                noDistantLib = ScriptableObject.CreateInstance<SampleLibrary>();
                customJson = new TextAsset("{\"gun_762\":[{\"file\":\"ak_test.mp3\",\"id\":812210}]}");
                noDistantLib.sampleIndexJson = customJson;
                noDistantLib.mixer = mixer;
                noDistantLib.clips.Add(new SampleClipEntry { file = "ak_test.mp3", clip = akClip });

                engine.InitializeForTesting(noDistantLib, mixer, new System.Random(56));
                engine.SetWorldProbe(null);
                engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
                Assert.IsTrue(engine.PlayGunshot("akm", new Vector3(0f, 0f, 200f), isLocal: false, suppressed: false, weaponClass: "ar"));

                AudioSource fallbackSrc = null;
                IReadOnlyList<AudioSource> pool = engine.GetPoolSources();
                for (int i = 0; i < pool.Count; i++)
                {
                    if (pool[i].clip != null) { fallbackSrc = pool[i]; break; }
                }
                Assert.IsNotNull(fallbackSrc);
                Assert.LessOrEqual(fallbackSrc.GetComponent<AudioLowPassFilter>().cutoffFrequency, AudioMath.DistantGunCutoff(200f) + 5f);
            }
            finally
            {
                if (noDistantLib != null) UnityEngine.Object.DestroyImmediate(noDistantLib);
                if (customJson != null) UnityEngine.Object.DestroyImmediate(customJson);
                for (int i = 0; i < created.Count; i++)
                {
                    if (created[i] != null) UnityEngine.Object.DestroyImmediate(created[i]);
                }
                Physics.SyncTransforms();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void FrontierMap_WorldProbe_DetectsRealBoxOcclusion()
        {
            using (LoadedMap loaded = MapLoader.Load("frontier", 1, null))
            {
                Assert.IsNotNull(loaded);
                Assert.Greater(loaded.BoxColliderCount, 0);
                Physics.SyncTransforms();

                var probe = new PhysicsAudioWorldProbe();
                // Pick a solid box collider to test real world occlusion raycast across it
                BoxCollider sampleBox = loaded.CollidersRoot.GetComponentInChildren<BoxCollider>();
                Assert.IsNotNull(sampleBox);
                Vector3 center = sampleBox.bounds.center;
                Vector3 ext = sampleBox.bounds.extents;
                Vector3 a = center + new Vector3(-(ext.x + 3f), 0f, 0f);
                Vector3 b = center + new Vector3(+(ext.x + 3f), 0f, 0f);

                int blockers = probe.CountWallBlockers(a, b);
                Assert.GreaterOrEqual(blockers, 1, "PhysicsAudioWorldProbe should detect real MapLoader World box collider");
            }
        }

        private static GameObject CreateWorldBox(string name, Vector3 pos, Vector3 size, int layer)
        {
            var box = new GameObject(name);
            box.layer = layer;
            box.transform.position = pos;
            var bc = box.AddComponent<BoxCollider>();
            bc.size = size;
            return box;
        }
    }
}
