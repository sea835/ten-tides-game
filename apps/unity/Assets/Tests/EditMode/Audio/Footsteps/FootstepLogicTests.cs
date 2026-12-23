using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Audio;
using TenTides.Audio.Footsteps;
using TenTides.Core.Character;

namespace TenTides.Tests.EditMode.Audio.Footsteps
{
    /// <summary>B-AUD-2 (AUD-STEPS): phần thuần số của bước chân: bề mặt, lớp âm, nhịp theo Gait, hạn mức 8 người.</summary>
    public class FootstepLogicTests
    {
        private static readonly FootstepSurface[] AllSurfaces = (FootstepSurface[])Enum.GetValues(typeof(FootstepSurface));
        private static readonly FootstepKind[] AllKinds = (FootstepKind[])Enum.GetValues(typeof(FootstepKind));
        private static readonly FootstepRelation[] AllRelations = (FootstepRelation[])Enum.GetValues(typeof(FootstepRelation));

        // ------------------------------------------------------------------ bề mặt

        // Mọi BoxMat của packages/content/src/battle.ts (như SurfaceMaterialTests) và bề mặt mong đợi (web: surface.ts BY_MAT).
        [TestCase("concrete", FootstepSurface.Concrete)]
        [TestCase("plaster", FootstepSurface.Concrete)]
        [TestCase("brick", FootstepSurface.Concrete)]
        [TestCase("stone", FootstepSurface.Concrete)]
        [TestCase("road", FootstepSurface.Concrete)]
        [TestCase("roof", FootstepSurface.Concrete)]
        [TestCase("concrete_top", FootstepSurface.Concrete)]
        [TestCase("stone_top", FootstepSurface.Concrete)]
        [TestCase("metal", FootstepSurface.Metal)]
        [TestCase("container", FootstepSurface.Metal)]
        [TestCase("hull", FootstepSurface.Metal)]
        [TestCase("rust", FootstepSurface.Metal)]
        [TestCase("fence", FootstepSurface.Metal)]
        [TestCase("sign", FootstepSurface.Metal)]
        [TestCase("wood", FootstepSurface.Wood)]
        [TestCase("sandbag", FootstepSurface.Sand)]
        [TestCase("", FootstepSurface.Concrete)]
        [TestCase(null, FootstepSurface.Concrete)]
        [TestCase("Wood", FootstepSurface.Wood)]
        public void BoxMat_MapsToSurface(string mat, FootstepSurface expected)
        {
            Assert.AreEqual(expected, FootstepSurfaces.FromBoxMat(mat));
        }

        [Test]
        public void DeckBox_IsAlwaysMetal()
        {
            Assert.AreEqual(FootstepSurface.Metal, FootstepSurfaces.FromBoxMat("wood", deck: true));
            Assert.AreEqual(FootstepSurface.Metal, FootstepSurfaces.FromBoxMat("concrete", deck: true));
        }

        [Test]
        public void EverySurface_HasItsOwnStepGroup()
        {
            var seen = new HashSet<string>();
            foreach (FootstepSurface s in AllSurfaces)
            {
                string g = FootstepSurfaces.GroupOf(s);
                StringAssert.StartsWith("step_", g);
                Assert.IsTrue(seen.Add(g), "nhóm trùng: " + g);
            }

            Assert.AreEqual(9, seen.Count, "9 bề mặt: cỏ, đất, cát, bê tông, gỗ, kim loại, nước nông, tuyết, bùn");
        }

        [TestCase("temperate", 4)]
        [TestCase("jungle", 4)]
        [TestCase("mud", 4)]
        [TestCase("default", 4)]
        [TestCase("desert", 3)]
        [TestCase("snow", 3)]
        public void Terrain_LayerCount_MatchesBiomeSets(string biome, int layers)
        {
            Assert.AreEqual(layers, FootstepSurfaces.LayerCount(biome));
        }

        [Test]
        public void Terrain_ChannelOfLayer_SkipsUnusedGrassChannel()
        {
            // desert/snow: [cát, (bỏ), đá, đất] -> lớp 0,1,2 là kênh 0,2,3.
            Assert.AreEqual(0, FootstepSurfaces.ChannelOfLayer("desert", 0));
            Assert.AreEqual(2, FootstepSurfaces.ChannelOfLayer("desert", 1));
            Assert.AreEqual(3, FootstepSurfaces.ChannelOfLayer("desert", 2));
            Assert.AreEqual(-1, FootstepSurfaces.ChannelOfLayer("desert", 3));
            Assert.AreEqual(1, FootstepSurfaces.ChannelOfLayer("temperate", 1));
        }

        [Test]
        public void Terrain_DominantLayer_PicksSurface()
        {
            // temperate: [cát, cỏ, đá, đất]
            Assert.AreEqual(FootstepSurface.Grass, FootstepSurfaces.FromSplatWeights("temperate", new[] { 0.1f, 0.7f, 0.1f, 0.1f }, 4));
            Assert.AreEqual(FootstepSurface.Sand, FootstepSurfaces.FromSplatWeights("temperate", new[] { 0.6f, 0.2f, 0.1f, 0.1f }, 4));
            Assert.AreEqual(FootstepSurface.Concrete, FootstepSurfaces.FromSplatWeights("temperate", new[] { 0.1f, 0.1f, 0.7f, 0.1f }, 4));
            Assert.AreEqual(FootstepSurface.Dirt, FootstepSurfaces.FromSplatWeights("temperate", new[] { 0.1f, 0.1f, 0.1f, 0.7f }, 4));
            // snow: [tuyết, đá, đất] -> lớp 0 là tuyết.
            Assert.AreEqual(FootstepSurface.Snow, FootstepSurfaces.FromSplatWeights("snow", new[] { 0.8f, 0.1f, 0.1f }, 3));
            Assert.AreEqual(FootstepSurface.Dirt, FootstepSurfaces.FromSplatWeights("snow", new[] { 0.1f, 0.1f, 0.8f }, 3));
            Assert.AreEqual(FootstepSurface.Sand, FootstepSurfaces.FromSplatWeights("desert", new[] { 0.8f, 0.1f, 0.1f }, 3));
            Assert.AreEqual(FootstepSurface.Grass, FootstepSurfaces.FromSplatWeights("jungle", new[] { 0.1f, 0.8f, 0.05f, 0.05f }, 4));
        }

        [Test]
        public void Terrain_SingleLayerOrMismatch_FallsBackToBiomeDefault()
        {
            Assert.AreEqual(FootstepSurface.Snow, FootstepSurfaces.FromSplatWeights("snow", new[] { 1f }, 1));
            Assert.AreEqual(FootstepSurface.Sand, FootstepSurfaces.FromSplatWeights("desert", new[] { 0.2f, 0.8f }, 2));
            Assert.AreEqual(FootstepSurface.Grass, FootstepSurfaces.FromSplatWeights("temperate", null, 0));
            Assert.AreEqual(FootstepSurface.Mud, FootstepSurfaces.DefaultForBiome("mud"));
        }

        [Test]
        public void Wading_IsFeetBelowSeaPlus5cm()
        {
            Assert.IsTrue(FootstepSurfaces.IsWading(-0.5f, 0f));
            Assert.IsTrue(FootstepSurfaces.IsWading(0.04f, 0f));
            Assert.IsFalse(FootstepSurfaces.IsWading(0.06f, 0f));
            Assert.IsTrue(FootstepSurfaces.IsWading(4.9f, 5f));
        }

        // ------------------------------------------------------------------ lớp âm

        [Test]
        public void Plan_EveryCombination_FitsBufferAndUsesKnownGroups()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            foreach (FootstepKind k in AllKinds)
            foreach (FootstepSurface s in AllSurfaces)
            foreach (FootstepRelation r in AllRelations)
            foreach (int idx in new[] { 0, 1 })
            {
                int n = FootstepPlanner.Plan(k, s, r, 0.5f, idx, buf);
                Assert.That(n, Is.InRange(1, FootstepPlanner.MaxLayers), $"{k}/{s}/{r}");
                for (int i = 0; i < n; i++)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(buf[i].Group));
                    Assert.Greater(buf[i].Volume, 0f);
                    Assert.Less(buf[i].Volume, 1f, "không có lớp nào át cả mix");
                    Assert.Greater(buf[i].Rate, 0.5f);
                }
            }
        }

        [Test]
        public void Plan_MainLayer_IsTheSurfaceGroup_ExceptCrawlAndLand()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            foreach (FootstepSurface s in AllSurfaces)
            {
                foreach (FootstepKind k in new[] { FootstepKind.Walk, FootstepKind.Run, FootstepKind.Sprint, FootstepKind.Crouch })
                {
                    FootstepPlanner.Plan(k, s, FootstepRelation.Enemy, 0f, 0, buf);
                    Assert.AreEqual(FootstepSurfaces.GroupOf(s), buf[0].Group, $"{k}/{s}");
                }

                // Trườn: vải kéo lê là chính, bề mặt chỉ làm lớp lót.
                int n = FootstepPlanner.Plan(FootstepKind.Prone, s, FootstepRelation.Enemy, 0f, 0, buf);
                Assert.AreEqual("foley_crawl", buf[0].Group);
                Assert.AreEqual(FootstepSurfaces.GroupOf(s), buf[1].Group);
                Assert.Less(buf[1].Volume, buf[0].Volume);
                Assert.AreEqual(2, n);

                // Đáp đất: dậm trầm + tiếng bề mặt + đồ nghề.
                n = FootstepPlanner.Plan(FootstepKind.Land, s, FootstepRelation.Enemy, 1f, 0, buf);
                Assert.AreEqual("land", buf[0].Group);
                Assert.AreEqual(FootstepSurfaces.GroupOf(s), buf[1].Group);
                Assert.AreEqual("foley_gear", buf[2].Group);
                Assert.AreEqual(3, n);
            }
        }

        [Test]
        public void Plan_GearRattle_OnlyOnOddStepsWhenRunning_AndNeverForSelf()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            Assert.AreEqual(2, FootstepPlanner.Plan(FootstepKind.Sprint, FootstepSurface.Grass, FootstepRelation.Enemy, 0f, 0, buf));
            Assert.AreEqual(3, FootstepPlanner.Plan(FootstepKind.Sprint, FootstepSurface.Grass, FootstepRelation.Enemy, 0f, 1, buf));
            Assert.AreEqual("foley_gear", buf[2].Group);
            Assert.AreEqual(2, FootstepPlanner.Plan(FootstepKind.Sprint, FootstepSurface.Grass, FootstepRelation.Self, 0f, 1, buf));
            Assert.AreEqual(2, FootstepPlanner.Plan(FootstepKind.Walk, FootstepSurface.Grass, FootstepRelation.Enemy, 0f, 1, buf), "đi bộ không lách cách");
        }

        [Test]
        public void Hearing_RangesFrom25To40Meters_ByKind()
        {
            Assert.AreEqual(25f, FootstepPlanner.HearingOf(FootstepKind.Crouch));
            Assert.AreEqual(25f, FootstepPlanner.HearingOf(FootstepKind.Prone));
            Assert.AreEqual(40f, FootstepPlanner.HearingOf(FootstepKind.Sprint));
            Assert.Less(FootstepPlanner.HearingOf(FootstepKind.Walk), FootstepPlanner.HearingOf(FootstepKind.Run));
            Assert.Less(FootstepPlanner.HearingOf(FootstepKind.Run), FootstepPlanner.HearingOf(FootstepKind.Sprint));
            foreach (FootstepKind k in AllKinds)
            foreach (float h in new[] { 0f, 0.5f, 1f })
            {
                Assert.That(FootstepPlanner.HearingOf(k, h), Is.InRange(25f, 40f), $"{k} {h}");
            }

            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            int n = FootstepPlanner.Plan(FootstepKind.Land, FootstepSurface.Metal, FootstepRelation.Enemy, 1f, 0, buf);
            for (int i = 0; i < n; i++) Assert.AreEqual(40f, buf[i].Hearing);
        }

        [Test]
        public void Volume_EnemyLoudest_AllyQuieter_SelfQuietest()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            foreach (FootstepKind k in AllKinds)
            foreach (FootstepSurface s in AllSurfaces)
            {
                FootstepPlanner.Plan(k, s, FootstepRelation.Enemy, 0.6f, 0, buf);
                float enemy = buf[0].Volume;
                FootstepPlanner.Plan(k, s, FootstepRelation.Ally, 0.6f, 0, buf);
                float ally = buf[0].Volume;
                FootstepPlanner.Plan(k, s, FootstepRelation.Self, 0.6f, 0, buf);
                float self = buf[0].Volume;
                Assert.Less(ally, enemy * 0.6f, $"đồng đội phải nhỏ hơn địch ({k}/{s})");
                Assert.Less(self, ally, $"bản thân nhỏ hơn đồng đội ({k}/{s})");
                Assert.Less(self, 0.2f, $"bản thân không át ({k}/{s})");
            }
        }

        [Test]
        public void Volume_GrowsWithSpeedAndShrinksWhenSneaking()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            float V(FootstepKind k)
            {
                FootstepPlanner.Plan(k, FootstepSurface.Concrete, FootstepRelation.Enemy, 0f, 0, buf);
                return buf[0].Volume;
            }

            Assert.Less(V(FootstepKind.Crouch), V(FootstepKind.Walk));
            Assert.Less(V(FootstepKind.Walk), V(FootstepKind.Run));
            Assert.Less(V(FootstepKind.Run), V(FootstepKind.Sprint));
        }

        [Test]
        public void Volume_LoudSurfacesCarryMore()
        {
            Assert.Greater(FootstepPlanner.SurfaceGain(FootstepSurface.Metal), FootstepPlanner.SurfaceGain(FootstepSurface.Grass));
            Assert.Greater(FootstepPlanner.SurfaceGain(FootstepSurface.Concrete), FootstepPlanner.SurfaceGain(FootstepSurface.Snow));
        }

        [Test]
        public void Priority_EnemyIsVital_OthersCombat()
        {
            var buf = new FootstepLayer[FootstepPlanner.MaxLayers];
            FootstepPlanner.Plan(FootstepKind.Run, FootstepSurface.Dirt, FootstepRelation.Enemy, 0f, 0, buf);
            Assert.AreEqual(VoicePriority.Vital, buf[0].Priority);
            FootstepPlanner.Plan(FootstepKind.Run, FootstepSurface.Dirt, FootstepRelation.Ally, 0f, 0, buf);
            Assert.AreEqual(VoicePriority.Combat, buf[0].Priority);
        }

        [Test]
        public void KindFor_FollowsStanceThenSpeed()
        {
            Assert.AreEqual(FootstepKind.Prone, FootstepPlanner.KindFor(5f, true, true));
            Assert.AreEqual(FootstepKind.Crouch, FootstepPlanner.KindFor(5f, true, false));
            Assert.AreEqual(FootstepKind.Walk, FootstepPlanner.KindFor(1.4f, false, false));
            Assert.AreEqual(FootstepKind.Run, FootstepPlanner.KindFor(5.5f, false, false));
            Assert.AreEqual(FootstepKind.Sprint, FootstepPlanner.KindFor(8.6f, false, false));
        }

        [Test]
        public void LandHardness_MatchesWebScale()
        {
            Assert.AreEqual(0f, FootstepPlanner.LandHardness(5.9f), "dưới 6 m/s không phát (web: minVy < -6)");
            Assert.AreEqual((6f - 3.5f) / 9f, FootstepPlanner.LandHardness(6f), 1e-5f);
            Assert.AreEqual(1f, FootstepPlanner.LandHardness(30f));
        }

        // ------------------------------------------------------------------ nhịp theo Gait

        /// <summary>Mô phỏng đi trong <paramref name="seconds"/> giây ở tốc độ v, đếm số tiếng bước.</summary>
        private static int CountSteps(double v, GaitMode mode, double seconds, double dt, List<int> sides = null)
        {
            var f = new FootstepPhase();
            double phase = 0;
            int count = 0;
            f.Advance(phase);
            for (double t = 0; t < seconds; t += dt)
            {
                phase += dt * Gait.PhaseRate(v, mode);
                if (f.Advance(phase))
                {
                    count++;
                    sides?.Add(f.Side);
                }
            }

            return count;
        }

        [TestCase(1.4, GaitMode.Stand)]
        [TestCase(5.5, GaitMode.Stand)]
        [TestCase(8.6, GaitMode.Stand)]
        [TestCase(1.2, GaitMode.Crouch)]
        [TestCase(1.0, GaitMode.Prone)]
        public void Steps_OnePerFootfall_AtGaitCadence(double v, GaitMode mode)
        {
            const double seconds = 20;
            int steps = CountSteps(v, mode, seconds, 1.0 / 60);
            double expected = Gait.Cadence(v, mode) * seconds;
            Assert.AreEqual(expected, steps, 1.5, "một tiếng mỗi bước, đúng nhịp Gait");
        }

        [Test]
        public void Steps_AlternateRightAndLeft()
        {
            var sides = new List<int>();
            CountSteps(5.5, GaitMode.Stand, 5, 1.0 / 60, sides);
            Assert.GreaterOrEqual(sides.Count, 10);
            for (int i = 1; i < sides.Count; i++) Assert.AreEqual(-sides[i - 1], sides[i], "chân đổi bên mỗi bước");
        }

        [Test]
        public void Steps_SameCountAtLowAndHighFrameRate()
        {
            int a = CountSteps(5.5, GaitMode.Stand, 20, 1.0 / 144);
            int b = CountSteps(5.5, GaitMode.Stand, 20, 1.0 / 30);
            Assert.AreEqual(a, b, 1);
        }

        [Test]
        public void Phase_ResetAndRewind_DoNotFire()
        {
            var f = new FootstepPhase();
            Assert.IsFalse(f.Advance(100.0), "lần đầu chỉ đồng bộ");
            Assert.IsFalse(f.Advance(0.0), "pha lùi (ResetAnimatorState) không phát");
            Assert.IsFalse(f.Advance(1.0));
            Assert.IsTrue(f.Advance(3.2), "vượt π");
            Assert.IsFalse(f.Advance(3.3));
            f.Reset();
            Assert.IsFalse(f.Advance(50.0));
        }

        [Test]
        public void Phase_BigFrameSkippingSeveralSteps_FiresOnce()
        {
            var f = new FootstepPhase();
            f.Advance(0.1);
            Assert.IsTrue(f.Advance(0.1 + 4 * Math.PI));
            Assert.IsFalse(f.Advance(0.1 + 4 * Math.PI + 0.01));
        }

        // ------------------------------------------------------------------ hạn mức 8 người

        [Test]
        public void Budget_OnlyEightNearestMayStep()
        {
            var b = new FootstepBudget();
            double now = 10;
            var allowed = new List<int>();
            // 12 người ở cách 5, 10, ..., 60 m (id = chỉ số). Mỗi người báo một bước.
            for (int round = 0; round < 2; round++)
            {
                allowed.Clear();
                for (int id = 0; id < 12; id++)
                {
                    if (b.Allow(id, 5f * (id + 1), now)) allowed.Add(id);
                }

                now += 0.3;
            }

            // Vòng hai: ai cũng đã được ghi nhận nên chỉ 8 người gần nhất còn được.
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, allowed);
        }

        [Test]
        public void Budget_NearPlayerTakesSlotFromFarOne()
        {
            var b = new FootstepBudget(2);
            double now = 1;
            Assert.IsTrue(b.Allow(1, 30f, now));
            Assert.IsTrue(b.Allow(2, 20f, now));
            Assert.IsFalse(b.Allow(3, 35f, now), "xa nhất, hết chỗ");
            Assert.IsTrue(b.Allow(4, 5f, now), "gần hơn thì được");
            Assert.IsFalse(b.Allow(1, 30f, now + 0.1), "người 1 đã bị đẩy ra");
        }

        [Test]
        public void Budget_FreesSlotsAfterOneSecondOfSilence()
        {
            var b = new FootstepBudget(1);
            Assert.IsTrue(b.Allow(1, 10f, 0));
            Assert.IsFalse(b.Allow(2, 20f, 0.5));
            Assert.IsTrue(b.Allow(2, 20f, 2.0), "người 1 im quá 1 s thì nhường chỗ");
            Assert.AreEqual(1, b.Tracked);
        }

        [Test]
        public void Teams_SameNonEmptyTeamIsAlly_ElseEnemy()
        {
            Assert.AreEqual(FootstepRelation.Ally, FootstepTeams.RelationOf("blue", "blue"));
            Assert.AreEqual(FootstepRelation.Enemy, FootstepTeams.RelationOf("blue", "red"));
            Assert.AreEqual(FootstepRelation.Enemy, FootstepTeams.RelationOf("", ""), "không chia đội: ai cũng là địch");
            Assert.AreEqual(FootstepRelation.Enemy, FootstepTeams.RelationOf(null, null));
        }
    }
}
