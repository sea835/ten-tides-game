using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Mix;
using TenTides.Core.Audio;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Audio.Fix
{
    /// <summary>
    /// AUD-FIX: mất tiếng / lúc tiếng này lúc tiếng kia trong trận đông. Mỗi test khoá một nguyên nhân gốc đã đo
    /// (xem báo cáo): cướp voice giết luôn tiếng mới, cửa sổ độ to bỏ súng địch gần, che khuất nhảy khi hết tia, mẫu lệch độ to,
    /// không lặp mẫu dùng chung cả nhóm, bản ghi cả loạt cho m249/minigun.
    /// </summary>
    public sealed class AudioFixTests
    {
        private const string MixerPath = "Assets/Audio/TenTides.mixer";
        private const float Dt = 1f / 60f;

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        /// <summary>Probe giả: độ mất cố định, có thể giả "hết tia" (TryMeasure trả false).</summary>
        private sealed class StubProbe : IAudioWorldProbe
        {
            public float Loss = 2f;
            public bool Starved;
            public int Calls;

            public int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos) => Mathf.RoundToInt(Loss);
            public float MeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos) => Starved ? 0f : Loss;

            public bool TryMeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos, out float loss)
            {
                Calls++;
                loss = Starved ? 0f : Loss;
                return !Starved;
            }

            public AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance) => AcousticEnvironment.Outdoor;
        }

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerPath);
            Assert.IsNotNull(library);
            Assert.IsNotNull(mixer);
            _go = new GameObject("AudioFixTests");
            _engine = _go.AddComponent<AudioEngine>();
            _now = 100.0;
            _engine.Clock = () => _now;
            _engine.InitializeForTesting(library, mixer, new System.Random(13));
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

        private void EnableMatchMix()
        {
            AudioMixOptions o = _engine.MixOptions;
            o.LoudnessWindow = true;
            o.Reflections = true;
            _engine.SetMixEnvironmentOverride(MixEnv.Open);
        }

        /// <summary>Độ to hiệu dụng phần đầu tiếng: âm lượng nguồn · HostGain (chuẩn mẫu trong GunLayerFx) · RMS 150 ms đầu của mẫu.</summary>
        private static float EffectiveDb(AudioSource s)
        {
            float host = s.TryGetComponent(out GunLayerFx fx) && fx.enabled ? fx.Staged.HostGain : 1f;
            return 20f * Mathf.Log10(Mathf.Max(1e-6f, s.volume * host)) + SampleLoudness.Shared.AttackDb(s.clip);
        }

        private bool IsPlaying(AudioSource s) => s != null && s.gameObject.activeSelf && s.clip != null && _engine.TryGetVoiceInfo(s, out _, out _, out _, out _, out _);

        // ------------------------------------------------------------------ (1) mất tiếng

        [Test]
        public void Steal_NewVoicePlays_AndVictimFadesInsteadOfHardStop()
        {
            // Đầy trần bằng tiếng xa (Distant).
            for (int i = 0; i < _engine.Voices.Cap; i++)
            {
                // AUD-P0-FIX: mẫu đệm không thuộc nhóm súng (gun_* nay có trần HeavyBody 4 voice nên không lấp đầy được limiter).
                Assert.IsTrue(_engine.PlaySample("wrench", new Vector3(0f, 0f, 200f + i), 1f, Bus.Weapons, priority: VoicePriority.Distant, hearing: 600f));
            }
            Assert.AreEqual(_engine.Voices.Cap, _engine.Voices.Count);

            Assert.IsTrue(_engine.PlaySample("gun_9mm", null, 0.8f, Bus.Weapons, priority: VoicePriority.Self));
            AudioSource self = _engine.LastStartedSource(VoicePriority.Self);
            // Trước AUD-FIX: Voices.Add sau Play gọi Kill() trên chính nguồn vừa phát → clip null, GameObject tắt.
            Assert.IsTrue(IsPlaying(self), "tiếng mình vừa cướp chỗ phải đang phát");
            Assert.AreEqual(1, _engine.Voices.Stolen);
            _engine.ActiveVoiceCount(out int fading);
            Assert.AreEqual(1, fading, "nạn nhân mờ dần trên nguồn dự phòng, không bị Stop() ngay");

            Step(4); // 67 ms > 30 ms
            _engine.ActiveVoiceCount(out fading);
            Assert.AreEqual(0, fading);
            Assert.IsTrue(IsPlaying(self));
        }

        [Test]
        public void PoolExhausted_NeverStopsSelfOrVital()
        {
            // Mẫu không có trần nhóm (gun_* chỉ 4 voice, nổ cũng có trần): nếu không thì pool chẳng bao giờ cạn và ô nguồn
            // bị tiếng khác dùng lại vẫn trông như "đang phát", nên so cả clip và vị trí.
            var keep = new List<(AudioSource src, AudioClip clip, Vector3 pos)>();
            void Keep(VoicePriority p, Vector3 pos)
            {
                _engine.PlaySample("wrench", pos, 0.8f, Bus.Weapons, priority: p, hearing: 400f);
                AudioSource s = _engine.LastStartedSource(p);
                keep.Add((s, s.clip, s.transform.position));
            }
            for (int i = 0; i < 10; i++)
            {
                Keep(VoicePriority.Self, new Vector3(1f + i, 0f, -2f));
                Keep(VoicePriority.Vital, new Vector3(1f + i, 0f, 2f));
            }
            // Ngập tiếng Combat / Distant gấp nhiều lần số voice.
            for (int i = 0; i < 200; i++)
            {
                VoicePriority p = (i & 1) == 0 ? VoicePriority.Combat : VoicePriority.Distant;
                _engine.PlaySample("wrench", new Vector3(i * 0.3f, 0f, 30f + i * 0.5f), 1f, Bus.Weapons, priority: p, hearing: 400f);
                if (i % 20 == 0) Step();
            }
            Assert.AreEqual(_engine.Voices.Cap, _engine.Voices.Count, "kịch bản phải làm cạn pool");
            foreach (var k in keep)
            {
                Assert.IsTrue(IsPlaying(k.src), "Self/Vital bị dừng khi pool cạn");
                Assert.AreSame(k.clip, k.src.clip);
                Assert.AreEqual(k.pos, k.src.transform.position, "ô nguồn bị tiếng khác chiếm");
            }
            Assert.AreEqual(0, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Self]);
            Assert.AreEqual(0, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Vital]);
            Assert.LessOrEqual(_engine.Voices.Count, _engine.Voices.Cap);
        }

        [Test]
        public void Crowd40_OwnAutoFire_AllOwnShotsAndVitalPlayed()
        {
            EnableMatchMix();
            var crowd = new CrowdScenario(40, 11, _now) { SelfFire = false };
            int own = 0, ownPlayed = 0, vital = 0, vitalPlayed = 0;
            double nextSelf = _now + 0.5, selfEnd = _now + 3.5, nextVital = _now + 0.2, end = _now + 4.5;
            int k = 0;
            var rng = new System.Random(3);
            while (_now < end)
            {
                crowd.Step(_engine, Vector3.zero, _now);
                if (_now >= nextSelf && _now < selfEnd)
                {
                    int before = _engine.VoiceStats.Started[(int)VoicePriority.Self];
                    _engine.PlayGunshot("m416", null, isLocal: true);
                    own++;
                    if (_engine.VoiceStats.Started[(int)VoicePriority.Self] > before && _engine.LastGunShot.Body) ownPlayed++;
                    nextSelf += 0.1; // 10 phát/s
                }
                if (_now >= nextVital)
                {
                    int before = _engine.VoiceStats.Started[(int)VoicePriority.Vital];
                    float a = (float)(rng.NextDouble() * Math.PI * 2);
                    switch (k++ % 3)
                    {
                        case 0: _engine.PlayBulletFlyby(new Vector3(Mathf.Sin(a) * 1.5f, 0f, Mathf.Cos(a) * 1.5f), 1.5f, 0f, 900f, true); break;
                        case 1: _engine.PlayExplosion(new Vector3(Mathf.Sin(a) * 20f, 0f, Mathf.Cos(a) * 20f), "frag"); break;
                        default: _engine.PlaySample("step_concrete", new Vector3(Mathf.Sin(a) * 4f, -1.5f, Mathf.Cos(a) * 4f), 0.8f, Bus.Sfx, null, null, null, 70f); break;
                    }
                    vital++;
                    if (_engine.VoiceStats.Started[(int)VoicePriority.Vital] > before) vitalPlayed++;
                    nextVital = _now + 0.12;
                }
                Step();
            }
            Assert.Greater(crowd.Gunshots, 150, "kịch bản phải đông");
            Assert.AreEqual(30, own);
            Assert.AreEqual(own, ownPlayed, "100% phát súng mình phải phát");
            Assert.AreEqual(vital, vitalPlayed, "100% tiếng Vital phải phát");
            Assert.AreEqual(0, _engine.VoiceStats.Rejected[(int)VoicePriority.Self]);
            Assert.AreEqual(0, _engine.VoiceStats.Rejected[(int)VoicePriority.Vital]);
            Assert.AreEqual(0, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Self], "không voice súng mình nào bị cướp");
            Assert.AreEqual(0, _engine.VoiceStats.StolenVictims[(int)VoicePriority.Vital], "không voice Vital nào bị cướp");
        }

        [Test]
        public void Crowd40_EnemyUnder150m_NeverCulledByLoudnessWindow()
        {
            EnableMatchMix();
            // 40 bot + mình bắn liên thanh (CrowdScenario.SelfFire) trong 4 s: không tiếng Combat nào bị cửa sổ độ to bỏ.
            var crowd = new CrowdScenario(40, 5, _now);
            for (int f = 0; f < 240; f++)
            {
                crowd.Step(_engine, Vector3.zero, _now);
                Step();
            }
            Assert.Greater(crowd.SelfShots, 10);
            Assert.AreEqual(0, _engine.VoiceStats.CulledByPrio[(int)VoicePriority.Combat], "tiếng Combat (< 150 m) bị bỏ");
            Step(600); // hết voice của đám đông
            int culledBefore = _engine.VoiceStats.Culled;
            // Súng địch 140 m sau 4 lớp tường, ngay sau phát súng mình (thấp hơn đỉnh > 42 dB): trước AUD-FIX bị bỏ hẳn.
            var probe = new StubProbe { Loss = 4f };
            _engine.SetWorldProbe(probe);
            for (int i = 0; i < 10; i++)
            {
                _engine.PlayGunshot("m416", null, isLocal: true);
                _engine.PlayGunshot("akm", new Vector3(0f, 0f, -140f), isLocal: false);
                Assert.IsTrue(_engine.LastGunShot.Body, "phát " + i + ": thân súng địch < 150 m bị bỏ");
                Step(6);
            }
            Assert.AreEqual(culledBefore, _engine.VoiceStats.Culled, "cửa sổ độ to không được bỏ tiếng Combat");
        }

        [Test]
        public void LoudnessWindow_OwnShot_OnlyDucksNearEnemy_AndSameSourceDoesNotSelfDuck()
        {
            var w = new LoudnessWindow();
            double now = 10;
            w.Register(1f, now, 1); // súng mình 0 dB
            // Địch gần sau tường: −50 dB so với đỉnh. Trước AUD-FIX: bỏ hẳn.
            float m = w.Evaluate(VoicePriority.Combat, 0.003f, now + 0.01, 77, out bool cull);
            Assert.IsFalse(cull);
            Assert.AreEqual(Mathf.Pow(10f, -w.MaxDuckDb / 20f), m, 1e-4f);
            // Distant vẫn bỏ như cũ (nền / súng > 150 m).
            w.Evaluate(VoicePriority.Distant, 0.003f, now + 0.01, 77, out cull);
            Assert.IsTrue(cull);

            // Một khẩu địch: phát trước to, đuôi / phát sau của CHÍNH nó nhỏ hơn nhiều: không bị nó đè.
            w.Clear();
            w.Register(0.5f, now, 77);
            Assert.AreEqual(1f, w.Evaluate(VoicePriority.Distant, 0.004f, now + 0.05, 77, out cull), 1e-6f);
            Assert.IsFalse(cull);
            Assert.AreEqual(1f, w.Evaluate(VoicePriority.Combat, 0.5f, now + 0.1, 77, out cull), 1e-6f);
            // Nguồn khác thì vẫn bị đỉnh đó tác động.
            w.Evaluate(VoicePriority.Distant, 0.002f, now + 0.05, 78, out cull);
            Assert.IsTrue(cull);
        }

        // ------------------------------------------------------------------ (2) lúc tiếng này lúc tiếng kia

        [Test]
        public void SameGun30Shots_SameSpot_PitchLevelSampleAndTailStable()
        {
            foreach (bool local in new[] { true, false })
            {
                var db = new List<float>();
                var pitch = new List<float>();
                string lastClip = null;
                string tail = null;
                VoicePriority prio = local ? VoicePriority.Self : VoicePriority.Combat;
                for (int i = 0; i < 30; i++)
                {
                    _engine.PlayGunshot("m416", local ? (Vector3?)null : new Vector3(10f, 0f, 60f), isLocal: local);
                    AudioSource s = _engine.LastStartedSource(prio);
                    Assert.IsTrue(_engine.LastGunShot.Body);
                    Assert.IsNotNull(s);
                    StringAssert.StartsWith("gun_556", s.clip.name);
                    // AUD-OVERHAUL: mỗi khẩu nay chỉ một mẫu (Guns/GunSampleTable.cs) — trước là "không lặp mẫu vừa bắn" khi xoay vòng
                    // 2 mẫu; xoay vòng mẫu bị bỏ có chủ đích vì chủ dự án nghe "bắn lúc âm này lúc âm khác".
                    if (lastClip != null) Assert.AreEqual(lastClip, s.clip.name, "phát " + i + " đổi mẫu");
                    lastClip = s.clip.name;
                    db.Add(EffectiveDb(s));
                    pitch.Add(s.pitch);
                    if (tail == null) tail = _engine.LastGunShot.TailGroup;
                    Assert.AreEqual(tail, _engine.LastGunShot.TailGroup, "đổi nhóm đuôi vang giữa các phát cùng chỗ");
                    Step(6); // 10 phát/s
                }
                db.Sort();
                pitch.Sort();
                Assert.LessOrEqual(db[db.Count - 1] - db[0], 1.5f, (local ? "súng mình" : "súng địch 60 m") + ": độ to dao động quá 1,5 dB");
                Assert.LessOrEqual(pitch[pitch.Count - 1] / pitch[0], 1.03f / 0.97f + 1e-4f, "cao độ lệch quá ±3%");
                Step(400);
            }
        }

        [Test]
        public void AllWeapons_BodyLoudness_ConsistentAcrossVariants()
        {
            string[] guns = { "m416", "akm", "scar", "kar98k", "awm", "p92", "deagle", "ump45", "vector", "s686", "dp28", "sks", "m249", "minigun" };
            foreach (string g in guns)
            {
                float mn = float.MaxValue, mx = float.MinValue;
                for (int i = 0; i < 12; i++)
                {
                    _engine.PlayGunshot(g, null, isLocal: true);
                    AudioSource s = _engine.LastStartedSource(VoicePriority.Self);
                    Assert.IsNotNull(s, g);
                    float d = EffectiveDb(s);
                    mn = Mathf.Min(mn, d);
                    mx = Mathf.Max(mx, d);
                    Step(30);
                }
                Assert.LessOrEqual(mx - mn, 1.5f, g + ": các biến thể mẫu lệch độ to");
                Step(400);
            }
        }

        [Test]
        public void M249AndMinigun_UseSingleShotSamples_NotBurstRecordings()
        {
            foreach (string g in new[] { "m249", "minigun" })
            {
                for (int i = 0; i < 6; i++)
                {
                    _engine.PlayGunshot(g, null, isLocal: true, weaponClass: "lmg");
                    AudioSource s = _engine.LastStartedSource(VoicePriority.Self);
                    StringAssert.StartsWith("gun_556", s.clip.name, g + " phải dùng mẫu một phát như web (GUN_SAMPLE)");
                    Step(12);
                }
            }
            _engine.PlayGunshot("unknown_lmg", null, isLocal: true, weaponClass: "lmg");
            StringAssert.DoesNotStartWith("gun_lmg", _engine.LastStartedSource(VoicePriority.Self).clip.name);
        }

        [Test]
        public void SampleBank_NoRepeat_IsPerSource()
        {
            SampleBank bank = _engine.Bank;
            string last1 = null, last2 = null;
            for (int i = 0; i < 40; i++)
            {
                bank.RepeatKey = 1;
                string a = bank.Pick("gun_556", new[] { 427596, 427598 }).name;
                bank.RepeatKey = 99;
                string b = bank.Pick("gun_556").name;
                bank.RepeatKey = 0;
                Assert.AreNotEqual(last1, a, "nguồn 1 lặp mẫu");
                Assert.AreNotEqual(last2, b, "nguồn 99 lặp mẫu");
                last1 = a;
                last2 = b;
            }
        }

        [Test]
        public void SampleLoudness_MeasuresAttack_AndNormalizesM416Pair()
        {
            IReadOnlyList<SampleVariant> e = _engine.Bank.GetGroupEntries("gun_556");
            AudioClip hot = null, cold = null;
            foreach (SampleVariant v in e)
            {
                if (v.Id == 427596 && v.Clip.name == "gun_556_427596") hot = v.Clip; // W28: cùng id còn có bản dẫn xuất
                if (v.Id == 427598) cold = v.Clip;
            }
            Assert.IsNotNull(hot);
            Assert.IsNotNull(cold);
            float dHot = SampleLoudness.Shared.AttackDb(hot);
            float dCold = SampleLoudness.Shared.AttackDb(cold);
            Assert.Greater(dHot - dCold, 5f, "đo được độ lệch hai mẫu m416 (≈ 7,5 dB)");
            float gHot = _engine.GunNormGain(hot, "m416", "ar", false, false);
            float gCold = _engine.GunNormGain(cold, "m416", "ar", false, false);
            float after = (dHot + 20f * Mathf.Log10(gHot)) - (dCold + 20f * Mathf.Log10(gCold));
            Assert.AreEqual(0f, after, 0.05f);
            Assert.LessOrEqual(SampleLoudness.Shared.LeadSamples(hot), hot.frequency / 10);
        }

        [Test]
        public void Occlusion_StaticSourceBehindWall_BudgetStarved_NoJump()
        {
            var probe = new StubProbe { Loss = 2f };
            _engine.SetWorldProbe(probe);
            Assert.IsTrue(_engine.PlaySample("gun_762", new Vector3(0f, 0f, 25f), 0.9f, Bus.Weapons, priority: VoicePriority.Combat, hearing: 300f));
            AudioSource s = _engine.LastStartedSource(VoicePriority.Combat);
            Assert.IsTrue(_engine.TryGetVoiceInfo(s, out _, out _, out _, out float loss0, out float g0));
            Assert.AreEqual(2f, loss0, 1e-4f, "đo được ngay lúc phát");
            float prev = g0;
            for (int f = 0; f < 60; f++)
            {
                probe.Starved = (f % 2) == 1; // nửa số khung hết tia
                Step();
                Assert.IsTrue(_engine.TryGetVoiceInfo(s, out _, out _, out _, out float loss, out float g));
                Assert.LessOrEqual(Mathf.Abs(g - prev), 0.15f, "khung " + f + ": hệ số che nhảy");
                Assert.AreEqual(AudioMath.OcclusionGain(2f), g, 0.02f, "hết tia không được coi là hở");
                prev = g;
            }
        }

        [Test]
        public void Occlusion_WallOpensAndCloses_Smoothly()
        {
            var probe = new StubProbe { Loss = 3f };
            _engine.SetWorldProbe(probe);
            _engine.PlaySample("explosion_far", new Vector3(5f, 0f, 30f), 0.9f, Bus.Sfx, priority: VoicePriority.Vital, hearing: 400f);
            AudioSource s = _engine.LastStartedSource(VoicePriority.Vital);
            _engine.TryGetVoiceInfo(s, out _, out _, out _, out _, out float prev);
            probe.Loss = 0f; // tường vỡ
            float reached = -1f;
            for (int f = 0; f < 60; f++)
            {
                Step();
                _engine.TryGetVoiceInfo(s, out _, out _, out _, out _, out float g);
                Assert.LessOrEqual(Mathf.Abs(g - prev), 0.15f, "mở: khung " + f);
                if (reached < 0f && g > 0.95f) reached = f * Dt;
                prev = g;
            }
            Assert.Greater(reached, 0f);
            Assert.Less(reached, 0.5f, "mở ra trong < 0,5 s");
            probe.Loss = 2f; // đóng lại
            for (int f = 0; f < 60; f++)
            {
                Step();
                _engine.TryGetVoiceInfo(s, out _, out _, out _, out _, out float g);
                Assert.LessOrEqual(Mathf.Abs(g - prev), 0.15f, "đóng: khung " + f);
                prev = g;
            }
            Assert.AreEqual(AudioMath.OcclusionGain(2f), prev, 0.02f);
        }

        [Test]
        public void Occlusion_SpawnBeyondRayBudget_UsesNearbyMeasurement_NotOpen()
        {
            var probe = new StubProbe { Loss = 2f };
            _engine.SetWorldProbe(probe);
            _engine.MaxRaycastsPerFrame = 1;
            Step(); // round-robin trống
            var srcs = new List<AudioSource>();
            for (int i = 0; i < 12; i++)
            {
                _engine.PlaySample("gun_762", new Vector3(0.2f * i, 0f, 40f), 0.9f, Bus.Weapons, priority: VoicePriority.Combat, hearing: 300f);
                srcs.Add(_engine.LastStartedSource(VoicePriority.Combat));
            }
            Assert.LessOrEqual(probe.Calls, 1 + AudioEngine.OcclusionSpawnReserveRays + 1, "vẫn tôn trọng ngân sách tia");
            foreach (AudioSource s in srcs)
            {
                Assert.IsTrue(_engine.TryGetVoiceInfo(s, out _, out _, out _, out float loss, out _));
                Assert.AreEqual(2f, loss, 1e-4f, "tiếng mới quá ngân sách tia phải lấy số đo gần đó, không coi là hở");
            }
            Assert.Greater(_engine.OcclusionSpawnRecalled, 0);
        }

        // ------------------------------------------------------------------ (3) dở: bảng không gian

        [Test]
        public void OneShots_DopplerZero_SpatialTable_UnityPriority()
        {
            _engine.PlayGunshot("m416", null, isLocal: true);
            _engine.PlayGunshot("akm", new Vector3(20f, 0f, 80f), isLocal: false);
            _engine.PlayExplosion(new Vector3(-30f, 0f, 10f));
            _engine.PlaySample("step_concrete", new Vector3(3f, -1.5f, 0f), 0.8f, Bus.Sfx, null, null, null, 70f);
            _engine.PlayBulletFlyby(new Vector3(1f, 0f, 1f), 1f, 0f, 900f, true);
            int checkedCount = 0;
            foreach (AudioSource s in _engine.GetPoolSources())
            {
                Assert.AreEqual(0f, s.dopplerLevel, "doppler làm lệch cao độ tiếng súng");
                Assert.AreEqual(AudioRolloffMode.Custom, s.rolloffMode, "suy giảm theo khoảng cách do AudioMath tính, đường Unity phẳng");
                Assert.AreEqual(1000f, s.maxDistance);
                if (!_engine.TryGetVoiceInfo(s, out VoicePriority p, out _, out _, out _, out _)) continue;
                checkedCount++;
                Assert.AreEqual(AudioEngine.UnityPriorityOf(p), s.priority);
                bool positional = s.spatialBlend > 0.5f;
                Assert.AreEqual(positional ? 1f : 0f, s.spatialBlend);
                if (p == VoicePriority.Self) Assert.IsFalse(positional, "súng mình là 2D");
            }
            Assert.Greater(checkedCount, 6);
            Assert.Less(AudioEngine.UnityPriorityOf(VoicePriority.Self), AudioEngine.UnityPriorityOf(VoicePriority.Vital));
            Assert.LessOrEqual(AudioEngine.UnityPriorityOf(VoicePriority.Vital), 32);
            Assert.GreaterOrEqual(AudioEngine.UnityPriorityOf(VoicePriority.Distant), 128);
        }

        [Test]
        public void LocalAutoFire_ChainKeepsFewBodies_AndReflectionsEveryShot()
        {
            _engine.MixOptions.Reflections = true;
            _engine.SetMixEnvironmentOverride(MixEnv.Indoor, new[] { 3.0, 2.5, 4, 2, 3.5, 2.5, 4, 2.2 });
            int prevRefl = _engine.MixReflectionsPlayed;
            for (int i = 0; i < 25; i++)
            {
                _engine.PlayGunshot("m416", null, isLocal: true);
                int added = _engine.MixReflectionsPlayed - prevRefl;
                prevRefl = _engine.MixReflectionsPlayed;
                Assert.AreEqual(3, added, "phát " + i + ": phản xạ trong nhà lúc có lúc không");
                // AUD-P0-FIX: thân súng mình ở kênh riêng 6 nguồn (không còn trong bể chung).
                int bodies = 0;
                foreach (AudioSource s in _engine.GetSelfLaneSources())
                {
                    if (_engine.TryGetVoiceInfo(s, out VoicePriority p, out bool fading, out int chain, out _, out _) && !fading && chain == AudioEngine.ChainLocalBody) bodies++;
                }
                Assert.LessOrEqual(bodies, SelfGunChannel.BodyLanes);
                Step(6);
            }
            Assert.AreEqual(0, _engine.VoiceStats.Rejected[(int)VoicePriority.Self]);
        }
    }
}
