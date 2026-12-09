using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Voice;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Tests.EditMode.Voice
{
    /// <summary>Chọn người nối, phím nói, trộn âm, biểu tượng trên đầu, HUD.</summary>
    public sealed class VoiceLogicTests
    {
        private static VoicePlayer P(string id, string team = "", bool bot = false, bool connected = true, bool alive = true, double x = 0, double z = 0, string name = null)
            => new VoicePlayer(id, name ?? id, team, bot, connected, alive, x, z);

        // ------------------------------------------------------------------------------------------ chọn người

        [Test]
        public void Planner_TeammatesBeforeNearest_AndRespectsMax()
        {
            var players = new List<VoicePlayer> { P("me", "blue", x: 0, z: 0) };
            players.Add(P("far-mate", "blue", x: 300, z: 0));
            players.Add(P("near-enemy", "red", x: 3, z: 0));
            players.Add(P("mid-enemy", "red", x: 30, z: 0));
            var result = new List<string>();
            VoicePeerPlanner.Wanted("me", players, 8, result);
            CollectionAssert.AreEqual(new[] { "far-mate", "near-enemy", "mid-enemy" }, result);
            VoicePeerPlanner.Wanted("me", players, 2, result);
            CollectionAssert.AreEqual(new[] { "far-mate", "near-enemy" }, result);
        }

        [Test]
        public void Planner_SkipsSelfBotsAndOffline_AndUnknownMe()
        {
            var players = new List<VoicePlayer> { P("me", "blue"), P("bot", "blue", bot: true), P("off", "blue", connected: false), P("ok", "red", x: 5) };
            var result = new List<string>();
            VoicePeerPlanner.Wanted("me", players, 8, result);
            CollectionAssert.AreEqual(new[] { "ok" }, result);
            VoicePeerPlanner.Wanted("nobody", players, 8, result);
            Assert.IsEmpty(result);
            VoicePeerPlanner.Wanted("", players, 8, result);
            Assert.IsEmpty(result);
        }

        [Test]
        public void Planner_NoTeam_NobodyIsMate_SortedByDistance_StableOnTies()
        {
            var players = new List<VoicePlayer> { P("me", ""), P("b", "", x: 10), P("a", "", x: 10), P("c", "", x: 2) };
            var result = new List<string>();
            VoicePeerPlanner.Wanted("me", players, 8, result);
            CollectionAssert.AreEqual(new[] { "c", "b", "a" }, result, "cùng khoảng cách giữ thứ tự danh sách như sort ổn định của JS");
        }

        // ------------------------------------------------------------------------------------------ phím nói

        [Test]
        public void TalkGate_PttOnlyTransmitsWhenHeld_AndMicAvailable()
        {
            var g = new VoiceTalkGate();
            Assert.IsFalse(g.Refresh(true, false, true, false, 0, out _), "không bấm thì không phát");
            Assert.IsFalse(g.SentOn);

            g.SetPtt(true, false);
            Assert.IsFalse(g.Refresh(true, false, false, false, 0, out _), "chưa có micro thì chưa phát");
            Assert.IsFalse(g.SentOn);

            Assert.IsTrue(g.Refresh(true, false, true, false, 0, out bool radioChanged));
            Assert.IsTrue(g.SentOn);
            Assert.IsFalse(g.SentRadio);
            Assert.IsFalse(radioChanged);
            Assert.IsFalse(g.Refresh(true, false, true, false, 10, out _), "không đổi thì không báo lại");

            g.SetPtt(false, false);
            Assert.IsTrue(g.Refresh(true, false, true, false, 20, out _));
            Assert.IsFalse(g.SentOn);
        }

        [Test]
        public void TalkGate_RadioNeedsHumanMates_AndReportsSquelchChange()
        {
            var g = new VoiceTalkGate();
            g.SetPtt(true, true);
            Assert.IsFalse(g.Refresh(true, false, true, hasRadioMates: false, 0, out _), "không có đồng đội người thì giữ bộ đàm cũng không phát");

            Assert.IsTrue(g.Refresh(true, false, true, true, 0, out bool changed));
            Assert.IsTrue(g.SentOn);
            Assert.IsTrue(g.SentRadio);
            Assert.IsTrue(changed);

            g.SetPtt(false, true);
            Assert.IsTrue(g.Refresh(true, false, true, true, 10, out changed));
            Assert.IsFalse(g.SentOn);
            Assert.IsFalse(g.SentRadio);
            Assert.IsTrue(changed);
        }

        [Test]
        public void TalkGate_PttAndRadio_TogglingRadioWhileTalking()
        {
            var g = new VoiceTalkGate();
            g.SetPtt(true, false);
            g.Refresh(true, false, true, true, 0, out _);
            Assert.IsFalse(g.SentRadio);
            g.SetPtt(true, true);
            Assert.IsTrue(g.Refresh(true, false, true, true, 0, out bool changed));
            Assert.IsTrue(g.SentOn);
            Assert.IsTrue(g.SentRadio);
            Assert.IsTrue(changed);
        }

        [Test]
        public void TalkGate_DisabledNeverTransmits_EvenWithKeyHeld()
        {
            var g = new VoiceTalkGate();
            g.SetPtt(true, false);
            Assert.IsFalse(g.Refresh(false, false, true, false, 0, out _));
            Assert.IsFalse(g.SentOn);
        }

        [Test]
        public void TalkGate_OpenMic_VadHangsFor450ms()
        {
            var g = new VoiceTalkGate();
            Assert.IsFalse(g.Refresh(true, true, true, false, 0, out _), "im lặng: không phát");
            g.ObserveLevel(0.02f, 100);
            Assert.IsFalse(g.Refresh(true, true, true, false, 100, out _), "dưới ngưỡng 0.025");
            g.ObserveLevel(0.03f, 1000);
            Assert.IsTrue(g.Refresh(true, true, true, false, 1000, out _));
            Assert.IsTrue(g.SentOn);
            Assert.IsFalse(g.Refresh(true, true, true, false, 1400, out _), "còn trong 450 ms");
            Assert.IsTrue(g.Refresh(true, true, true, false, 1460, out _));
            Assert.IsFalse(g.SentOn);
        }

        [Test]
        public void TalkGate_OpenMicOff_IgnoresVoiceLevel()
        {
            var g = new VoiceTalkGate();
            g.ObserveLevel(0.5f, 0);
            Assert.IsFalse(g.Refresh(true, false, true, false, 10, out _), "không mở micro luôn thì tiếng động không tự phát");
        }

        [Test]
        public void TalkGate_ReleaseAll()
        {
            var g = new VoiceTalkGate();
            g.SetPtt(true, false);
            g.SetPtt(true, true);
            g.ReleaseAll();
            Assert.IsFalse(g.PttHeld);
            Assert.IsFalse(g.RadioHeld);
        }

        // ------------------------------------------------------------------------------------------ trộn âm

        [Test]
        public void Mixer_RadioOnlyBetweenMates()
        {
            var set = VoiceSettings.CreateDefault();
            VoicePlayer me = P("me", "blue"), mate = P("m", "blue"), foe = P("f", "red"), noTeam = P("n", "");
            Assert.IsTrue(VoiceMixer.Compute("m", me, true, mate, true, true, Vector3.zero, set).Radio);
            Assert.IsFalse(VoiceMixer.Compute("f", me, true, foe, true, true, Vector3.zero, set).Radio);
            Assert.IsFalse(VoiceMixer.Compute("m", me, true, mate, true, false, Vector3.zero, set).Radio);
            VoicePlayer me2 = P("me", "");
            Assert.IsFalse(VoiceMixer.Compute("n", me2, true, noTeam, true, true, Vector3.zero, set).Radio, "không có phe thì không ai là đồng đội");
        }

        [Test]
        public void Mixer_MutedDeadAndVolume()
        {
            var set = VoiceSettings.CreateDefault();
            set.volume = 1.5f;
            VoicePlayer me = P("me", "blue"), who = P("w", "red");
            Assert.AreEqual(1.5f, VoiceMixer.Compute("w", me, true, who, true, false, Vector3.zero, set).Volume);
            set.muted.Add("w");
            Assert.AreEqual(0f, VoiceMixer.Compute("w", me, true, who, true, false, Vector3.zero, set).Volume);
            set.muted.Clear();
            VoicePlayer dead = P("w", "red", alive: false);
            Assert.AreEqual(0f, VoiceMixer.Compute("w", me, true, dead, true, false, Vector3.zero, set).Volume);
            VoicePlayer meDead = P("me", "blue", alive: false);
            Assert.AreEqual(1.5f, VoiceMixer.Compute("w", meDead, true, dead, true, false, Vector3.zero, set).Volume, "người xem nghe hết");
        }

        // ------------------------------------------------------------------------------------------ biểu tượng trên đầu

        [Test]
        public void Heads_NormalTalkOnlyWithinRange_RadioMatesAnywhere()
        {
            var room = new FakeRoom("me");
            room.Add("me", "blue", x: 0, z: 0);
            room.Add("near", "red", x: 10, z: 0);
            room.Add("far", "red", x: 100, z: 0);
            room.Add("farMate", "blue", x: 150, z: 0);
            room.Add("farMateNormal", "blue", x: 150, z: 5);
            var talking = new Dictionary<string, VoiceTalkInfo>
            {
                ["near"] = new VoiceTalkInfo(false),
                ["far"] = new VoiceTalkInfo(false),
                ["farMate"] = new VoiceTalkInfo(true),
                ["farMateNormal"] = new VoiceTalkInfo(false),
            };
            var result = new List<VoiceHead>();
            VoiceHeadsModel.Build(room, talking, VoiceSettings.CreateDefault(), Vector3.zero, 1f, result);
            var ids = new List<string>();
            foreach (VoiceHead h in result) ids.Add(h.Id);
            CollectionAssert.AreEquivalent(new[] { "near", "farMate" }, ids);
            VoiceHead mate = result.Find(h => h.Id == "farMate");
            Assert.IsTrue(mate.Radio);
            Assert.AreEqual(VoiceConstants.HeadHeight, mate.Position.y, 1e-4f);
            VoiceHead near = result.Find(h => h.Id == "near");
            Assert.IsFalse(near.Radio);
            Assert.AreEqual(0.32f + 10f * 0.012f, near.Scale, 1e-4f);
        }

        [Test]
        public void Heads_SkipsMutedDeadMissingBodyAndRespectsDisabledAndPool()
        {
            var room = new FakeRoom("me");
            room.Add("me", "blue");
            room.Add("muted", "red", x: 5);
            room.Add("dead", "red", x: 5, alive: false);
            room.Add("nobody", "red", x: 5);
            room.Bodies.Remove("nobody");
            var talking = new Dictionary<string, VoiceTalkInfo>
            {
                ["muted"] = new VoiceTalkInfo(false),
                ["dead"] = new VoiceTalkInfo(false),
                ["nobody"] = new VoiceTalkInfo(false),
            };
            var set = VoiceSettings.CreateDefault();
            set.muted.Add("muted");
            var result = new List<VoiceHead>();
            VoiceHeadsModel.Build(room, talking, set, Vector3.zero, 1f, result);
            Assert.IsEmpty(result);

            for (int i = 0; i < 12; i++)
            {
                room.Add("t" + i, "red", x: i);
                talking["t" + i] = new VoiceTalkInfo(false);
            }
            VoiceHeadsModel.Build(room, talking, VoiceSettings.CreateDefault(), Vector3.zero, 1f, result);
            Assert.AreEqual(VoiceConstants.HeadPool, result.Count);

            var off = VoiceSettings.CreateDefault();
            off.enabled = false;
            VoiceHeadsModel.Build(room, talking, off, Vector3.zero, 1f, result);
            Assert.IsEmpty(result);
        }

        [Test]
        public void Heads_ProneAndCrouchLowerTheIcon()
        {
            var room = new FakeRoom("me");
            room.Add("me", "blue");
            room.Players["p"] = new VoicePlayer("p", "p", "red", false, true, true, 4, 0, prone: true);
            room.Order.Add("p");
            room.Bodies["p"] = new Vector3(-4, 0, 0);
            room.Players["c"] = new VoicePlayer("c", "c", "red", false, true, true, 4, 0, crouching: true);
            room.Order.Add("c");
            room.Bodies["c"] = new Vector3(-4, 0, 0);
            var talking = new Dictionary<string, VoiceTalkInfo> { ["p"] = new VoiceTalkInfo(false), ["c"] = new VoiceTalkInfo(false) };
            var result = new List<VoiceHead>();
            VoiceHeadsModel.Build(room, talking, VoiceSettings.CreateDefault(), Vector3.zero, 1f, result);
            Assert.AreEqual(1.2f, result.Find(h => h.Id == "p").Position.y, 1e-4f);
            Assert.AreEqual(2.0f, result.Find(h => h.Id == "c").Position.y, 1e-4f);
        }

        // ------------------------------------------------------------------------------------------ HUD

        [Test]
        public void Hud_HintThenTalkers_MutedHidden_UnknownHidden()
        {
            var set = VoiceSettings.CreateDefault();
            var talking = new Dictionary<string, VoiceTalkInfo> { ["a"] = new VoiceTalkInfo(false), ["b"] = new VoiceTalkInfo(true), ["m"] = new VoiceTalkInfo(false), ["bot"] = new VoiceTalkInfo(false) };
            set.muted.Add("m");
            var rows = new List<VoiceHudRow>();
            VoiceHudModel.Build(set, false, false, "", talking, id => id == "bot" ? null : "Tên " + id, rows);
            Assert.AreEqual(3, rows.Count);
            Assert.AreEqual(VoiceHudRowKind.Hint, rows[0].Kind);
            StringAssert.Contains("L", rows[0].Text);
            StringAssert.Contains("U", rows[0].Text);
            Assert.AreEqual(VoiceHudRowKind.Talker, rows[1].Kind);
            Assert.AreEqual("Tên a", rows[1].Text);
            Assert.AreEqual(VoiceHudRowKind.TalkerRadio, rows[2].Kind);
        }

        [Test]
        public void Hud_MyMicStates()
        {
            var set = VoiceSettings.CreateDefault();
            var none = new Dictionary<string, VoiceTalkInfo>();
            var rows = new List<VoiceHudRow>();
            VoiceHudModel.Build(set, true, false, "lỗi", none, id => id, rows);
            Assert.AreEqual(VoiceHudRowKind.MeSpeaking, rows[0].Kind, "đang nói thì không hiện lỗi");
            VoiceHudModel.Build(set, true, true, "", none, id => id, rows);
            Assert.AreEqual(VoiceHudRowKind.MeRadio, rows[0].Kind);
            VoiceHudModel.Build(set, false, false, "Không dùng được micro", none, id => id, rows);
            Assert.AreEqual(VoiceHudRowKind.Error, rows[0].Kind);
            set.openMic = true;
            VoiceHudModel.Build(set, false, false, "", none, id => id, rows);
            StringAssert.Contains(VoiceText.Get("voice.hud.hintOpen"), rows[0].Text);
            set.enabled = false;
            VoiceHudModel.Build(set, true, false, "", none, id => id, rows);
            Assert.IsEmpty(rows, "tắt giọng nói thì không hiện gì");
        }

        [Test]
        public void Hud_MarkFor()
        {
            var set = VoiceSettings.CreateDefault();
            set.muted.Add("m");
            var talking = new Dictionary<string, VoiceTalkInfo> { ["a"] = new VoiceTalkInfo(false), ["r"] = new VoiceTalkInfo(true), ["m"] = new VoiceTalkInfo(false) };
            Assert.AreEqual(VoiceMark.Speaking, VoiceHudModel.MarkFor("a", set, talking, false, false, false));
            Assert.AreEqual(VoiceMark.Radio, VoiceHudModel.MarkFor("r", set, talking, false, false, false));
            Assert.AreEqual(VoiceMark.Muted, VoiceHudModel.MarkFor("m", set, talking, false, false, false));
            Assert.AreEqual(VoiceMark.None, VoiceHudModel.MarkFor("z", set, talking, false, false, false));
            Assert.AreEqual(VoiceMark.Radio, VoiceHudModel.MarkFor("me", set, talking, true, true, true));
            Assert.AreEqual(VoiceMark.None, VoiceHudModel.MarkFor("me", set, talking, true, false, false));
        }

        // ------------------------------------------------------------------------------------------ chuỗi

        [Test]
        public void Text_EveryKeyHasViAndEn_AndFormatsWork()
        {
            foreach (var kv in VoiceText.All)
            {
                Assert.IsNotEmpty(kv.Value.vi, kv.Key);
                Assert.IsNotEmpty(kv.Value.en, kv.Key);
                Assert.IsTrue(kv.Key.StartsWith("voice.") || kv.Key.StartsWith("common."), kv.Key);
            }
            string lang = VoiceText.Language;
            try
            {
                VoiceText.Language = "en";
                Assert.AreEqual("Hold K to talk", VoiceText.Format("voice.hud.hintPtt", "K"));
                VoiceText.Language = "vi";
                Assert.AreEqual("Giữ K để nói", VoiceText.Format("voice.hud.hintPtt", "K"));
                Assert.AreEqual("khoá.lạ", VoiceText.Get("khoá.lạ"));
            }
            finally
            {
                VoiceText.Language = lang;
            }
        }

        [Test]
        public void Text_StringsCsvMatchesCodeTable()
        {
            // Chuỗi voice đã gộp vào bảng chung Localization/strings.csv: mọi khoá trong VoiceText phải có ở đó, cùng vi/en.
            string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Localization/strings.csv"));
            string[] lines = System.IO.File.ReadAllLines(path);
            Assert.AreEqual("key,vi,en,source", lines[0]);
            var fromCsv = new Dictionary<string, (string vi, string en)>();
            for (int i = 1; i < lines.Length; i++)
            {
                // Các dòng voice/common dùng ở đây không có dấu phẩy hay nháy nên tách đơn giản được.
                if (!lines[i].StartsWith("voice.") && !lines[i].StartsWith("common.")) continue;
                string[] f = lines[i].Split(',');
                if (f.Length != 4) continue;
                fromCsv[f[0]] = (f[1], f[2]);
            }
            foreach (var kv in VoiceText.All)
            {
                Assert.IsTrue(fromCsv.TryGetValue(kv.Key, out var row), "thiếu trong strings.csv: " + kv.Key);
                Assert.AreEqual(kv.Value.vi, row.vi, kv.Key);
                Assert.AreEqual(kv.Value.en, row.en, kv.Key);
            }
        }

        [Test]
        public void Text_ResolverOverridesDefaults()
        {
            Func<string, string> old = VoiceText.Resolver;
            try
            {
                VoiceText.Resolver = k => k == "voice.hud.radio" ? "Radio!" : null;
                Assert.AreEqual("Radio!", VoiceText.Get("voice.hud.radio"));
                Assert.AreEqual("Đang nói", VoiceText.Get("voice.hud.speaking"));
            }
            finally
            {
                VoiceText.Resolver = old;
            }
        }
    }
}
