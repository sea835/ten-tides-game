// Test cho việc UI-GAME-META (wave M): bảng điểm Tab một nguồn, nhãn cờ không bị dịch, theme mọi PanelSettings, USS không dùng :last-child,
// các màn ngoài trận có lớp tactical, chữ không tràn ở 1280×720 / 2560×1440 (đo bằng bố cục thật). Assembly này đặt ngôn ngữ = vi (LocViFixtureUiMeta).
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.CommsView;
using TenTides.Game;
using TenTides.Localization;
using TenTides.Lobby;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.UiMeta
{
    public sealed class UiMetaTests
    {
        private string _lang;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            ScoreboardGate.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            ScoreboardGate.Reset();
            Loc.SetLanguage(_lang, persist: false);
        }

        private static string Read(string rel) => File.ReadAllText(Path.Combine(Paths.ProjectRoot, rel));

        // ---------------------------------------------------------------- bảng điểm Tab: một nguồn sự thật

        [Test]
        public void ScoreboardGate_PrimaryHidesSecondary_AlwaysOneBoard()
        {
            Assert.AreEqual(1, ScoreboardGate.VisibleBoards(false, true), "chưa có bảng chính: bảng Comms vẫn hiện (cảnh thử)");
            ScoreboardGate.RegisterPrimary();
            Assert.IsTrue(ScoreboardGate.PrimaryActive);
            Assert.AreEqual(1, ScoreboardGate.VisibleBoards(true, true), "hai bảng cùng muốn hiện → chỉ 1");
            Assert.AreEqual(0, ScoreboardGate.VisibleBoards(false, true), "bảng chính đang tắt thì bảng phụ cũng không chen vào");
            Assert.IsFalse(ScoreboardGate.SecondaryVisible(true));
            ScoreboardGate.UnregisterPrimary();
            Assert.IsFalse(ScoreboardGate.PrimaryActive);
            ScoreboardGate.UnregisterPrimary();
            Assert.IsFalse(ScoreboardGate.PrimaryActive, "gỡ thừa không âm");
        }

        [Test]
        public void MatchFlow_RegistersAsPrimaryBoard()
        {
            var go = new GameObject("uimeta-matchflow");
            try
            {
                var flow = go.AddComponent<MatchFlow>();
                MethodInfo gate = typeof(MatchFlow).GetMethod("SetBoardGate", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(gate, "MatchFlow phải có SetBoardGate để đăng ký bảng chính");
                gate.Invoke(flow, new object[] { true });
                Assert.IsTrue(ScoreboardGate.PrimaryActive);
                gate.Invoke(flow, new object[] { true });
                Assert.IsTrue(ScoreboardGate.PrimaryActive);
                gate.Invoke(flow, new object[] { false });
                Assert.IsFalse(ScoreboardGate.PrimaryActive, "đăng ký hai lần chỉ tính một");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static VisualElement NewCommsTree(out CommsHudController hud, GameObject go, bool visible)
        {
            var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(CommsHudController.DefaultUxmlPath);
            Assert.IsNotNull(asset);
            VisualElement root = asset.CloneTree();
            hud = go.AddComponent<CommsHudController>();
            hud.BindRoot(root);
            var snap = new CommsHudSnapshot();
            snap.Scoreboard.Visible = visible;
            snap.Scoreboard.IsTeamMode = true;
            snap.Scoreboard.BlueRows.Add(new ScoreboardRow { Id = "b1", Name = "Minh", Team = "blue", Kills = 3, Deaths = 1, Score = 300, PingMs = 20, Alive = true });
            snap.Scoreboard.RedRows.Add(new ScoreboardRow { Id = "r1", Name = "Dich", Team = "red", Kills = 2, Deaths = 2, Score = 200, PingMs = 40, Alive = true });
            hud.SetSnapshot(snap);
            hud.Refresh();
            return root;
        }

        private static int VisibleCount(VisualElement matchBoard, VisualElement commsBoard)
        {
            int n = 0;
            if (matchBoard != null && matchBoard.style.display == DisplayStyle.Flex) n++;
            if (commsBoard != null && commsBoard.style.display == DisplayStyle.Flex) n++;
            return n;
        }

        [Test]
        public void CommsOverlay_HiddenWhileMatchFlowBoardOwnsTab_ShownAsFallback()
        {
            var go = new GameObject("uimeta-comms");
            try
            {
                VisualElement tree = NewCommsTree(out CommsHudController hud, go, true);
                var board = tree.Q<VisualElement>("cm-scoreboard");
                Assert.AreEqual(DisplayStyle.Flex, board.style.display.value, "không có MatchFlow: bảng Comms hiện như cũ");

                // MatchFlow đăng ký bảng chính và đang hiện bảng của nó: bảng Comms phải tắt, tổng đúng 1 bảng.
                ScoreboardGate.RegisterPrimary();
                var matchBoard = new VisualElement();
                matchBoard.style.display = DisplayStyle.Flex;
                hud.Refresh();
                Assert.AreEqual(DisplayStyle.None, board.style.display.value);
                Assert.AreEqual(1, VisibleCount(matchBoard, board));

                // Thả Tab: cả hai tắt; bấm lại: vẫn chỉ 1.
                ScoreboardGate.UnregisterPrimary();
                hud.Refresh();
                Assert.AreEqual(DisplayStyle.Flex, board.style.display.value, "bảng chính gỡ thì bảng phụ hiện lại");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RealHudAndCommsTrees_ShowExactlyOneScoreboardOnTab()
        {
            var go = new GameObject("uimeta-both");
            var hudGo = new GameObject("uimeta-hudview");
            try
            {
                var hudUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
                VisualElement hudTree = hudUxml.CloneTree();
                var view = hudGo.AddComponent<HudView>();
                view.BindRoot(hudTree, new HudModel());
                VisualElement matchPanel = hudTree.Q<VisualElement>("match-score");
                matchPanel.style.display = DisplayStyle.Flex; // MatchFlow: tabHeld

                VisualElement commsTree = NewCommsTree(out CommsHudController hud, go, true); // Comms: ScoreboardHeld
                ScoreboardGate.RegisterPrimary();
                hud.Refresh();
                Assert.AreEqual(1, VisibleCount(matchPanel, commsTree.Q<VisualElement>("cm-scoreboard")), "giữ Tab: đúng 1 bảng");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(hudGo);
            }
        }

        private static List<ScoreboardRowData> FakeRows(int perTeam, bool stats)
        {
            var rows = new List<ScoreboardRowData>();
            for (int t = 0; t < 2; t++)
            {
                for (int i = 0; i < perTeam; i++)
                {
                    rows.Add(new ScoreboardRowData
                    {
                        Id = (t == 0 ? "b" : "r") + i,
                        Name = "Lính " + i,
                        Team = t == 0 ? "blue" : "red",
                        ClassName = "Đột Kích",
                        Kills = 10 - i % 10,
                        Alive = i % 3 != 0,
                        IsMe = t == 0 && i == 0,
                        Rank = 5,
                        StatusText = "còn sống",
                        HasStats = stats,
                        Deaths = i,
                        Score = 1000 - i * 10,
                        PingMs = 20 + i,
                    });
                }
            }

            return rows;
        }

        [Test]
        public void ScoreboardView_32Soldiers_OneBoardWithMergedStatColumns()
        {
            var body = new VisualElement();
            ScoreboardView.Build(body, FakeRows(16, true), true, t => t == "blue" ? "Phe Xanh" : "Phe Đỏ");
            Assert.AreEqual(2, body.Query<VisualElement>(className: "tt-sb-col").ToList().Count, "hai cột phe trong MỘT bảng");
            Assert.AreEqual(32, body.Query<VisualElement>(className: ScoreboardView.RowClass).ToList().Count, "2×16 dòng");
            Assert.AreEqual(32, body.Query<Label>("sb-deaths").ToList().Count, "cột Gục (từ số liệu Comms)");
            Assert.AreEqual(32, body.Query<Label>("sb-score").ToList().Count);
            Assert.AreEqual(32, body.Query<Label>("sb-ping").ToList().Count);
            Assert.IsFalse(body.ClassListContains(ScoreboardView.CompactClass), "16 người một phe chưa cần thu gọn");
            Assert.AreEqual("0", body.Query<Label>("sb-deaths").First().text);
        }

        [Test]
        public void ScoreboardView_WithoutCommsStats_HasNoExtraColumns()
        {
            var body = new VisualElement();
            ScoreboardView.Build(body, FakeRows(4, false), true, t => t);
            Assert.AreEqual(0, body.Query<Label>("sb-score").ToList().Count);
            Assert.AreEqual(8, body.Query<VisualElement>(className: ScoreboardView.RowClass).ToList().Count);
        }

        [Test]
        public void ScoreboardView_FiftyPerTeam_GoesCompactAndFitsPanelHeight()
        {
            var body = new VisualElement();
            ScoreboardView.Build(body, FakeRows(50, true), true, t => t);
            Assert.IsTrue(body.ClassListContains(ScoreboardView.CompactClass));
            string uss = Read("Assets/UI/Hud/BattleHud.uss");
            Assert.IsTrue(Regex.IsMatch(uss, @"\.tt-sb-compact \.m-entry\s*\{\s*height:\s*17px"), "hàng thu gọn 17 px: 50 dòng ≈ 850 px < 1080");
        }

        // ---------------------------------------------------------------- nhãn cờ không bị dịch (lỗi B → N ở tiếng Anh)

        [Test]
        public void Translator_FlagLetterB_StaysB_InEnglish()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            var root = new VisualElement();
            foreach (string cls in new[] { "w-flag-letter", "bm-flag-letter", "wc-flag-letter" })
            {
                var l = new Label("B");
                l.AddToClassList(cls);
                root.Add(l);
            }

            UiTranslator.TranslateTree(root, force: true);
            foreach (VisualElement c in root.Children()) Assert.AreEqual("B", ((Label)c).text, "nhãn cờ B không được thành N");
        }

        [Test]
        public void Translator_CompassMark_StillTranslatesNorthAndEast()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            var root = new VisualElement();
            var north = new Label("B");
            north.AddToClassList(UiTranslator.CompassMarkClass);
            var east = new Label("Đ");
            east.AddToClassList(UiTranslator.CompassMarkClass);
            root.Add(north);
            root.Add(east);
            UiTranslator.TranslateTree(root, force: true);
            Assert.AreEqual("N", north.text, "la bàn: B (Bắc) → N");
            Assert.AreEqual("E", east.text, "la bàn: Đ (Đông) → E");
        }

        [Test]
        public void Translator_CompassKeyOnPlainLabel_IsNotTranslated()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            var plain = new Label("B");
            var root = new VisualElement();
            root.Add(plain);
            UiTranslator.TranslateTree(root, force: true);
            Assert.AreEqual("B", plain.text, "nhãn 1 ký tự không phải la bàn thì giữ nguyên");
        }

        [Test]
        public void Translator_NoTranslateClass_SkipsWholeSubtree()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            var holder = new VisualElement();
            UiTranslator.MarkNoTranslate(holder);
            var inner = new Label("Cài đặt");
            holder.Add(inner);
            var outer = new Label("Cài đặt");
            var root = new VisualElement();
            root.Add(holder);
            root.Add(outer);
            UiTranslator.TranslateTree(root, force: true);
            Assert.AreEqual("Cài đặt", inner.text, "phần tử đánh dấu không dịch");
            Assert.AreEqual("Settings", outer.text, "phần tử khác vẫn dịch");
            Assert.AreEqual("tt-notranslate", UiTranslator.NoTranslateClass);
        }

        [Test]
        public void RealHud_FlagBarInEnglish_ShowsLettersAToG()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            var go = new GameObject("uimeta-flags");
            try
            {
                var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
                VisualElement root = uxml.CloneTree();
                var model = new HudModel { IsAlive = true, IsWarMode = true, Phase = MatchPhase.Battle, MySide = TeamSide.Blue };
                string[] ids = { "A", "B", "C", "D", "E", "F", "G" };
                for (int i = 0; i < ids.Length; i++) model.Flags.Add(new FlagState { Id = ids[i], Name = "Cứ điểm " + ids[i], Owner = TeamSide.None, Radius = 24f });
                var view = go.AddComponent<HudView>();
                view.BindRoot(root, model);
                view.Refresh();
                UiTranslator.TranslateTree(root, force: true);
                var letters = new List<string>();
                root.Query<Label>(className: "w-flag-letter").ForEach(l => { if (!string.IsNullOrEmpty(l.text)) letters.Add(l.text); });
                CollectionAssert.AreEqual(ids, letters, "thanh cờ ở en phải là A B C D E F G (không có N)");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- theme và USS

        [Test]
        public void EveryPanelSettingsAsset_HasTheme()
        {
            string[] guids = AssetDatabase.FindAssets("t:PanelSettings", new[] { "Assets" });
            Assert.Greater(guids.Length, 0);
            foreach (string g in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(g);
                var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
                Assert.IsNotNull(ps.themeStyleSheet, "PanelSettings thiếu theme: " + path);
            }
        }

        [Test]
        public void RuntimePanelSettings_InUiCode_AllGetATheme()
        {
            // Mọi tệp mã chạy lúc chơi tạo PanelSettings bằng mã phải gắn theme (Unity cảnh báo "No Theme Style Sheet" nếu không).
            foreach (string f in Paths.Files("Assets/Scripts", "*.cs"))
            {
                if (f.Replace('\\', '/').Contains("/Editor/")) continue;
                string text = File.ReadAllText(f);
                if (!text.Contains("CreateInstance<PanelSettings>")) continue;
                string name = Path.GetFileName(f);
                Assert.IsTrue(text.Contains("EnsureTheme") || text.Contains("themeStyleSheet"), name + " tạo PanelSettings mà không gắn theme");
            }
        }

        [Test]
        public void RuntimePanelSettings_InUiCode_AllIgnoreRootPicking()
        {
            // Mọi tệp mã chạy lúc chơi tạo PanelSettings bằng mã phải đặt PickingMode.Ignore cho rootVisualElement để không phủ toàn màn hình nuốt chuột của HUD bên dưới.
            foreach (string f in Paths.Files("Assets/Scripts", "*.cs"))
            {
                if (f.Replace('\\', '/').Contains("/Editor/")) continue;
                string text = File.ReadAllText(f);
                if (!text.Contains("CreateInstance<PanelSettings>")) continue;
                string name = Path.GetFileName(f);
                Assert.IsTrue(text.Contains("PickingMode.Ignore"), name + " tạo PanelSettings mà không đặt PickingMode.Ignore cho rootVisualElement");
            }
        }

        [Test]
        public void EnsureTheme_GivesFreshPanelSettingsTheDefaultTheme()
        {
            var ps = ScriptableObject.CreateInstance<PanelSettings>();
            try
            {
                ps.themeStyleSheet = null;
                Assert.IsTrue(TacticalUi.EnsureTheme(ps), "Resources/TenTidesTheme phải nạp được");
                Assert.IsNotNull(ps.themeStyleSheet);
            }
            finally
            {
                Object.DestroyImmediate(ps);
            }
        }

        [Test]
        public void Uss_DoesNotUseUnsupportedStructuralPseudoClasses()
        {
            var bad = new Regex(@":(last-child|first-child|nth-child|only-child|nth-last-child|empty|not)\b");
            var found = new List<string>();
            foreach (string f in Paths.Files("Assets/UI", "*.uss"))
            {
                string text = Regex.Replace(File.ReadAllText(f), @"/\*.*?\*/", "", RegexOptions.Singleline);
                foreach (Match m in bad.Matches(text)) found.Add(Path.GetFileName(f) + ": " + m.Value);
            }

            CollectionAssert.IsEmpty(found, "UI Toolkit không hỗ trợ giả lớp cấu trúc (gây cảnh báo Unknown pseudo class): dùng lớp tt-last");
        }

        [Test]
        public void LastClass_IsSetOnTheLastVisibleChild()
        {
            var row = new VisualElement();
            for (int i = 0; i < 3; i++) row.Add(new VisualElement());
            row[2].style.display = DisplayStyle.None;
            TacticalUi.MarkLast(row);
            Assert.IsFalse(row[0].ClassListContains(TacticalUi.LastClass));
            Assert.IsTrue(row[1].ClassListContains(TacticalUi.LastClass), "con cuối đang hiện");
            Assert.IsFalse(row[2].ClassListContains(TacticalUi.LastClass));
        }

        // ---------------------------------------------------------------- các màn có lớp tactical

        [Test]
        public void Screens_UseTacticalSheetAndFrames()
        {
            foreach (string uxml in new[] { "Assets/UI/Lobby/Lobby.uxml", "Assets/UI/Settings/SettingsMenu.uxml", "Assets/UI/Account/Resources/AccountPanel.uxml" })
            {
                string text = Read(uxml);
                StringAssert.Contains("TacticalUi.uss", text, uxml + " phải nạp bảng kiểu tactical chung");
                StringAssert.Contains("tt-frame", text, uxml + " phải có khung vát");
            }

            foreach (string uss in new[] { "Assets/UI/Lobby/Lobby.uss", "Assets/UI/Settings/SettingsMenu.uss", "Assets/UI/Meta/Resources/MetaScreens.uss", "Assets/UI/Account/Resources/AccountPanel.uss" })
            {
                string text = Read(uss);
                StringAssert.Contains("--tt-accent", text, uss + " dùng màu nhấn --tt-accent");
                foreach (Match m in Regex.Matches(text, @"border-radius:\s*(\d+)px"))
                    Assert.LessOrEqual(int.Parse(m.Groups[1].Value), 3, uss + ": góc bo lớn không hợp ngôn ngữ vát góc");
            }
        }

        [Test]
        public void SharedSheet_DeclaresPaletteAndScreenParts()
        {
            string uss = Read("Assets/UI/Shared/Resources/TacticalUi.uss");
            foreach (string v in new[] { "--tt-friend", "--tt-enemy", "--tt-squad", "--tt-neutral", "--tt-hit", "--tt-kill", "--tt-warn", "--tt-accent" })
                StringAssert.Contains(v + ":", uss);
            foreach (string c in new[] { ".tt-frame", ".tt-titlebar", ".tt-tab.on", ".tt-btn.primary", ".tt-card.on", ".tt-card.locked", ".tt-key", ".tt-hintbar", ".tt-last" })
                StringAssert.Contains(c, uss, "thiếu lớp " + c);
            Assert.IsNotNull(TacticalUi.Sheet, "Resources/TacticalUi phải nạp được");
        }

        [Test]
        public void Lobby_Decorate_AddsFramesAndKeyHints()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Lobby/Lobby.uxml");
            VisualElement root = uxml.CloneTree();
            LobbyTactical.Decorate(root);
            LobbyTactical.Decorate(root);
            var card = root.Q<VisualElement>(className: "lb-card");
            Assert.IsTrue(TacticalFrame.IsAttached(card), "thẻ vào game có khung vát");
            foreach (string host in new[] { LobbyTactical.EntryHintsName, LobbyTactical.RoomHintsName })
            {
                VisualElement bar = root.Q<VisualElement>(host);
                Assert.AreEqual(2, bar.Query<Label>(className: "tt-key").ToList().Count, host + ": phím TAB và ENTER, không dựng trùng khi gọi lại");
            }

            Assert.IsNotNull(root.Q<VisualElement>("start-btn"));
            Assert.IsTrue(root.Q<Button>("start-btn").ClassListContains("primary"), "nút chính nổi bật");
        }

        [Test]
        public void LoadingScreen_HasFrameProgressAndTabBEscHints()
        {
            VisualElement root = MapLoadingScreen.Build(null);
            Assert.IsTrue(TacticalFrame.IsAttached(root.Q<VisualElement>("load-card")));
            Assert.IsNotNull(root.Q<VisualElement>("load-bar-fill"));
            var keys = new List<string>();
            root.Query<Label>(className: "tt-key").ForEach(l => keys.Add(l.text));
            CollectionAssert.AreEqual(new[] { "TAB", "B", "ESC" }, keys);
        }

        [Test]
        public void MetaScreens_CloseHintBarAndFramedShell()
        {
            VisualElement bar = MetaUi.CloseHintBar();
            Assert.AreEqual("ESC", bar.Q<Label>(className: "tt-key").text);
            VisualElement shell = MetaUi.V("mt-shell", "tt-frame");
            Assert.IsTrue(TacticalFrame.IsAttached(shell), "MetaUi.V tự gắn khung cho phần tử có lớp tt-frame");
        }

        [Test]
        public void BuyMenu_FooterShowsBAndEscKeys()
        {
            var menu = new BuyMenuElement();
            var footer = menu.Q<VisualElement>("buy-hints");
            Assert.IsNotNull(footer);
            var keys = new List<string>();
            footer.Query<Label>(className: "tt-key").ForEach(l => keys.Add(l.text));
            CollectionAssert.AreEqual(new[] { "B", "ESC" }, keys);
        }

        // ---------------------------------------------------------------- chữ không tràn (bố cục thật, vi và en)

        private static readonly int[][] Sizes = { new[] { 1280, 720 }, new[] { 2560, 1440 }, new[] { 1280, 800 } };

        /// <summary>Gom mọi chữ tràn của một cảnh vào <paramref name="all"/> (không dừng ở cái đầu tiên, để thấy hết một lần).</summary>
        private static void CollectOverflow(List<string> all, string what, VisualElement root)
        {
            var report = new List<string>();
            TextFit.FindOverflow(root, report, 8);
            foreach (string line in new HashSet<string>(report)) all.Add(what + " | " + line);
        }

        private static void AssertNone(List<string> all) => Assert.AreEqual(0, all.Count, "chữ tràn:\n" + string.Join("\n", all));

        [Test]
        public void Layout_LobbyEntryAndRoom_NoTextOverflow()
        {
            var overflow = new List<string>();
            foreach (string lang in new[] { Loc.Vi, Loc.En })
            {
                Loc.SetLanguage(lang, persist: false);
                foreach (int[] s in Sizes)
                {
                    foreach (bool room in new[] { false, true })
                    {
                        using (var rig = new PanelRig(s[0], s[1]))
                        {
                            rig.Load("Assets/UI/Lobby/Lobby.uxml");
                            VisualElement root = rig.Root;
                            LobbyTactical.Decorate(root);
                            root.Q<VisualElement>("entry-panel").style.display = room ? DisplayStyle.None : DisplayStyle.Flex;
                            if (room) LobbyTactical.PopulatePreview(root);
                            UiTranslator.TranslateTree(root, force: true);
                            rig.Layout();
                            CollectOverflow(overflow, $"sảnh {(room ? "phòng" : "vào game")} {lang} {s[0]}x{s[1]}", root);
                        }
                    }
                }
            }
            AssertNone(overflow);
        }

        [Test]
        public void Layout_LoadingScreen_NoTextOverflow()
        {
            var overflow = new List<string>();
            foreach (string lang in new[] { Loc.Vi, Loc.En })
            {
                Loc.SetLanguage(lang, persist: false);
                foreach (int[] s in Sizes)
                {
                    using (var rig = new PanelRig(s[0], s[1]))
                    {
                        rig.Load("Assets/UI/Lobby/Lobby.uxml");
                        rig.Root.Q<VisualElement>("lobby-root").style.display = DisplayStyle.None;
                        VisualElement load = MapLoadingScreen.Build(null);
                        load.Q<Label>("load-map").text = Loc.Tr("Bản đồ: {0}", "stalingrad");
                        rig.Root.Add(load);
                        UiTranslator.TranslateTree(rig.Root, force: true);
                        rig.Layout();
                        CollectOverflow(overflow, $"màn tải {lang} {s[0]}x{s[1]}", load);
                    }
                }
            }
            AssertNone(overflow);
        }

        [Test]
        public void Layout_SettingsAllTabs_NoTextOverflow()
        {
            var overflow = new List<string>();
            foreach (string lang in new[] { Loc.Vi, Loc.En })
            {
                Loc.SetLanguage(lang, persist: false);
                foreach (int[] s in Sizes)
                {
                    using (var rig = new PanelRig(s[0], s[1]))
                    {
                        rig.Load("Assets/UI/Settings/SettingsMenu.uxml");
                        var input = new TenTides.Input.TenTidesInput();
                        var go = new GameObject("uimeta-settings");
                        try
                        {
                            var ctrl = go.AddComponent<SettingsMenuController>();
                            ctrl.BindRoot(rig.Root, input);
                            ctrl.Open();
                            foreach (SettingsTab tab in System.Enum.GetValues(typeof(SettingsTab)))
                            {
                                ctrl.SelectTab(tab);
                                UiTranslator.TranslateTree(rig.Root, force: true);
                                rig.Layout();
                                // Chỉ đo phần đang nhìn thấy trong khung cuộn: tiêu đề, thanh tab và các hàng của tab này.
                                CollectOverflow(overflow, $"cài đặt {tab} {lang} {s[0]}x{s[1]}", rig.Root.Q<VisualElement>("settings-modal"));
                            }
                        }
                        finally
                        {
                            input.UI.Disable();
                            Object.DestroyImmediate(input.asset);
                            Object.DestroyImmediate(go);
                        }
                    }
                }
            }
            AssertNone(overflow);
        }

        [Test]
        public void Layout_TabScoreboardWith2x16_NoTextOverflow()
        {
            var overflow = new List<string>();
            foreach (string lang in new[] { Loc.Vi, Loc.En })
            {
                Loc.SetLanguage(lang, persist: false);
                foreach (int[] s in Sizes)
                {
                    using (var rig = new PanelRig(s[0], s[1]))
                    {
                        rig.Load("Assets/UI/Hud/BattleHud.uxml");
                        VisualElement panel = rig.Root.Q<VisualElement>("match-score");
                        panel.RemoveFromClassList("m-hide");
                        panel.style.display = DisplayStyle.Flex;
                        ScoreboardView.Build(rig.Root.Q<VisualElement>("score-body"), FakeRows(16, true), true, t => t == "blue" ? Loc.Tr("Phe Xanh") : Loc.Tr("Phe Đỏ"));
                        UiTranslator.TranslateTree(rig.Root, force: true);
                        rig.Layout();
                        CollectOverflow(overflow, $"bảng điểm Tab {lang} {s[0]}x{s[1]}", panel);
                    }
                }
            }
            AssertNone(overflow);
        }
    }
}
