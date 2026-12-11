using System.IO;
using System.Linq;
using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Settings;
using TenTides.UI;
using TenTides.UI.Settings;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Access
{
    /// <summary>Phần giao diện của U4-ACCESS: HudView, minimap, hitmarker, bộ áp trợ năng, tab Trợ năng và nguồn sự kiện của súng.</summary>
    public class AccessUiTests
    {
        private const string HudUxml = "Assets/UI/Hud/BattleHud.uxml";
        private const string SettingsUxml = "Assets/UI/Settings/SettingsMenu.uxml";
        private const string PanelSettingsPath = "Assets/UI/Hud/BattleHudPanelSettings.asset";

        private string _savedReal;
        private bool _hadReal;
        private string _lang;

        [SetUp]
        public void SetUp()
        {
            _hadReal = PlayerPrefs.HasKey(GameSettings.PlayerPrefsKey);
            _savedReal = _hadReal ? PlayerPrefs.GetString(GameSettings.PlayerPrefsKey) : null;
            _lang = Loc.Language;
        }

        [TearDown]
        public void TearDown()
        {
            if (_hadReal) PlayerPrefs.SetString(GameSettings.PlayerPrefsKey, _savedReal);
            else PlayerPrefs.DeleteKey(GameSettings.PlayerPrefsKey);
            PlayerPrefs.Save();
            GameSettings.Reload(applyToEngine: false, notify: false);
            Loc.SetLanguage(_lang, persist: false);
            ColorblindPalette.SetMode(ColorblindMode.Off);
            SoundCaptionBus.CaptionsEnabled = false;
            SoundCaptionBus.DirectionEnabled = false;
            SoundCaptionBus.Reset();
        }

        private static HudView BindHud(out GameObject go, out VisualElement root)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxml);
            Assert.IsNotNull(uxml, "thiếu BattleHud.uxml");
            root = new VisualElement { name = "test-doc-root" };
            uxml.CloneTree(root);
            go = new GameObject("TestHudAccess");
            var view = go.AddComponent<HudView>();
            view.BindRoot(root, new HudModel());
            Assert.IsTrue(view.IsBound);
            return view;
        }

        // ---------------------------------------------------------------- minimap + hitmarker

        [Test]
        public void Minimap_UsesDifferentShapesForFriendEnemyAndNeutral()
        {
            Assert.AreEqual(MinimapGlyph.Circle, MinimapElement.GlyphFor(TeamSide.Blue, TeamSide.Blue), "phe mình tròn");
            Assert.AreEqual(MinimapGlyph.Triangle, MinimapElement.GlyphFor(TeamSide.Red, TeamSide.Blue), "địch tam giác");
            Assert.AreEqual(MinimapGlyph.Square, MinimapElement.GlyphFor(TeamSide.None, TeamSide.Blue), "trung lập vuông");

            // Ở phe Đỏ thì ngược lại: hình theo phe MÌNH, không theo tên màu.
            Assert.AreEqual(MinimapGlyph.Circle, MinimapElement.GlyphFor(TeamSide.Red, TeamSide.Red));
            Assert.AreEqual(MinimapGlyph.Triangle, MinimapElement.GlyphFor(TeamSide.Blue, TeamSide.Red));
            Assert.AreNotEqual(MinimapElement.GlyphFor(TeamSide.Blue, TeamSide.Blue), MinimapElement.GlyphFor(TeamSide.Red, TeamSide.Blue));
        }

        [Test]
        public void Hitmarker_KillIsAThickRingedX_DifferentFromAnOrdinaryHit()
        {
            HitmarkerGlyph hit = HitmarkerElement.GlyphFor(HitmarkerKind.Normal, false);
            HitmarkerGlyph head = HitmarkerElement.GlyphFor(HitmarkerKind.Headshot, false);
            HitmarkerGlyph kill = HitmarkerElement.GlyphFor(HitmarkerKind.Kill, false);
            HitmarkerGlyph armor = HitmarkerElement.GlyphFor(HitmarkerKind.Normal, true);

            Assert.IsFalse(hit.Ring);
            Assert.IsTrue(kill.Ring, "hạ gục có vòng");
            Assert.Greater(kill.LineWidth, hit.LineWidth * 1.8f, "X hạ gục dày hơn hẳn");
            Assert.Greater(kill.OuterRadius, hit.OuterRadius);
            Assert.IsTrue(head.TopPip, "headshot có chấm trên đỉnh");
            Assert.IsFalse(hit.TopPip);
            Assert.IsTrue(armor.CenterBox, "trúng giáp có ô vuông giữa");
            Assert.IsFalse(hit.CenterBox);
        }

        [Test]
        public void Hitmarker_ColorsComeFromThePalette()
        {
            foreach (ColorblindMode mode in new[] { ColorblindMode.Off, ColorblindMode.Deuteranopia, ColorblindMode.Protanopia, ColorblindMode.Tritanopia })
            {
                PaletteColors p = ColorblindPalette.For(mode);
                Assert.AreEqual(p.Hit, HitmarkerElement.ColorFor(HitmarkerKind.Normal, false, in p), mode.ToString());
                Assert.AreEqual(p.Warn, HitmarkerElement.ColorFor(HitmarkerKind.Headshot, false, in p), mode.ToString());
                Assert.AreEqual(p.Kill, HitmarkerElement.ColorFor(HitmarkerKind.Kill, false, in p), mode.ToString());
            }

            PaletteColors off = ColorblindPalette.For(ColorblindMode.Off);
            Assert.AreNotEqual(off.Kill, ColorblindPalette.For(ColorblindMode.Protanopia).Kill, "protanopia đổi màu hạ gục");
        }

        // ---------------------------------------------------------------- HudView

        [Test]
        public void HudView_AttachesAndDetachesTheColorblindStylesheet_WhenTheModeChanges()
        {
            HudView view = BindHud(out GameObject go, out VisualElement root);
            try
            {
                VisualElement hudRoot = root.Q<VisualElement>("hud-root");
                Assert.IsNotNull(hudRoot);
                Assert.AreEqual(0, CountColorblindSheets(hudRoot), "chưa bật thì không có stylesheet mù màu");

                ColorblindPalette.SetMode(ColorblindMode.Tritanopia);
                view.Refresh();
                Assert.IsTrue(hudRoot.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Tritanopia)));
                Assert.IsTrue(hudRoot.ClassListContains("tt-cb-tritanopia"));

                ColorblindPalette.SetMode(ColorblindMode.Protanopia);
                view.Refresh();
                Assert.IsFalse(hudRoot.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Tritanopia)));
                Assert.IsTrue(hudRoot.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Protanopia)));

                ColorblindPalette.SetMode(ColorblindMode.Off);
                view.Refresh();
                Assert.IsFalse(hudRoot.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Protanopia)));
                Assert.AreEqual(ColorblindMode.Off, ColorblindStyles.Current(hudRoot));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static int CountColorblindSheets(VisualElement e)
        {
            int n = 0;
            for (int m = 1; m <= 3; m++) if (e.styleSheets.Contains(ColorblindStyles.SheetFor((ColorblindMode)m))) n++;
            return n;
        }

        [Test]
        public void HudView_ShowsCaptionRowsWithMergedCountAndDirection_ThenHidesThemWhenExpired()
        {
            HudView view = BindHud(out GameObject go, out _);
            try
            {
                double t = 100.0;
                SoundCaptionBus.Clock = () => t;
                SoundCaptionBus.CaptionsEnabled = true;
                SoundCaptionBus.SetListener(Vector3.zero, 0f);
                Loc.SetLanguage(Loc.En, persist: false);

                SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(30f, 0f, 0f)); // bên phải, 30 m
                view.Refresh();
                Assert.AreEqual(1, view.AccessVisibleRows);
                StringAssert.Contains("30 m", view.AccessRowText(0));
                StringAssert.DoesNotContain("×", view.AccessRowText(0));
                Assert.AreEqual(2, view.AccessRowSector(0), "mũi tên chỉ sang phải");
                Assert.AreEqual(DisplayStyle.Flex, view.AccessCaptionsRoot.style.display.value);

                t += 0.5;
                SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(30f, 0f, 0f));
                view.Refresh();
                StringAssert.Contains("×2", view.AccessRowText(0));

                SoundCaptionBus.SetListener(Vector3.zero, 90f); // quay sang +X: nguồn ở +X thành phía trước
                view.Refresh();
                Assert.AreEqual(0, view.AccessRowSector(0));

                t += 3.0;
                view.Refresh();
                Assert.AreEqual(0, view.AccessVisibleRows, "hết 2,5 s thì hết dòng");
                Assert.AreEqual(DisplayStyle.None, view.AccessCaptionsRoot.style.display.value);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HudView_DirectionRingLightsTheSectorOfTheSound_WithoutCaptions()
        {
            HudView view = BindHud(out GameObject go, out _);
            try
            {
                double t = 5.0;
                SoundCaptionBus.Clock = () => t;
                SoundCaptionBus.DirectionEnabled = true; // chỉ bật chỉ báo hướng, không bật phụ đề
                SoundCaptionBus.SetListener(Vector3.zero, 0f);
                SoundCaptionBus.Report(SoundCaptionKind.GunshotNear, new Vector3(0f, 0f, -20f)); // sau lưng
                view.Refresh();
                Assert.Greater(view.AccessDirection.SectorValue(4), 0.5f);
                Assert.AreEqual(0f, view.AccessDirection.SectorValue(0), 1e-6f);
                Assert.AreEqual(0, view.AccessVisibleRows, "phụ đề tắt thì không có dòng");

                t += SoundDirectionIndicator.PingLife + 0.1;
                view.Refresh();
                Assert.AreEqual(0f, view.AccessDirection.SectorValue(4), 1e-6f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HudView_WithBothFeaturesOff_ShowsNothing()
        {
            HudView view = BindHud(out GameObject go, out _);
            try
            {
                SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(0f, 0f, 10f));
                view.Refresh();
                Assert.AreEqual(0, view.AccessVisibleRows);
                Assert.AreEqual(0, SoundCaptionBus.Captions.Lines.Count);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // ---------------------------------------------------------------- bộ áp trợ năng

        [Test]
        public void Applier_SetsTheRightClassAndSheetPerMode_AndRemovesThemWhenOff()
        {
            var root = new VisualElement();
            GameSettingsData d = GameSettingsData.CreateDefault();

            d.colorblindMode = true;
            d.colorblindKind = ColorblindKind.Tritanopia;
            HudAccessibilityApplier.ApplyToRoot(root, in d, null, scaleFonts: false);
            Assert.IsTrue(root.ClassListContains(HudAccessibilityApplier.ColorblindTritanClass));
            Assert.IsFalse(root.ClassListContains(HudAccessibilityApplier.ColorblindClass), "tritan không dùng bảng cam/xanh của kiểu đỏ–lục");
            Assert.IsTrue(root.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Tritanopia)));

            d.colorblindKind = ColorblindKind.Protanopia;
            HudAccessibilityApplier.ApplyToRoot(root, in d, null, scaleFonts: false);
            Assert.IsTrue(root.ClassListContains(HudAccessibilityApplier.ColorblindClass));
            Assert.IsFalse(root.ClassListContains(HudAccessibilityApplier.ColorblindTritanClass));
            Assert.IsTrue(root.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Protanopia)));
            Assert.IsFalse(root.styleSheets.Contains(ColorblindStyles.SheetFor(ColorblindMode.Tritanopia)));

            d.colorblindMode = false;
            HudAccessibilityApplier.ApplyToRoot(root, in d, null, scaleFonts: false);
            Assert.IsFalse(root.ClassListContains(HudAccessibilityApplier.ColorblindClass));
            Assert.IsFalse(root.ClassListContains(HudAccessibilityApplier.ColorblindTritanClass));
            Assert.AreEqual(0, root.styleSheets.count);
        }

        // ---------------------------------------------------------------- tab Trợ năng

        private static void Click(Button b)
        {
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = b;
                b.SendEvent(e);
            }
        }

        [Test]
        public void SettingsTab_HasTheNewControls_AndTheyWriteGameSettings()
        {
            var settingsUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SettingsUxml);
            var basePs = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            PanelSettings ps = Object.Instantiate(basePs);
            var go = new GameObject("TestSettingsAccess");
            var input = new TenTidesInput();
            try
            {
                GameSettings.ResetToDefaults(save: false, applyToEngine: false);
                // Ở Edit mode OnEnable của bộ điều khiển không chạy nên GameSettings.Changed không tới nó: nối cầu nối tay, và Open() để đồng bộ lại giao diện.
                AccessSettingsBridge.Install();
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = ps;
                doc.visualTreeAsset = settingsUxml;
                VisualElement root = doc.rootVisualElement;
                var ctrl = go.AddComponent<SettingsMenuController>();
                ctrl.BindRoot(root, input);
                ctrl.Open();
                ctrl.SelectTab(SettingsTab.Accessibility);

                Toggle captions = root.Q<Toggle>("acc-captions");
                Toggle direction = root.Q<Toggle>("acc-sound-direction");
                Button deut = root.Q<Button>("acc-cb-deut");
                Button prot = root.Q<Button>("acc-cb-prot");
                Button trit = root.Q<Button>("acc-cb-trit");
                Assert.IsNotNull(captions);
                Assert.IsNotNull(direction);
                Assert.IsNotNull(deut);
                Assert.IsNotNull(prot);
                Assert.IsNotNull(trit);
                Assert.IsFalse(captions.value, "mặc định tắt");
                Assert.IsFalse(direction.value, "mặc định tắt");

                captions.value = true;
                direction.value = true;
                Assert.IsTrue(GameSettings.Current.captionsEnabled);
                Assert.IsTrue(GameSettings.Current.soundDirectionEnabled);
                Assert.IsTrue(SoundCaptionBus.CaptionsEnabled, "đã chuyển sang cổng phụ đề");
                Assert.IsTrue(SoundCaptionBus.DirectionEnabled);

                Click(trit);
                ctrl.Open();
                Assert.IsTrue(GameSettings.Current.colorblindMode, "chọn kiểu thì bật luôn");
                Assert.AreEqual(ColorblindKind.Tritanopia, GameSettings.Current.colorblindKind);
                Assert.AreEqual(ColorblindMode.Tritanopia, ColorblindPalette.Mode);
                Assert.IsTrue(trit.ClassListContains("on"));
                Assert.IsFalse(deut.ClassListContains("on"));
                Assert.IsTrue(root.Q<Toggle>("acc-colorblind").value);

                Click(prot);
                ctrl.Open();
                Assert.AreEqual(ColorblindMode.Protanopia, ColorblindPalette.Mode);
                Assert.IsTrue(prot.ClassListContains("on"));
                Assert.IsFalse(trit.ClassListContains("on"));

                root.Q<Toggle>("acc-colorblind").value = false;
                ctrl.Open();
                Assert.AreEqual(ColorblindMode.Off, ColorblindPalette.Mode, "tắt công tắc về bảng gốc");
                Assert.AreEqual(ColorblindKind.Protanopia, GameSettings.Current.colorblindKind, "nhớ kiểu đã chọn");
                Assert.IsFalse(prot.ClassListContains("on"));

                ctrl.ResetAllDefaults();
                Assert.IsFalse(GameSettings.Current.captionsEnabled);
                Assert.IsFalse(GameSettings.Current.soundDirectionEnabled);
                Assert.IsFalse(GameSettings.Current.colorblindMode);
                Assert.AreEqual(GameSettings.DefaultColorblindKind, GameSettings.Current.colorblindKind);
                ctrl.Close();
            }
            finally
            {
                AccessSettingsBridge.Uninstall();
                input.UI.Disable();
                Object.DestroyImmediate(input.asset);
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(ps);
            }
        }

        // ---------------------------------------------------------------- nguồn sự kiện

        [Test]
        public void WeaponCaptions_MapBoomKindsAndShots()
        {
            Assert.IsTrue(WeaponController.TryCaptionForBoom(BoomMessage.KindValues.Frag, out SoundCaptionKind k));
            Assert.AreEqual(SoundCaptionKind.Explosion, k);
            Assert.IsTrue(WeaponController.TryCaptionForBoom(BoomMessage.KindValues.Mine, out k));
            Assert.AreEqual(SoundCaptionKind.Explosion, k);
            Assert.IsTrue(WeaponController.TryCaptionForBoom(BoomMessage.KindValues.Shell, out k));
            Assert.AreEqual(SoundCaptionKind.Explosion, k);
            Assert.IsTrue(WeaponController.TryCaptionForBoom(BoomMessage.KindValues.Flash, out k));
            Assert.AreEqual(SoundCaptionKind.Flashbang, k);
            Assert.IsFalse(WeaponController.TryCaptionForBoom(BoomMessage.KindValues.Smoke, out _), "lựu đạn khói không nổ");
            Assert.IsFalse(WeaponController.TryCaptionForBoom(null, out _));

            Assert.AreEqual(SoundCaptionKind.GunshotSuppressed, WeaponController.CaptionForShot(true));
            Assert.AreEqual(SoundCaptionKind.Gunshot, WeaponController.CaptionForShot(false));
        }

        [Test]
        public void PendingCsv_IsWellFormed_AndCoversEverySettingAndCaptionKey()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization", "pending", "u4-access.csv"));
            string mainPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization", "strings.csv"));
            Assert.IsTrue(File.Exists(path) || File.Exists(mainPath), "u4-access.csv còn ở pending hoặc đã nhập vào strings.csv");

            string text = (File.Exists(path) ? File.ReadAllText(path) : string.Empty) + "\n" + File.ReadAllText(mainPath);
            string[] needed =
            {
                "settings.access.colorblind", "settings.access.colorblindKind", "settings.access.captions", "settings.access.direction", "settings.section.sound",
                "hud.access.gunNear", "hud.access.gunFar", "hud.access.gunSuppressed", "hud.access.explosion", "hud.access.flashbang",
                "hud.access.mortar", "hud.access.whiz", "hud.access.vehicle", "hud.access.footsteps"
            };
            foreach (string key in needed) StringAssert.Contains("\n" + key + ",", "\n" + text, key);

            foreach (SoundCaptionKind kind in System.Enum.GetValues(typeof(SoundCaptionKind)).Cast<SoundCaptionKind>())
            {
                string key = SoundCaptionText.KeyOf(kind);
                StringAssert.Contains("\n" + key + ",", "\n" + text, "khoá chưa có trong pending/strings: " + key);
                Assert.IsNotEmpty(SoundCaptionText.Fallback(kind, Loc.Vi));
                Assert.IsNotEmpty(SoundCaptionText.Fallback(kind, Loc.En));
            }
        }
    }
}
