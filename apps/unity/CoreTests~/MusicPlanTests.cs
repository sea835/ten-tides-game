// Nhạc nền trận (A10 / B-AUD-14): chọn lớp theo pha, mức, crossfade, duck, lịch tiếng dâng, thắng/thua. Số kỳ vọng tính tay từ
// Soundscape.tsx Music.war() (mức ended 0,45, shrink 0,72, fight 0,5, lobby 0,95; swell 22–40 s giữa trận, 14–26 s sảnh, ×0,7 vùng co).
using System;
using NUnit.Framework;
using TenTides.Core.Audio;

namespace TenTides.Core.Tests
{
    public class MusicPlanTests
    {
        private const float Dt = 1f / 60f;

        private static void Run(MusicMixer m, float seconds)
        {
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < n; i++) m.Tick(Dt);
        }

        [Test]
        public void PhaseOf_MapsServerPhases()
        {
            Assert.AreEqual(MusicPhase.None, MusicPlan.PhaseOf(null, false));
            Assert.AreEqual(MusicPhase.None, MusicPlan.PhaseOf("", true));
            Assert.AreEqual(MusicPhase.Lobby, MusicPlan.PhaseOf("lobby", false));
            Assert.AreEqual(MusicPhase.Lobby, MusicPlan.PhaseOf("prep", true));
            Assert.AreEqual(MusicPhase.Fight, MusicPlan.PhaseOf("battle", false));
            Assert.AreEqual(MusicPhase.Shrink, MusicPlan.PhaseOf("battle", true));
            Assert.AreEqual(MusicPhase.Ended, MusicPlan.PhaseOf("ended", true));
        }

        [Test]
        public void Level_MatchesWeb()
        {
            Assert.AreEqual(0f, MusicPlan.Level(MusicPhase.None));
            Assert.AreEqual(0.95f, MusicPlan.Level(MusicPhase.Lobby));
            Assert.AreEqual(0.5f, MusicPlan.Level(MusicPhase.Fight));
            Assert.AreEqual(0.72f, MusicPlan.Level(MusicPhase.Shrink));
            Assert.AreEqual(0.45f, MusicPlan.Level(MusicPhase.Ended));
        }

        [Test]
        public void TrackGain_UsesOnlyTheLoopsOfThePhase()
        {
            int[][] used =
            {
                new int[0],
                new[] { MusicTracks.DroneLobby, MusicTracks.DrumsLobby },
                new[] { MusicTracks.DroneFight, MusicTracks.DrumsFight },
                new[] { MusicTracks.DroneShrink, MusicTracks.DrumsShrink, MusicTracks.OstShrink },
                new[] { MusicTracks.DroneFight },
            };
            for (int p = 0; p < used.Length; p++)
            {
                for (int t = 0; t < MusicTracks.Count; t++)
                {
                    bool inPhase = Array.IndexOf(used[p], t) >= 0;
                    Assert.AreEqual(inPhase, MusicPlan.TrackGain((MusicPhase)p, t) > 0f, $"pha {(MusicPhase)p} khe {MusicTracks.Groups[t]}");
                }
            }

            Assert.AreEqual(MusicTracks.Count, MusicTracks.Groups.Length);
        }

        [Test]
        public void Mixer_StartsSilent_AndFadesInOverAboutTwoAndAHalfSeconds()
        {
            var m = new MusicMixer();
            Run(m, 1f);
            for (int t = 0; t < MusicTracks.Count; t++) Assert.AreEqual(0f, m.Gain(t));

            m.SetPhase(MusicPhase.Lobby);
            Run(m, 1f);
            float mid = m.Gain(MusicTracks.DroneLobby);
            Assert.Greater(mid, 0.05f);
            Assert.Less(mid, m.Target(MusicTracks.DroneLobby));
            Run(m, 3f); // vòng to nhất (trống sảnh 0,81) đầy sau ~3,4 s
            Assert.AreEqual(0.95f * 0.6f, m.Gain(MusicTracks.DroneLobby), 1e-5f);
            Assert.AreEqual(0.95f * 0.85f, m.Gain(MusicTracks.DrumsLobby), 1e-5f);
            Assert.AreEqual(0f, m.Gain(MusicTracks.DroneFight));
        }

        [Test]
        public void Mixer_Crossfade_LobbyToFightToShrinkToEnded()
        {
            var m = new MusicMixer();
            m.SetPhase(MusicPhase.Lobby);
            Run(m, 3f);
            m.SetPhase(MusicPhase.Fight);
            Run(m, 1f);
            Assert.Greater(m.Gain(MusicTracks.DroneLobby), 0f, "lobby còn mờ dần, chưa tắt hẳn");
            Assert.Greater(m.Gain(MusicTracks.DroneFight), 0f, "fight đã vào");
            Run(m, 3f);
            Assert.AreEqual(0f, m.Gain(MusicTracks.DroneLobby));
            Assert.IsFalse(m.Wanted(MusicTracks.DroneLobby), "hết dùng thì thả vòng");
            Assert.AreEqual(0.5f * 0.6f, m.Gain(MusicTracks.DroneFight), 1e-5f);
            Assert.AreEqual(0.5f * 0.64f, m.Gain(MusicTracks.DrumsFight), 1e-5f);

            m.SetPhase(MusicPhase.Shrink);
            Run(m, 4f);
            Assert.AreEqual(0f, m.Gain(MusicTracks.DroneFight));
            Assert.AreEqual(0.72f * 0.45f, m.Gain(MusicTracks.OstShrink), 1e-5f);

            m.SetPhase(MusicPhase.Ended);
            Run(m, 4f);
            Assert.AreEqual(0f, m.Gain(MusicTracks.OstShrink));
            Assert.AreEqual(0f, m.Gain(MusicTracks.DrumsShrink));
            Assert.AreEqual(0.45f * 0.26f, m.Gain(MusicTracks.DroneFight), 1e-5f);
        }

        [Test]
        public void Mixer_Disabled_SilencesEverything_AndReEnableFadesBack()
        {
            var m = new MusicMixer();
            m.SetPhase(MusicPhase.Shrink);
            Run(m, 4f);
            m.SetEnabled(false);
            for (int t = 0; t < MusicTracks.Count; t++) Assert.AreEqual(0f, m.Target(t));
            Run(m, 4f);
            for (int t = 0; t < MusicTracks.Count; t++)
            {
                Assert.AreEqual(0f, m.Gain(t));
                Assert.IsFalse(m.Wanted(t));
            }

            m.SetEnabled(true);
            Run(m, 4f);
            Assert.AreEqual(0.72f * 0.6f, m.Gain(MusicTracks.DroneShrink), 1e-5f);
        }

        [Test]
        public void Duck_DropsAboutSixDb_ThenReleases_AndLongestWins()
        {
            var m = new MusicMixer();
            m.SetPhase(MusicPhase.Lobby);
            Run(m, 4f);
            float full = m.Gain(MusicTracks.DroneLobby);
            m.Duck(1f);
            m.Duck(0.2f);
            Run(m, 0.5f);
            Assert.AreEqual(MusicPlan.DuckGain, m.DuckFactor, 0.01f);
            Assert.AreEqual(full * MusicPlan.DuckGain, m.Gain(MusicTracks.DroneLobby), full * 0.02f);
            Run(m, 4f);
            Assert.AreEqual(1f, m.DuckFactor, 0.01f);
            Assert.AreEqual(-6.02f, 20f * (float)Math.Log10(MusicPlan.DuckGain), 0.05f);
        }

        [Test]
        public void SwellDue_FiresOncePerSchedule_NotInEndedOrDisabled()
        {
            var m = new MusicMixer();
            Assert.IsFalse(m.SwellDue(0, 0.5), "chưa có pha");
            m.SetPhase(MusicPhase.Fight);
            Assert.IsFalse(m.SwellDue(100, 0.0), "lần đầu chỉ hẹn giờ: 22 s");
            Assert.IsFalse(m.SwellDue(121.9, 0.9));
            Assert.IsTrue(m.SwellDue(122.0, 0.9));
            Assert.IsFalse(m.SwellDue(122.1, 1.0), "hẹn lại: 22 + 18 = 40 s");
            Assert.IsFalse(m.SwellDue(162.0, 0.0));
            Assert.IsTrue(m.SwellDue(162.2, 0.0));

            m.SetPhase(MusicPhase.Ended);
            Assert.IsFalse(m.SwellDue(1000, 0.5));
            Assert.IsFalse(m.SwellDue(2000, 0.5));
            m.SetPhase(MusicPhase.Lobby);
            m.SetEnabled(false);
            Assert.IsFalse(m.SwellDue(3000, 0.5));
            Assert.IsFalse(m.SwellDue(4000, 0.5));
        }

        [Test]
        public void SwellDelay_RangesPerPhase()
        {
            Assert.AreEqual(14.0, MusicPlan.SwellDelay(MusicPhase.Lobby, 0), 1e-9);
            Assert.AreEqual(26.0, MusicPlan.SwellDelay(MusicPhase.Lobby, 1), 1e-9);
            Assert.AreEqual(22.0, MusicPlan.SwellDelay(MusicPhase.Fight, 0), 1e-9);
            Assert.AreEqual(40.0, MusicPlan.SwellDelay(MusicPhase.Fight, 1), 1e-9);
            Assert.AreEqual(22.0 * 0.7, MusicPlan.SwellDelay(MusicPhase.Shrink, 0), 1e-9);
            Assert.AreEqual(40.0 * 0.7, MusicPlan.SwellDelay(MusicPhase.Shrink, 1), 1e-9);
        }

        [Test]
        public void IsWin_ByIdOrTeam_EmptyIsLoss()
        {
            Assert.IsTrue(MusicPlan.IsWin("u1", "u1", "blue"));
            Assert.IsTrue(MusicPlan.IsWin("blue", "u1", "blue"));
            Assert.IsFalse(MusicPlan.IsWin("red", "u1", "blue"));
            Assert.IsFalse(MusicPlan.IsWin("u2", "u1", ""));
            Assert.IsFalse(MusicPlan.IsWin("", "u1", ""), "không ai sống sót");
            Assert.IsFalse(MusicPlan.IsWin("", "", ""), "rỗng khớp rỗng vẫn là thua");
            Assert.AreEqual("music_stinger_win", MusicPlan.StingerGroup(true));
            Assert.AreEqual("music_stinger_lose", MusicPlan.StingerGroup(false));
        }

        [Test]
        public void DuckTriggers_BlastAndHurt()
        {
            Assert.AreEqual(1.8f, MusicPlan.BlastDuckSeconds(10f, "shell"));
            Assert.AreEqual(1.2f, MusicPlan.BlastDuckSeconds(40f, "frag"));
            Assert.AreEqual(0f, MusicPlan.BlastDuckSeconds(70f, "shell"));
            Assert.AreEqual(0f, MusicPlan.BlastDuckSeconds(5f, "smoke"));
            Assert.AreEqual(0.9f, MusicPlan.HurtDuckSeconds(35f));
            Assert.AreEqual(0f, MusicPlan.HurtDuckSeconds(12f));
        }

        [Test]
        public void Tick_AllocatesNothing()
        {
            var m = new MusicMixer();
            m.SetPhase(MusicPhase.Shrink);
            for (int i = 0; i < 100; i++) m.Tick(Dt);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++)
            {
                m.Tick(Dt);
                m.SwellDue(i * 0.016, 0.3);
                m.Duck(0.5f);
                for (int t = 0; t < MusicTracks.Count; t++) m.Gain(t);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before; // tính trước khi Assert: đóng hộp tham số `0` (24 byte) xảy ra trước vế phải
            Assert.AreEqual(0L, allocated);
        }
    }
}
