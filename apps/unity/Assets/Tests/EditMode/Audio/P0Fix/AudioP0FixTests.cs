using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Mix;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Audio.P0Fix
{
    /// <summary>
    /// AUD-P0-FIX (lỗi chủ dự án 11/12 16:15: súng mình bắn đơn lúc có lúc không, sấy mất tiếng nổ chỉ còn tiếng trầm "bịt bịt bịt"):
    /// kênh riêng 6 nguồn cố định cho súng mình (không SetActive / limiter / ngân sách / thu hồi), cắt sẵn đoạn im đầu mẫu thay vì seek
    /// timeSamples, GunLayerFx không khoá và không bỏ khối đệm, thump chỉ là lớp phụ của thân, compressor Master nới, nhóm voice cho
    /// MỌI clip súng / nổ / xe (không còn Other), mỗi khẩu một mẫu.
    /// </summary>
    public sealed class AudioP0FixTests
    {
        private const string MixerPath = "Assets/Audio/TenTides.mixer";
        private const float Dt = 1f / 60f;

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            Assert.IsNotNull(library);
            _go = new GameObject("AudioP0FixTests");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(33));
            _engine.SetWorldProbe(null);
            _engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
            _engine.GunEnvironmentOverride = Acoustic.Open;
        }

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            _go = null;
        }

        private void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
            {
                _now += Dt;
                _engine.Tick(_now, Dt);
            }
        }

        // ------------------------------------------------------------------ A. kênh riêng súng mình

        [Test]
        public void SelfChannel_SixBodyLanes_FixedAtInit_ActivePriority0_FxAttached()
        {
            SelfGunChannel g = _engine.SelfGun;
            Assert.IsNotNull(g);
            Assert.AreEqual(6, SelfGunChannel.BodyLanes);
            Assert.AreEqual(6, SelfGunChannel.LaneCount(SelfLaneKind.Body));
            Assert.AreEqual(SelfGunChannel.BodyLanes + SelfGunChannel.TailLanes + SelfGunChannel.ReflectionLanes, g.Count);
            int bodies = 0;
            for (int i = 0; i < g.Count; i++)
            {
                SelfGunLane l = g.Lanes[i];
                Assert.IsTrue(l.Source.gameObject.activeSelf, "luôn activeSelf");
                Assert.AreEqual(0, l.Source.priority, "priority 0");
                Assert.IsNotNull(l.Fx, "GunLayerFx gắn sẵn lúc khởi tạo");
                Assert.IsTrue(l.Fx.enabled);
                Assert.AreEqual(0f, l.Source.spatialBlend, "2D");
                if (l.Kind == SelfLaneKind.Body) bodies++;
            }
            Assert.AreEqual(6, bodies);
            Assert.GreaterOrEqual(SelfGunChannel.TailLanes + SelfGunChannel.ReflectionLanes, 4, "đuôi / dội có kênh riêng nhỏ");
        }

        [Test]
        public void SelfShots_NeverTouchSetActive_NeverAddComponent_NeverEnterLimiterOrPool()
        {
            var comps = new Dictionary<AudioSource, int>();
            foreach (AudioSource s in _engine.GetSelfLaneSources()) comps[s] = s.GetComponents<Component>().Length;
            int limiterBefore = _engine.Voices.Count;
            int serialBefore = (int)_engine.VoiceSerial;
            for (int i = 0; i < 40; i++)
            {
                Assert.IsTrue(_engine.PlayGunshotLayered("m416", null, true, false, "ar", 41));
                Assert.IsTrue(_engine.LastGunShot.Body, "phát " + i);
                Step(6);
                foreach (AudioSource s in _engine.GetSelfLaneSources())
                {
                    Assert.IsTrue(s.gameObject.activeSelf, "SetActive(false) trên nguồn súng mình, phát " + i);
                    Assert.AreEqual(comps[s], s.GetComponents<Component>().Length, "AddComponent lúc bắn");
                    Assert.AreEqual(0, s.priority);
                }
            }
            Assert.AreEqual(limiterBefore, _engine.Voices.Count, "súng mình không qua VoiceLimiter");
            Assert.Greater((int)_engine.VoiceSerial, serialBefore);
            foreach (AudioSource s in _engine.GetPoolSources())
            {
                Assert.IsFalse(s.clip != null && s.clip.name.StartsWith("gun_556", StringComparison.Ordinal), "thân súng mình lọt vào bể chung");
            }
        }

        [Test]
        public void SelfFire_TenPerSecond_30Shots_NoHardCut_NoDrop_NoRejection()
        {
            _engine.ResetVoiceStats();
            for (int i = 0; i < 30; i++)
            {
                Assert.IsTrue(_engine.PlayGunshotLayered("akm", null, true, false, "ar", 42));
                GunShotReport r = _engine.LastGunShot;
                Assert.IsTrue(r.Body && r.Tail, "phát " + i);
                SelfGunLane lane = _engine.LastSelfBodyLane;
                Assert.IsNotNull(lane);
                Assert.IsTrue(lane.Busy);
                Assert.IsNotNull(lane.Source.clip, "phát " + i);
                Assert.LessOrEqual(_engine.SelfGun.BusyCount(SelfLaneKind.Body, false), SelfGunChannel.BodyLanes);
                Step(6);
            }
            SelfGunChannel g = _engine.SelfGun;
            Assert.AreEqual(30, g.Started[(int)SelfLaneKind.Body]);
            Assert.AreEqual(0, g.HardCuts[(int)SelfLaneKind.Body], g.StatsLine());
            Assert.AreEqual(0, g.HardCuts[(int)SelfLaneKind.Tail], g.StatsLine());
            Assert.AreEqual(0, g.Dropped);
            Assert.AreEqual(0, _engine.VoiceStats.Rejected[(int)VoicePriority.Self]);
            Assert.AreEqual(0, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Self]);
            Assert.Greater(g.SoftCuts[(int)SelfLaneKind.Body], 0, "đầy 6 nguồn thì voice cũ nhất phải mờ dần nhường chỗ");
        }

        [Test]
        public void SelfFire_TwentyPerSecond_StillNoHardCuts()
        {
            for (int i = 0; i < 40; i++)
            {
                _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
                Step(3);
            }
            SelfGunChannel g = _engine.SelfGun;
            Assert.AreEqual(0, g.HardCuts[0] + g.HardCuts[1], g.StatsLine());
        }

        [Test]
        public void SelfChannel_CutFade_AtMostFiveMs_AndRampIsMonotonic()
        {
            Assert.LessOrEqual(SelfGunChannel.CutFadeSeconds, 0.005f);
            Assert.Less(SelfGunChannel.CutFadeSeconds + 0.02, 0.03, "trả nguồn sau mờ dần + 1 khối DSP");

            var go = new GameObject("FadeFx", typeof(AudioSource));
            try
            {
                GunLayerFx fx = go.AddComponent<GunLayerFx>();
                fx.SetSampleRateForTesting(48000);
                var spec = new GunLayerSpec();
                spec.Clear();
                fx.Configure(spec);
                fx.BeginFadeOut(SelfGunChannel.CutFadeSeconds);
                var data = new float[2 * 480];
                for (int i = 0; i < data.Length; i++) data[i] = 1f;
                fx.Process(data, 2);
                Assert.AreEqual(1f, data[0], 1e-4f, "bắt đầu từ nguyên mức, không nhảy");
                for (int f = 1; f < 480; f++)
                {
                    Assert.LessOrEqual(data[2 * f], data[2 * (f - 1)] + 1e-6f, "mờ dần đơn điệu, khung " + f);
                    Assert.AreEqual(data[2 * f], data[2 * f + 1], 1e-6f);
                }
                Assert.AreEqual(0f, data[2 * 240], 1e-4f, "5 ms = 240 mẫu ở 48 kHz: tắt hẳn");
                Assert.AreEqual(0f, data[2 * 479]);
                // Cấu hình mới (phát kế tiếp trên nguồn này) huỷ mờ dần.
                fx.Configure(spec);
                for (int i = 0; i < data.Length; i++) data[i] = 1f;
                fx.Process(data, 2);
                Assert.AreEqual(1f, data[2 * 479], 1e-6f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SelfTailAndBody_NotStolenByPoolFlood()
        {
            _engine.ResetVoiceStats();
            // Ngập bể chung: 40 người bắn gần + nổ.
            for (int i = 0; i < 40; i++)
            {
                _engine.PlayGunshotLayered("akm", new Vector3(10f + i, 0f, 20f + i), false, false, "ar", double.NaN);
                if (i % 5 == 0) _engine.PlayExplosion(new Vector3(30f + i, 0f, 30f), "frag");
            }
            int stolenBefore = _engine.VoiceStats.StolenVictims[(int)VoicePriority.Self] + _engine.VoiceStats.StolenVictims[(int)VoicePriority.Vital];
            for (int i = 0; i < 10; i++)
            {
                _engine.PlayGunshotLayered("m416", null, true, false, "ar", 41);
                Assert.IsTrue(_engine.LastGunShot.Body, "thân phát " + i + " mất khi bể chung đầy");
                Assert.IsTrue(_engine.LastGunShot.Tail, "đuôi phát " + i + " mất khi bể chung đầy");
                Step(6);
            }
            Assert.AreEqual(0, _engine.VoiceStats.Rejected[(int)VoicePriority.Self]);
            Assert.AreEqual(0, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Self]);
            Assert.AreEqual(stolenBefore, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Self] + _engine.VoiceStats.StolenVictims[(int)VoicePriority.Vital], "không cướp tiếng Vital / Self");
            Assert.Greater(_engine.SelfGun.BusyCount(SelfLaneKind.Tail), 0);
        }

        [Test]
        public void SelfShots_NotCulledByLoudnessWindow_OrReclaimedAsQuiet()
        {
            _engine.MixOptions.LoudnessWindow = true;
            _engine.SetMixEnvironmentOverride(MixEnv.Open);
            // Nổ rất to ngay trước (đỉnh cửa sổ độ to cao): súng mình phải vẫn phát, không bị bỏ.
            _engine.PlayExplosion(new Vector3(0f, 0f, 5f), "frag");
            _engine.ResetVoiceStats();
            for (int i = 0; i < 20; i++)
            {
                _engine.PlayGunshotLayered("akm", null, true, false, "ar", 42);
                Assert.IsTrue(_engine.LastGunShot.Body);
                Step(6);
            }
            Assert.AreEqual(0, _engine.VoiceStats.CulledByPrio[(int)VoicePriority.Self]);
            Assert.AreEqual(0, _engine.VoiceStats.Reclaimed, "thu hồi dưới −50 dBFS không áp cho kênh riêng");
            Assert.AreEqual(0, _engine.VoiceStats.BudgetRejected);
        }

        [Test]
        public void SelfChannel_SuppressionDuck_StillAppliesToLaneVolume()
        {
            _engine.PlayGunshotLayered("akm", null, true, false, "ar", 42);
            SelfGunLane lane = _engine.LastSelfBodyLane;
            float v0 = lane.Source.volume;
            Assert.Greater(v0, 0f);
            _engine.NotifySuppressed(0.5f, 0f);
            Step(10);
            Assert.Less(_engine.SuppressionGain, 1f);
            Assert.Less(lane.Source.volume, v0, "bị áp chế thì nguồn thân hạ theo hệ số chung");
        }

        [Test]
        public void SelfChannel_ReleasedLanes_AreClearedAndStayActive()
        {
            _engine.PlayGunshotLayered("akm", null, true, false, "ar", 42);
            Assert.IsTrue(_engine.LastSelfBodyLane.Fx.Staged.OverlayCount > 0);
            Step(60 * 10); // 10 s: mọi mẫu hết
            SelfGunChannel g = _engine.SelfGun;
            for (int i = 0; i < g.Count; i++)
            {
                SelfGunLane l = g.Lanes[i];
                Assert.IsFalse(l.Busy, l.Source.name);
                Assert.IsNull(l.Source.clip);
                Assert.IsTrue(l.Source.gameObject.activeSelf, "không SetActive(false) khi trả nguồn");
                Assert.AreEqual(0, l.Fx.Staged.OverlayCount, "thump / cơ khí của phát cũ không được sót lại");
                Assert.AreEqual(0, l.Fx.Staged.TapCount);
            }
            Assert.AreEqual(0, g.InactiveSeen);
        }

        [Test]
        public void StatsLine_PrintsSelfBodyChannelNumbers()
        {
            AudioEngine.StatsEnabled = false;
            _engine.PlayGunshotLayered("akm", null, true, false, "ar", 42);
            string line = _engine.VoiceStatsLine();
            StringAssert.Contains("selfGun", line);
            StringAssert.Contains("cắt cứng", line);
            StringAssert.Contains("thân 1/6", line);
            Assert.AreEqual(1, _engine.LocalShotSerial);
        }

        // ------------------------------------------------------------------ B. cắt sẵn đoạn im đầu, không seek

        [Test]
        public void TrimmedGunClips_OnsetUnderOneMillisecond_ForEveryTableClip()
        {
            int trimmedClips = 0;
            var seen = new HashSet<AudioClip>();
            foreach (GunSampleChoice c in GunSampleTable.All)
            {
                CheckTrim(_engine.Bank.PickNamed(c.BodyGroup, c.BodyClip), seen, ref trimmedClips);
                CheckTrim(_engine.Bank.PickNamed(GunSampleTable.FarGroup, c.FarClip), seen, ref trimmedClips);
                CheckTrim(_engine.Bank.PickNamed(GunSampleTable.SuppressedGroup, c.SuppressedClip), seen, ref trimmedClips);
            }
            Assert.GreaterOrEqual(seen.Count, 15);
            Assert.GreaterOrEqual(trimmedClips, 5, "ít nhất vài mẫu thật sự có đoạn im đầu để cắt");
        }

        private static void CheckTrim(AudioClip orig, HashSet<AudioClip> seen, ref int trimmedClips)
        {
            Assert.IsNotNull(orig);
            if (!seen.Add(orig)) return;
            int lead = SampleLoudness.Shared.LeadSamples(orig);
            AudioClip t = GunClipTrim.Shared.Trimmed(orig);
            Assert.IsNotNull(t);
            Assert.AreEqual(orig.name, t.name, "giữ tên clip gốc");
            int onset = GunClipTrim.OnsetFrames(t);
            Assert.GreaterOrEqual(onset, 0, orig.name);
            Assert.LessOrEqual(onset, orig.frequency / 1000, $"{orig.name}: onset {onset} khung > 1 ms");
            if (lead > 0)
            {
                trimmedClips++;
                Assert.AreNotSame(orig, t);
                Assert.AreEqual(orig.samples - lead, t.samples, orig.name);
                Assert.AreEqual(orig.channels, t.channels);
                Assert.AreEqual(orig.frequency, t.frequency);
            }
            else
            {
                Assert.AreSame(orig, t, "không có đoạn im thì dùng nguyên clip");
            }
            Assert.AreSame(t, GunClipTrim.Shared.Trimmed(orig), "cache: không dựng lại mỗi phát");
        }

        [Test]
        public void RemoteBodyShot_PlaysTrimmedClip_TimeSamplesZero()
        {
            Assert.IsTrue(_engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, 30f), false, false, "ar", 42));
            AudioSource s = _engine.LastStartedSource(VoicePriority.Combat);
            Assert.IsNotNull(s);
            Assert.AreEqual("gun_762_156073_v1", s.clip.name);
            Assert.AreEqual(0, s.timeSamples, "không seek trước Play");
            Assert.LessOrEqual(GunClipTrim.OnsetFrames(s.clip), s.clip.frequency / 1000);
            AudioClip orig = _engine.Bank.PickNamed("gun_762", "gun_762_156073_v1");
            Assert.LessOrEqual(s.clip.samples, orig.samples); // W28: bản dẫn xuất .wav không có đoạn im đầu nên không cần cắt
        }

        [Test]
        public void SelfBodyShot_PlaysTrimmedClip_NoSeek()
        {
            _engine.PlayGunshotLayered("akm", null, true, false, "ar", 42);
            SelfGunLane lane = _engine.LastSelfBodyLane;
            Assert.AreEqual("gun_762_156073_v1", lane.Source.clip.name);
            Assert.AreEqual(0, lane.Source.timeSamples);
            Assert.LessOrEqual(GunClipTrim.OnsetFrames(lane.Source.clip), lane.Source.clip.frequency / 1000);
        }

        // ------------------------------------------------------------------ C. GunLayerFx không khoá, không bỏ khối đệm

        [Test]
        public void GunLayerFx_NoLockInAudioPath_NeverDropsABlock_WhileConfigureRaces()
        {
            var go = new GameObject("RaceFx", typeof(AudioSource));
            try
            {
                GunLayerFx fx = go.AddComponent<GunLayerFx>();
                fx.SetSampleRateForTesting(48000);
                var a = new GunLayerSpec();
                a.Clear();
                a.HostGain = 2f;
                var b = new GunLayerSpec();
                b.Clear();
                b.HostGain = 3f;
                fx.Configure(a);

                int stop = 0, blocks = 0, bad = 0;
                var worker = new Thread(() =>
                {
                    var data = new float[2 * 512];
                    while (Volatile.Read(ref stop) == 0)
                    {
                        for (int i = 0; i < data.Length; i++) data[i] = 1f;
                        fx.Process(data, 2);
                        float first = data[0], last = data[data.Length - 1];
                        // Mỗi khối phải được xử lý TRỌN với một trong hai cấu hình (2× hoặc 3×), không bao giờ 1× (cấu hình cũ chưa nhận) hay 0.
                        if (!(Mathf.Abs(first - 2f) < 1e-5f || Mathf.Abs(first - 3f) < 1e-5f) || Mathf.Abs(first - last) > 1e-5f) Interlocked.Increment(ref bad);
                        Interlocked.Increment(ref blocks);
                    }
                });
                worker.Start();
                for (int i = 0; i < 20000; i++) fx.Configure((i & 1) == 0 ? b : a);
                Thread.Sleep(20);
                Volatile.Write(ref stop, 1);
                worker.Join();

                Assert.Greater(blocks, 10, "luồng âm thanh giả có chạy");
                Assert.AreEqual(0, bad, "có khối đệm bị bỏ / xử lý bằng cấu hình cũ giữa chừng");
                Assert.AreEqual(20001, fx.ConfigCount);
                Assert.GreaterOrEqual(fx.AppliedCount, 1);
                Assert.AreEqual(blocks, fx.BlocksProcessed);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void GunLayerFx_Source_HasNoMonitorOrLock()
        {
            string path = Path.Combine(Application.dataPath, "Scripts/Audio/Guns/GunLayerFx.cs");
            string text = File.ReadAllText(path);
            StringAssert.DoesNotContain("Monitor.", text);
            StringAssert.DoesNotContain("lock (", text);
            StringAssert.Contains("Interlocked.Exchange", text);
        }

        [Test]
        public void Thump_IsOverlayOfBody_NeverPlaysAlone()
        {
            var go = new GameObject("ThumpFx", typeof(AudioSource));
            try
            {
                GunLayerFx fx = go.AddComponent<GunLayerFx>();
                fx.SetSampleRateForTesting(48000);
                var spec = new GunLayerSpec();
                spec.Clear();
                var thump = new GunPcm(new[] { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f }, 48000);
                Assert.IsTrue(spec.AddOverlay(thump, 1f, 0.5f, 0f));
                fx.Configure(spec);

                // Thân im (voice chưa có tiếng): thump không được tự phát.
                var silent = new float[2 * 256];
                for (int block = 0; block < 4; block++)
                {
                    fx.Process(silent, 2);
                    for (int i = 0; i < silent.Length; i++) Assert.AreEqual(0f, silent[i], "thump phát một mình ở khối " + block);
                }

                Assert.AreEqual(0, fx.OnsetCount, "chưa có tiếng thân nào chảy vào bộ lọc");

                // Thân có tiếng từ khung 10: thump bắt đầu đúng khung đó, cùng voice.
                var withBody = new float[2 * 256];
                for (int f = 10; f < 20; f++) { withBody[2 * f] = 0.25f; withBody[2 * f + 1] = 0.25f; }
                fx.Process(withBody, 2);
                for (int f = 0; f < 10; f++) Assert.AreEqual(0f, withBody[2 * f], "thump trước thân ở khung " + f);
                Assert.AreEqual(0.25f + 0.5f, withBody[2 * 10], 1e-6f);
                Assert.AreEqual(0.25f + 0.5f, withBody[2 * 15], 1e-6f);
                Assert.AreEqual(1, fx.OnsetCount);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void LocalShot_ThumpAndMech_RideTheBodyLane_NotTailNotAnotherVoice()
        {
            _engine.PlayGunshotLayered("akm", null, true, false, "ar", 42);
            GunShotReport r = _engine.LastGunShot;
            Assert.IsTrue(r.Thump && r.Mech);
            SelfGunLane body = _engine.LastSelfBodyLane;
            Assert.AreEqual(2, body.Fx.Staged.OverlayCount, "cơ khí + thump trên thân");
            for (int i = 0; i < _engine.SelfGun.Count; i++)
            {
                SelfGunLane l = _engine.SelfGun.Lanes[i];
                if (l == body || !l.Busy) continue;
                Assert.AreEqual(0, l.Fx.Staged.OverlayCount, "lớp thump / cơ khí chỉ nằm trên voice thân: " + l.Source.name);
            }
        }

        // ------------------------------------------------------------------ D. compressor Master

        [Test]
        public void MasterCompressor_RelaxedInEverySnapshot()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "Audio/TenTides.mixer"));
            float[] thr = Values(text, "e3003258441334d3eb80a65cb826bfee");
            float[] atk = Values(text, "c50d08a03b42d47718a72110d4eb493d");
            float[] rel = Values(text, "c66e48662044648a58c3346c82b1badd");
            Assert.GreaterOrEqual(thr.Length, 8, "một giá trị mỗi snapshot");
            Assert.AreEqual(thr.Length, atk.Length);
            Assert.AreEqual(thr.Length, rel.Length);
            foreach (float t in thr) Assert.GreaterOrEqual(t, -3f, "Threshold −2 dB (trước −6)");
            foreach (float a in atk) Assert.GreaterOrEqual(a, 15f, "Attack ≥ 15 ms (trước 10)");
            foreach (float r in rel) Assert.LessOrEqual(r, 70f, "Release ~60 ms (trước 120)");
        }

        private static float[] Values(string yaml, string guid)
        {
            var list = new List<float>();
            foreach (Match m in Regex.Matches(yaml, @"^\s{4}" + guid + @":\s*(-?[0-9.]+)\s*$", RegexOptions.Multiline))
            {
                list.Add(float.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            }
            return list.ToArray();
        }

        // ------------------------------------------------------------------ E. nhóm voice

        [Test]
        public void EverySampleGroup_OfGunsExplosionsVehicles_IsBudgeted_NeverOther()
        {
            int scanned = 0;
            foreach (string group in _engine.Bank.GroupNames)
            {
                if (!VoiceBudget.MustBeBudgeted(group)) continue;
                scanned++;
                VoiceCategory c = VoiceBudget.CategoryOfGroup(group);
                Assert.AreNotEqual(VoiceCategory.Other, c, group);
                Assert.Greater(VoiceBudget.Cap(c), 0, group + " cần trần");
                if (group.StartsWith("gun_", StringComparison.Ordinal) || group.StartsWith("mech_", StringComparison.Ordinal)
                    || group.StartsWith("launcher_", StringComparison.Ordinal) || group.StartsWith("missile_", StringComparison.Ordinal))
                {
                    Assert.Greater(VoiceBudget.MaxLifeSeconds(c), 0f, group + " cần tuổi thọ tối đa");
                }
            }
            Assert.GreaterOrEqual(scanned, 30, "quét đủ nhóm súng / đuôi / nổ trong sample_index.json");
            Assert.AreEqual(VoiceCategory.HeavyTail, VoiceBudget.CategoryOfGroup("gun_tail_open_heavy"));
            Assert.AreEqual(VoiceCategory.HeavyBody, VoiceBudget.CategoryOfGroup("gun_cannon"));
            Assert.AreEqual(VoiceCategory.HeavyBody, VoiceBudget.CategoryOfGroup("gun_thump_heavy"));
            Assert.AreEqual(VoiceCategory.Other, VoiceBudget.CategoryOfGroup("ui_click"));
        }

        [Test]
        public void CannonMortarMissileAndHeavyBlast_GoToHeavyCategories_ZeroInOther()
        {
            Assert.IsTrue(_engine.PlayCannon(new Vector3(0f, 0f, 50f), false));
            _engine.PlayMortarFire(new Vector3(40f, 0f, 20f), false);
            _engine.PlayHeavyBlastLayers(new Vector3(0f, 0f, 30f), 1f);
            _engine.PlayMissileLaunch(new Vector3(20f, 0f, 20f));
            _engine.PlayExplosion(new Vector3(0f, 0f, 60f), "shell");
            var cat = new int[VoiceBudget.CategoryCount];
            _engine.CountVoicesByCategory(cat);
            Assert.GreaterOrEqual(cat[(int)VoiceCategory.HeavyTail], 1, "đuôi gun_tail_open_heavy");
            Assert.GreaterOrEqual(cat[(int)VoiceCategory.HeavyBody], 2);
            int gunLike = 0;
            foreach (AudioSource s in _engine.GetPoolSources())
            {
                if (s.clip == null || !_engine.TryGetVoiceSerial(s, out _, out VoiceCategory c, out _)) continue;
                string g = _engine.Bank.GroupOf(s.clip);
                if (g == null || !VoiceBudget.MustBeBudgeted(g)) continue;
                gunLike++;
                Assert.AreNotEqual(VoiceCategory.Other, c, $"{s.clip.name} ({g}) rơi vào Other");
            }
            Assert.GreaterOrEqual(gunLike, 5);
            Assert.AreEqual(0, cat[(int)VoiceCategory.Other], "không voice súng / nổ nào ở Other");
        }

        [Test]
        public void HeavyTailLife_IsCapped_AndHeavyCategoriesHaveCeilings()
        {
            Assert.Greater(VoiceBudget.MaxLifeSeconds(VoiceCategory.HeavyTail), 0f);
            Assert.LessOrEqual(VoiceBudget.MaxLifeSeconds(VoiceCategory.HeavyTail), 3f, "không giữ voice 2–4 s như lúc ở Other");
            Assert.Greater(VoiceBudget.MaxLifeSeconds(VoiceCategory.HeavyBody), 0f);
            Assert.AreEqual(16, VoiceBudget.CategoryCount);
            // Spam 20 phát pháo gần nhau: nhóm có trần, không phình ra 40 voice.
            for (int i = 0; i < 20; i++)
            {
                _engine.PlayCannon(new Vector3(i, 0f, 40f), false);
                Step(2);
            }
            Assert.LessOrEqual(_engine.ActiveVoicesIn(VoiceCategory.HeavyTail), VoiceBudget.Cap(VoiceCategory.HeavyTail));
            Assert.LessOrEqual(_engine.ActiveVoicesIn(VoiceCategory.HeavyBody), VoiceBudget.Cap(VoiceCategory.HeavyBody));
        }

        [Test]
        public void ReloadFoley_IsGunFoleyCategory_NotOther()
        {
            _engine.ScheduleGunFoley(AudioEngine.LocalFoleyOwner, 0f, GunFoleyKind.MagOut, 1f, null);
            Step(2);
            var cat = new int[VoiceBudget.CategoryCount];
            _engine.CountVoicesByCategory(cat);
            Assert.AreEqual(1, cat[(int)VoiceCategory.GunFoley]);
            Assert.AreEqual(0, cat[(int)VoiceCategory.Other]);
        }

        // ------------------------------------------------------------------ F. mỗi khẩu 1 mẫu

        [Test]
        public void Local_30Shots_SameWeapon_OneBodyClip_OneTailClip_MicroPitchOnly()
        {
            foreach (string w in new[] { "akm", "m416" })
            {
                var bodies = new HashSet<string>();
                var tails = new HashSet<string>();
                float pMin = 9f, pMax = 0f;
                for (int i = 0; i < 30; i++)
                {
                    _engine.PlayGunshotLayered(w, null, true, false, "ar", double.NaN);
                    SelfGunLane b = _engine.LastSelfBodyLane;
                    bodies.Add(b.Source.clip.name);
                    pMin = Mathf.Min(pMin, b.Source.pitch);
                    pMax = Mathf.Max(pMax, b.Source.pitch);
                    for (int k = 0; k < _engine.SelfGun.Count; k++)
                    {
                        SelfGunLane l = _engine.SelfGun.Lanes[k];
                        if (l.Busy && l.Kind == SelfLaneKind.Tail && l.Source.clip != null) tails.Add(l.Source.clip.name);
                    }
                    Step(6);
                }
                Assert.AreEqual(1, bodies.Count, w + ": " + string.Join(",", bodies));
                Assert.AreEqual(1, tails.Count, w + ": " + string.Join(",", tails));
                Assert.LessOrEqual(pMax / pMin, 1.04f, w + " micro-pitch ±2 %");
            }
        }

        [Test]
        public void NearEnemy_30Shots_SameWeapon_OneBodyClip_MicroPitchOnly()
        {
            var bodies = new HashSet<string>();
            float pMin = 9f, pMax = 0f;
            for (int i = 0; i < 30; i++)
            {
                _engine.PlayGunshotLayered("akm", new Vector3(0f, 0f, 35f), false, false, "ar", double.NaN);
                Assert.IsTrue(_engine.LastGunShot.Body, "phát " + i);
                AudioSource s = _engine.LastStartedSource(VoicePriority.Combat);
                bodies.Add(s.clip.name);
                pMin = Mathf.Min(pMin, s.pitch);
                pMax = Mathf.Max(pMax, s.pitch);
                Step(6);
            }
            Assert.AreEqual(1, bodies.Count, string.Join(",", bodies));
            Assert.LessOrEqual(pMax / pMin, 1.04f);
        }

        // ------------------------------------------------------------------ probe

        [Test]
        public void Probe_ToDb_AndEmptyReport_DoNotThrow()
        {
            Assert.AreEqual(0f, GunOutputProbe.ToDb(1f), 1e-4f);
            Assert.AreEqual(-18.06f, GunOutputProbe.ToDb(0.125f), 0.02f);
            Assert.AreEqual(-120f, GunOutputProbe.ToDb(0f));
            var go = new GameObject("ProbeTest");
            try
            {
                var p = go.AddComponent<GunOutputProbe>();
                p.enabled = false;
                string rep = p.Report();
                StringAssert.Contains("shots=0/", rep);
                Assert.AreEqual(0, p.CountLoud(-18f));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
