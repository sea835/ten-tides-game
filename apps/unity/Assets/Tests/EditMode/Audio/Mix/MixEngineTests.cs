using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Mix;
using TenTides.Core;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.AudioMix
{
    /// <summary>AUD-MIX gắn vào AudioEngine: snapshot mới trong mixer, trộn có trọng số, phản xạ, cửa sổ HDR, bộ đàm, ngân sách.</summary>
    public class MixEngineTests
    {
        private const string MixerPath = "Assets/Audio/TenTides.mixer";
        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            Assert.IsNotNull(library);
            Assert.IsNotNull(mixer);
            _go = new GameObject("MixTestEngine");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(5));
            _engine.SetWorldProbe(null);
            _engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
        }

        [TearDown]
        public void TearDown()
        {
            AudioMixPrefs.OverrideForTesting(null);
            if (_go != null) Object.DestroyImmediate(_go);
        }

        private void Run(float seconds, float dt = 0.016f)
        {
            int n = Mathf.CeilToInt(seconds / dt);
            for (int i = 0; i < n; i++)
            {
                _now += dt;
                _engine.Tick(_now, dt);
            }
        }

        [Test]
        public void TestMode_AllMixFeaturesOff_ByDefault()
        {
            AudioMixOptions o = _engine.MixOptions;
            Assert.IsFalse(o.Snapshots || o.EnvironmentProbe || o.Reflections || o.LoudnessWindow || o.Limiter || o.TinnitusPref);
            Assert.IsTrue(AudioMixOptions.Defaults().Snapshots && AudioMixOptions.Defaults().Limiter);
        }

        [Test]
        public void Mixer_HasExtendedSnapshots_AndUserParams()
        {
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            foreach (string name in new[] { "Hilltop", "Forest", "Urban", "Hilltop_ADS", "Forest_ADS", "Urban_ADS" })
            {
                AudioMixerSnapshot s = mixer.FindSnapshot(name);
                Assert.IsNotNull(s, name);
                Assert.AreEqual(name, s.name);
            }
            // Thứ tự nhóm / tham số người chơi giữ nguyên.
            Assert.IsTrue(mixer.GetFloat(AudioDefaults.AmbienceVolumeParam, out _));
            bool envDuck = false;
            foreach (AudioMixerGroup g in mixer.FindMatchingGroups(AudioDefaults.AmbienceDuckGroupName))
            {
                if (g.name == AudioDefaults.AmbienceDuckGroupName) envDuck = true;
            }
            Assert.IsTrue(envDuck);
        }

        [Test]
        public void WeightedSnapshots_FollowEnvironment_Ads_Stun()
        {
            _engine.MixOptions.Snapshots = true;
            Run(0.2f);
            Assert.AreEqual(1f, _engine.MixSnapshotWeight("Outdoor"), 0.02f);
            _engine.SetMixEnvironmentOverride(MixEnv.Urban);
            Run(0.6f);
            Assert.AreEqual(6, _engine.MixExtendedSnapshots);
            Assert.AreEqual(MixEnv.Urban, _engine.MixEnvironment);
            Assert.AreEqual(1f, _engine.MixSnapshotWeight("Urban"), 0.02f);
            Assert.Greater(_engine.MixSnapshotTransitions, 1, "trượt qua nhiều bước, không cắt");

            // Sang rừng: giữa chừng có cả hai.
            _engine.SetMixEnvironmentOverride(MixEnv.Forest);
            Run(0.1f);
            float urban = _engine.MixSnapshotWeight("Urban");
            float forest = _engine.MixSnapshotWeight("Forest");
            Assert.Greater(urban, 0.05f);
            Assert.Greater(forest, 0.05f);
            Assert.AreEqual(1f, urban + forest, 0.02f);

            Run(0.6f);
            _engine.SetAiming(true);
            Run(0.3f);
            Assert.AreEqual(1f, _engine.MixSnapshotWeight("Forest_ADS"), 0.02f);

            _engine.TriggerStun(1f, 1f);
            Run(0.2f);
            Assert.Greater(_engine.MixSnapshotWeight("Stunned"), 0.9f);

            // Snapshot cũ (CurrentSnapshot) vẫn cập nhật cho mã khác.
            Assert.AreEqual(AudioSnapshotKind.Stunned, _engine.CurrentSnapshot);

            // Trong nhà / hầm theo dò cũ (Tab của AudioLab).
            _engine.SetMixEnvironmentOverride(null);
            _engine.SetEnvironmentOverride(AcousticEnvironment.Tunnel);
            Run(3f);
            Assert.AreEqual(MixEnv.Tunnel, _engine.MixEnvironment);
            Assert.AreEqual(1f, _engine.MixSnapshotWeight("Tunnel_ADS"), 0.02f);
        }

        [Test]
        public void ListenerEnvironment_FromK6Cells()
        {
            _engine.MixOptions.Snapshots = true;
            _engine.MixOptions.EnvironmentProbe = true;
            var tx = new double[12];
            var tz = new double[12];
            for (int i = 0; i < tx.Length; i++)
            {
                tx[i] = Math.Cos(i) * 7;
                tz[i] = Math.Sin(i) * 7;
            }
            _engine.SetAcousticMap(new AcousticMap
            {
                HeightAt = (x, z) => 0,
                Raycast = (o, d, max) => double.PositiveInfinity,
                TreeX = tx,
                TreeZ = tz,
            });
            Run(0.5f);
            Assert.AreEqual(Acoustic.Forest, _engine.ListenerAcoustic);
            Assert.AreEqual(MixEnv.Forest, _engine.MixEnvironment);
            Assert.LessOrEqual(_engine.LastTickRaycastCount, _engine.MaxRaycastsPerFrame);
            Assert.AreEqual(1, _engine.AcousticCells.Probes, "cùng ô thì dò một lần");
        }

        [Test]
        public void LocalGunshot_InUrban_AddsWallSlaps_OpenAddsNone()
        {
            _engine.MixOptions.Reflections = true;
            _engine.SetMixEnvironmentOverride(MixEnv.Open, new[] { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity });
            Assert.IsTrue(_engine.PlayGunshot("m416", null, isLocal: true));
            Assert.AreEqual(0, _engine.MixReflectionsPlayed);

            Run(10f);
            _engine.SetMixEnvironmentOverride(MixEnv.Urban, new[] { 7.0, 18, double.PositiveInfinity, 11, 24, double.PositiveInfinity, 9, 31 });
            int pre = _engine.Voices.Count;
            Assert.IsTrue(_engine.PlayGunshot("m416", null, isLocal: true));
            Assert.AreEqual(3, _engine.MixReflectionsPlayed);
            // AUD-P0-FIX: phản xạ của súng mình ở kênh riêng (2D, lệch trái phải bằng panStereo), không qua VoiceLimiter.
            Assert.AreEqual(pre, _engine.Voices.Count);
            Assert.AreEqual(3, _engine.SelfGun.BusyCount(SelfLaneKind.Reflection));

            // Tiếng dội sát tai, có lệch trái phải, đi bus Weapons, phát trễ.
            int panned = 0;
            foreach (AudioSource s in _engine.GetSelfLaneSources())
            {
                if (s.clip != null && _engine.TryGetSelfLane(s, out SelfGunLane lane) && lane.Kind == SelfLaneKind.Reflection)
                {
                    Assert.AreEqual("Weapons", s.outputAudioMixerGroup.name);
                    if (Mathf.Abs(s.panStereo) > 0.1f) panned++;
                }
            }
            Assert.Greater(panned, 0);

            // Trong nhà: "ùng" phản xạ sớm. Ngân sách 8 voice phản xạ cùng lúc giữ chỗ cho tiếng chính.
            Run(10f);
            _engine.SetMixEnvironmentOverride(MixEnv.Indoor, new[] { 3.0, 2.5, 4, 2, 3.5, 2.5, 4, 2.2 });
            int before = _engine.MixReflectionsPlayed;
            for (int i = 0; i < 6; i++) _engine.PlayGunshot("m416", null, isLocal: true);
            // AUD-P0-FIX: phản xạ súng mình ở kênh riêng 4 nguồn (voice cũ nhất mờ 5 ms nhường chỗ), không còn bị ngân sách 8 giữ chỗ bỏ
            // phát ("lúc có lúc không"): cả 6 phát × 3 lớp đều có tiếng.
            Assert.AreEqual(18, _engine.MixReflectionsPlayed - before);
            Assert.LessOrEqual(_engine.SelfGun.BusyCount(SelfLaneKind.Reflection), SelfGunChannel.ReflectionLanes);
        }

        [Test]
        public void RemoteGunshot_Reflections_OnlyWithinRange()
        {
            _engine.MixOptions.Reflections = true;
            _engine.SetMixEnvironmentOverride(MixEnv.Urban, new[] { 7.0, 18, double.PositiveInfinity, 11, 24, double.PositiveInfinity, 9, 31 });
            _engine.PlayGunshot("akm", new Vector3(0f, 0f, 60f), isLocal: false);
            Assert.Greater(_engine.MixReflectionsPlayed, 0);
            int n = _engine.MixReflectionsPlayed;
            Run(10f);
            _engine.PlayGunshot("akm", new Vector3(0f, 0f, 220f), isLocal: false);
            Assert.AreEqual(n, _engine.MixReflectionsPlayed, "xa hơn 150 m: mẫu súng xa đã có vọng");
        }

        [Test]
        public void LoudnessWindow_CullsQuietAmbience_UnderOwnGunfire()
        {
            _engine.MixOptions.LoudnessWindow = true;
            Assert.IsTrue(_engine.PlayGunshot("m416", null, isLocal: true));
            int v = _engine.Voices.Count;
            // Nền môi trường −46 dB ngay sau phát súng: bỏ.
            _engine.PlaySample("radio", null, 0.005f, Bus.Ambience);
            Assert.AreEqual(v, _engine.Voices.Count);
            Assert.AreEqual(1, _engine.Loudness.Culled);
            // Bước chân gần (Vital) không bao giờ bị bỏ dù nhỏ.
            _engine.PlaySample("step_concrete", new Vector3(0f, 0f, 3f), 0.05f, Bus.Sfx);
            Assert.AreEqual(v + 1, _engine.Voices.Count);
            // 1 s sau: hết cửa sổ (kể cả đuôi vang trễ của phát súng), nền lại được phát.
            Run(1f);
            int v2 = _engine.Voices.Count;
            // AUD-OVERHAUL: 0,005 × RMS đỉnh mẫu < −50 dBFS nay bị bỏ lúc nhận (tiếng Distant không nghe được); dùng 0,02 (−34 dB).
            _engine.PlaySample("radio", null, 0.02f, Bus.Ambience);
            Assert.AreEqual(v2 + 1, _engine.Voices.Count);
        }

        [Test]
        public void Tinnitus_Option_GatesRinging()
        {
            Assert.IsTrue(_engine.TinnitusAllowed, "chế độ test: luôn cho phép như trước");
            _engine.MixOptions.TinnitusPref = true;
            AudioMixPrefs.OverrideForTesting(false);
            Assert.IsFalse(_engine.TinnitusAllowed);
            _engine.TriggerStun(2f, 1f);
            Assert.IsTrue(_engine.IsStunned, "tắt ù tai vẫn bí tiếng");
            AudioMixPrefs.OverrideForTesting(true);
            Assert.IsTrue(_engine.TinnitusAllowed);
        }

        [Test]
        public void RadioChannel_SquelchOpen_Bed_RogerClose_OnVoiceBus()
        {
            RadioChannel radio = _engine.Radio;
            Assert.IsNotNull(radio);
            Assert.AreSame(radio, _engine.Radio);
            Assert.AreEqual("Voice", radio.FxSource.outputAudioMixerGroup.name);
            Assert.IsNotNull(radio.FxSource.GetComponent<RadioFilter>());

            Assert.IsTrue(radio.Transmit(0.55f));
            Assert.IsTrue(radio.IsKeyed);
            StringAssert.StartsWith("radio_squelch_open", radio.Played[0]);
            Assert.That(radio.Played, Has.Some.StartsWith("radio_static"));

            for (int i = 0; i < 10; i++)
            {
                _now += 0.02;
                radio.Tick(_now, 0.02f);
            }
            Assert.IsTrue(radio.IsKeyed);
            Assert.Greater(radio.BedLevel, 0.5f);
            // Câu thứ hai trong lúc đang nói: nối dài, không bật máy lại.
            int opens = radio.Played.FindAll(p => p.StartsWith("radio_squelch_open")).Count;
            radio.Transmit(0.55f);
            Assert.AreEqual(opens, radio.Played.FindAll(p => p.StartsWith("radio_squelch_open")).Count);

            for (int i = 0; i < 40; i++)
            {
                _now += 0.02;
                radio.Tick(_now, 0.02f);
            }
            Assert.IsFalse(radio.IsKeyed);
            Assert.That(radio.Played, Has.Some.StartsWith("radio_squelch_close"));
            Assert.That(radio.Played, Has.Some.EqualTo("synth_roger"));
            for (int i = 0; i < 30; i++)
            {
                _now += 0.02;
                radio.Tick(_now, 0.02f);
            }
            Assert.AreEqual(0f, radio.BedLevel);

            foreach (string k in new[] { "spot", "enemy", "danger", "order", "spotted" })
            {
                Assert.IsTrue(radio.Ping(k), k);
                StringAssert.StartsWith("ping_" + k, radio.Played[radio.Played.Count - 1]);
            }

            AudioSource voice = radio.CreateVoiceInput();
            Assert.AreEqual("Voice", voice.outputAudioMixerGroup.name);
            Assert.IsNotNull(voice.GetComponent<RadioFilter>());

            _engine.SetMuted(true);
            Assert.IsFalse(radio.Ping("spot"));
        }

        [Test]
        public void CrowdOf40Bots_MixOn_TickWithinBudget_NoGcInTick()
        {
            AudioMixOptions o = _engine.MixOptions;
            o.Snapshots = o.EnvironmentProbe = o.Reflections = o.LoudnessWindow = true;
            int rays = 0;
            _engine.SetAcousticMap(new AcousticMap
            {
                HeightAt = (x, z) => 0,
                Raycast = (a, d, max) => { rays++; return 14.0; },
                TreeX = new double[0],
                TreeZ = new double[0],
            });
            var crowd = new CrowdScenario(40, 7, _now);
            // Khởi động JIT.
            for (int f = 0; f < 60; f++)
            {
                _now += 0.016;
                crowd.Step(_engine, Vector3.zero, _now);
                _engine.Tick(_now, 0.016f);
            }

            const int frames = 300;
            var sw = new Stopwatch();
            int maxRays = 0;
            for (int f = 0; f < frames; f++)
            {
                _now += 0.016;
                sw.Start();
                crowd.Step(_engine, Vector3.zero, _now);
                _engine.Tick(_now, 0.016f);
                sw.Stop();
                maxRays = Math.Max(maxRays, _engine.LastTickRaycastCount);
            }
            double ms = sw.Elapsed.TotalMilliseconds / frames;
            UnityEngine.Debug.Log($"[AUD-MIX perf] 40 bot, lớp trộn bật: {ms:F3} ms/khung (phát + Tick), {crowd.Gunshots} phát bot, " +
                $"{crowd.SelfShots} phát mình, phản xạ {_engine.MixReflectionsPlayed}, HDR giảm {_engine.Loudness.Ducked}/bỏ {_engine.Loudness.Culled}, " +
                $"voice cướp {_engine.Voices.Stolen}/rớt {_engine.Voices.Dropped}, tia tối đa {maxRays}/khung");
            Assert.Greater(crowd.Gunshots, 300);
            Assert.LessOrEqual(maxRays, _engine.MaxRaycastsPerFrame);
            Assert.LessOrEqual(ms, 1.5, "ngân sách luồng chính của âm thanh");

            // Tick không cấp phát (ô K6 đã nhớ).
            int gc = GC.CollectionCount(0);
            long before = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            for (int f = 0; f < 30; f++)
            {
                _now += 0.016;
                _engine.Tick(_now, 0.016f);
            }
            long after = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            Assert.AreEqual(gc, GC.CollectionCount(0));
            Assert.LessOrEqual(after - before, 4096L);
        }
    }
}
