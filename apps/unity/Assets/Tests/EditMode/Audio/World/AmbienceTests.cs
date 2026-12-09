using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Ambience;
using TenTides.Audio.Lab;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.World
{
    /// <summary>B-AUD-10 / A12: nền âm theo bản đồ, giờ, thời tiết, chỗ đứng; tiếng lẻ và chiến trường xa.</summary>
    public class AmbienceTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        private static AmbienceInputs Day(float inland = 200f) => new AmbienceInputs { Clock = 0.41f, Dusk = 1f, Day = 1f, Inland = inland, Altitude = 5f };
        private static AmbienceInputs Night(float inland = 200f) => new AmbienceInputs { Clock = 0.9f, Night = 1f, Inland = inland, Altitude = 5f };

        [Test]
        public void EverySupportedMap_HasItsOwnProfile()
        {
            foreach (string id in MapCatalog.SupportedMaps)
            {
                Assert.IsTrue(AmbienceProfiles.HasProfile(id), id);
                Assert.AreEqual(id, AmbienceProfiles.For(id).MapId);
            }

            Assert.AreEqual(0f, AmbienceProfiles.For("island").BattleRate, "solo/squad không giả tiếng súng");
            Assert.AreEqual(0f, AmbienceProfiles.For("stalingrad").Insects);
            Assert.Greater(AmbienceProfiles.For("dienbien").DayBed, AmbienceProfiles.For("frontier").DayBed);
            Assert.Greater(AmbienceProfiles.For("normandy").Gulls, 0f);
            Assert.AreEqual(0f, AmbienceProfiles.For("unknown", "snow").Insects, "không có hồ sơ thì theo biome");
        }

        [Test]
        public void DayNight_SwapsBirdsAndInsects()
        {
            AmbienceProfile p = AmbienceProfiles.For("frontier");
            AmbienceLevels day = AmbienceMix.Compute(p, Day());
            AmbienceLevels night = AmbienceMix.Compute(p, Night());
            Assert.Greater(day.DayBed, 0.05f);
            Assert.AreEqual(0f, day.Night, 1e-5f);
            Assert.Greater(night.Night, 0.1f);
            Assert.AreEqual(0f, night.DayBed, 1e-5f);
            Assert.AreEqual(0f, night.BirdRate, 1e-5f);

            // Rạng sáng chim hót dày hơn giữa trưa.
            var dawn = new AmbienceInputs { Clock = 0.06f, Dusk = 0.9f, Day = 0.1f, Inland = 200f };
            Assert.Greater(AmbienceMix.Compute(p, dawn).BirdRate, 2f * day.BirdRate);
            Assert.Greater(AmbienceMix.Dawn(0.06f, 0.9f, 0.1f), 0.5f);
            Assert.AreEqual(0f, AmbienceMix.Dawn(0.7f, 0.9f, 0.3f), "chiều tà không phải rạng sáng");
        }

        [Test]
        public void Rain_Indoors_IsQuieterAndLowpassed_LikeRainOnRoof()
        {
            AmbienceProfile p = AmbienceProfiles.For("frontier");
            AmbienceInputs outside = Day();
            outside.Rain = 1f;
            AmbienceInputs inside = outside;
            inside.Indoor = 1f;
            AmbienceLevels o = AmbienceMix.Compute(p, outside);
            AmbienceLevels i = AmbienceMix.Compute(p, inside);
            Assert.Greater(o.Rain, 0.1f);
            Assert.Greater(i.Rain, 0f, "trong nhà vẫn nghe mưa trên mái");
            Assert.Less(i.Rain, o.Rain);
            Assert.AreEqual(AmbienceMix.RoofRainCutoff, i.RainCutoff, 1f);
            Assert.Greater(o.RainCutoff, 15000f);
            Assert.Less(i.WindCutoff, 1000f, "gió lọt vào nhà chỉ còn tiếng ù");
            Assert.Greater(i.RoomTone, 0f);
            Assert.AreEqual(0f, o.BirdRate, 1e-5f, "mưa thì chim im");

            // Sảnh chờ: mưa nhỏ hẳn.
            AmbienceInputs waiting = outside;
            waiting.Battle = true;
            waiting.Waiting = true;
            Assert.Less(AmbienceMix.Compute(p, waiting).Rain, 0.5f * o.Rain);
        }

        [Test]
        public void Shore_And_Wind_FollowPositionAndWeather()
        {
            AmbienceProfile p = AmbienceProfiles.For("normandy");
            AmbienceLevels beach = AmbienceMix.Compute(p, Day(3f));
            AmbienceLevels inland = AmbienceMix.Compute(p, Day(300f));
            Assert.Greater(beach.Surf, 0.1f);
            Assert.AreEqual(0f, inland.Surf, 1e-5f);
            Assert.Greater(beach.Ocean, 3f * inland.Ocean);
            Assert.Greater(beach.GullRate, inland.GullRate);

            AmbienceInputs calm = Day();
            AmbienceInputs storm = calm;
            storm.Storm = 1f;
            storm.Rain = 1f;
            AmbienceInputs high = calm;
            high.Altitude = 30f;
            high.Hilltop = 1f;
            float w0 = AmbienceMix.Compute(p, calm).Wind;
            Assert.Greater(AmbienceMix.Compute(p, storm).Wind, 2f * w0);
            Assert.Greater(AmbienceMix.Compute(p, high).Wind, 1.5f * w0);
            Assert.Greater(AmbienceMix.Compute(AmbienceProfiles.For("stalingrad"), calm).Wind,
                AmbienceMix.Compute(AmbienceProfiles.For("dienbien"), calm).Wind);
        }

        [Test]
        public void Silence_NeverDead_FloorIsKept()
        {
            // Hồ sơ câm hết, đêm không côn trùng, trong nhà.
            var mute = new AmbienceProfile { Wind = 0f, Ocean = 0f, Surf = 0f, DayBed = 0f, Insects = 0f, Birds = 0f };
            AmbienceInputs s = Night();
            Assert.GreaterOrEqual(AmbienceMix.Compute(mute, s).BedSum, AmbienceMix.MinBed - 1e-5f);
            s.Indoor = 1f;
            AmbienceLevels indoor = AmbienceMix.Compute(mute, s);
            Assert.GreaterOrEqual(indoor.BedSum, AmbienceMix.MinBed - 1e-5f);
            Assert.GreaterOrEqual(indoor.RoomTone, AmbienceMix.MinBed * 0.5f);
            // Tất cả bản đồ, mọi lúc thử: không chết.
            foreach (string id in AmbienceProfiles.MapIds)
            {
                for (int m = 0; m < AudioLabCatalog.AmbienceMoments.Length; m++)
                {
                    AmbienceLevels lv = AmbienceMix.Compute(AmbienceProfiles.For(id), AudioLabCatalog.AmbienceInputsFor(m, 3f));
                    Assert.GreaterOrEqual(lv.BedSum, AmbienceMix.MinBed - 1e-5f, id + " / " + AudioLabCatalog.AmbienceMoments[m]);
                }
            }
        }

        [Test]
        public void DistantBattle_OnlyInBattle_FarAway_InBursts()
        {
            AmbienceProfile p = AmbienceProfiles.For("normandy");
            AmbienceInputs s = Day();
            s.Battle = true;
            s.Waiting = true;
            Assert.AreEqual(0f, AmbienceMix.Compute(p, s).BattleRate, "sảnh chờ/chuẩn bị chưa có chiến trường");
            s.Waiting = false;
            AmbienceLevels lv = AmbienceMix.Compute(p, s);
            Assert.AreEqual(p.BattleRate, lv.BattleRate, 1e-6f);

            var sched = new AmbienceScheduler(1234);
            var events = new List<AmbienceEvent>();
            const float dt = 0.05f;
            const float seconds = 600f;
            int bursts = 0;
            var kinds = new HashSet<AmbienceEventKind>();
            for (float t = 0f; t < seconds; t += dt)
            {
                int before = events.Count;
                sched.Step(dt, lv, p, events);
                bool any = false;
                for (int i = before; i < events.Count; i++)
                {
                    AmbienceEvent e = events[i];
                    if (e.Kind < AmbienceEventKind.DistantRifle) continue;
                    any = true;
                    kinds.Add(e.Kind);
                    float horiz = new Vector2(e.Offset.x, e.Offset.z).magnitude;
                    Assert.GreaterOrEqual(horiz, AmbienceScheduler.BattleMinDistance - 40f, "ngoài tầm súng thật");
                    Assert.LessOrEqual(horiz, AmbienceScheduler.BattleMaxDistance + 40f);
                    Assert.Greater(e.Offset.y, 0f);
                    Assert.Greater(e.Volume, 0f);
                    Assert.Less(e.Volume, 0.25f, "xa thì nhỏ");
                    Assert.GreaterOrEqual(e.Delay, 0f);
                }

                if (any) bursts++;
            }

            float expected = p.BattleRate * seconds;
            Assert.That(bursts, Is.InRange((int)(expected * 0.6f), (int)(expected * 1.4f)));
            Assert.AreEqual(3, kinds.Count, "đủ súng trường, súng máy, pháo");

            // Cùng seed → cùng chuỗi.
            var a = new List<AmbienceEvent>();
            var b = new List<AmbienceEvent>();
            var s1 = new AmbienceScheduler(9);
            var s2 = new AmbienceScheduler(9);
            for (int i = 0; i < 2000; i++)
            {
                s1.Step(dt, lv, p, a);
                s2.Step(dt, lv, p, b);
            }

            Assert.AreEqual(a.Count, b.Count);
            Assert.Greater(a.Count, 0);
            Assert.AreEqual(a[a.Count - 1].Offset, b[b.Count - 1].Offset);
        }

        [Test]
        public void ShoreField_SignedDistanceToWater()
        {
            // Nước ở x < 0 (độ cao −2), đất ở x ≥ 0 (độ cao +3).
            ShoreField f = ShoreField.Build((x, z) => x < 0f ? -2f : 3f, 0f, -200f, -100f, 400f, 200f);
            Assert.That(f.WaterFraction, Is.InRange(0.45f, 0.55f));
            Assert.AreEqual(36f, f.Inland(36f, 0f), f.CellSize);
            Assert.AreEqual(-20f, f.Inland(-20f, 0f), f.CellSize);
            Assert.Greater(f.Inland(150f, 50f), 100f);

            ShoreField dry = ShoreField.Build((x, z) => 5f, 0f, 0f, 0f, 100f, 100f);
            Assert.AreEqual(ShoreField.Far, dry.Inland(50f, 50f));
        }

        [Test]
        public void Controller_FindsClips_AndDrivesSourcesAndFilters()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            var go = new GameObject("TestAmbience");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                engine.InitializeForTesting(library, mixer, new System.Random(3));
                var amb = go.AddComponent<AmbienceController>();
                amb.Initialize(engine, library, 77);
                Assert.GreaterOrEqual(amb.ClipCount(AmbienceLayer.Wind), 1);
                Assert.GreaterOrEqual(amb.ClipCount(AmbienceLayer.Rain), 1);
                Assert.GreaterOrEqual(amb.ClipCount(AmbienceLayer.Ocean), 1);
                Assert.GreaterOrEqual(amb.ClipCount(AmbienceLayer.Night), 1);
                Assert.GreaterOrEqual(amb.ClipCount(AmbienceLayer.RoomTone), 1);
                Assert.AreEqual(10, amb.BirdClipCount, "one_bird_* trong Sfx/ambience");
                Assert.AreEqual(4, amb.GullClipCount);
                if (mixer != null)
                {
                    Assert.AreEqual(engine.GetMixerGroup(Bus.Ambience), amb.SourceOf(AmbienceLayer.Wind).outputAudioMixerGroup, "đi qua bus Ambience");
                }

                amb.SetProfile(AmbienceProfiles.For("frontier"));
                AmbienceInputs s = Day();
                s.Rain = 1f;
                s.Indoor = 1f;
                for (int i = 0; i < 120; i++) amb.Tick(0.05f, s, Vector3.zero);
                AudioSource rain = amb.SourceOf(AmbienceLayer.Rain);
                Assert.IsNotNull(rain.clip);
                Assert.AreEqual(amb.TargetOf(AmbienceLayer.Rain), rain.volume, 0.01f);
                Assert.AreEqual(AmbienceMix.RoofRainCutoff, amb.LowPassOf(AmbienceLayer.Rain).cutoffFrequency, 20f);
                Assert.IsNull(amb.SourceOf(AmbienceLayer.Night).clip, "ban ngày không có côn trùng");

                // Ra ngoài, tạnh, đêm: mưa tắt dần rồi dừng nguồn, côn trùng lên.
                s = Night();
                for (int i = 0; i < 120; i++) amb.Tick(0.05f, s, Vector3.zero);
                Assert.IsNull(rain.clip, "lớp câm quá 2 s thì dừng nguồn");
                Assert.Greater(amb.SourceOf(AmbienceLayer.Night).volume, 0.1f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Controller_PlaysDistantBattle_ThroughEngine_OnAmbienceBus()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            var go = new GameObject("TestAmbienceBattle");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                engine.InitializeForTesting(library, mixer, new System.Random(4));
                engine.SetWorldProbe(null);
                var amb = go.AddComponent<AmbienceController>();
                amb.Initialize(engine, library, 5);
                amb.SetProfile(AmbienceProfiles.For("verdun"));
                AmbienceInputs s = Day();
                s.Battle = true;
                for (int i = 0; i < 2400; i++) amb.Tick(0.05f, s, Vector3.zero);
                int battle = amb.EventCounts[(int)AmbienceEventKind.DistantRifle]
                    + amb.EventCounts[(int)AmbienceEventKind.DistantMachineGun]
                    + amb.EventCounts[(int)AmbienceEventKind.DistantArtillery];
                Assert.Greater(battle, 0, "120 s ở Verdun phải có chiến trường xa");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
