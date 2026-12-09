using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.EditorTools.Localization;
using TenTides.Localization;
using TenTides.Localization.Bridge;
using TenTides.Voice;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Localization
{
    /// <summary>
    /// U4: bảng vi/en đóng vào build, tra chuỗi (Loc), bộ dịch cây UI (UiTranslator), nối MetaText/VoiceText, tab Chung của Cài đặt.
    /// Không có TS tương ứng (bản web dùng bảng riêng); đối chiếu với scripts/unity/check-strings.ts ở chỗ khoá/{n}.
    /// </summary>
    public class LocalizationTests
    {
        private string _lang;
        private string _meta;
        private string _voice;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            _meta = MetaText.Language;
            _voice = VoiceText.Language;
            Loc.UseTable(null);
        }

        [TearDown]
        public void TearDown()
        {
            LocalizationBridge.Unhook();
            MetaText.Language = _meta;
            VoiceText.Language = _voice;
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
        }

        private static LocalizationTable Fake(params string[] triples)
        {
            var list = new List<LocEntry>();
            for (int i = 0; i < triples.Length; i += 3) list.Add(new LocEntry(triples[i], triples[i + 1], triples[i + 2], "x:1"));
            return LocalizationTable.Create(list);
        }

        // ---------------------------------------------------------------- CSV

        [Test]
        public void CsvReader_ParsesQuotesCommasNewlinesAndCrlf()
        {
            string text = "key,vi,en,source\r\na.b.c,\"Một, hai\",\"Say \"\"hi\"\"\",f:1\na.b.d,\"dòng\nhai\",x,f:2\n";
            List<LocEntry> rows = CsvReader.ParseEntries(text);
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual("Một, hai", rows[0].vi);
            Assert.AreEqual("Say \"hi\"", rows[0].en);
            Assert.AreEqual("dòng\nhai", rows[1].vi);
        }

        [Test]
        public void CsvReader_RejectsBomBadHeaderAndWrongColumnCount()
        {
            Assert.Throws<FormatException>(() => CsvReader.Parse("\uFEFFkey,vi,en,source\n"));
            Assert.Throws<FormatException>(() => CsvReader.ParseEntries("k,v,e,s\na.b.c,1,2,3\n"));
            Assert.Throws<FormatException>(() => CsvReader.ParseEntries("key,vi,en,source\na.b.c,1,2\n"));
            Assert.Throws<FormatException>(() => CsvReader.Parse("key,\"abc"));
        }

        [Test]
        public void CsvReader_QuoteRoundTrips()
        {
            foreach (string s in new[] { "plain", "a,b", "he said \"x\"", "line\nbreak" })
            {
                List<string[]> rows = CsvReader.Parse(CsvReader.Quote(s) + ",z\n");
                Assert.AreEqual(s, rows[0][0]);
            }
        }

        // ---------------------------------------------------------------- LocIndex

        [Test]
        public void Index_TranslatesExactBothWays_AndLeavesUnknownAlone()
        {
            var idx = new LocIndex(Fake("a.b.off", "Tắt", "Off", "a.b.on", "Bật", "On").Entries);
            Assert.AreEqual("Off", idx.Translate("Tắt", Loc.En));
            Assert.AreEqual("Tắt", idx.Translate("Off", Loc.Vi));
            Assert.AreEqual("Off", idx.Translate("Off", Loc.En));
            Assert.AreEqual("Tắt", idx.Translate("Tắt", Loc.Vi));
            Assert.AreEqual("Không có", idx.Translate("Không có", Loc.En));
            Assert.IsNull(idx.Resolve(""));
            Assert.IsNull(idx.Resolve(null));
        }

        [Test]
        public void Index_TranslatesFormattedStringsThroughTemplates()
        {
            var idx = new LocIndex(Fake(
                "a.b.zone", "Vùng thu hẹp sau {0}s", "Zone shrinks in {0}s",
                "a.b.cap", "{0} xanh · {1} đỏ", "{0} blue · {1} red",
                "a.b.swap", "{0} gặp {1}", "{1} meets {0}").Entries);
            Assert.AreEqual("Zone shrinks in 45s", idx.Translate("Vùng thu hẹp sau 45s", Loc.En));
            Assert.AreEqual("Vùng thu hẹp sau 7s", idx.Translate("Zone shrinks in 7s", Loc.Vi));
            Assert.AreEqual("3 blue · 12 red", idx.Translate("3 xanh · 12 đỏ", Loc.En));
            Assert.AreEqual("B meets A", idx.Translate("A gặp B", Loc.En), "thứ tự {n} đổi theo mẫu đích");
            Assert.AreEqual("A gặp B", idx.Translate("B meets A", Loc.Vi));
            Assert.AreEqual("Vùng thu hẹp", idx.Translate("Vùng thu hẹp", Loc.En), "thiếu phần cố định thì không khớp");
        }

        [Test]
        public void Index_TranslatesArgumentsThatAreTableStrings()
        {
            var idx = new LocIndex(Fake("a.b.board", "Lên {0}", "Board {0}", "a.b.tank", "Xe tăng", "Tank").Entries);
            Assert.AreEqual("Board Tank", idx.Translate("Lên Xe tăng", Loc.En));
        }

        [Test]
        public void Index_KeepsUppercaseAndSurroundingWhitespace()
        {
            var idx = new LocIndex(Fake("a.b.close", "Đóng", "Close", "a.b.title", "CÀI ĐẶT", "SETTINGS").Entries);
            Assert.AreEqual("CLOSE", idx.Translate("ĐÓNG", Loc.En));
            Assert.AreEqual("SETTINGS", idx.Translate("CÀI ĐẶT", Loc.En));
            Assert.AreEqual("  Close\n", idx.Translate("  Đóng\n", Loc.En));
        }

        [Test]
        public void Index_IgnoresNumbersSymbolsAndTooGenericTemplates()
        {
            var idx = new LocIndex(Fake("a.b.ratio", "{0}/{1}", "{0}/{1}", "a.b.xp", "{0} XP", "{0} XP", "a.b.hp", "HP {0}", "Health {0}").Entries);
            Assert.IsNull(idx.Resolve("12/30"));
            Assert.IsNull(idx.Resolve("45 XP"), "vi == en thì không có gì để đổi");
            Assert.AreEqual("Health 80", idx.Translate("HP 80", Loc.En));
        }

        [Test]
        public void Index_RealTable_HasNoAmbiguousKeysAndResolvesEveryRowToItself()
        {
            LocIndex idx = Loc.Index;
            Assert.GreaterOrEqual(idx.Count, 659);
            foreach (LocIndex.Row r in idx.Rows)
            {
                Assert.AreEqual(r.En.Text, Loc.Get(r.Key, Loc.En));
                Assert.AreEqual(r.Vi.Text, Loc.Get(r.Key, Loc.Vi));
                // Chuỗi có {n} thay bằng số thật phải dịch được sang en đúng khuôn.
                if (r.Vi.HasArgs && r.Vi.Text != r.En.Text)
                {
                    string[] vals = { "5", "6", "7", "8" };
                    string vi = r.Vi.Render(vals);
                    string got = idx.Translate(vi, Loc.En);
                    if (got == vi) continue; // mẫu quá chung (bị loại có chủ đích)
                    Assert.IsFalse(Loc.LooksVietnamese(got), r.Key + ": '" + vi + "' → '" + got + "'");
                }
            }
        }

        // ---------------------------------------------------------------- Loc

        [Test]
        public void Loc_DetectsSystemLanguage_VietnameseOnly()
        {
            Assert.AreEqual(Loc.Vi, Loc.DetectSystem(SystemLanguage.Vietnamese));
            Assert.AreEqual(Loc.En, Loc.DetectSystem(SystemLanguage.English));
            Assert.AreEqual(Loc.En, Loc.DetectSystem(SystemLanguage.German));
            Assert.AreEqual(Loc.En, Loc.DetectSystem(SystemLanguage.Unknown));
        }

        [Test]
        public void Loc_Normalize_AcceptsRegionTagsAndRejectsOthers()
        {
            Assert.AreEqual("vi", Loc.Normalize("VI"));
            Assert.AreEqual("vi", Loc.Normalize("vi-VN"));
            Assert.AreEqual("en", Loc.Normalize(" en-US "));
            Assert.IsNull(Loc.Normalize("fr"));
            Assert.IsNull(Loc.Normalize(""));
            Assert.IsNull(Loc.Normalize(null));
            Assert.Throws<ArgumentException>(() => Loc.SetLanguage("fr", persist: false));
        }

        [Test]
        public void Loc_SetLanguage_RaisesChangedOnlyWhenChanged_AndSwitchesT()
        {
            Loc.UseTable(Fake("a.b.close", "Đóng", "Close", "a.b.hint", "Giữ {0} để nói", "Hold {0} to talk"));
            Loc.SetLanguage("vi", persist: false);
            int fired = 0;
            Action h = () => fired++;
            Loc.Changed += h;
            try
            {
                Loc.SetLanguage("vi", persist: false);
                Assert.AreEqual(0, fired);
                Loc.SetLanguage("en", persist: false);
                Assert.AreEqual(1, fired);
                Assert.AreEqual("Close", Loc.T("a.b.close"));
                Assert.AreEqual("Hold V to talk", Loc.T("a.b.hint", "V"));
                Loc.SetLanguage("vi", persist: false);
                Assert.AreEqual("Đóng", Loc.T("a.b.close"));
                Assert.AreEqual("Giữ V để nói", Loc.T("a.b.hint", "V"));
            }
            finally
            {
                Loc.Changed -= h;
            }
        }

        [Test]
        public void Loc_T_UnknownKeyReturnsKey_AndTrTranslatesViLiterals()
        {
            Loc.UseTable(Fake("a.b.respawn", "Hồi sinh", "Respawn", "a.b.in", "Hồi sinh sau {0}s", "Respawn in {0}s"));
            Assert.AreEqual("no.such.key", Loc.T("no.such.key"));
            Loc.SetLanguage("vi", persist: false);
            Assert.AreEqual("Hồi sinh", Loc.Tr("Hồi sinh"));
            Assert.AreEqual("Hồi sinh sau 3s", Loc.Tr("Hồi sinh sau {0}s", 3));
            Loc.SetLanguage("en", persist: false);
            Assert.AreEqual("Respawn", Loc.Tr("Hồi sinh"));
            Assert.AreEqual("Respawn in 3s", Loc.Tr("Hồi sinh sau {0}s", 3));
            Assert.AreEqual("Respawn in 9s", Loc.Tr("Hồi sinh sau 9s"));
            Assert.AreEqual("Chưa có trong bảng", Loc.Tr("Chưa có trong bảng"));
            Assert.AreEqual("x 4", Loc.Tr("x {0}", 4));
        }

        [Test]
        public void Loc_LooksVietnamese_DetectsDiacriticsButNotEnglish()
        {
            Assert.IsTrue(Loc.LooksVietnamese("Hồi sinh"));
            Assert.IsTrue(Loc.LooksVietnamese("Đóng"));
            Assert.IsTrue(Loc.LooksVietnamese("Phím"));
            Assert.IsFalse(Loc.LooksVietnamese("Respawn in 3s"));
            Assert.IsFalse(Loc.LooksVietnamese("AK-47 · 30/90"));
            Assert.IsFalse(Loc.LooksVietnamese(null));
        }

        // ---------------------------------------------------------------- bảng đóng vào build

        [Test]
        public void TableAsset_ExistsAndMatchesCsvFiles()
        {
            Assert.IsTrue(LocalizationTableBuilder.IsInSync(out string why), "asset lệch strings.csv + pending: " + why + " — chạy menu TenTides/Localization/Rebuild table");
        }

        [Test]
        public void TableAsset_LoadsFromResourcesPath()
        {
            var t = Resources.Load<LocalizationTable>(LocalizationTable.ResourcePath);
            Assert.IsNotNull(t, "Resources.Load không thấy bảng: bản build sẽ không có chuỗi");
            Assert.GreaterOrEqual(t.Entries.Count, 659);
        }

        [Test]
        public void MainCsv_KeepsAllRowsInTable()
        {
            string main = File.ReadAllText(LocalizationTableBuilder.StringsCsvPath);
            List<LocEntry> rows = CsvReader.ParseEntries(main);
            var table = AssetDatabase.LoadAssetAtPath<LocalizationTable>(LocalizationTable.AssetPath);
            var keys = new HashSet<string>();
            foreach (LocEntry e in table.Entries) keys.Add(e.key);
            foreach (LocEntry e in rows) Assert.IsTrue(keys.Contains(e.key), "asset thiếu khoá " + e.key);
        }

        [Test]
        public void PendingCsvFiles_AreWellFormed_AndNeverRedefineMainKeysDifferently()
        {
            var main = new Dictionary<string, LocEntry>();
            foreach (LocEntry e in CsvReader.ParseEntries(File.ReadAllText(LocalizationTableBuilder.StringsCsvPath))) main[e.key] = e;
            if (!Directory.Exists(LocalizationTableBuilder.PendingDir)) return;
            var keyRe = new System.Text.RegularExpressions.Regex(@"^[a-z][a-zA-Z0-9]*(\.[a-z][a-zA-Z0-9]*){2}$");
            foreach (string f in Directory.GetFiles(LocalizationTableBuilder.PendingDir, "*.csv"))
            {
                foreach (LocEntry e in CsvReader.ParseEntries(File.ReadAllText(f), Path.GetFileName(f)))
                {
                    Assert.IsTrue(keyRe.IsMatch(e.key), Path.GetFileName(f) + ": khoá sai dạng " + e.key);
                    Assert.IsNotEmpty(e.vi, e.key);
                    Assert.IsNotEmpty(e.en, e.key);
                    Assert.IsNotEmpty(e.source, e.key);
                    if (main.TryGetValue(e.key, out LocEntry m))
                    {
                        Assert.AreEqual(m.vi, e.vi, Path.GetFileName(f) + ": khoá " + e.key + " đã có ở strings.csv với vi khác");
                        Assert.AreEqual(m.en, e.en, Path.GetFileName(f) + ": khoá " + e.key + " đã có ở strings.csv với en khác");
                    }
                }
            }
        }

        // ---------------------------------------------------------------- bộ dịch cây UI

        private static VisualElement Tree(out Label off, out Button close, out Label timer, out TextField input)
        {
            var root = new VisualElement();
            off = new Label("Tắt");
            close = new Button { text = "Đóng", tooltip = "Đóng" };
            timer = new Label("Vùng thu hẹp sau 12s");
            input = new TextField { value = "Đóng" };
            input.textEdition.placeholder = "Phím";
            root.Add(off);
            root.Add(close);
            root.Add(timer);
            root.Add(input);
            return root;
        }

        private static LocalizationTable UiTable() => Fake(
            "common.label.off", "Tắt", "Off",
            "common.action.close", "Đóng", "Close",
            "hud.battle.zoneShrinkIn", "Vùng thu hẹp sau {0}s", "Zone shrinks in {0}s",
            "settings.tab.keys", "Phím", "Keys");

        [Test]
        public void UiTranslator_TranslatesTextTooltipAndPlaceholder_ButNotTypedText()
        {
            Loc.UseTable(UiTable());
            Loc.SetLanguage("en", persist: false);
            VisualElement root = Tree(out Label off, out Button close, out Label timer, out TextField input);
            UiTranslator.TranslateTree(root);
            Assert.AreEqual("Off", off.text);
            Assert.AreEqual("Close", close.text);
            Assert.AreEqual("Close", close.tooltip);
            Assert.AreEqual("Zone shrinks in 12s", timer.text);
            Assert.AreEqual("Keys", input.textEdition.placeholder);
            Assert.AreEqual("Đóng", input.value, "chữ người chơi gõ giữ nguyên");
        }

        [Test]
        public void UiTranslator_SwitchesBackAndForth_WithoutLosingOriginalText()
        {
            Loc.UseTable(UiTable());
            VisualElement root = Tree(out Label off, out Button close, out Label timer, out TextField input);
            Loc.SetLanguage("en", persist: false);
            UiTranslator.TranslateTree(root);
            Loc.SetLanguage("vi", persist: false);
            UiTranslator.TranslateTree(root);
            Assert.AreEqual("Tắt", off.text);
            Assert.AreEqual("Đóng", close.text);
            Assert.AreEqual("Đóng", close.tooltip);
            Assert.AreEqual("Vùng thu hẹp sau 12s", timer.text);
            Assert.AreEqual("Phím", input.textEdition.placeholder);
            Loc.SetLanguage("en", persist: false);
            UiTranslator.TranslateTree(root);
            Assert.AreEqual("Off", off.text);
            Assert.AreEqual("Zone shrinks in 12s", timer.text);
        }

        [Test]
        public void UiTranslator_TranslatesTextTheCodeAssignsLater_AndEnglishTextBackToVietnamese()
        {
            Loc.UseTable(UiTable());
            Loc.SetLanguage("en", persist: false);
            var l = new Label("Tắt");
            UiTranslator.TranslateTree(l);
            Assert.AreEqual("Off", l.text);
            l.text = "Vùng thu hẹp sau 3s"; // mã HUD gán lại mỗi khung
            UiTranslator.TranslateTree(l);
            Assert.AreEqual("Zone shrinks in 3s", l.text);
            l.text = "Vùng thu hẹp sau 2s";
            UiTranslator.TranslateTree(l);
            Assert.AreEqual("Zone shrinks in 2s", l.text);

            // Chuỗi dựng sẵn bằng tiếng Anh (vd MetaText lúc đang en) cũng đổi về tiếng Việt khi chuyển ngôn ngữ.
            var built = new Label("Close");
            UiTranslator.TranslateTree(built);
            Loc.SetLanguage("vi", persist: false);
            UiTranslator.TranslateTree(built);
            Assert.AreEqual("Đóng", built.text);
        }

        [Test]
        public void UiTranslator_SecondPassOnUnchangedTreeChangesNothing()
        {
            Loc.UseTable(UiTable());
            Loc.SetLanguage("en", persist: false);
            VisualElement root = Tree(out _, out _, out _, out _);
            UiTranslator.TranslateTree(root);
            UiTranslator.TranslateTree(root);
            Assert.AreEqual(0, UiTranslator.Changed);
            Assert.GreaterOrEqual(UiTranslator.Visited, 5);
        }

        [Test]
        public void UiTranslator_KeepsDeliberateEnglishInVietnamese_AndInUppercase()
        {
            Loc.UseTable(Fake("a.b.double", "Hạ kép", "Double kill", "a.b.close", "Đóng", "Close"));
            Loc.SetLanguage("vi", persist: false);
            var upper = new Label("DOUBLE KILL");
            var english = new Label("Close"); // chữ tiếng Anh cố ý, gặp khi đang ở tiếng Việt
            UiTranslator.TranslateTree(upper);
            UiTranslator.TranslateTree(english);
            Assert.AreEqual("DOUBLE KILL", upper.text);
            Assert.AreEqual("Close", english.text);
            Loc.SetLanguage("en", persist: false);
            UiTranslator.TranslateTree(upper);
            UiTranslator.TranslateTree(english);
            Loc.SetLanguage("vi", persist: false);
            UiTranslator.TranslateTree(upper);
            UiTranslator.TranslateTree(english);
            Assert.AreEqual("DOUBLE KILL", upper.text);
            Assert.AreEqual("Close", english.text);
        }

        [Test]
        public void Index_SplitsJoinedStringsAndStripsLeadingSymbols()
        {
            var idx = new LocIndex(Fake("a.b.host", "chủ phòng", "host", "a.b.you", "bạn", "you", "a.b.cls", "Đột Kích", "Assault", "a.b.pre", "Mã phòng  ", "Room code  ", "a.b.in", "Vào ", "Join ", "a.b.blue", "Phe Xanh", "Blue Team").Entries);
            Assert.AreEqual("Hải · host · you", idx.Translate("Hải · chủ phòng · bạn", Loc.En));
            Assert.AreEqual("▲ Assault", idx.Translate("▲ Đột Kích", Loc.En));
            Assert.AreEqual("Room code  K7QP", idx.Translate("Mã phòng  K7QP", Loc.En));
            Assert.AreEqual("Join Blue Team", idx.Translate("Vào Phe Xanh", Loc.En));
            Assert.AreEqual("Xin chào · tạm biệt", idx.Translate("Xin chào · tạm biệt", Loc.En), "không mảnh nào thuộc bảng thì giữ nguyên");
        }

        // ---------------------------------------------------------------- mọi UXML dịch hết khi en

        /// <summary>Tên ngôn ngữ hiển thị bằng chính ngôn ngữ đó (không dịch).</summary>
        private static readonly HashSet<string> NativeNames = new HashSet<string> { "Tiếng Việt" };

        [Test]
        public void EveryUxml_HasNoVietnameseLeftWhenEnglish()
        {
            Loc.UseTable(null);
            Loc.SetLanguage("en", persist: false);
            var left = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:VisualTreeAsset", new[] { "Assets/UI" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
                var root = new VisualElement();
                asset.CloneTree(root);
                UiTranslator.TranslateTree(root);
                var found = new List<string>();
                UiTranslator.CollectVietnamese(root, found);
                foreach (string s in found)
                {
                    if (!NativeNames.Contains(s)) left.Add(Path.GetFileName(path) + ": " + s);
                }
            }

            Assert.IsEmpty(left, "UXML còn chữ tiếng Việt khi en:\n" + string.Join("\n", left));
        }

        [Test]
        public void EveryUxml_RoundTripsBackToVietnameseExactly()
        {
            Loc.UseTable(null);
            foreach (string guid in AssetDatabase.FindAssets("t:VisualTreeAsset", new[] { "Assets/UI" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
                var root = new VisualElement();
                asset.CloneTree(root);
                Loc.SetLanguage("vi", persist: false);
                UiTranslator.TranslateTree(root); // như LocalizationRuntime: quét ngay từ lúc ở tiếng Việt
                var before = Texts(root);
                Loc.SetLanguage("en", persist: false);
                UiTranslator.TranslateTree(root);
                Loc.SetLanguage("vi", persist: false);
                UiTranslator.TranslateTree(root);
                CollectionAssert.AreEqual(before, Texts(root), path);
            }
        }

        private static List<string> Texts(VisualElement ve)
        {
            var list = new List<string>();
            void Walk(VisualElement e)
            {
                if (e is TextElement t && !t.ClassListContains("unity-base-text-field__input")) list.Add(t.text);
                list.Add(e.tooltip);
                for (int i = 0; i < e.hierarchy.childCount; i++) Walk(e.hierarchy[i]);
            }

            Walk(ve);
            return list;
        }

        // ---------------------------------------------------------------- nối MetaText / VoiceText

        [Test]
        public void Bridge_SyncsMetaTextAndVoiceTextWithLoc_AndTakesStringsFromTable()
        {
            LocalizationBridge.Hook();
            Loc.SetLanguage("en", persist: false);
            Assert.AreEqual("en", MetaText.Language);
            Assert.AreEqual("en", VoiceText.Language);
            Assert.AreEqual("Armory · Gacha", MetaText.T("meta.gacha.title"));
            Assert.AreEqual("Speaking", VoiceText.Get("voice.hud.speaking"));
            Loc.SetLanguage("vi", persist: false);
            Assert.AreEqual("vi", MetaText.Language);
            Assert.AreEqual("Kho súng · Gacha", MetaText.T("meta.gacha.title"));
            Assert.AreEqual("Đang nói", VoiceText.Get("voice.hud.speaking"));
        }

        [Test]
        public void Bridge_TableOverridesBuiltInText_AndUnknownKeysFallBack()
        {
            Loc.UseTable(Fake("meta.gacha.title", "VI TỪ BẢNG", "EN FROM TABLE"));
            LocalizationBridge.Hook();
            Loc.SetLanguage("en", persist: false);
            Assert.AreEqual("EN FROM TABLE", MetaText.T("meta.gacha.title"));
            // Khoá MetaText không có trong bảng thì dùng chuỗi khai báo trong MetaText.
            Assert.AreEqual("Roll skins", MetaText.T("meta.gacha.tabRoll"));
            Assert.AreEqual("Speaking", VoiceText.Get("voice.hud.speaking"));
        }

        [Test]
        public void MetaAndVoiceTexts_AreAllInTheSharedTable_WithSameStrings()
        {
            LocIndex idx = Loc.Index;
            foreach (MetaText.Entry e in MetaText.All)
            {
                Assert.IsTrue(idx.Has(e.Key), "MetaText khoá " + e.Key + " chưa có trong bảng chung (ghi vào pending/)");
                Assert.AreEqual(e.Vi, Loc.Get(e.Key, Loc.Vi), e.Key);
                Assert.AreEqual(e.En, Loc.Get(e.Key, Loc.En), e.Key);
            }

            foreach (KeyValuePair<string, (string vi, string en)> kv in VoiceText.All)
            {
                Assert.IsTrue(idx.Has(kv.Key), "VoiceText khoá " + kv.Key + " chưa có trong bảng chung");
                Assert.AreEqual(kv.Value.vi, Loc.Get(kv.Key, Loc.Vi), kv.Key);
                Assert.AreEqual(kv.Value.en, Loc.Get(kv.Key, Loc.En), kv.Key);
            }
        }
    }
}
