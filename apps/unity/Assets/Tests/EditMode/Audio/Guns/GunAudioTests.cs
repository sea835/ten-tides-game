using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.Guns
{
    /// <summary>
    /// Tiếng súng nhiều lớp (B-AUD-3), đạn bay (B-AUD-7), thao tác súng (B-AUD-9) ở AudioEngine: đếm lớp, số voice mỗi phát (≤ 3),
    /// trễ d/343 và 2d/343, môi trường của nguồn, crossfade gần/xa, bolt sau mỗi phát Kar98k, DSP lớp phụ của GunLayerFx.
    /// </summary>
    public sealed class GunAudioTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";
        private static readonly string[] TwelveGuns = { "m416", "akm", "scar", "kar98k", "awm", "p92", "deagle", "ump45", "vector", "s686", "dp28", "sks" };
        private static readonly string[] TwelveClasses = { "ar", "ar", "ar", "sniper", "sniper", "pistol", "pistol", "smg", "smg", "shotgun", "lmg", "dmr" };

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            Assert.IsNotNull(library);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            _go = new GameObject("GunAudioTests");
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

        private void Advance(double seconds)
        {
            _now += seconds;
            _engine.Tick(_now, (float)seconds);
        }

        private void ReleaseAll()
        {
            // Hết thời lượng mọi voice (đuôi dài nhất < 5 s) để phát sau có đủ chỗ.
            Advance(10);
        }

        private List<AudioSource> SourcesWithClip(string prefix)
        {
            var list = new List<AudioSource>();
            // AUD-P0-FIX: bể chung + kênh riêng súng mình.
            foreach (AudioSource s in _engine.GetAllVoiceSources())
            {
                if (s != null && s.gameObject.activeSelf && s.clip != null && s.clip.name.StartsWith(prefix, StringComparison.Ordinal)) list.Add(s);
            }
            return list;
        }

        // ------------------------------------------------------------ súng của mình

        [Test]
        public void LocalShot_HasBodyMechThumpTail_InAtMostThreeVoices_WithoutDelay()
        {
            int before = _engine.Voices.Count;
            Assert.IsTrue(_engine.PlayGunshotLayered("m416", null, true, false, "ar", 41));
            GunShotReport r = _engine.LastGunShot;
            Assert.IsTrue(r.Body, "thân súng");
            Assert.IsTrue(r.Mech, "lớp cơ khí của mình");
            Assert.IsTrue(r.Thump, "thump luôn có với súng mình");
            Assert.IsTrue(r.Tail, "đuôi vang");
            Assert.IsFalse(r.Distant);
            Assert.AreEqual(2, r.Voices);
            // AUD-P0-FIX: súng mình ở kênh riêng, KHÔNG qua VoiceLimiter.
            Assert.AreEqual(0, _engine.Voices.Count - before);
            Assert.AreEqual(1, _engine.SelfGun.BusyCount(SelfLaneKind.Body));
            Assert.AreEqual(1, _engine.SelfGun.BusyCount(SelfLaneKind.Tail));
            Assert.AreEqual(0f, r.Delay, "súng mình không trễ");
            Assert.AreEqual("gun_tail_open", r.TailGroup);

            // Thân súng: 2D, kênh Weapons, có GunLayerFx bật với 2 lớp trộn thêm.
            List<AudioSource> body = SourcesWithClip("gun_556");
            Assert.AreEqual(1, body.Count);
            Assert.AreEqual(0f, body[0].spatialBlend);
            Assert.AreEqual("Weapons", body[0].outputAudioMixerGroup.name);
            Assert.IsTrue(body[0].TryGetComponent(out GunLayerFx fx));
            Assert.IsTrue(fx.enabled);
            Assert.AreEqual(2, fx.Staged.OverlayCount);
        }

        [Test]
        public void TwelveGuns_LocalAndRemote_AllLayered_AtMostThreeVoices()
        {
            float[] distances = { 10f, 60f, 160f, 400f };
            for (int i = 0; i < TwelveGuns.Length; i++)
            {
                Assert.IsTrue(_engine.PlayGunshotLayered(TwelveGuns[i], null, true, false, TwelveClasses[i], double.NaN), TwelveGuns[i]);
                GunShotReport r = _engine.LastGunShot;
                Assert.IsTrue(r.Body && r.Tail && r.Mech, TwelveGuns[i] + " mình");
                Assert.LessOrEqual(r.Voices, 3);
                foreach (float d in distances)
                {
                    ReleaseAll();
                    int before = _engine.Voices.Count;
                    Assert.IsTrue(_engine.PlayGunshotLayered(TwelveGuns[i], new Vector3(0f, 0f, d), false, false, TwelveClasses[i], double.NaN));
                    if (d >= GunSound.HearingRange(TwelveClasses[i], false))
                    {
                        Assert.AreEqual(before, _engine.Voices.Count, TwelveGuns[i] + " ngoài tầm @" + d);
                        continue;
                    }
                    r = _engine.LastGunShot;
                    // AUD-OVERHAUL: sát mép tầm nghe (400 m) đuôi vang Distant dưới −50 dBFS bị bỏ lúc nhận (không giữ voice vô ích).
                    Assert.GreaterOrEqual(r.Voices, d >= 400f ? 1 : 2, TwelveGuns[i] + " @" + d);
                    Assert.LessOrEqual(r.Voices, 3, TwelveGuns[i] + " @" + d);
                    Assert.AreEqual(r.Voices, _engine.Voices.Count - before);
                    Assert.IsFalse(r.Mech, "người khác không có lớp cơ khí");
                    Assert.AreEqual(d < 40f, r.Thump, TwelveGuns[i] + " thump trong 40 m @" + d);
                    Assert.AreEqual(AudioMath.SpeedOfSoundDelay(d), r.Delay, 1e-5f, "trễ d/343");
                }
                ReleaseAll();
            }
        }

        [Test]
        public void Remote_NearFarCrossfade_Between100And220m()
        {
            _engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, 60f), false, false, "ar", 47);
            Assert.IsTrue(_engine.LastGunShot.Body);
            Assert.IsFalse(_engine.LastGunShot.Distant);
            ReleaseAll();

            _engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, 160f), false, false, "ar", 47);
            GunShotReport r = _engine.LastGunShot;
            Assert.IsTrue(r.Body && r.Distant && r.Tail);
            Assert.AreEqual(3, r.Voices);
            Assert.AreEqual(1f, r.NearWeight * r.NearWeight + r.FarWeight * r.FarWeight, 1e-4f);
            Assert.AreEqual(1, SourcesWithClip("gun_distant").Count);
            ReleaseAll();

            _engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, 300f), false, false, "ar", 47);
            r = _engine.LastGunShot;
            Assert.IsFalse(r.Body);
            Assert.IsTrue(r.Distant && r.Tail);
            ReleaseAll();

            // Không có bước nhảy: mức thân + xa thay đổi liên tục qua khoảng chuyển.
            float prev = -1f;
            for (float d = 90f; d <= 230f; d += 5f)
            {
                _engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, d), false, false, "ar", 47);
                r = _engine.LastGunShot;
                float sum = r.BodyVolume + r.DistantVolume;
                if (prev > 0f) Assert.Less(Mathf.Abs(sum - prev) / prev, 0.25f, "nhảy mức ở " + d);
                prev = sum;
                ReleaseAll();
            }
        }

        [Test]
        public void SourceEnvironment_PicksTail_AndIndoorAddsEarlyReflectionsAndWallEchoes()
        {
            var expect = new Dictionary<Acoustic, string>
            {
                { Acoustic.Open, "gun_tail_open" },
                { Acoustic.Hilltop, "gun_tail_hilltop" },
                { Acoustic.Forest, "gun_tail_forest" },
                { Acoustic.Urban, "gun_tail_urban" },
                { Acoustic.Indoor, "gun_tail_indoor" },
            };
            foreach (KeyValuePair<Acoustic, string> kv in expect)
            {
                _engine.GunEnvironmentOverride = kv.Key;
                _engine.PlayGunshotLayered("m416", new Vector3(0f, 0f, 30f), false, false, "ar", 41);
                Assert.AreEqual(kv.Key, _engine.LastGunShot.Env);
                Assert.AreEqual(kv.Value, _engine.LastGunShot.TailGroup, kv.Key.ToString());
                ReleaseAll();
            }

            // Trong nhà, vách cách 10 m: 3 phản xạ sớm (7, 16, 27 ms) + tiếng dội vách sau đúng 2·10/343 s.
            double inf = double.PositiveInfinity;
            _engine.GunEnvironmentOverride = Acoustic.Indoor;
            _engine.GunWallsOverride = new[] { 10.0, inf, inf, inf, inf, inf, inf, inf };
            _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
            GunShotReport r = _engine.LastGunShot;
            Assert.AreEqual(4, r.Taps);
            Assert.AreEqual(0.007f, r.TapDelays[0], 1e-6f);
            Assert.AreEqual(0.016f, r.TapDelays[1], 1e-6f);
            Assert.AreEqual(0.027f, r.TapDelays[2], 1e-6f);
            Assert.AreEqual(2f * 10f / 343f, r.TapDelays[3], 1e-6f);
            ReleaseAll();

            // Phố: dội vách, không có phản xạ sớm.
            _engine.GunEnvironmentOverride = Acoustic.Urban;
            _engine.GunWallsOverride = new[] { 6.0, inf, 18, inf, inf, inf, 30, inf };
            _engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, 20f), false, false, "ar", 47);
            r = _engine.LastGunShot;
            Assert.AreEqual(3, r.Taps);
            Assert.AreEqual(12f / 343f, r.TapDelays[0], 1e-6f);
            Assert.AreEqual(36f / 343f, r.TapDelays[1], 1e-6f);
            Assert.AreEqual(60f / 343f, r.TapDelays[2], 1e-6f);
        }

        [Test]
        public void BigGunFar_GetsHillEcho_OnHeavyTail()
        {
            _engine.PlayGunshotLayered("awm", new Vector3(0f, 0f, 150f), false, false, "sniper", 105);
            GunShotReport r = _engine.LastGunShot;
            Assert.IsTrue(r.HillEcho);
            Assert.AreEqual("gun_tail_open_heavy", r.TailGroup);
            ReleaseAll();
            _engine.PlayGunshotLayered("m416", new Vector3(0f, 0f, 150f), false, false, "ar", 41);
            Assert.IsFalse(_engine.LastGunShot.HillEcho);
            ReleaseAll();
            _engine.GunEnvironmentOverride = Acoustic.Hilltop;
            _engine.PlayGunshotLayered("awm", new Vector3(0f, 0f, 150f), false, false, "sniper", 105);
            Assert.IsFalse(_engine.LastGunShot.HillEcho, "đỉnh đồi không có gì dội lại");
        }

        [Test]
        public void LocalBurst_TailIsSmaller_AndPitchVaries()
        {
            _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
            float first = _engine.LastGunShot.TailVolume;
            var pitches = new HashSet<float>();
            for (int i = 0; i < 6; i++)
            {
                Advance(0.1);
                _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
                foreach (AudioSource s in SourcesWithClip("gun_556")) pitches.Add(s.pitch);
            }
            Assert.Less(_engine.LastGunShot.TailVolume, first * 0.75f, "liên thanh: đuôi × 0,6");
            Assert.Greater(pitches.Count, 3, "mỗi phát lệch cao độ");
        }

        [Test]
        public void Suppressed_Remote_UsesSuppressedSample_ShortRange_NoCrossfade()
        {
            Assert.IsTrue(_engine.PlayGunshotLayered("m416", new Vector3(0f, 0f, 60f), false, true, "ar", 41));
            GunShotReport r = _engine.LastGunShot;
            Assert.IsTrue(r.Body);
            Assert.IsFalse(r.Distant);
            Assert.AreEqual(1, SourcesWithClip("gun_suppressed").Count);
            ReleaseAll();
            int before = _engine.Voices.Count;
            Assert.IsTrue(_engine.PlayGunshotLayered("m416", new Vector3(0f, 0f, 150f), false, true, "ar", 41));
            Assert.AreEqual(before, _engine.Voices.Count, "giảm thanh ngoài 1/4 tầm: không nghe");
        }

        [Test]
        public void LabToken_ForcesEnvironment()
        {
            _engine.GunEnvironmentOverride = null;
            Assert.IsTrue(_engine.PlayGunshot("kar98k@urban", new Vector3(0f, 0f, 40f), isLocal: false));
            Assert.AreEqual(Acoustic.Urban, _engine.LastGunShot.Env);
            Assert.AreEqual("kar98k", _engine.LastGunShot.WeaponId);
            Assert.Greater(_engine.LastGunShot.Taps, 0);
        }

        [Test]
        public void RepeatedShots_DoNotAllocate()
        {
            // Làm nóng: giải mã mẫu cơ khí / thump, gắn GunLayerFx lên các voice.
            for (int i = 0; i < 40; i++)
            {
                _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
                _engine.PlayGunshotLayered("akm", new Vector3(5f, 0f, 30f + i), false, false, "ar", 47);
                Advance(0.1);
            }
            ReleaseAll();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30; i++)
            {
                _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
                _engine.PlayGunshotLayered("akm", new Vector3(5f, 0f, 30f + i), false, false, "ar", 47);
                Advance(0.1);
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Debug.Log($"[GunAudioTests] 60 phát cấp phát {bytes} byte");
            Assert.Less(bytes, 60 * 64, "không cấp phát mỗi phát (cho phép vài byte lặt vặt của Editor)");
        }

        // ------------------------------------------------------------ đạn bay

        [Test]
        public void Flyby_SupersonicCracks_SubsonicOnlyWhizzesClose()
        {
            Assert.IsTrue(_engine.PlayBulletFlyby(new Vector3(8f, 0f, 0f), 8f, 0.05f, 900f, true));
            Assert.AreEqual(1, SourcesWithClip("bullet_crack").Count);
            ReleaseAll();
            Assert.IsFalse(_engine.PlayBulletFlyby(new Vector3(8f, 0f, 0f), 8f, 0.05f, 300f, false), "cận âm ở 8 m: im");
            Assert.IsTrue(_engine.PlayBulletFlyby(new Vector3(2f, 0f, 0f), 2f, 0.05f, 300f, false));
            Assert.AreEqual(1, SourcesWithClip("bullet_whiz").Count);
            ReleaseAll();
            // Sát tai: thêm lớp "chát" trong cùng voice.
            int before = _engine.Voices.Count;
            Assert.IsTrue(_engine.PlayBulletFlyby(new Vector3(0.5f, 0f, 0f), 0.5f, 0f, 900f, true));
            Assert.AreEqual(1, _engine.Voices.Count - before);
            AudioSource s = SourcesWithClip("bullet_crack")[0];
            Assert.IsTrue(s.TryGetComponent(out GunLayerFx fx));
            Assert.AreEqual(2, fx.Staged.OverlayCount, "rít + chát");
            // API cũ (AudioLab): cận âm sát tai giờ cũng có tiếng.
            ReleaseAll();
            Assert.IsTrue(_engine.PlayBulletWhiz(new Vector3(1.5f, 0f, 0f), 1.5f, 0f, supersonic: false));
        }

        // ------------------------------------------------------------ thao tác súng

        [Test]
        public void Kar98k_OneBoltAfterEveryShot_M416None()
        {
            for (int shot = 0; shot < 3; shot++)
            {
                Assert.IsTrue(_engine.ScheduleGunAfterShot(AudioEngine.LocalShotFoleyOwner, "sniper", false, null));
                Advance(0.3);
                Assert.AreEqual(0, SourcesWithClip("mech_bolt").Count, "chưa tới 0,45 s");
                Advance(0.2);
                Assert.AreEqual(1, SourcesWithClip("mech_bolt").Count, "phát " + shot);
                Assert.AreEqual(0, _engine.PendingFoleyCount);
                ReleaseAll();
            }
            Assert.IsFalse(_engine.ScheduleGunAfterShot(AudioEngine.LocalShotFoleyOwner, "ar", false, null));
            Assert.IsTrue(_engine.ScheduleGunAfterShot(AudioEngine.LocalShotFoleyOwner, "shotgun", true, null));
            Advance(0.25);
            Assert.AreEqual(1, SourcesWithClip("mech_pump").Count);
        }

        [Test]
        public void Reload_PhasesPlayInOrder_CancelStopsRest_RemoteOnlyWhenNear()
        {
            Assert.AreEqual(3, _engine.ScheduleGunReload(AudioEngine.LocalFoleyOwner, "ar", 2.4, 0, false, 2.4, 0, null));
            Advance(0.35);
            Assert.AreEqual(1, SourcesWithClip("mech_mag").Count, "tháo băng ở 0,12");
            Assert.AreEqual(2, _engine.PendingFoleyCount);
            Advance(1.4);
            Assert.GreaterOrEqual(SourcesWithClip("mech_mag").Count, 1, "lắp băng ở 0,70");
            Assert.AreEqual(1, _engine.PendingFoleyCount, "còn kéo khoá");
            _engine.CancelGunFoley(AudioEngine.LocalFoleyOwner);
            Assert.AreEqual(0, _engine.PendingFoleyCount);

            // Người khác: trong 28 m thì nghe, xa hơn thì bỏ.
            Assert.Greater(_engine.ScheduleGunReload(99, "lmg", 5, 0, false, 5, 0, new Vector3(0f, 0f, 12f)), 0);
            Assert.AreEqual(0, _engine.ScheduleGunReload(100, "lmg", 5, 0, false, 5, 0, new Vector3(0f, 0f, 60f)));
            Advance(0.5);
            Assert.AreEqual(1, SourcesWithClip("mech_lmg_cover").Count);
            Assert.AreEqual(1f, SourcesWithClip("mech_lmg_cover")[0].spatialBlend, "tiếng người khác có vị trí");
        }

        // ------------------------------------------------------------ DSP

        [Test]
        public void GunLayerFx_TapsAndOverlays_AreSampleAccurate()
        {
            var go = new GameObject("FxTest", typeof(AudioSource));
            try
            {
                GunLayerFx fx = go.AddComponent<GunLayerFx>();
                fx.SetSampleRateForTesting(48000);
                var spec = new GunLayerSpec();
                spec.Clear();
                Assert.IsTrue(spec.AddTap(0.01f, 0.5f, 0f, 30000f));
                var pcm = new GunPcm(new[] { 1f, 1f, 1f, 1f, 0f }, 48000);
                Assert.IsTrue(spec.AddOverlay(pcm, 1f, 0.25f, 0f));
                fx.Configure(spec);

                // Xung đơn vị ở mẫu 0 (stereo): tiếng dội ra đúng ở mẫu 480, lớp trộn thêm ở 4 mẫu đầu.
                var data = new float[2 * 1024];
                data[0] = 1f;
                data[1] = 1f;
                fx.Process(data, 2);
                Assert.AreEqual(1.25f, data[0], 1e-6f);
                Assert.AreEqual(0.25f, data[2], 1e-6f);
                Assert.AreEqual(0f, data[2 * 4], 1e-6f);
                Assert.AreEqual(0.5f, data[2 * 480], 1e-6f);
                Assert.AreEqual(0.5f, data[2 * 480 + 1], 1e-6f);
                Assert.AreEqual(0f, data[2 * 481], 1e-6f);

                // Cấu hình lại (voice dùng lại): vòng đệm xoá, không còn tiếng cũ.
                spec.Clear();
                fx.Configure(spec);
                Array.Clear(data, 0, data.Length);
                fx.Process(data, 2);
                for (int i = 0; i < data.Length; i++) Assert.AreEqual(0f, data[i]);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void OtherSounds_DisableGunFx_OnReusedVoices()
        {
            for (int i = 0; i < 12; i++) _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
            ReleaseAll();
            for (int i = 0; i < 40; i++) _engine.PlaySample("impact_dirt", new Vector3(i, 0f, 5f), 0.5f);
            foreach (AudioSource s in _engine.GetPoolSources())
            {
                if (s == null || !s.gameObject.activeSelf || s.clip == null || !s.clip.name.StartsWith("impact_dirt", StringComparison.Ordinal)) continue;
                if (s.TryGetComponent(out GunLayerFx fx)) Assert.IsFalse(fx.enabled, s.name);
                Assert.AreEqual(0f, s.spread);
            }
        }
    }
}
