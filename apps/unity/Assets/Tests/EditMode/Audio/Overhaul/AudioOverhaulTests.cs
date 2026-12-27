using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Footsteps;
using TenTides.Audio.Mix;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Audio.Overhaul
{
    /// <summary>
    /// AUD-OVERHAUL: cướp tiếng (ngân sách voice theo nhóm, thu hồi voice dưới −50 dBFS, không dùng mẫu nổ cho súng), mỗi khẩu một
    /// mẫu, đuôi vang có trễ môi trường, trực thăng tổng hợp (nhịp cánh theo vòng quay, phổ, buồng lái, xa), bảng cân bằng.
    /// </summary>
    public sealed class AudioOverhaulTests
    {
        private const string MixerPath = "Assets/Audio/TenTides.mixer";
        private const float Dt = 1f / 60f;
        private const int Sr = 48000;

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            Assert.IsNotNull(library);
            _go = new GameObject("AudioOverhaulTests");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(21));
            _engine.SetWorldProbe(null);
            _engine.SetListener(Vector3.zero, Vector3.forward, Vector3.right, Vector3.up);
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

        private List<AudioSource> ActiveSources()
        {
            var list = new List<AudioSource>();
            foreach (AudioSource s in _engine.GetAllVoiceSources()) // AUD-P0-FIX: gồm kênh riêng súng mình
            {
                if (s != null && s.gameObject.activeSelf && s.clip != null && _engine.TryGetVoiceSerial(s, out _, out _, out _)) list.Add(s);
            }
            return list;
        }

        // ------------------------------------------------------------------ B. mỗi khẩu một mẫu

        [Test]
        public void GunTable_EveryWeaponInWeaponsJson_HasEntry()
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Data/Tables/weapons.json");
            Assert.IsNotNull(json);
            var ids = new HashSet<string>();
            foreach (Match m in Regex.Matches(json.text, "\"id\"\\s*:\\s*\"([a-z0-9_]+)\"")) ids.Add(m.Groups[1].Value);
            Assert.GreaterOrEqual(ids.Count, 16, "đọc được bảng súng");
            foreach (string id in ids) Assert.IsTrue(GunSampleTable.HasEntry(id), $"thiếu ánh xạ mẫu cho {id}");
        }

        [Test]
        public void GunTable_AllClipsExist_NoneFromExplosionGroups()
        {
            foreach (GunSampleChoice c in GunSampleTable.All)
            {
                Assert.IsNotNull(_engine.Bank.PickNamed(c.BodyGroup, c.BodyClip), $"{c.WeaponId}: {c.BodyClip}");
                Assert.IsNotNull(_engine.Bank.PickNamed(GunSampleTable.FarGroup, c.FarClip), $"{c.WeaponId}: {c.FarClip}");
                Assert.IsNotNull(_engine.Bank.PickNamed(GunSampleTable.SuppressedGroup, c.SuppressedClip), $"{c.WeaponId}: {c.SuppressedClip}");
                StringAssert.DoesNotStartWith("explosion", c.BodyClip);
                StringAssert.DoesNotStartWith("explosion", c.FarClip);
            }
        }

        [Test]
        public void SelfAkm_30Shots_ExactlyOneBodyClip_OneTailClip_MicroVariationOnly()
        {
            var bodies = new HashSet<string>();
            var tails = new HashSet<string>();
            float pMin = 9f, pMax = 0f, dbMin = 99f, dbMax = -99f;
            for (int i = 0; i < 30; i++)
            {
                Assert.IsTrue(_engine.PlayGunshotLayered("akm", null, true, false, "ar", double.NaN));
                GunShotReport r = _engine.LastGunShot;
                Assert.IsTrue(r.Body);
                AudioSource b = _engine.LastStartedSource(VoicePriority.Self);
                bodies.Add(b.clip.name);
                tails.Add(r.TailGroup);
                pMin = Mathf.Min(pMin, b.pitch);
                pMax = Mathf.Max(pMax, b.pitch);
                float db = 20f * Mathf.Log10(r.BodyVolume);
                dbMin = Mathf.Min(dbMin, db);
                dbMax = Mathf.Max(dbMax, db);
                foreach (AudioSource s in ActiveSources())
                {
                    if (s.clip.name.StartsWith("gun_tail", StringComparison.Ordinal)) tails.Add(s.clip.name);
                }
                Step(6);
            }
            Assert.AreEqual(1, bodies.Count, string.Join(",", bodies));
            Assert.IsTrue(bodies.Contains("gun_762_156073_v1"));
            Assert.AreEqual(2, tails.Count, "một nhóm đuôi + một đoạn đuôi: " + string.Join(",", tails));
            Assert.LessOrEqual(pMax / pMin, 1.04f, "micro-pitch ±2 %");
            Assert.LessOrEqual(dbMax - dbMin, 1.1f, "gain ±0,5 dB");
        }

        [Test]
        public void EveryWeapon_30Shots_SingleBodyClip()
        {
            foreach (GunSampleChoice c in GunSampleTable.All)
            {
                var bodies = new HashSet<string>();
                for (int i = 0; i < 30; i++)
                {
                    _engine.PlayGunshotLayered(c.WeaponId, null, true, false, null, double.NaN);
                    if (_engine.LastGunShot.Body) bodies.Add(_engine.LastStartedSource(VoicePriority.Self).clip.name);
                    Step(5);
                }
                Assert.AreEqual(1, bodies.Count, $"{c.WeaponId}: {string.Join(",", bodies)}");
                Assert.IsTrue(bodies.Contains(c.BodyClip), c.WeaponId);
            }
        }

        [Test]
        public void ReloadFoley_EachKind_OneFixedClip()
        {
            foreach (GunFoleyKind kind in new[] { GunFoleyKind.MagOut, GunFoleyKind.MagIn, GunFoleyKind.BoltCycle, GunFoleyKind.Pump })
            {
                var clips = new HashSet<string>();
                for (int i = 0; i < 8; i++)
                {
                    _engine.ScheduleGunFoley(AudioEngine.LocalFoleyOwner, 0f, kind, 1f, null);
                    Step();
                    AudioSource s = _engine.LastStartedSource(VoicePriority.Self);
                    Assert.IsNotNull(s, kind.ToString());
                    clips.Add(s.clip.name);
                    Step(30);
                }
                Assert.AreEqual(1, clips.Count, kind + ": " + string.Join(",", clips));
                Assert.IsTrue(clips.Contains(GunSampleTable.FoleyClip(kind)), kind.ToString());
            }
        }

        [Test]
        public void RemoteGunfire_AnyDistance_NeverUsesExplosionSamples()
        {
            string[] weapons = { "akm", "m416", "kar98k", "p92", "m249", "s686" };
            for (int d = 40; d <= 400; d += 40)
            {
                foreach (string w in weapons)
                {
                    _engine.PlayGunshot(w, new Vector3(0f, 0f, d), isLocal: false);
                    _engine.PlayGunshot(w, new Vector3(d, 0f, 0f), isLocal: false, suppressed: true);
                }
                foreach (AudioSource s in ActiveSources()) StringAssert.DoesNotStartWith("explosion", s.clip.name, $"d = {d}");
                Step(240);
            }
        }

        [Test]
        public void FarExplosion_SingleVoice_NearExplosion_HasEchoAndDebris()
        {
            long s0 = _engine.VoiceSerial;
            _engine.PlayExplosion(new Vector3(0f, 0f, 250f), "frag");
            _engine.MaxStartedLevelDb(s0, out _, out int far);
            Assert.AreEqual(1, far, "nổ xa: một voice (trước 2 × explosion_far dài 4–6 s)");
            Step(600);
            long s1 = _engine.VoiceSerial;
            _engine.PlayExplosion(new Vector3(0f, 0f, 20f), "frag");
            _engine.MaxStartedLevelDb(s1, out _, out int near);
            Assert.AreEqual(3, near, "nổ + vọng + mảnh vụn");
            Assert.LessOrEqual(_engine.ActiveVoicesIn(VoiceCategory.Explosion), VoiceBudget.Cap(VoiceCategory.Explosion));
        }

        // ------------------------------------------------------------------ A. cướp tiếng / ngân sách

        [Test]
        public void Crowd40Bots_SelfHolding_Budget32_SelfAndVital100_NoAudibleSteals_NoQuietHold()
        {
            _engine.GunEnvironmentOverride = Acoustic.Open;
            var crowd = new CrowdScenario(40, 11, _now) { SelfFire = false };
            var rng = new System.Random(3);
            var quiet = new Dictionary<AudioSource, (long, double)>();
            double end = _now + 3.0, nextSelf = _now + 0.3, nextVital = _now + 0.2;
            int selfReq = 0, selfOk = 0, vitalReq = 0, vitalOk = 0, maxActive = 0, kind = 0;
            double maxQuiet = 0;
            int[] cat = new int[VoiceBudget.CategoryCount];
            _engine.ResetVoiceStats();
            while (_now < end)
            {
                crowd.Step(_engine, Vector3.zero, _now);
                if (_now >= nextSelf)
                {
                    selfReq++;
                    _engine.PlayGunshotLayered("m416", null, true, false, "ar", double.NaN);
                    if (_engine.LastGunShot.Body) selfOk++;
                    nextSelf += 0.1;
                }
                if (_now >= nextVital)
                {
                    long before = _engine.VoiceSerial;
                    float a = (float)(rng.NextDouble() * Math.PI * 2);
                    if (kind++ % 2 == 0) _engine.PlayBulletFlyby(new Vector3(Mathf.Sin(a) * 1.5f, 0f, Mathf.Cos(a) * 1.5f), 1.5f, 0f, 900f, true);
                    else _engine.EmitFootstep(new Vector3(Mathf.Sin(a) * 4f, -1.5f, Mathf.Cos(a) * 4f), FootstepKind.Run, FootstepSurface.Concrete, FootstepRelation.Enemy);
                    vitalReq++;
                    if (_engine.VoiceSerial != before) vitalOk++;
                    nextVital += 0.15;
                }
                Step();
                maxActive = Mathf.Max(maxActive, _engine.CountVoicesByCategory(cat));
                foreach (AudioSource s in _engine.GetPoolSources())
                {
                    if (!_engine.TryGetVoiceSerial(s, out long serial, out _, out bool fading) || fading || _engine.EffectiveGainOf(s) >= VoiceBudget.InaudibleGain)
                    {
                        quiet.Remove(s);
                        continue;
                    }
                    if (!quiet.TryGetValue(s, out var q) || q.Item1 != serial) quiet[s] = (serial, _now);
                    else maxQuiet = Math.Max(maxQuiet, _now - q.Item2);
                }
            }
            Assert.LessOrEqual(maxActive, 32);
            Assert.AreEqual(selfReq, selfOk, "mọi phát súng mình có tiếng");
            Assert.AreEqual(vitalReq, vitalOk, "mọi tiếng Vital có tiếng");
            Assert.AreEqual(0, _engine.VoiceStats.StolenAudible, "không cướp tiếng còn nghe được: " + _engine.VoiceStats);
            Assert.LessOrEqual(maxQuiet, 0.2, "voice dưới −50 dBFS bị thu hồi trong 0,2 s");
        }

        [Test]
        public void InaudibleAtAdmission_IsDropped_AndCounted()
        {
            int before = _engine.VoiceStats.Inaudible;
            long s0 = _engine.VoiceSerial;
            // Tiếng Distant: gain 0,0042 (> ngưỡng limiter 0,004) × RMS đỉnh mẫu (< 0,75) < −50 dBFS → không chiếm voice.
            _engine.PlaySample("impact_dirt", null, 0.0042f, Bus.Sfx, 1f, null, VoicePriority.Distant);
            Assert.AreEqual(s0, _engine.VoiceSerial, "không chiếm voice");
            Assert.AreEqual(before + 1, _engine.VoiceStats.Inaudible);
            // Combat cùng mức vẫn phát (thu hồi sau nếu thật sự nhỏ).
            _engine.PlaySample("impact_dirt", null, 0.0042f, Bus.Sfx, 1f, null, VoicePriority.Combat);
            Assert.AreNotEqual(s0, _engine.VoiceSerial);
        }

        [Test]
        public void QuietVoice_BelowMinus50dB_ReclaimedWithin200ms_NotHeldToEnd()
        {
            // explosion_far (4–6 s) ở mức nhỏ (Combat, gain ≈ −41 dB): phần lớn mẫu dưới −50 dBFS; trước đây giữ voice tới hết mẫu.
            Assert.IsTrue(_engine.PlaySample("explosion_far", new Vector3(0f, 0f, 30f), 0.01f, Bus.Sfx, 1f, null, VoicePriority.Combat, 400f));
            AudioSource s = _engine.LastStartedSource(VoicePriority.Combat);
            Assert.IsNotNull(s);
            Assert.Greater(s.clip.length, 3.5f);
            double started = _now, quietSince = -1, releasedAt = -1;
            while (_now - started < s.clip.length + 0.5)
            {
                Step();
                bool alive = _engine.TryGetVoiceSerial(s, out _, out _, out bool fading) && !fading;
                if (!alive)
                {
                    releasedAt = _now;
                    break;
                }
                if (_engine.EffectiveGainOf(s) < VoiceBudget.InaudibleGain)
                {
                    if (quietSince < 0) quietSince = _now;
                    Assert.LessOrEqual(_now - quietSince, 0.2, "giữ voice dưới ngưỡng quá 0,2 s");
                }
                else
                {
                    quietSince = -1;
                }
            }
            Assert.Greater(releasedAt, 0);
            Assert.Less(releasedAt - started, s.clip.length - 0.5, "trả chỗ sớm, không giữ tới hết mẫu");
            Assert.Greater(_engine.VoiceStats.Reclaimed, 0);
        }

        [Test]
        public void VoiceBudget_RemoteChainCategories_EvenWhenNegative()
        {
            Vector3 p = new Vector3(-123.4f, 5f, 987.6f);
            for (int layer = 1; layer <= 4; layer++)
            {
                int chain = unchecked(AudioEngineChain(p, layer));
                VoiceCategory c = VoiceBudget.FromChain(chain);
                Assert.AreEqual((VoiceCategory)((int)VoiceCategory.RemoteBody + layer - 1), c, $"lớp {layer}, khoá {chain}");
            }
            Assert.AreEqual(VoiceCategory.SelfBody, VoiceBudget.FromChain(AudioEngine.ChainLocalBody));
            Assert.AreEqual(VoiceCategory.SelfTail, VoiceBudget.FromChain(AudioEngine.ChainLocalTail));
            Assert.LessOrEqual(VoiceBudget.LimiterCap, VoiceBudget.Pool);
            Assert.AreEqual(VoiceBudget.Pool, _engine.PoolSize);
        }

        private static int AudioEngineChain(Vector3 pos, int layer)
        {
            // Như AudioEngine.FixRemoteChain (internal): ô 2 m, nhân 8 + lớp, bật bit 16.
            int x = Mathf.FloorToInt(pos.x * 0.5f);
            int y = Mathf.FloorToInt(pos.y * 0.25f);
            int z = Mathf.FloorToInt(pos.z * 0.5f);
            int h = unchecked((x * 73856093) ^ (y * 19349663) ^ (z * 83492791));
            int src = (h & 0x0FFFFFFF) | 0x10000000;
            return unchecked(src * 8 + layer) | 16;
        }

        // ------------------------------------------------------------------ B. đuôi vang theo môi trường

        [Test]
        public void TailEnvHysteresis_IgnoresFlipFlop_SwitchesOnceWhenStable()
        {
            var h = new TailEnvHysteresis();
            double t = 0;
            Assert.AreEqual(Acoustic.Open, h.Resolve(1, Acoustic.Open, t, out _));
            for (int i = 0; i < 20; i++)
            {
                t += 0.1;
                Assert.AreEqual(Acoustic.Open, h.Resolve(1, i % 2 == 0 ? Acoustic.Urban : Acoustic.Open, t, out bool sw));
                Assert.IsFalse(sw);
            }
            int switches = 0;
            Acoustic last = Acoustic.Open;
            for (int i = 0; i < 10; i++)
            {
                t += 0.1;
                last = h.Resolve(1, Acoustic.Urban, t, out bool sw);
                if (sw) switches++;
            }
            Assert.AreEqual(Acoustic.Urban, last);
            Assert.AreEqual(1, switches);
        }

        [Test]
        public void SelfTails_EnvironmentChange_NeverTwoEnvironmentsAtOnce()
        {
            _engine.SetEnvironmentOverride(AcousticEnvironment.Outdoor);
            Step();
            for (int i = 0; i < 40; i++)
            {
                if (i == 12) _engine.SetEnvironmentOverride(AcousticEnvironment.Indoor);
                if (i == 14) _engine.SetEnvironmentOverride(AcousticEnvironment.Outdoor); // dò nhảy qua lại: bỏ qua
                if (i == 16) _engine.SetEnvironmentOverride(AcousticEnvironment.Indoor);
                _engine.PlayGunshotLayered("m416", null, true, false, "ar", double.NaN);
                Step(6);
                var groups = new HashSet<string>();
                foreach (AudioSource s in ActiveSources())
                {
                    if (!s.clip.name.StartsWith("gun_tail", StringComparison.Ordinal)) continue;
                    if (_engine.TryGetVoiceSerial(s, out _, out _, out bool fading) && fading) continue;
                    groups.Add(s.clip.name.Substring(0, s.clip.name.LastIndexOf('_', s.clip.name.LastIndexOf('_') - 1)));
                }
                Assert.LessOrEqual(groups.Count, 1, $"phát {i}: {string.Join(",", groups)}");
            }
            Assert.AreEqual("gun_tail_indoor", _engine.LastGunShot.TailGroup, "cuối cùng đã sang trong nhà");
        }

        // ------------------------------------------------------------------ C. trực thăng

        private static float[] RenderHeli(float spin, float distance, bool cockpit, float seconds = 4f, float load = 0.5f)
        {
            var s = new HeliRotorSynth(Sr, 0xBEEFu);
            s.Set(spin, load, distance, cockpit, 1f);
            s.Snap();
            var buf = new float[(int)(Sr * seconds)];
            s.Render(buf, 0, buf.Length);
            return buf;
        }

        /// <summary>Nhịp chính của đường bao (Hz): tự tương quan đường bao 1 kHz, đỉnh đầu ≥ 85 % đỉnh lớn nhất trong 6–40 Hz.</summary>
        private static float EnvelopeRate(float[] x)
        {
            int dec = Sr / 1000;
            int n = x.Length / dec;
            var e = new float[n];
            float lp = 0f, mean = 0f;
            for (int i = 0; i < n; i++)
            {
                float acc = 0f;
                for (int k = 0; k < dec; k++) acc += Mathf.Abs(x[i * dec + k]);
                lp += (acc / dec - lp) * 0.3f;
                e[i] = lp;
                mean += lp;
            }
            mean /= n;
            for (int i = 0; i < n; i++) e[i] -= mean;
            int lo = 1000 / 40, hi = 1000 / 6;
            var ac = new float[hi + 2];
            for (int lag = lo - 1; lag <= hi + 1; lag++)
            {
                double s = 0;
                for (int i = 0; i + lag < n; i++) s += e[i] * e[i + lag];
                ac[lag] = (float)s;
            }
            float best = 0f;
            for (int lag = lo; lag <= hi; lag++) best = Mathf.Max(best, ac[lag]);
            for (int lag = lo; lag <= hi; lag++)
            {
                if (ac[lag] >= ac[lag - 1] && ac[lag] >= ac[lag + 1] && ac[lag] >= 0.85f * best) return 1000f / lag;
            }
            return 0f;
        }

        /// <summary>Tỉ lệ năng lượng (dB) trên `fLo` Hz so với tổng, bằng FFT 2^16 mẫu có cửa sổ Hann.</summary>
        private static float BandRatioDb(float[] x, float fLo, float fHi = 1e9f)
        {
            const int n = 1 << 16;
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n && i < x.Length; i++) re[i] = x[i] * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
            Fft(re, im);
            double tot = 0, band = 0;
            for (int k = 1; k < n / 2; k++)
            {
                double p = re[k] * re[k] + im[k] * im[k];
                double f = (double)k * Sr / n;
                tot += p;
                if (f >= fLo && f < fHi) band += p;
            }
            return (float)(10 * Math.Log10(band / tot + 1e-30));
        }

        private static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    (re[i], re[j]) = (re[j], re[i]);
                    (im[i], im[j]) = (im[j], im[i]);
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr;
                        im[b] = im[a] - ti;
                        re[a] += tr;
                        im[a] += ti;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }

        [Test]
        public void Heli_BladeSlapRate_TracksRotorRpm()
        {
            float full = EnvelopeRate(RenderHeli(1f, 30f, false));
            float part = EnvelopeRate(RenderHeli(0.6f, 30f, false));
            Assert.AreEqual(HeliRotorSynth.BladeRate(1), full, 1.0, "4 lá × 4,6 Hz");
            Assert.That(full, Is.InRange(15f, 25f));
            Assert.AreEqual(HeliRotorSynth.BladeRate(0.6), part, 0.8);
            Assert.AreEqual(18.4, HeliRotorSynth.BladeRate(1), 1e-6);
        }

        [Test]
        public void Heli_Spectrum_NoHarshHighs_FarOnlyLowThump()
        {
            // Mẫu cũ ở 30 m (eng_heli_blade + eng_heli_turbine ở rate 1,3, lọc 10 kHz): năng lượng > 6 kHz −37,8 dB so với tổng,
            // 1–3 kHz −7,6 dB (đo ngoài Unity: tools/heli.py). Mới phải thấp hơn ≥ 12 dB.
            float[] near = RenderHeli(1f, 30f, false);
            Assert.LessOrEqual(BandRatioDb(near, 6000f), -37.8f - 12f);
            Assert.LessOrEqual(BandRatioDb(near, 1000f, 3000f), -7.6f - 6f, "tua-bin rít mềm");
            float[] far = RenderHeli(1f, 300f, false);
            Assert.LessOrEqual(BandRatioDb(far, 1000f), -30f, "xa chỉ còn nhịp trầm");
            Assert.AreEqual(HeliRotorSynth.BladeRate(1), EnvelopeRate(far), 1.0, "xa vẫn nghe rõ nhịp");
        }

        [Test]
        public void Heli_Cockpit_LowPassed_TurbineReduced()
        {
            float[] outside = RenderHeli(1f, 0f, false);
            float[] cockpit = RenderHeli(1f, 0f, true);
            Assert.LessOrEqual(BandRatioDb(cockpit, 1000f), BandRatioDb(outside, 1000f) - 12f);
            Assert.LessOrEqual(BandRatioDb(cockpit, 1100f, 1300f), BandRatioDb(outside, 1100f, 1300f) - 10f, "dải tua-bin");
            Assert.LessOrEqual(HeliRotorSynth.CutoffFor(0f, true), 750.0);
            Assert.Greater(HeliRotorSynth.CutoffFor(10f, false), HeliRotorSynth.CutoffFor(300f, false) * 8);
        }

        [Test]
        public void Heli_EngineVoices_UseSynth_OneLoop_DopplerOnlyAbove20mps()
        {
            var voices = new VehicleEngineVoices(_engine);
            Vector3 slow = new Vector3(120f, 20f, 0f), fast = new Vector3(0f, 20f, 300f);
            for (int i = 0; i < 90; i++)
            {
                slow.x -= 10f * Dt;
                fast.z -= 45f * Dt;
                var f = new EngineFrame { Speed = 10f, Load = 0.5f, Spin = 1f };
                voices.Submit("slow", EngineKind.Heli, slow, in f);
                voices.Submit("fast", EngineKind.Heli, fast, in f);
                voices.EndFrame(Dt);
                Step();
            }
            var a = new List<SampleLoop>();
            var b = new List<SampleLoop>();
            Assert.AreEqual(1, voices.CopyLoops("slow", a), "một vòng tổng hợp");
            Assert.AreEqual(1, voices.CopyLoops("fast", b));
            Assert.IsNotNull(voices.HeliFxOf("slow"));
            Assert.AreSame(AudioEngine.DcClip, a[0].Source.clip);
            Assert.AreEqual(1f, a[0].TargetPitch, 1e-4f, "10 m/s: không Doppler");
            Assert.Greater(b[0].TargetPitch, 1.05f, "45 m/s tới: Doppler nhẹ");
            Assert.Less(b[0].TargetPitch, 1.15f);
            Assert.Greater(VehicleEngineVoices.HeliDistanceGain(300f), 0.1f, "300 m vẫn nghe (mẫu cũ: −41 dB)");
            voices.StopAll();
        }

        // ------------------------------------------------------------------ D. bảng cân bằng

        [Test]
        public void MixBalanceTable_WellFormed()
        {
            var names = new HashSet<string>();
            int measured = 0;
            foreach (MixBalanceRow r in MixBalance.Rows)
            {
                Assert.IsTrue(names.Add(r.Name), "trùng " + r.Name);
                Assert.IsFalse(string.IsNullOrEmpty(r.Group));
                Assert.That(r.SampleLufs, Is.InRange(-40f, -5f), r.Name);
                if (r.Distance > 0f && r.Hearing > 0f) Assert.LessOrEqual(r.Distance, r.Hearing, r.Name);
                if (r.Measured)
                {
                    measured++;
                    Assert.Less(r.MinDb, r.MaxDb, r.Name);
                }
            }
            Assert.GreaterOrEqual(measured, 14);
            foreach (string must in new[] { "self_gun_m416", "explosion_15m", "explosion_250m", "enemy_walk_25m", "bullet_crack_2m", "reload_self", "ambient_battle_900m", "heli_rotor_30m", "tank_engine_20m", "ui_click", "radio_squelch" })
            {
                Assert.IsNotNull(MixBalance.Find(must), must);
            }
        }

        [Test]
        public void MixBalance_Measured_WithinTargets_AndRules()
        {
            _engine.MixOptions.Reflections = false;
            _engine.MixOptions.LoudnessWindow = false;
            var got = new Dictionary<string, float>();
            foreach (MixBalanceRow r in MixBalance.Rows)
            {
                if (!r.Measured) continue;
                float db = MixBalanceProbe.Measure(_engine, r, ref _now, out string clip);
                Assert.IsFalse(float.IsNaN(db), r.Name);
                Assert.That(db, Is.InRange(r.MinDb, r.MaxDb), $"{r.Name} ({clip})");
                got[r.Name] = db;
            }
            float self = got["self_gun_m416"];
            foreach (KeyValuePair<string, float> kv in got)
            {
                if (kv.Key.StartsWith("self_gun", StringComparison.Ordinal)) continue;
                Assert.Less(kv.Value, self + 0.5f, $"súng mình to nhất ({kv.Key})");
            }
            Assert.Greater(got["explosion_15m"], self - 10f, "nổ gần vẫn to");
            Assert.GreaterOrEqual(got["enemy_walk_25m"], -42f, "bước chân địch 25 m nghe rõ");
            Assert.Greater(got["enemy_walk_10m"], got["ally_walk_10m"], "địch to hơn đồng đội");
            Assert.LessOrEqual(got["ambient_battle_900m"], -34f, "nền thấp");
            Assert.Less(got["reload_self"], self - 6f);
        }

        // ------------------------------------------------------------------ E. thống kê

        [Test]
        public void StatsEnabled_TogglesWithoutEnv_AndReportsNewCounters()
        {
            bool old = AudioEngine.StatsEnabled;
            try
            {
                AudioEngine.StatsEnabled = true;
                Assert.IsTrue(AudioEngine.LogVoiceStats);
                AudioEngine.StatsEnabled = false;
                Assert.IsFalse(AudioEngine.LogVoiceStats);
            }
            finally
            {
                AudioEngine.StatsEnabled = old;
            }
            string line = _engine.VoiceStatsLine();
            StringAssert.Contains("cướp tiếng nghe được", line);
            StringAssert.Contains("thu hồi", line);
            StringAssert.Contains("ngân sách", line);
        }
    }
}
