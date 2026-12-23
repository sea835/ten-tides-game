using System;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Core.Audio;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Audio
{
    /// <summary>
    /// A10 / B-AUD-14: nhạc nền trận. Cần SampleLibrary đã có nhóm music_* (chạy `node scripts/audio/generate.mjs` rồi AudioLibrarySync).
    /// Phần logic thuần (mức, crossfade, duck, lịch dâng, thắng/thua) kiểm ở CoreTests~/MusicPlanTests.cs.
    /// </summary>
    public sealed class MusicTests
    {
        private const string MixerPath = "Assets/Audio/TenTides.mixer";
        private const float Dt = 0.1f;

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            Assert.IsNotNull(library);
            _go = new GameObject("MusicTests");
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
            if (_go != null) Object.DestroyImmediate(_go);
            _go = null;
        }

        private void Run(float seconds)
        {
            int n = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < n; i++)
            {
                _now += Dt;
                _engine.Tick(_now, Dt);
            }
        }

        private void AssertPlaying(params int[] tracks)
        {
            for (int t = 0; t < MusicTracks.Count; t++)
            {
                bool want = Array.IndexOf(tracks, t) >= 0;
                Assert.AreEqual(want, _engine.MusicLoop(t) != null, "khe " + MusicTracks.Groups[t]);
            }
        }

        [Test]
        public void SampleLibrary_HasEveryMusicGroup()
        {
            SampleBank bank = _engine.Bank;
            foreach (string g in MusicTracks.Groups) Assert.IsTrue(bank.HasGroup(g), g);
            Assert.IsTrue(bank.HasGroup(MusicTracks.StingerWin));
            Assert.IsTrue(bank.HasGroup(MusicTracks.StingerLose));
            Assert.AreEqual(3, bank.GetGroupEntries(MusicTracks.Swell).Count);
        }

        [Test]
        public void Phase_PicksTheRightLoops_OnTheMusicBus()
        {
            AssertPlaying();
            _engine.SetMusicPhase(MusicPhase.Lobby);
            Run(1f);
            AssertPlaying(MusicTracks.DroneLobby, MusicTracks.DrumsLobby);
            Assert.AreEqual(Bus.Music, _engine.MusicLoop(MusicTracks.DroneLobby).Bus);
            Assert.IsFalse(_engine.MusicLoop(MusicTracks.DroneLobby).IsPositional, "nhạc không 3D, không che khuất");

            _engine.SetMusicPhase(MusicPhase.Fight);
            Run(5f);
            AssertPlaying(MusicTracks.DroneFight, MusicTracks.DrumsFight);

            _engine.SetMusicPhase(MusicPhase.Shrink);
            Run(5f);
            AssertPlaying(MusicTracks.DroneShrink, MusicTracks.DrumsShrink, MusicTracks.OstShrink);

            _engine.SetMusicPhase(MusicPhase.Ended);
            Run(5f);
            AssertPlaying(MusicTracks.DroneFight);

            _engine.SetMusicPhase(MusicPhase.None);
            Run(5f);
            AssertPlaying();
        }

        [Test]
        public void Crossfade_KeepsBothLoopsForAWhile()
        {
            _engine.SetMusicPhase(MusicPhase.Lobby);
            Run(4f);
            _engine.SetMusicPhase(MusicPhase.Fight);
            Run(1f);
            AssertPlaying(MusicTracks.DroneLobby, MusicTracks.DrumsLobby, MusicTracks.DroneFight, MusicTracks.DrumsFight);
        }

        [Test]
        public void MusicOff_ZeroesTheBus_AndReleasesLoops()
        {
            _engine.SetMusicPhase(MusicPhase.Fight);
            Run(3f);
            AssertPlaying(MusicTracks.DroneFight, MusicTracks.DrumsFight);

            // Đường của phím N: GameSettings.musicEnabled → SyncFromGameSettings.
            GameSettingsData d = GameSettingsData.CreateDefault();
            d.musicEnabled = false;
            _engine.SyncFromGameSettings(d);
            Assert.AreEqual(-80f, _engine.GetBusDb(Bus.Music), 0.05f);
            Run(5f);
            Assert.IsFalse(_engine.Music.Enabled);
            AssertPlaying();
            Assert.IsFalse(_engine.PlayMusicStinger(true), "tắt nhạc thì không phát stinger");

            d.musicEnabled = true;
            _engine.SyncFromGameSettings(d);
            Assert.Greater(_engine.GetBusDb(Bus.Music), -80f);
            Run(3f);
            AssertPlaying(MusicTracks.DroneFight, MusicTracks.DrumsFight);
        }

        [Test]
        public void Stinger_WinAndLose_PickTheirGroup()
        {
            Assert.IsTrue(_engine.PlayMusicStinger(true));
            Assert.AreEqual("music_stinger_win", _engine.LastStingerGroup);
            Assert.IsTrue(_engine.PlayMusicStinger(false));
            Assert.AreEqual("music_stinger_lose", _engine.LastStingerGroup);
        }

        [Test]
        public void Duck_OnNearBlast_LowersMusic_ButNotOnFarOrSmoke()
        {
            _engine.SetMusicPhase(MusicPhase.Fight);
            Run(4f);
            Assert.AreEqual(1f, _engine.Music.DuckFactor, 1e-4f);

            _engine.PlayExplosion(new Vector3(0f, 0f, 400f), "shell");
            Run(0.3f);
            Assert.AreEqual(1f, _engine.Music.DuckFactor, 1e-3f, "nổ xa không hạ nhạc");

            _engine.PlayExplosion(new Vector3(0f, 0f, 15f), "shell");
            Run(0.5f);
            Assert.Less(_engine.Music.DuckFactor, 0.6f, "nổ gần hạ ~6 dB");
            Run(5f);
            Assert.Greater(_engine.Music.DuckFactor, 0.99f);
        }

        [Test]
        public void Swell_PlaysEventually_InFight()
        {
            _engine.SetMusicPhase(MusicPhase.Fight);
            Run(60f);
            Assert.GreaterOrEqual(_engine.MusicSwellCount, 1, "giữa trận có tiếng dâng trong 22–40 s");
        }

        [Test]
        public void Tick_WithMusicPlaying_AddsNoGcAllocations()
        {
            int baseline = Allocs(40);
            _engine.SetMusicPhase(MusicPhase.Shrink);
            Run(6f);
            AssertPlaying(MusicTracks.DroneShrink, MusicTracks.DrumsShrink, MusicTracks.OstShrink);
            int withMusic = Allocs(40);
            Assert.LessOrEqual(withMusic, baseline, "nhạc đang phát không được thêm cấp phát vào Tick");
        }

        private int Allocs(int frames)
        {
            Recorder rec = Recorder.Get("GC.Alloc");
            int total = 0;
            for (int i = 0; i < frames; i++)
            {
                _now += Dt;
                rec.enabled = false;
                rec.FilterToCurrentThread();
                rec.enabled = true;
                _engine.Tick(_now, Dt);
                rec.enabled = false;
                rec.CollectFromAllThreads();
                total += rec.sampleBlockCount;
            }

            return total;
        }
    }
}
