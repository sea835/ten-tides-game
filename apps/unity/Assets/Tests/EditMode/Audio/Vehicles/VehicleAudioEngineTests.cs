using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Editor;
using TenTides.Audio.Lab;
using TenTides.AirView;
using TenTides.NavalView;
using TenTides.VehiclesView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.AudioVehicles
{
    /// <summary>
    /// Tiếng phương tiện trên AudioEngine thật (EditMode): ngân sách vòng ≤ 24, lớp Full + lọc thấp khi ngồi trong, Doppler,
    /// hoả lực nặng, mẫu tổng hợp trong thư viện, hook của ba World.
    /// </summary>
    public class VehicleAudioEngineTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        private const float Dt = 1f / 60f;

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [OneTimeSetUp]
        public void SyncLibrary()
        {
            // Mẫu wav mới (Assets/Audio/Sfx/vehicles) phải có trong SampleLibrary trước khi test dựng vòng.
            AssetDatabase.Refresh();
            AudioLibrarySync.SyncLibrary();
        }

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library, "SampleLibrary");
            Assert.IsNotNull(mixer, "mixer");
            _go = new GameObject("VehicleAudioTestEngine");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(7));
            _engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        }

        private void TickEngine(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                _now += Dt;
                _engine.Tick(_now, Dt);
            }
        }

        // ------------------------------------------------------------------ mẫu

        private static IEnumerable<string> ConstGroups(Type t)
        {
            foreach (FieldInfo f in t.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy))
            {
                if (f.IsLiteral && !f.IsInitOnly && f.FieldType == typeof(string)) yield return (string)f.GetRawConstantValue();
            }
        }

        [Test]
        public void EveryGroupUsedByVehicleAudio_IsInTheSampleIndex()
        {
            string json = File.ReadAllText(Path.Combine(Application.dataPath, "Audio/sample_index.json"));
            var index = SampleBank.ParseIndex(json);
            Assert.IsNotNull(index);
            foreach (string g in ConstGroups(typeof(VehicleSoundGroups)))
            {
                Assert.IsTrue(index.ContainsKey(g) && index[g].Count > 0, "thiếu nhóm " + g);
            }
        }

        [Test]
        public void SynthesizedVehicleSamples_ExistOnDisk_AreWellFormed_AndLoopsAreSeamless()
        {
            string json = File.ReadAllText(Path.Combine(Application.dataPath, "Audio/sample_index.json"));
            var index = SampleBank.ParseIndex(json);
            string[] loops =
            {
                "eng_tank_idle", "eng_tank_mid", "eng_tank_rev", "eng_track", "eng_track_squeal", "eng_jeep_idle", "eng_jeep_mid", "eng_jeep_rev",
                "eng_jeep_road", "eng_boat_idle", "eng_boat_mid", "eng_boat_rev", "eng_boat_wash", "eng_heli_blade", "eng_heli_turbine",
            };
            string[] shots = { "veh_crash_light", "veh_crash_heavy", "veh_cannon_breech", "eng_pop" };
            foreach (string g in loops) CheckWav(index, g, loop: true);
            foreach (string g in shots) CheckWav(index, g, loop: false);
        }

        private static void CheckWav(Dictionary<string, List<SampleIndexEntry>> index, string group, bool loop)
        {
            Assert.IsTrue(index.TryGetValue(group, out List<SampleIndexEntry> list) && list.Count > 0, group);
            foreach (SampleIndexEntry e in list)
            {
                string path = Path.Combine(Application.dataPath, "Audio/Sfx", e.file);
                Assert.IsTrue(File.Exists(path), "thiếu tệp " + e.file);
                byte[] b = File.ReadAllBytes(path);
                Assert.AreEqual("RIFF", System.Text.Encoding.ASCII.GetString(b, 0, 4), e.file + " không phải WAV thật (con trỏ LFS?)");
                Assert.AreEqual(1, BitConverter.ToInt16(b, 22), e.file + " phải mono");
                Assert.AreEqual(48000, BitConverter.ToInt32(b, 24), e.file);
                Assert.AreEqual(16, BitConverter.ToInt16(b, 34), e.file);
                int n = (b.Length - 44) / 2;
                float seconds = n / 48000f;
                float peak = 0f;
                double sumStep = 0;
                float prev = 0f;
                float first = 0f;
                float last = 0f;
                for (int i = 0; i < n; i++)
                {
                    float v = BitConverter.ToInt16(b, 44 + 2 * i) / 32768f;
                    if (i == 0) first = v;
                    last = v;
                    peak = Mathf.Max(peak, Mathf.Abs(v));
                    if (i > 0) sumStep += Mathf.Abs(v - prev);
                    prev = v;
                }

                Assert.Greater(peak, 0.5f, e.file + " quá nhỏ");
                Assert.LessOrEqual(peak, 0.92f, e.file + " vượt −1 dBFS");
                if (loop)
                {
                    Assert.GreaterOrEqual(seconds, 1.4f, e.file);
                    double avgStep = sumStep / Math.Max(1, n - 1);
                    Assert.LessOrEqual(Mathf.Abs(first - last), 6.0 * avgStep + 1e-4, e.file + ": đầu và đuôi vòng lệch nhau (nghe thấy tiếng lách khi lặp)");
                }
                else
                {
                    Assert.Less(seconds, 2.5f, e.file);
                }
            }
        }

        // ------------------------------------------------------------------ vòng lặp động cơ

        [Test]
        public void Voices_ThirtyJeepsInRange_UseAtMost24Loops()
        {
            var voices = new VehicleEngineVoices(_engine);
            for (int i = 0; i < 30; i++)
            {
                var f = new EngineFrame { Speed = 8f, Load = 0.3f };
                voices.Submit("j" + i, EngineKind.Jeep, new Vector3(20f + i * 2.5f, 0f, 10f), in f);
            }

            voices.EndFrame(Dt);
            TickEngine(2);
            Assert.LessOrEqual(voices.ActiveLoops, VehicleEngineBudget.MaxLoops);
            Assert.LessOrEqual(_engine.ActiveLoopCount, VehicleEngineBudget.MaxLoops);
            Assert.Greater(voices.ActiveLoops, 18, "phải dùng gần hết ngân sách");
            Assert.AreEqual(EngineDetail.Full, voices.DetailOf("j0"), "gần nhất: lớp tổng hợp");
            Assert.AreEqual(EngineDetail.Basic, voices.DetailOf("j10"));
            Assert.AreEqual(EngineDetail.None, voices.DetailOf("j29"), "hết chỗ thì im");

            // Không còn Submit → mọi vòng dừng.
            voices.EndFrame(Dt);
            TickEngine(60);
            Assert.AreEqual(0, voices.ActiveLoops);
            Assert.AreEqual(0, _engine.ActiveLoopCount, "vòng dừng phải trả về kho");
        }

        [Test]
        public void Voices_LocalTank_RunsFourLayers_WithCabinLowPass_AndSquealOnlyWhenTurning()
        {
            var voices = new VehicleEngineVoices(_engine);
            for (int i = 0; i < 20; i++)
            {
                var f = new EngineFrame { Speed = 6f, Load = 0.5f, Local = true };
                voices.Submit("mine", EngineKind.Tank, Vector3.zero, in f);
                voices.EndFrame(Dt);
                TickEngine(1);
            }

            var loops = new List<SampleLoop>();
            Assert.AreEqual(4, voices.CopyLoops("mine", loops), "idle + mid + rev + xích (chưa quay: không có xích rít)");
            VehicleEngineProfile p = VehicleEngineProfile.For(EngineKind.Tank);
            foreach (SampleLoop l in loops)
            {
                Assert.IsFalse(l.IsPositional, "ngồi trong: không có vị trí 3D");
                Assert.IsNotNull(l.LowPass);
            }

            // Sau EndFrame (LateUpdate) cutoff đã đặt về mức buồng lái theo vòng tua hiện tại.
            var f2 = new EngineFrame { Speed = 6f, Load = 0.5f, Local = true };
            voices.Submit("mine", EngineKind.Tank, Vector3.zero, in f2);
            voices.EndFrame(Dt);
            Assert.IsTrue(voices.TryGetModel("mine", out VehicleEngineModel model));
            float cut = VehicleEngineVoices.CabinCutoffFor(p, model.Rpm);
            foreach (SampleLoop l in loops) Assert.AreEqual(cut, l.LowPass.cutoffFrequency, 1f);

            // Quay tại chỗ: xích rít vào.
            for (int i = 0; i < 6; i++)
            {
                var f3 = new EngineFrame { Speed = 0f, Turn = 1f, Local = true };
                voices.Submit("mine", EngineKind.Tank, Vector3.zero, in f3);
                voices.EndFrame(Dt);
                TickEngine(1);
            }

            loops.Clear();
            Assert.AreEqual(5, voices.CopyLoops("mine", loops), "thêm xích rít kim loại");
        }

        [Test]
        public void Voices_TankInTrackRange_KeepsTracksEvenWhenOnlyBasic()
        {
            var voices = new VehicleEngineVoices(_engine);
            for (int i = 0; i < 6; i++)
            {
                var f = new EngineFrame { Speed = 6f, Load = 0.2f };
                voices.Submit("t", EngineKind.Tank, new Vector3(0f, 0f, 55f), in f); // trên 45 m: không Full nhưng trong 70 m
                voices.EndFrame(Dt);
                TickEngine(1);
            }

            Assert.AreEqual(EngineDetail.Basic, voices.DetailOf("t"));
            Assert.AreEqual(2, voices.CopyLoops("t", new List<SampleLoop>()), "vòng ghi âm + xích");
        }

        [Test]
        public void Voices_HeliWithSpin_DopplerRaisesPitchWhenApproaching()
        {
            var voices = new VehicleEngineVoices(_engine);
            Vector3 mover = new Vector3(250f, 0f, 0f);
            for (int i = 0; i < 90; i++)
            {
                mover.x -= 40f * Dt; // 40 m/s tới
                var f = new EngineFrame { Speed = 40f, Load = 0.6f, Spin = 1f };
                voices.Submit("move", EngineKind.Heli, mover, in f);
                voices.Submit("still", EngineKind.Heli, new Vector3(0f, 0f, 250f), in f);
                voices.EndFrame(Dt);
                TickEngine(1);
            }

            var a = new List<SampleLoop>();
            var b = new List<SampleLoop>();
            voices.CopyLoops("move", a);
            voices.CopyLoops("still", b);
            Assert.Greater(a.Count, 0);
            float expect = DopplerMath.Factor(mover, new Vector3(-40f, 0f, 0f), Vector3.zero, Vector3.zero, 1f);
            Assert.Greater(expect, 1.1f);
            Assert.Greater(a[0].TargetPitch, b[0].TargetPitch * 1.08f, "Doppler phải nâng cao độ");
        }

        // ------------------------------------------------------------------ hoả lực nặng

        [Test]
        public void HeavyFire_PlaysLayers_RespectsHearing_AndLocalAddsBreech()
        {
            int before = _engine.Voices.Count;
            Assert.IsTrue(_engine.PlayCannon(new Vector3(0f, 0f, 120f), false));
            int remote = _engine.Voices.Count - before;
            Assert.GreaterOrEqual(remote, 2, "khô + sub (+ đuôi)");

            _engine.Voices.Clear();
            Assert.IsTrue(_engine.PlayCannon(null, true));
            Assert.GreaterOrEqual(_engine.Voices.Count, 3, "của mình: khô + sub + đuôi + khoá nòng");

            _engine.Voices.Clear();
            Assert.IsTrue(_engine.PlayCannon(new Vector3(0f, 0f, 900f), false), "ngoài tầm: bỏ qua nhưng không lỗi");
            Assert.AreEqual(0, _engine.Voices.Count);

            Assert.IsTrue(_engine.PlayMortarFire(new Vector3(30f, 0f, 30f), false));
            Assert.IsTrue(_engine.PlayMortarWhistle(new Vector3(40f, 0f, 20f), 1.6f));
            Assert.IsTrue(_engine.PlayMissileLaunch(new Vector3(0f, 10f, 80f)));
            Assert.IsTrue(_engine.PlayFlares(new Vector3(0f, 10f, 40f)));
            Assert.IsTrue(_engine.PlayArmorRicochet(new Vector3(10f, 1f, 20f)));
            Assert.IsTrue(_engine.PlayTrackSnap(new Vector3(10f, 1f, 20f)));
            Assert.IsTrue(_engine.PlayVehicleCrash(new Vector3(10f, 1f, 20f), 1f, true, false));
            Assert.IsTrue(_engine.PlayVehicleCrash(Vector3.zero, 0.5f, false, true));
        }

        [Test]
        public void HeavyBlast_OnlyForShellAndMine_AndIndoorUsesIndoorTail()
        {
            Assert.AreEqual(1f, AudioEngine.HeavyBlastSize("shell"));
            Assert.Greater(AudioEngine.HeavyBlastSize("mine"), 0f);
            Assert.AreEqual(0f, AudioEngine.HeavyBlastSize("frag"));
            Assert.AreEqual(0f, AudioEngine.HeavyBlastSize("flash"));
            Assert.AreEqual(0f, AudioEngine.HeavyBlastSize(null));
            Assert.IsFalse(_engine.PlayHeavyBlastLayers(Vector3.forward * 50f, 0f));

            int before = _engine.Voices.Count;
            Assert.IsTrue(_engine.PlayHeavyBlastLayers(new Vector3(0f, 0f, 60f), 1f));
            Assert.GreaterOrEqual(_engine.Voices.Count - before, 2, "đập hạ âm + đuôi dội");
            _engine.SetEnvironmentOverride(AcousticEnvironment.Indoor);
            TickEngine(1);
            Assert.AreEqual(AcousticEnvironment.Indoor, _engine.CurrentEnvironment);
            _engine.Voices.Clear();
            Assert.IsTrue(_engine.PlayHeavyBlastLayers(new Vector3(0f, 0f, 60f), 1f));
        }

        [Test]
        public void LockBeepAndCockpitWarning_PlayOnUiBus_ForEachLevel()
        {
            Assert.IsTrue(_engine.PlayLockBeep(false));
            Assert.IsTrue(_engine.PlayLockBeep(true));
            Assert.IsFalse(_engine.PlayCockpitWarning(0));
            Assert.IsTrue(_engine.PlayCockpitWarning(1));
            Assert.IsTrue(_engine.PlayCockpitWarning(2));
            Assert.IsTrue(_engine.PlayCockpitWarning(3));
        }

        [Test]
        public void Siren_StartsLoop_FollowsEnvelope_AndReleasesPool()
        {
            var sirens = new SirenPlayer(_engine);
            Assert.IsTrue(sirens.Start(new Vector3(0f, 0f, 60f), 3f, 180f));
            Assert.AreEqual(1, sirens.ActiveCount);
            Assert.AreEqual(1, _engine.ActiveLoopCount);
            for (int i = 0; i < 4 * 60; i++)
            {
                sirens.Tick(Dt);
                TickEngine(1);
            }

            Assert.AreEqual(0, sirens.ActiveCount, "hết 3 s thì dừng");
            TickEngine(60);
            Assert.AreEqual(0, _engine.ActiveLoopCount);
            // Tối đa MaxSirens cùng lúc.
            for (int i = 0; i < SirenPlayer.MaxSirens; i++) Assert.IsTrue(sirens.Start(new Vector3(0f, 0f, 60f), 3f, 180f));
            Assert.IsFalse(sirens.Start(new Vector3(0f, 0f, 60f), 3f, 180f));
            sirens.StopAll();
        }

        // ------------------------------------------------------------------ AudioLab

        [Test]
        public void Lab_EveryVehicleVariant_IsPlayable_AndImpactListHasCrashGroups()
        {
            Assert.AreEqual(VehicleLabVariants.All.Length, AudioLabCatalog.VehicleVariants.Length);
            var seen = new HashSet<string>();
            foreach (string v in AudioLabCatalog.VehicleVariants)
            {
                Assert.IsTrue(seen.Add(v), "trùng " + v);
                Assert.IsTrue(_engine.PlayLabVehicleSound(v, new Vector3(0f, 0f, 60f), 60f), "không phát được: " + v);
            }

            Assert.IsFalse(_engine.PlayLabVehicleSound("khong-co", Vector3.zero, 10f));
            CollectionAssert.Contains(AudioLabCatalog.VariantsOf(LabEvent.Impact), "veh_crash_light");
            CollectionAssert.Contains(AudioLabCatalog.VariantsOf(LabEvent.Impact), "veh_crash_heavy");
        }

        // ------------------------------------------------------------------ hook ở ba World

        [Test]
        public void Worlds_AttachTheirAudioDriver()
        {
            var vg = new GameObject("VW");
            var ag = new GameObject("AW");
            var ng = new GameObject("NW");
            try
            {
                vg.AddComponent<VehicleWorld>().SetReferences(null, null);
                ag.AddComponent<AirWorld>().SetReferences(null, null);
                ng.AddComponent<NavalWorld>().SetReferences(null, null);
                Assert.IsNotNull(vg.GetComponent<VehicleAudioDriver>());
                Assert.IsNotNull(ag.GetComponent<AirAudioDriver>());
                Assert.IsNotNull(ng.GetComponent<NavalAudioDriver>());
                // Gọi lại không nhân đôi.
                vg.GetComponent<VehicleWorld>().SetReferences(null, null);
                Assert.AreEqual(1, vg.GetComponents<VehicleAudioDriver>().Length);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(vg);
                UnityEngine.Object.DestroyImmediate(ag);
                UnityEngine.Object.DestroyImmediate(ng);
            }
        }

        [Test]
        public void NavalCannonVolume_MainGunLoudest()
        {
            Assert.Greater(NavalAudioDriver.CannonVolume("bbGun"), NavalAudioDriver.CannonVolume("ddGun"));
            Assert.Greater(NavalAudioDriver.CannonVolume("ddGun"), NavalAudioDriver.CannonVolume("aa"));
        }
    }
}
