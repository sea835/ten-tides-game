using System.Collections.Generic;
using NUnit.Framework;
using TenTides.CommsView;
using TenTides.Core.Protocol;
using TenTides.Net.Schema;
using TenTides.Voice;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Glue
{
    /// <summary>GLUE 2 và 4: bộ đàm / bíp ping qua RadioAudio, nút Giọng nói trong menu Esc, dấu giọng nói trên bảng điểm.</summary>
    public sealed class GlueCommsVoiceTests
    {
        private System.Func<string, ScoreVoiceMark> _savedMark;
        private System.Func<ScoreVoiceMark, Texture2D> _savedIcon;

        [SetUp]
        public void SetUp()
        {
            _savedMark = ScoreVoiceMarks.MarkProvider;
            _savedIcon = ScoreVoiceMarks.IconProvider;
        }

        [TearDown]
        public void TearDown()
        {
            ScoreVoiceMarks.MarkProvider = _savedMark;
            ScoreVoiceMarks.IconProvider = _savedIcon;
        }

        private static PlayerState Player(string name, string team, bool bot = false)
        {
            return new PlayerState
            {
                name = name,
                team = team,
                alive = true,
                hp = 100,
                maxHp = 100,
                bot = bot,
                kit = new KitState { active = "primary1", primary1 = "m416" },
                gear = new GearState { cls = "assault" },
            };
        }

        private static IslandState State()
        {
            var s = new IslandState { mode = "battle", battleMode = "squad", phase = "battle", timeLeft = 300 };
            s.players["a"] = Player("A", "blue");
            s.players["b"] = Player("B", "blue");
            s.players["bot1"] = Player("Bot", "blue", bot: true);
            s.players["r"] = Player("R", "red");
            return s;
        }

        [Test]
        public void ReceivingRadioAndPing_OutsidePlayMode_DoesNotThrowAndPlaysNothing()
        {
            Assert.IsFalse(RadioAudio.PlayRadioLine());
            foreach (string kind in new[] { "spotted", "enemy", "danger", "spot", "order", "rally" })
            {
                Assert.IsFalse(RadioAudio.PlayPing(kind), kind);
            }

            var go = new GameObject("GlueComms");
            try
            {
                var comms = go.AddComponent<CommsController>();
                Assert.DoesNotThrow(() => comms.ReceivePing(new PingBroadcast { from = "a", kind = "enemy" }, "b", 1000.0));
                Assert.DoesNotThrow(() => comms.ReceiveRadio(new RadioBroadcast { from = "a", line = "help" }, "b", 1000.0));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Scoreboard_RowsCarryTheVoiceMark_ExceptBots()
        {
            var calls = new List<string>();
            ScoreVoiceMarks.MarkProvider = id =>
            {
                calls.Add(id);
                return id == "a" ? ScoreVoiceMark.Speaking : id == "b" ? ScoreVoiceMark.Muted : ScoreVoiceMark.Radio;
            };

            var snap = new ScoreboardSnapshot();
            new CommsScoreboard().BuildSnapshot(State(), "a", null, null, snap);

            ScoreboardRow Find(string id)
            {
                foreach (ScoreboardRow r in snap.BlueRows) if (r.Id == id) return r;
                foreach (ScoreboardRow r in snap.RedRows) if (r.Id == id) return r;
                Assert.Fail("không có dòng " + id);
                return default;
            }

            Assert.AreEqual(ScoreVoiceMark.Speaking, Find("a").Voice);
            Assert.AreEqual(ScoreVoiceMark.Muted, Find("b").Voice);
            Assert.AreEqual(ScoreVoiceMark.Radio, Find("r").Voice);
            Assert.AreEqual(ScoreVoiceMark.None, Find("bot1").Voice, "bot không có giọng nói");
            CollectionAssert.DoesNotContain(calls, "bot1");
        }

        [Test]
        public void Scoreboard_WithoutProvider_ShowsNoMarks()
        {
            ScoreVoiceMarks.MarkProvider = null;
            var snap = new ScoreboardSnapshot();
            new CommsScoreboard().BuildSnapshot(State(), "a", null, null, snap);
            foreach (ScoreboardRow r in snap.BlueRows) Assert.AreEqual(ScoreVoiceMark.None, r.Voice);
            Assert.IsNull(ScoreVoiceMarks.IconOf(ScoreVoiceMark.None));
        }

        [Test]
        public void VoiceScoreboardLink_MapsEveryVoiceMark_AndInstallsIcons()
        {
            Assert.AreEqual(ScoreVoiceMark.None, VoiceScoreboardLink.Map(VoiceMark.None));
            Assert.AreEqual(ScoreVoiceMark.Speaking, VoiceScoreboardLink.Map(VoiceMark.Speaking));
            Assert.AreEqual(ScoreVoiceMark.Radio, VoiceScoreboardLink.Map(VoiceMark.Radio));
            Assert.AreEqual(ScoreVoiceMark.Muted, VoiceScoreboardLink.Map(VoiceMark.Muted));
            foreach (VoiceMark m in System.Enum.GetValues(typeof(VoiceMark)))
            {
                Assert.IsTrue(System.Enum.IsDefined(typeof(ScoreVoiceMark), (int)VoiceScoreboardLink.Map(m)), m.ToString());
            }

            VoiceScoreboardLink.Install();
            Assert.IsNotNull(ScoreVoiceMarks.MarkProvider);
            Assert.AreEqual(ScoreVoiceMark.None, ScoreVoiceMarks.MarkOf("a", bot: false), "chưa có VoiceController thì không dấu");
            Texture2D mic = ScoreVoiceMarks.IconOf(ScoreVoiceMark.Speaking);
            Texture2D radio = ScoreVoiceMarks.IconOf(ScoreVoiceMark.Radio);
            Texture2D muted = ScoreVoiceMarks.IconOf(ScoreVoiceMark.Muted);
            Assert.IsNotNull(mic);
            Assert.IsNotNull(radio);
            Assert.IsNotNull(muted);
            Assert.AreNotSame(mic, radio);
            Assert.AreNotSame(radio, muted);
        }

        [Test]
        public void PauseMenu_HasVoiceButton_AndLinkBindsEachButtonOnce()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
            Assert.IsNotNull(tree);
            var root = new VisualElement();
            tree.CloneTree(root);
            Button voice = root.Q<Button>(VoicePauseMenuLink.ButtonName);
            Assert.IsNotNull(voice, "BattleHud.uxml thiếu nút pause-voice");
            Assert.IsNotNull(root.Q<VisualElement>("pause-panel").Q<Button>(VoicePauseMenuLink.ButtonName), "nút phải nằm trong pause-panel");
            Assert.IsNotNull(root.Q<Button>("pause-settings"));

            var bound = new HashSet<Button>();
            int opened = 0;
            Assert.IsTrue(VoicePauseMenuLink.TryBind(root, bound, () => opened++));
            Assert.IsFalse(VoicePauseMenuLink.TryBind(root, bound, () => opened++), "không gắn hai lần cùng một nút");
            Assert.IsFalse(VoicePauseMenuLink.TryBind(new VisualElement(), bound, () => opened++));
            Assert.IsFalse(VoicePauseMenuLink.TryBind(null, bound, () => opened++));
            Assert.AreEqual(1, bound.Count);
        }
    }
}
