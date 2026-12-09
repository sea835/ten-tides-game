using NUnit.Framework;
using TenTides.Input;
using TenTides.Localization;
using TenTides.Settings;
using TenTides.UI.Settings;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TenTides.Tests.EditMode.Localization
{
    /// <summary>Tab Chung của màn Cài đặt: chọn vi/en, đổi ngay, lưu PlayerPrefs.</summary>
    public class SettingsLanguageTests
    {
        private string _lang;
        private string _prefs;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            _prefs = PlayerPrefs.GetString(Loc.PrefsKey, "");
            Loc.UseTable(null);
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(_lang, persist: false);
            if (_prefs == "") PlayerPrefs.DeleteKey(Loc.PrefsKey);
            else PlayerPrefs.SetString(Loc.PrefsKey, _prefs);
        }

        private static void Click(Button b)
        {
            using (var e = NavigationSubmitEvent.GetPooled())
            {
                e.target = b;
                b.SendEvent(e);
            }
        }

        [Test]
        public void GeneralTab_ChipsSwitchLanguageImmediately_AndSaveToPlayerPrefs()
        {
            var settingsUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Settings/SettingsMenu.uxml");
            var basePs = AssetDatabase.LoadAssetAtPath<PanelSettings>("Assets/UI/Hud/BattleHudPanelSettings.asset");
            PanelSettings ps = Object.Instantiate(basePs);
            var go = new GameObject("TestSettingsLanguage");
            var input = new TenTidesInput();
            try
            {
                Loc.SetLanguage("vi", persist: false);
                var doc = go.AddComponent<UIDocument>();
                doc.panelSettings = ps;
                doc.visualTreeAsset = settingsUxml;
                VisualElement root = doc.rootVisualElement;
                var ctrl = go.AddComponent<SettingsMenuController>();
                ctrl.BindRoot(root, input);

                Assert.IsNotNull(root.Q<Button>("tab-general"), "thiếu tab Chung");
                VisualElement page = root.Q<VisualElement>("page-general");
                Assert.IsNotNull(page, "thiếu trang Chung");
                ctrl.SelectTab(SettingsTab.General);
                Assert.IsTrue(page.ClassListContains("on"));
                Assert.IsFalse(root.Q<VisualElement>("page-controls").ClassListContains("on"));

                Button vi = root.Q<Button>("gen-lang-vi");
                Button en = root.Q<Button>("gen-lang-en");
                Assert.IsTrue(vi.ClassListContains("on"));
                Assert.IsFalse(en.ClassListContains("on"));

                Click(en);
                Assert.AreEqual("en", Loc.Language);
                Assert.AreEqual("en", PlayerPrefs.GetString(Loc.PrefsKey));
                Assert.IsTrue(en.ClassListContains("on"));
                Assert.IsFalse(vi.ClassListContains("on"));

                UiTranslator.TranslateTree(root);
                Assert.AreEqual("General", root.Q<Button>("tab-general").text);
                Assert.AreEqual("Controls", root.Q<Button>("tab-controls").text);
                Assert.AreEqual("English", en.text, "tên ngôn ngữ giữ nguyên");
                Assert.AreEqual("Tiếng Việt", vi.text);

                Click(vi);
                UiTranslator.TranslateTree(root);
                Assert.AreEqual("vi", Loc.Language);
                Assert.AreEqual("Chung", root.Q<Button>("tab-general").text);
                Assert.AreEqual("Điều khiển", root.Q<Button>("tab-controls").text);

                Assert.AreEqual(6, System.Enum.GetValues(typeof(SettingsTab)).Length);
            }
            finally
            {
                input.UI.Disable();
                Object.DestroyImmediate(input.asset);
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(ps);
            }
        }
    }
}
