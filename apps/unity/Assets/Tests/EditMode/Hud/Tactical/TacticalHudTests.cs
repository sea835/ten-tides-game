// Test cho việc UI-GAME-HUD (wave K): biến màu --tt-*, HudPalette, khung vát, phản hồi trạng thái HUD, bảng điểm Tab,
// cửa hàng B, huy hiệu dòng lên quân hàm, XP trận ở màn cuối. Assembly này đặt ngôn ngữ = vi (LocViFixtureHud).
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.Core.Protocol;
using TenTides.UI;
using TenTides.UI.Battle;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Hud.Tactical
{
    public sealed class TacticalHudTests
    {
        private const string HudUssPath = "Assets/UI/Hud/BattleHud.uss";
        private const string HudUxmlPath = "Assets/UI/Hud/BattleHud.uxml";
        private const string HudDir = "Assets/UI/Hud";

        private GameObject _go;
        private HudView _view;
        private HudModel _model;
        private VisualElement _root;

        [SetUp]
        public void SetUp()
        {
            HudPalette.Reset();
            _go = new GameObject("TacticalHudTests");
            _view = _go.AddComponent<HudView>();
            _model = new HudModel();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
            Assert.IsNotNull(uxml);
            _root = new VisualElement();
            uxml.CloneTree(_root);
            _view.BindRoot(_root, _model);
        }

        [TearDown]
        public void TearDown()
        {
            HudPalette.Reset();
            if (_go != null) Object.DestroyImmediate(_go);
        }

        private static string ReadAsset(string path) => File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), path));

        private static string RootBlock(string uss)
        {
            Match m = Regex.Match(uss, @":root\s*\{(?<b>[^}]*)\}");
            Assert.IsTrue(m.Success, "BattleHud.uss thiếu khối :root");
            return m.Groups["b"].Value;
        }

        private static Color ParseRgb(string v)
        {
            Match m = Regex.Match(v, @"rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)");
            Assert.IsTrue(m.Success, "không đọc được màu " + v);
            return new Color32(byte.Parse(m.Groups[1].Value), byte.Parse(m.Groups[2].Value), byte.Parse(m.Groups[3].Value), 255);
        }

        // ---------------------------------------------------------------- biến màu và USS

        [Test]
        public void RootUss_DeclaresAllPaletteVariables()
        {
            string block = RootBlock(ReadAsset(HudUssPath));
            string[] names = { "--tt-friend", "--tt-enemy", "--tt-squad", "--tt-neutral", "--tt-hit", "--tt-kill", "--tt-warn", "--tt-accent" };
            CollectionAssert.AreEqual(names, HudPalette.VarNames, "tên biến phải đúng (agent trợ năng ghi đè theo tên)");
            foreach (string n in names) StringAssert.Contains(n + ":", block, "thiếu biến " + n + " ở :root");
        }

        [Test]
        public void PaletteDefaults_MatchRootUssValues()
        {
            string block = RootBlock(ReadAsset(HudUssPath));
            PaletteSet d = PaletteSet.Default();
            Color[] want = { d.Friend, d.Enemy, d.Squad, d.Neutral, d.Hit, d.Kill, d.Warn, d.Accent };
            for (int i = 0; i < HudPalette.VarNames.Length; i++)
            {
                Match m = Regex.Match(block, Regex.Escape(HudPalette.VarNames[i]) + @"\s*:\s*(?<v>rgb\([^)]*\))");
                Assert.IsTrue(m.Success, HudPalette.VarNames[i]);
                Color uss = ParseRgb(m.Groups["v"].Value);
                Assert.AreEqual((Color32)want[i], (Color32)uss, HudPalette.VarNames[i] + " lệch giữa USS và HudPalette");
            }
        }

        [Test]
        public void HudUss_HasNoHexColors_AndFactionRulesUseVariables()
        {
            var faction = new Regex(@"\.(blue|red|enemy|friend|squad|spotted|tt-side-\w+|tt-dot-\w+|tt-sb-team-\w+)\b|blue-|red-|-blue\b|-red\b");
            var colorDecl = new Regex(@"(^|;|\{)\s*(color|background-color|border(-top|-right|-bottom|-left)?-color|-unity-background-image-tint-color)\s*:\s*(?<v>[^;]+);");
            var bad = new List<string>();
            foreach (string path in Directory.GetFiles(Path.Combine(Directory.GetCurrentDirectory(), HudDir), "*.uss", SearchOption.AllDirectories))
            {
                string uss = Regex.Replace(File.ReadAllText(path), @"/\*.*?\*/", "", RegexOptions.Singleline);
                if (Regex.IsMatch(uss, @"#[0-9a-fA-F]{3,8}\b")) bad.Add(Path.GetFileName(path) + ": có mã hex");
                foreach (Match rule in Regex.Matches(uss, @"(?<sel>[^{}]+)\{(?<body>[^}]*)\}"))
                {
                    string sel = rule.Groups["sel"].Value.Trim();
                    if (sel.StartsWith(":root") || sel.StartsWith(".colorblind") || !faction.IsMatch(sel)) continue;
                    foreach (Match d in colorDecl.Matches("{" + rule.Groups["body"].Value))
                    {
                        string v = d.Groups["v"].Value.Trim();
                        Match rgb = Regex.Match(v, @"^rgb\(\s*(\d+)\s*,\s*(\d+)\s*,\s*(\d+)\s*\)$");
                        if (!rgb.Success) continue; // var(...), rgba(...) bán trong suốt: được
                        int r = int.Parse(rgb.Groups[1].Value), g = int.Parse(rgb.Groups[2].Value), b = int.Parse(rgb.Groups[3].Value);
                        int chroma = Mathf.Max(r, Mathf.Max(g, b)) - Mathf.Min(r, Mathf.Min(g, b));
                        if (chroma > 40) bad.Add(Path.GetFileName(path) + ": " + sel + " → " + v);
                    }
                }
            }

            Assert.IsEmpty(bad, "màu phe cứng trong USS HUD (dùng var(--tt-…)):\n" + string.Join("\n", bad));
        }

        [Test]
        public void Uxml_KeepsElementNamesUsedByCodeAndOldTests()
        {
            string[] names =
            {
                "hud-root", "lowhp-vignette", "outside-tint", "compass", "compass-marks", "compass-readout", "war-top", "tickets-blue",
                "tickets-blue-fill", "tickets-blue-val", "war-flags", "match-clock-war", "tickets-red", "tickets-red-fill", "tickets-red-val",
                "battle-top", "alive-count", "kills-count", "match-clock-battle", "zone-pill", "zone-label", "capture-bar", "capture-badge",
                "capture-title", "capture-bar-red", "capture-bar-blue", "capture-count", "outside-notice", "outside-text", "minimap-frame",
                "killfeed", "squad-panel", "squad-title", "squad-list", "crosshair", "cross-top", "cross-bottom", "cross-left", "cross-right",
                "cross-dot", "hitmarker-frame", "damage-label", "toast-box", "toast-label", "action-progress", "action-progress-label",
                "killer-banner", "killer-name", "killer-sub", "money-box", "money-value", "vitals-box", "armor-badge", "armor-label",
                "armor-bar-fill", "helmet-badge", "helmet-label", "helmet-bar-fill", "hp-bar-fill", "hp-label", "item-frag", "item-smoke",
                "item-flash", "item-mine", "item-bandage", "item-medkit", "weapons-box", "slot-1", "slot-1-label", "slot-2", "slot-2-label",
                "slot-3", "slot-3-label", "ammo-box", "ammo-mag", "ammo-reserve", "ammo-meta", "vehicle-prompt", "vehicle-prompt-label",
                "vehicle-hud", "vehicle-panel", "vehicle-title", "vehicle-speed", "vehicle-hp-fill", "vehicle-reload-fill", "match-root",
                "match-score", "score-body", "deploy-panel", "dead-panel", "lobby-panel", "summary-panel", "summary-body", "pause-panel",
                "pause-settings", "pause-voice", "status-panel",
            };
            var missing = new List<string>();
            foreach (string n in names)
                if (_root.Q(n) == null) missing.Add(n);
            Assert.IsEmpty(missing, "UXML mất phần tử: " + string.Join(", ", missing));
            Assert.IsNotNull(_root.Q<Label>("ammo-state"), "nhãn trạng thái đạn mới");
        }

        // ---------------------------------------------------------------- khung vát + màu phe

        [Test]
        public void Bind_AttachesChamferFrameToEveryTtFrameElement()
        {
            int total = 0;
            _root.Query(className: TacticalFrame.ClassName).ForEach(e =>
            {
                total++;
                Assert.IsTrue(TacticalFrame.IsAttached(e), (e.name ?? "") + " " + string.Join(" ", e.GetClasses()));
            });
            Assert.Greater(total, 20, "các khối HUD chính đều có khung vát");
            Assert.IsTrue(TacticalFrame.IsAttached(_root.Q("vitals-box")));
            Assert.IsTrue(TacticalFrame.IsAttached(_view.GetKillfeedRowElement(0)), "dòng killfeed dựng bằng mã cũng có khung");
        }

        [Test]
        public void PaletteApply_RecolorsKillfeedAndSides_ResetClearsInline()
        {
            _model.PushKill(new KillfeedEntry { KillerName = "A", VictimName = "B", WeaponLabel = "M416" });
            _view.Refresh();
            Label victim = _view.GetKillfeedRowElement(0).Q<Label>(className: "b-feed-victim");
            Assert.AreNotEqual(StyleKeyword.Undefined, victim.style.color.keyword, "bộ mặc định: không tô inline, màu do var(--tt-enemy) trong USS");

            var set = PaletteSet.Default();
            set.Enemy = new Color32(255, 170, 64, 255);
            set.Friend = new Color32(96, 176, 255, 255);
            HudPalette.Apply(set);
            Assert.AreEqual(set.Enemy, victim.style.color.value);
            Assert.AreEqual(set.Enemy, HudPalette.Enemy);
            Assert.AreEqual(set.Friend, _root.Q<Label>("tickets-blue-val").style.color.value);
            Assert.AreEqual(set.Friend, _root.Q("tickets-blue").style.unityBackgroundImageTintColor.value, "vạch nhấn phe trên khung vát");
            Assert.AreEqual(set.Enemy, _root.Q("tickets-red-fill").style.backgroundColor.value);

            HudPalette.Reset();
            Assert.IsTrue(HudPalette.IsDefault);
            Assert.AreNotEqual(StyleKeyword.Undefined, victim.style.color.keyword, "về mặc định thì gỡ màu inline");
        }

        [Test]
        public void Scoreboard_TeamColumns_MeRowHighlighted_NumbersRightAligned_PaletteApplies()
        {
            VisualElement body = _root.Q("score-body");
            var rows = new List<ScoreboardRowData>
            {
                new ScoreboardRowData { Id = "u1", Name = "Hải", Team = "blue", ClassName = "Đột Kích", Kills = 12, Alive = true, IsMe = true, Rank = 9 },
                new ScoreboardRowData { Id = "u2", Name = "Lan", Team = "blue", ClassName = "Trinh Sát", Kills = 3, Alive = false },
                new ScoreboardRowData { Id = "u3", Name = "Minh", Team = "red", ClassName = "Yểm Trợ", Kills = 7, Alive = true, Rank = 4 },
            };
            ScoreboardView.Build(body, rows, true, t => t == "blue" ? "Phe Xanh" : "Phe Đỏ");

            VisualElement blue = body.Q("sb-team-blue");
            VisualElement red = body.Q("sb-team-red");
            Assert.IsNotNull(blue);
            Assert.IsNotNull(red);
            Assert.IsTrue(blue.ClassListContains("tt-side-blue") && TacticalFrame.IsAttached(blue), "tiêu đề phe có khung vát + vạch màu phe");
            Assert.AreEqual("PHE XANH", blue.Q<Label>(className: "tt-sb-team-name").text);
            Assert.AreEqual("1/2  ·  15", blue.Q<Label>("sb-team-info").text);
            Assert.IsTrue(body.Q("sb-row-u1").ClassListContains("me"));
            Assert.IsTrue(body.Q("sb-row-u2").ClassListContains("dead"));
            Assert.AreEqual(1, body.Query(className: "me").ToList().Count);
            Label kills = body.Q("sb-row-u3").Q<Label>("sb-kills");
            Assert.AreEqual("7", kills.text);
            Assert.IsTrue(kills.ClassListContains(ScoreboardView.NumClass), "cột số canh phải");
            Assert.AreEqual(9, body.Q("sb-row-u1").Q<RankBadgeElement>("rank-badge").Rank);

            var set = PaletteSet.Default();
            set.Friend = new Color32(20, 200, 255, 255);
            HudPalette.Apply(set);
            Assert.AreEqual(set.Friend, blue.Q<Label>(className: "tt-sb-team-name").style.color.value, "HudPalette.Apply tô lại bảng điểm (qua HudView)");
            Assert.AreEqual(set.Friend, blue.style.unityBackgroundImageTintColor.value);
        }

        // ---------------------------------------------------------------- phản hồi trạng thái

        private void Alive(float hp, int mag)
        {
            _model.IsAlive = true;
            _model.Hp = hp;
            _model.WeaponName = "M416";
            _model.MagAmmo = mag;
            _model.ReserveAmmo = 90;
        }

        [Test]
        public void LowHp_Below30_AddsWarningClass_AndPulsingGlow()
        {
            VisualElement vitals = _root.Q("vitals-box");
            Alive(80f, 20);
            _view.Refresh();
            Assert.IsFalse(vitals.ClassListContains(HudView.LowHpClass));

            Alive(22f, 20);
            _view.Refresh();
            Assert.IsTrue(vitals.ClassListContains(HudView.LowHpClass));
            Assert.IsTrue(_root.Q<Label>("hp-label").ClassListContains(HudView.LowHpClass));
            VisualElement vignette = _root.Q("lowhp-vignette");
            Assert.AreEqual(DisplayStyle.Flex, vignette.style.display.value);
            Assert.AreSame(vignette, _view.LowHpGlow.parent, "quầng đỏ nằm trong lowhp-vignette");
            float op = vignette.style.opacity.value;
            Assert.That(op, Is.InRange(0.3f, 1f), "opacity nhịp theo thời gian");

            Alive(30f, 20);
            _view.Refresh();
            Assert.IsFalse(vitals.ClassListContains(HudView.LowHpClass), "đúng 30 thì thôi cảnh báo (< 30)");
        }

        [Test]
        public void Ammo_EmptyLowAndReloading_SetClassesAndStateLabel()
        {
            VisualElement box = _root.Q("ammo-box");
            Label state = _view.AmmoStateLabel;
            Assert.IsNotNull(state);

            Alive(100f, 0);
            _view.Refresh();
            Assert.IsTrue(box.ClassListContains(HudView.AmmoEmptyClass));
            Assert.IsTrue(_root.Q<Label>("ammo-mag").ClassListContains("empty"));
            Assert.AreEqual(HudText.Empty, state.text);
            Assert.AreEqual("HẾT ĐẠN · R", state.text);

            _model.IsReloading = true;
            _view.Refresh();
            Assert.IsFalse(box.ClassListContains(HudView.AmmoEmptyClass));
            Assert.IsTrue(box.ClassListContains(HudView.ReloadingClass));
            Assert.AreEqual("ĐANG NẠP ĐẠN", state.text);

            _model.IsReloading = false;
            _model.MagCapacity = 30;
            _model.MagAmmo = 6;
            _view.Refresh();
            Assert.IsTrue(box.ClassListContains(HudView.AmmoLowClass), "≤ 25 % băng");
            Assert.AreEqual(string.Empty, state.text);

            _model.MagAmmo = 20;
            _view.Refresh();
            Assert.IsFalse(box.ClassListContains(HudView.AmmoLowClass));
            Assert.IsFalse(box.ClassListContains(HudView.ReloadingClass));
        }

        [Test]
        public void FireModeChange_FlashesModeLine()
        {
            Label meta = _root.Q<Label>("ammo-meta");
            Alive(100f, 20);
            _model.FireMode = FireMode.Auto;
            _view.Refresh();
            Assert.IsFalse(meta.ClassListContains(HudView.FireModeFlashClass));
            _model.FireMode = FireMode.Semi;
            _view.Refresh();
            Assert.IsTrue(meta.ClassListContains(HudView.FireModeFlashClass));
        }

        [Test]
        public void Toast_EnterAnimationClass_AddedThenRemovedNextFrames()
        {
            VisualElement toast = _root.Q("toast-box");
            _model.ShowToast("Phe mình chiếm Đồn A", 1.8f);
            _view.Refresh();
            Assert.IsTrue(toast.ClassListContains(HudView.EnterClass), "khung đầu: trạng thái bắt đầu của transition");
            _view.Refresh();
            _view.Refresh();
            Assert.IsFalse(toast.ClassListContains(HudView.EnterClass), "khung sau: gỡ để transition ≤ 200 ms chạy");

            _model.ToastRemaining = 0.09f;
            _view.Refresh();
            Assert.AreEqual(0.5f, toast.style.opacity.value, 0.02f, "mờ dần lúc hết giờ");
        }

        // ---------------------------------------------------------------- XP, cửa hàng, màn cuối

        [Test]
        public void RankUpLine_ShowsRankBadge_NormalLineHidesIt()
        {
            double now = 50.0;
            _view.XpClock = () => now;
            _model.XpFeed.Add("kill", 100, 11, now, seedRank: 10);
            _view.Refresh();
            Assert.AreEqual(2, _view.XpVisibleRows);
            RankBadgeElement normal = _view.XpRowBadge(0);
            RankBadgeElement rank = _view.XpRowBadge(1);
            Assert.AreEqual(DisplayStyle.None, normal.style.display.value, "dòng +XP không có huy hiệu");
            Assert.AreEqual(11, rank.Rank);
            Assert.AreEqual(DisplayStyle.Flex, rank.style.display.value);
            VisualElement row = rank.parent;
            Assert.IsTrue(row.ClassListContains(HudView.XpRankUpClass) && row.ClassListContains(TacticalFrame.ClassName));
        }

        [Test]
        public void BuyMenu_MarksNotEnoughMoneyAndOwnedItems()
        {
            BuyMenuElement buy = _view.Overlays.Buy;
            WeaponTables tables = WeaponTables.LoadDefault();
            BuyCatalog cat = BuyCatalog.Build(tables.Catalog, BattleShopController.AmmoList(tables));
            BuyItem a1 = null, a2 = null, cheap = null;
            foreach (BuyItem it in cat.Items(BuyTab.Gear))
            {
                if (it.EquipKind == "armor" && it.Level == 1) a1 = it;
                else if (it.EquipKind == "armor" && it.Level == 2) a2 = it;
                else if (cheap == null && string.IsNullOrEmpty(it.EquipKind) && it.Price > 0 && it.Price <= 300) cheap = it;
            }

            Assert.IsNotNull(a1);
            Assert.IsNotNull(a2);
            Assert.IsNotNull(cheap);
            buy.SetCatalog(cat);
            buy.SetKit(new BuyKitView { Money = a2.Price - 1, Armor = 1 });
            buy.SetTab(BuyTab.Gear);
            Button owned = buy.Q<Button>("buy-" + a1.Id);
            Button poor = buy.Q<Button>("buy-" + a2.Id);
            Button ok = buy.Q<Button>("buy-" + cheap.Id);
            Assert.IsTrue(owned.ClassListContains(BuyMenuElement.OwnedClass));
            Assert.AreEqual(HudText.Owned, owned.Q<Label>("buy-state").text);
            Assert.IsTrue(poor.ClassListContains(BuyMenuElement.PoorClass));
            Assert.IsFalse(poor.enabledSelf);
            Assert.AreEqual("KHÔNG ĐỦ TIỀN", poor.Q<Label>("buy-state").text);
            Assert.IsFalse(ok.ClassListContains(BuyMenuElement.PoorClass) || ok.ClassListContains(BuyMenuElement.OwnedClass));
            Assert.IsNull(ok.Q<Label>("buy-state"));
            Assert.IsTrue(TacticalFrame.IsAttached(ok), "ô món có khung vát");
        }

        private static MatchSummaryMessage Summary()
        {
            return new MatchSummaryMessage
            {
                mode = "war",
                winner = "blue",
                mvp = new[] { new MatchSummaryMessage.MvpEntry { kind = "kills", id = "u1", value = 9 } },
                rows = new[]
                {
                    new MatchSummaryMessage.MatchSummaryRow { id = "u1", name = "Hải", team = "blue", rank = 9, kills = 9, score = 1200 },
                    new MatchSummaryMessage.MatchSummaryRow { id = "u2", name = "Lan", team = "red", rank = 0, kills = 2, score = 400 },
                },
            };
        }

        [Test]
        public void MatchSummary_ShowsMatchXpStrip_WithRankBadge_AndFactionDots()
        {
            var host = new VisualElement();
            var view = new MatchSummaryView(host);
            int rebuilt = 0;
            view.Rebuilt += () => rebuilt++;
            view.SetMatchXp(1250, 9);
            view.Set(Summary(), "u1");
            Assert.AreEqual(1, rebuilt);
            VisualElement strip = host.Q("match-xp");
            Assert.IsNotNull(strip, "dải XP trận");
            Assert.AreEqual("+1,250 XP", strip.Q<Label>("match-xp-value").text);
            Assert.AreEqual(9, strip.Q<RankBadgeElement>("match-xp-badge").Rank);
            Assert.IsNotNull(strip.Q<Label>("match-xp-rank"));
            Assert.AreEqual(1250, view.MatchXp);

            VisualElement dot = host.Q("mvp-row-u2").Q("team-dot");
            Assert.IsTrue(dot.ClassListContains("tt-dot-red"), "chấm phe theo lớp USS (var), không tô cứng");
            Assert.AreNotEqual(StyleKeyword.Undefined, dot.style.backgroundColor.keyword, "không có màu inline");

            view.SetMatchXp(0, 0);
            Assert.AreEqual(2, rebuilt, "đổi XP thì dựng lại");
            StringAssert.Contains("Đăng nhập", host.Q("match-xp").Q<Label>("match-xp-value").text, "khách: nhắc đăng nhập");
        }
    }
}
