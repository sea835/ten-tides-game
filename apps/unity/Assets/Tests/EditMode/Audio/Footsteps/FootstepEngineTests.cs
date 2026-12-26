using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Footsteps;
using TenTides.Character;
using TenTides.Core.Character;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Tests.EditMode.Audio.Footsteps
{
    /// <summary>
    /// B-AUD-2 (AUD-STEPS) qua AudioEngine thật (kho mẫu thật): mỗi bước đúng nhóm bề mặt, tầm nghe, đồng đội nhỏ hơn địch,
    /// bản thân không định vị, hạn mức 8 người; dò bề mặt trên bản đồ nạp thật; SoldierFootsteps theo pha của Gait.
    /// </summary>
    public class FootstepEngineTests
    {
        private const string MixerAssetPath = "Assets/Audio/TenTides.mixer";

        private GameObject _go;
        private AudioEngine _engine;
        private double _now;

        [SetUp]
        public void SetUp()
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
            Assert.IsNotNull(library);
            _go = new GameObject("TestFootstepEngine");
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
            if (_go != null) UnityEngine.Object.DestroyImmediate(_go);
        }

        private List<AudioSource> Active()
        {
            var list = new List<AudioSource>();
            foreach (AudioSource s in _engine.GetPoolSources())
            {
                if (s != null && s.gameObject.activeSelf && s.clip != null) list.Add(s);
            }

            return list;
        }

        private static bool Has(List<AudioSource> sources, string group)
        {
            foreach (AudioSource s in sources)
            {
                if (s.clip.name.StartsWith(group + "_", StringComparison.Ordinal)) return true;
            }

            return false;
        }

        [Test]
        public void SampleGroups_ForEverySurfaceAndLayer_HaveClips()
        {
            var groups = new List<string> { "land", "foley_cloth", "foley_crawl", "foley_gear" };
            foreach (FootstepSurface s in Enum.GetValues(typeof(FootstepSurface))) groups.Add(FootstepSurfaces.GroupOf(s));
            foreach (string g in groups)
            {
                int clips = 0;
                foreach (SampleVariant v in _engine.Bank.GetGroupEntries(g)) if (v.Clip != null) clips++;
                Assert.GreaterOrEqual(clips, 4, $"{g}: cần ≥ 4 biến thể để không lặp");
            }
        }

        [Test]
        public void Enemy_Run_PlaysOneStepOnTheRightSurfaceGroup_ForEachSurface()
        {
            foreach (FootstepSurface surface in Enum.GetValues(typeof(FootstepSurface)))
            {
                SetUp();
                try
                {
                    int played = _engine.PlayFootstep(1, new Vector3(0f, 0f, 12f), FootstepKind.Run, surface, FootstepRelation.Enemy, 0);
                    // Bùn thêm một lớp "bụp" ướt; mọi bề mặt khác chỉ bước + vải.
                    int expected = surface == FootstepSurface.Mud ? 3 : 2;
                    Assert.AreEqual(expected, played, surface.ToString());
                    List<AudioSource> active = Active();
                    Assert.AreEqual(expected, active.Count, "chạy thường: một tiếng bước + một lớp vải (bùn: thêm 1)");
                    if (surface == FootstepSurface.Mud)
                    {
                        Assert.IsTrue(Has(active, "impact_mud"));
                    }
                    Assert.IsTrue(Has(active, FootstepSurfaces.GroupOf(surface)), $"thiếu {FootstepSurfaces.GroupOf(surface)}");
                    Assert.IsTrue(Has(active, "foley_cloth"));
                    foreach (AudioSource s in active) Assert.AreEqual(1f, s.spatialBlend, 1e-4f, "người khác được định vị");
                }
                finally
                {
                    TearDown();
                }
            }
        }

        [Test]
        public void Enemy_SprintOnMud_EveryLayerGetsAVoice()
        {
            // Bước lẻ (lúc đồ nghề thường lách cách): số lớp báo phát phải bằng số nguồn thật (nhóm Footstep trần 3 voice).
            int played = _engine.PlayFootstep(1, new Vector3(0f, 0f, 12f), FootstepKind.Sprint, FootstepSurface.Mud, FootstepRelation.Enemy, 1);
            Assert.AreEqual(3, played);
            Assert.AreEqual(3, Active().Count);
            Assert.IsTrue(Has(Active(), "impact_mud"));
        }

        [Test]
        public void Enemy_Prone_PlaysCrawlFoleyPlusSoftSurfaceUnderlay()
        {
            Assert.AreEqual(2, _engine.PlayFootstep(1, new Vector3(5f, 0f, 5f), FootstepKind.Prone, FootstepSurface.Sand, FootstepRelation.Enemy));
            List<AudioSource> active = Active();
            Assert.IsTrue(Has(active, "foley_crawl"));
            Assert.IsTrue(Has(active, "step_sand"));
        }

        [Test]
        public void Enemy_Land_PlaysThumpSurfaceAndGear()
        {
            Assert.AreEqual(3, _engine.PlayFootstep(1, new Vector3(0f, 0f, 20f), FootstepKind.Land, FootstepSurface.Metal, FootstepRelation.Enemy, 0, 0.8f));
            List<AudioSource> active = Active();
            Assert.IsTrue(Has(active, "land"));
            Assert.IsTrue(Has(active, "step_metal"));
            Assert.IsTrue(Has(active, "foley_gear"));
        }

        [Test]
        public void BeyondHearingRange_PlaysNothing_ByKind()
        {
            // Đi 28 m, chạy thường 34 m, nước rút 40 m, ngồi 25 m.
            var cases = new[]
            {
                (FootstepKind.Walk, 28f), (FootstepKind.Run, 34f), (FootstepKind.Sprint, 40f), (FootstepKind.Crouch, 25f), (FootstepKind.Prone, 25f),
            };
            foreach ((FootstepKind kind, float range) in cases)
            {
                Assert.AreEqual(0, _engine.PlayFootstep(1, new Vector3(0f, 0f, range + 1f), kind, FootstepSurface.Grass, FootstepRelation.Enemy), $"{kind} ngoài {range} m");
                Assert.AreEqual(0, Active().Count);
                Assert.Greater(_engine.PlayFootstep(2, new Vector3(0f, 0f, range * 0.5f), kind, FootstepSurface.Grass, FootstepRelation.Enemy), 0, $"{kind} trong {range} m");
                SetUpAgain();
            }
        }

        private void SetUpAgain()
        {
            TearDown();
            SetUp();
        }

        [Test]
        public void Ally_IsQuieterThanEnemy_AtSameDistanceAndSurface()
        {
            Vector3 at = new Vector3(8f, 0f, 8f);
            _engine.PlayFootstep(1, at, FootstepKind.Run, FootstepSurface.Concrete, FootstepRelation.Enemy);
            float enemy = MaxVolume(Active());
            SetUpAgain();
            _engine.PlayFootstep(1, at, FootstepKind.Run, FootstepSurface.Concrete, FootstepRelation.Ally);
            float ally = MaxVolume(Active());
            Assert.Greater(enemy, 0f);
            Assert.Less(ally, enemy * 0.6f, "đồng đội nhỏ hơn địch rõ rệt");
        }

        [Test]
        public void Self_IsNotPositional_AndMuchQuieterThanEnemyAtOneMeter()
        {
            Assert.Greater(_engine.PlayFootstep(PlayerFootsteps.SelfEmitterId, Vector3.zero, FootstepKind.Sprint, FootstepSurface.Metal, FootstepRelation.Self), 0);
            List<AudioSource> active = Active();
            Assert.Greater(active.Count, 0);
            foreach (AudioSource s in active) Assert.AreEqual(0f, s.spatialBlend, 1e-4f, "bản thân không định vị");
            float self = MaxVolume(active);

            SetUpAgain();
            _engine.PlayFootstep(7, new Vector3(0f, 0f, 1f), FootstepKind.Sprint, FootstepSurface.Metal, FootstepRelation.Enemy);
            float enemy = MaxVolume(Active());
            Assert.Less(self, enemy * 0.5f);
        }

        [Test]
        public void Self_IsNeverCountedAgainstTheEightPlayerBudget()
        {
            for (int i = 0; i < 20; i++) _engine.PlayFootstep(PlayerFootsteps.SelfEmitterId, Vector3.zero, FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Self, i);
            Assert.AreEqual(0, _engine.StepBudget.Tracked);
        }

        [Test]
        public void OnlyEightNearestEnemies_StepAtOnce()
        {
            int played = 0;
            for (int round = 0; round < 2; round++)
            {
                played = 0;
                for (int id = 0; id < 12; id++)
                {
                    // 12 địch cách 6, 8, ..., 28 m: tất cả trong tầm nghe nước rút, nhưng chỉ 8 người gần nhất được phát.
                    float d = 6f + 2f * id;
                    if (_engine.PlayFootstep(id + 1, new Vector3(0f, 0f, d), FootstepKind.Sprint, FootstepSurface.Dirt, FootstepRelation.Enemy) > 0) played++;
                }

                _now += 0.2;
            }

            Assert.AreEqual(FootstepBudget.DefaultCap, played);
        }

        [Test]
        public void PitchVaries_AndSampleDoesNotRepeatBackToBack()
        {
            var rates = new HashSet<float>();
            string last = null;
            int repeats = 0;
            for (int i = 0; i < 20; i++)
            {
                EmitGrassStep(ref last, ref repeats, rates, i);
            }

            Assert.GreaterOrEqual(rates.Count, 10, "cao độ khác nhau mỗi bước");
            Assert.AreEqual(0, repeats, "SampleBank không lặp liên tiếp cùng một mẫu");
        }

        // Giữ cùng một engine (kho mẫu nhớ mẫu vừa phát); dọn nguồn đã dùng bằng cách đẩy đồng hồ qua hết thời lượng mẫu.
        private void EmitGrassStep(ref string last, ref int repeats, HashSet<float> rates, int i)
        {
            _now += 1.0;
            _engine.Tick(_now, 0.016f);
            _engine.EmitFootstep(new Vector3(0f, 0f, 10f), FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Enemy, i);
            foreach (AudioSource s in Active())
            {
                if (!s.clip.name.StartsWith("step_grass_", StringComparison.Ordinal)) continue;
                rates.Add(s.pitch);
                if (s.clip.name == last) repeats++;
                last = s.clip.name;
            }
        }

        private static float MaxVolume(List<AudioSource> sources)
        {
            float m = 0f;
            foreach (AudioSource s in sources) m = Mathf.Max(m, s.volume);
            return m;
        }

        // ------------------------------------------------------------------ SoldierFootsteps theo pha Gait

        [Test]
        public void SoldierFootsteps_FiresOncePerFootfall_AtGaitCadence()
        {
            var soldier = new GameObject("TestSoldier");
            try
            {
                soldier.transform.position = new Vector3(0f, 0f, 15f);
                SoldierFootsteps steps = SoldierFootsteps.For(soldier); steps.UseEngine(_engine);
                Assert.AreSame(steps, SoldierFootsteps.For(soldier), "For không thêm bản thứ hai");

                // Đồng hồ âm thanh đứng yên để nguồn không bị thu hồi; không có bản đồ trong cảnh nên bề mặt là cỏ.
                double phase = 0;
                steps.Feed(phase, 5.5f, false, false, true, "red");
                const double seconds = 2.0;
                for (int f = 0; f < (int)(seconds * 60); f++)
                {
                    phase += (1.0 / 60) * Gait.PhaseRate(5.5, GaitMode.Stand);
                    steps.Feed(phase, 5.5f, false, false, true, "red");
                }

                int grass = 0;
                foreach (AudioSource s in Active())
                {
                    if (s.clip.name.StartsWith("step_grass_", StringComparison.Ordinal)) grass++;
                }

                Assert.AreEqual(Gait.Cadence(5.5) * seconds, grass, 1.5, "một tiếng bước mỗi lần chân chạm đất");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(soldier);
            }
        }

        [Test]
        public void SoldierFootsteps_NotStepping_StaysSilent()
        {
            var soldier = new GameObject("TestSoldierAir");
            try
            {
                soldier.transform.position = new Vector3(0f, 0f, 10f);
                SoldierFootsteps steps = SoldierFootsteps.For(soldier); steps.UseEngine(_engine);
                steps.Feed(0, 5.5f, false, false, false, "red");
                steps.Feed(3.5, 5.5f, false, false, false, "red"); // vượt π nhưng đang ở trên không/bơi
                steps.Feed(7.0, 0.2f, false, false, true, "red");  // quá chậm
                Assert.AreEqual(0, Active().Count);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(soldier);
            }
        }

        [Test]
        public void SoldierFootsteps_FootfallInRange_PlaysAtTheSoldierFeet_AndFarOneDoesNot()
        {
            var near = new GameObject("NearSoldier");
            var far = new GameObject("FarSoldier");
            try
            {
                near.transform.position = new Vector3(10f, 0f, 0f);
                far.transform.position = new Vector3(0f, 0f, 60f);
                SoldierFootsteps a = SoldierFootsteps.For(near); a.UseEngine(_engine);
                SoldierFootsteps b = SoldierFootsteps.For(far); b.UseEngine(_engine);
                a.Feed(0.1, 5.5f, false, false, true, "red");
                b.Feed(0.1, 5.5f, false, false, true, "red");
                a.Feed(3.3, 5.5f, false, false, true, "red");
                b.Feed(3.3, 5.5f, false, false, true, "red");

                List<AudioSource> active = Active();
                Assert.Greater(active.Count, 0, "địch ở 10 m phải nghe được");
                foreach (AudioSource s in active)
                {
                    Assert.AreEqual(10f, s.transform.position.x, 0.01f, "âm đặt ở chân người bước, bên phải người nghe (định hướng)");
                    Assert.Less(s.transform.position.z, 1f);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(near);
                UnityEngine.Object.DestroyImmediate(far);
            }
        }

        [Test]
        public void SoldierFootsteps_Land_HardFallPlaysThump_SoftFallIsSilent()
        {
            var soldier = new GameObject("LandSoldier");
            try
            {
                soldier.transform.position = new Vector3(0f, 0f, 12f);
                SoldierFootsteps steps = SoldierFootsteps.For(soldier); steps.UseEngine(_engine);
                steps.Land(4f, "red");
                Assert.AreEqual(0, Active().Count, "rơi dưới 6 m/s không phát");
                steps.Land(11f, "red");
                Assert.IsTrue(Has(Active(), "land"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(soldier);
            }
        }

        // ------------------------------------------------------------------ dò bề mặt trên bản đồ nạp thật

        [Test]
        public void Probe_OnLoadedMap_ReadsBoxMaterialUnderFeet()
        {
            using (LoadedMap map = MapLoader.Load("frontier", 1u, null))
            {
                Physics.SyncTransforms();
                BoxPlacement[] boxes = map.Placements.boxes;
                var probe = new FootstepSurfaceProbe();
                var seen = new HashSet<FootstepSurface>();
                int verified = 0;
                for (int i = 0; i < boxes.Length && verified < 40; i++)
                {
                    BoxPlacement b = boxes[i];
                    BoxCollider col = map.GetBoxCollider(i);
                    if (!b.solid || col == null || b.pitch != 0f || b.roll != 0f || b.w < 1.5f || b.d < 1.5f || b.h < 0.3f) continue;

                    Vector3 top = col.transform.position + Vector3.up * (b.h * 0.5f);
                    if (!Physics.Raycast(top + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider != col) continue; // có khối khác che mặt trên

                    FootstepSurface expected = FootstepSurfaces.FromBoxMat(b.mat, b.deck);
                    if (FootstepSurfaces.IsWading(hit.point.y, map.Meta.seaLevel)) continue;
                    Assert.AreEqual(expected, probe.Sample(map, hit.point), $"box {i} mat '{b.mat}'");
                    seen.Add(expected);
                    verified++;
                }

                Assert.GreaterOrEqual(verified, 5, "cần kiểm ít nhất vài khối thật");
            }
        }

        [Test]
        public void Probe_BelowSeaLevel_IsWater_AndHighGroundIsNot()
        {
            using (LoadedMap map = MapLoader.Load("frontier", 1u, null))
            {
                Physics.SyncTransforms();
                var probe = new FootstepSurfaceProbe();
                Vector3 p = map.Terrain.transform.position + new Vector3(map.TerrainData.size.x * 0.5f, 0f, map.TerrainData.size.z * 0.5f);
                Assert.AreEqual(FootstepSurface.Water, probe.Sample(map, new Vector3(p.x, map.Meta.seaLevel - 0.3f, p.z)));

                float h = map.Terrain.SampleHeight(p) + map.Terrain.transform.position.y;
                if (h > map.Meta.seaLevel + 0.2f)
                {
                    FootstepSurface s = probe.Sample(map, new Vector3(p.x, h, p.z));
                    Assert.AreNotEqual(FootstepSurface.Water, s);
                }
            }
        }

        [Test]
        public void Probe_NoMap_FallsBackToGrass()
        {
            Assert.AreEqual(FootstepSurface.Grass, new FootstepSurfaceProbe().Sample((LoadedMap)null, Vector3.zero));
        }
    }
}
