using NUnit.Framework;
using TenTides.Localization;
using TenTides.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode
{
    public class HudClockAndKillfeedTests
    {
        private const string HudUxmlPath = "Assets/UI/Hud/BattleHud.uxml";

        private GameObject _hudObject;
        private PanelSettings _tempPanelSettings;
        private UIDocument _document;
        private HudView _view;
        private HudModel _model;
        private string _previousLanguage;

        [SetUp]
        public void SetUp()
        {
            _previousLanguage = Loc.Language;

            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
            Assert.IsNotNull(uxml, $"Missing {HudUxmlPath}");

            _tempPanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _tempPanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _tempPanelSettings.referenceResolution = new Vector2Int(1920, 1080);

            _hudObject = new GameObject("HudClockAndKillfeedTests_Root");
            _document = _hudObject.AddComponent<UIDocument>();
            _document.panelSettings = _tempPanelSettings;
            _document.visualTreeAsset = uxml;

            _view = _hudObject.AddComponent<HudView>();
            SerializedObject so = new SerializedObject(_view);
            so.FindProperty("uiDocument").objectReferenceValue = _document;
            so.FindProperty("hudLayout").objectReferenceValue = uxml;
            so.FindProperty("panelSettings").objectReferenceValue = _tempPanelSettings;
            so.ApplyModifiedPropertiesWithoutUndo();

            _model = new HudModel();
            _view.Bind(_model);
            Assert.IsTrue(_view.IsBound, "HudView should bind cleanly to UIDocument root.");
        }

        [TearDown]
        public void TearDown()
        {
            Loc.UseTable(null);
            if (!string.IsNullOrEmpty(_previousLanguage))
            {
                Loc.SetLanguage(_previousLanguage, persist: false);
            }

            if (_hudObject != null)
            {
                Object.DestroyImmediate(_hudObject);
                _hudObject = null;
            }

            if (_tempPanelSettings != null)
            {
                Object.DestroyImmediate(_tempPanelSettings);
                _tempPanelSettings = null;
            }
        }

        [Test]
        public void WarMode_HidesMatchClock_WhileTimedModeShowsZeroAtTimeEnd()
        {
            VisualElement root = _document.rootVisualElement;
            Label warClock = root.Q<Label>("match-clock-war");
            Label battleClock = root.Q<Label>("match-clock-battle");
            Assert.IsNotNull(warClock);
            Assert.IsNotNull(battleClock);

            _model.IsWarMode = true;
            _model.IsNavalMode = false;
            _model.TimeLeftSeconds = 0f;
            _view.Refresh();

            Assert.IsFalse(_model.HasTimeLimit);
            Assert.AreEqual(DisplayStyle.None, warClock.style.display.value);
            Assert.AreEqual(DisplayStyle.None, warClock.parent.style.display.value);

            _model.IsWarMode = false;
            _model.TimeLeftSeconds = 0f;
            _view.Refresh();

            Assert.IsTrue(_model.HasTimeLimit);
            Assert.AreEqual(DisplayStyle.Flex, battleClock.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, battleClock.parent.style.display.value);
            Assert.AreEqual("0:00", battleClock.text);
        }

        [Test]
        public void ModeHasTimeLimit_ReturnsFalseOnlyForUnlimitedWarMode()
        {
            Assert.IsFalse(HudModel.ModeHasTimeLimit("war"));

            Assert.IsTrue(HudModel.ModeHasTimeLimit("solo"));
            Assert.IsTrue(HudModel.ModeHasTimeLimit("squad"));
            Assert.IsTrue(HudModel.ModeHasTimeLimit("naval"));
        }

        [Test]
        public void Killfeed_UsesVietnameseWordsForHeadshotAndTeamkill()
        {
            Loc.SetLanguage(Loc.Vi, persist: false);
            PushKillfeedSamples();

            string w0 = _view.GetKillfeedRowElement(0).Q<Label>(className: "b-feed-weapon").text;
            string w1 = _view.GetKillfeedRowElement(1).Q<Label>(className: "b-feed-weapon").text;
            string w2 = _view.GetKillfeedRowElement(2).Q<Label>(className: "b-feed-weapon").text;

            Assert.AreEqual("M416 · vào đầu", w0);
            Assert.AreEqual("M416 · nhầm đồng đội", w1);
            Assert.AreEqual("M416 · vào đầu · nhầm đồng đội", w2);
            StringAssert.DoesNotContain("[HS]", w0);
            StringAssert.DoesNotContain("[TK]", w1);
        }

        [Test]
        public void Killfeed_UsesEnglishWordsForHeadshotAndTeamkill()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            PushKillfeedSamples();

            string w0 = _view.GetKillfeedRowElement(0).Q<Label>(className: "b-feed-weapon").text;
            string w1 = _view.GetKillfeedRowElement(1).Q<Label>(className: "b-feed-weapon").text;
            string w2 = _view.GetKillfeedRowElement(2).Q<Label>(className: "b-feed-weapon").text;

            Assert.AreEqual("M416 · headshot", w0);
            Assert.AreEqual("M416 · team kill", w1);
            Assert.AreEqual("M416 · headshot · team kill", w2);
            StringAssert.DoesNotContain("[HS]", w0);
            StringAssert.DoesNotContain("[TK]", w1);
        }

        private void PushKillfeedSamples()
        {
            _model.PushKill(new KillfeedEntry
            {
                KillerName = "An",
                WeaponLabel = "M416",
                VictimName = "Bình",
                IsHeadshot = true,
            });
            _model.PushKill(new KillfeedEntry
            {
                KillerName = "Chi",
                WeaponLabel = "M416",
                VictimName = "Dũng",
                IsTeamkill = true,
            });
            _model.PushKill(new KillfeedEntry
            {
                KillerName = "Hà",
                WeaponLabel = "M416",
                VictimName = "Khánh",
                IsHeadshot = true,
                IsTeamkill = true,
            });
            _view.Refresh();
        }
    }
}
