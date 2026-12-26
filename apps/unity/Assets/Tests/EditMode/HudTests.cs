using System;
using NUnit.Framework;
using TenTides.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode
{
    public class HudTests
    {
        private const string HudUxmlPath = "Assets/UI/Hud/BattleHud.uxml";
        private const string HudPanelSettingsPath = "Assets/UI/Hud/BattleHudPanelSettings.asset";

        private GameObject _hudObject;
        private PanelSettings _tempPanelSettings;
        private UIDocument _document;
        private HudView _view;
        private HudModel _model;

        [SetUp]
        public void SetUp()
        {
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
            Assert.IsNotNull(uxml, $"Missing {HudUxmlPath}");

            _tempPanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _tempPanelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _tempPanelSettings.referenceResolution = new Vector2Int(1920, 1080);

            _hudObject = new GameObject("HudTests_Root");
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
            if (_hudObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_hudObject);
                _hudObject = null;
            }

            if (_tempPanelSettings != null)
            {
                UnityEngine.Object.DestroyImmediate(_tempPanelSettings);
                _tempPanelSettings = null;
            }
        }

        [Test]
        public void FormatTimeMmSs_MatchesWebFormatting()
        {
            Assert.AreEqual("0:00", HudModel.FormatTimeMmSs(0f));
            Assert.AreEqual("0:00", HudModel.FormatTimeMmSs(-12f));
            Assert.AreEqual("0:00", HudModel.FormatTimeMmSs(float.NaN));
            Assert.AreEqual("0:09", HudModel.FormatTimeMmSs(9f));
            Assert.AreEqual("0:59", HudModel.FormatTimeMmSs(59.9f));
            Assert.AreEqual("1:00", HudModel.FormatTimeMmSs(60f));
            Assert.AreEqual("1:15", HudModel.FormatTimeMmSs(75f));
            Assert.AreEqual("10:00", HudModel.FormatTimeMmSs(600f));
            Assert.AreEqual("12:25", HudModel.FormatTimeMmSs(745f));
            Assert.AreEqual("61:01", HudModel.FormatTimeMmSs(3661f));
        }

        [Test]
        public void HudModelChanges_UpdateVitalsAmmoAndGearLabels()
        {
            VisualElement root = _document.rootVisualElement;
            Label hpLabel = root.Q<Label>("hp-label");
            VisualElement hpFill = root.Q<VisualElement>("hp-bar-fill");
            VisualElement lowHpVignette = root.Q<VisualElement>("lowhp-vignette");
            Label armorLabel = root.Q<Label>("armor-label");
            Label helmetLabel = root.Q<Label>("helmet-label");
            Label ammoMag = root.Q<Label>("ammo-mag");
            Label ammoReserve = root.Q<Label>("ammo-reserve");
            Label ammoMeta = root.Q<Label>("ammo-meta");
            Label moneyVal = root.Q<Label>("money-value");

            _model.Hp = 78.2f;
            _model.ArmorLevel = 2;
            _model.ArmorRatio = 0.65f;
            _model.HelmetLevel = 3;
            _model.HelmetRatio = 0.9f;
            _model.WeaponName = "AKM";
            _model.FireMode = FireMode.Auto;
            _model.AmmoTypeName = "7.62mm";
            _model.MagAmmo = 18;
            _model.ReserveAmmo = 90;
            _model.Money = 1500;
            _view.Refresh();

            Assert.AreEqual("79", hpLabel.text);
            Assert.IsFalse(hpFill.ClassListContains("low"));
            Assert.AreEqual(DisplayStyle.None, lowHpVignette.style.display.value);
            Assert.AreEqual("GIÁP Lv.2", armorLabel.text);
            Assert.AreEqual("MŨ Lv.3", helmetLabel.text);
            Assert.AreEqual("18", ammoMag.text);
            Assert.AreEqual("/ 90", ammoReserve.text);
            Assert.AreEqual("AKM · LIÊN THANH · 7.62mm", ammoMeta.text);
            Assert.IsFalse(ammoMag.ClassListContains("empty"));
            Assert.AreEqual($"{1500:N0}$", moneyVal.text);

            // Drop HP below 30 and empty mag
            _model.Hp = 22f;
            _model.MagAmmo = 0;
            _model.FireMode = FireMode.Semi;
            _view.Refresh();

            Assert.AreEqual("22", hpLabel.text);
            Assert.IsTrue(hpFill.ClassListContains("low"));
            Assert.AreEqual(DisplayStyle.Flex, lowHpVignette.style.display.value);
            Assert.AreEqual("0", ammoMag.text);
            Assert.IsTrue(ammoMag.ClassListContains("empty"));
            Assert.AreEqual("AKM · BÁN TỰ ĐỘNG · 7.62mm", ammoMeta.text);
        }

        [Test]
        public void HudModelChanges_UpdateWarScoresFlagsTimerAndBattleTop()
        {
            VisualElement root = _document.rootVisualElement;
            Label blueVal = root.Q<Label>("tickets-blue-val");
            Label redVal = root.Q<Label>("tickets-red-val");
            Label warClock = root.Q<Label>("match-clock-war");
            VisualElement warFlags = root.Q<VisualElement>("war-flags");

            _model.IsWarMode = true;
            _model.MySide = TeamSide.Blue;
            _model.TicketsBlue = 215;
            _model.TicketsRed = 180;
            _model.TimeLeftSeconds = 125f;
            _model.Flags.Clear();
            _model.Flags.Add(new FlagState { Id = "A", Name = "Cảng", Owner = TeamSide.Blue, Progress = 1f });
            _model.Flags.Add(new FlagState { Id = "B", Name = "Đồi", Owner = TeamSide.Red, Progress = -1f });
            _view.Refresh();

            Assert.AreEqual("215", blueVal.text);
            Assert.AreEqual("180", redVal.text);
            Assert.AreEqual("2:05", warClock.text);
            Assert.AreEqual(DisplayStyle.Flex, warFlags[0].style.display.value);
            Assert.IsTrue(warFlags[0].ClassListContains("blue"));
            Assert.IsTrue(warFlags[0].ClassListContains("ours"));
            Assert.IsTrue(warFlags[1].ClassListContains("red"));
            Assert.IsFalse(warFlags[1].ClassListContains("ours"));

            // Switch to Battle Royale mode
            Label aliveLabel = root.Q<Label>("alive-count");
            Label killsLabel = root.Q<Label>("kills-count");
            Label battleClock = root.Q<Label>("match-clock-battle");
            Label zoneLabel = root.Q<Label>("zone-label");

            _model.IsWarMode = false;
            _model.AliveCount = 37;
            _model.Kills = 4;
            _model.ZoneShrinking = true;
            _model.ZoneTimeLeftSeconds = 19f;
            _model.TimeLeftSeconds = 59f;
            _view.Refresh();

            Assert.AreEqual("37 còn sống", aliveLabel.text);
            Assert.AreEqual("4 hạ gục", killsLabel.text);
            Assert.AreEqual("0:59", battleClock.text);
            Assert.AreEqual("Vùng an toàn đang thu hẹp · 19s", zoneLabel.text);
        }

        [Test]
        public void NavalMode_HidesBothTopBars_SoShipCardsDoNotOverlap()
        {
            VisualElement root = _document.rootVisualElement;
            _model.IsWarMode = false;
            _model.IsNavalMode = true;
            _view.Refresh();
            Assert.AreEqual(DisplayStyle.None, root.Q<VisualElement>("war-top").style.display.value);
            Assert.AreEqual(DisplayStyle.None, root.Q<VisualElement>("battle-top").style.display.value);

            _model.IsNavalMode = false;
            _view.Refresh();
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("battle-top").style.display.value);
        }

        [Test]
        public void CrosshairSpread_AndCompassYaw_UpdateLayoutAndReadout()
        {
            VisualElement root = _document.rootVisualElement;
            VisualElement crossTop = root.Q<VisualElement>("cross-top");
            VisualElement crossBottom = root.Q<VisualElement>("cross-bottom");
            VisualElement crossLeft = root.Q<VisualElement>("cross-left");
            VisualElement crossRight = root.Q<VisualElement>("cross-right");
            Label compassReadout = root.Q<Label>("compass-readout");

            _model.FovDeg = 70f;
            _model.SpreadRad = 0.005f;
            _model.CompassYawRad = 0f;
            _view.Refresh();

            float smallTop = crossTop.style.top.value.value;
            float smallBottom = crossBottom.style.top.value.value;
            Assert.AreEqual("0°", compassReadout.text);

            _model.SpreadRad = 0.045f;
            _model.CompassYawRad = -Mathf.PI * 0.5f; // East = 90°
            _view.Refresh();

            float wideTop = crossTop.style.top.value.value;
            float wideBottom = crossBottom.style.top.value.value;
            float wideLeft = crossLeft.style.left.value.value;
            float wideRight = crossRight.style.left.value.value;

            Assert.Less(wideTop, smallTop, "Larger spread should push top tick up.");
            Assert.Greater(wideBottom, smallBottom, "Larger spread should push bottom tick down.");
            Assert.Less(wideLeft, 80f - 10f);
            Assert.Greater(wideRight, 80f);
            Assert.AreEqual("90°", compassReadout.text);
        }

        [Test]
        public void Killfeed_CapsAtMaxN_AndReusesPooledElements()
        {
            _model.MaxKillfeed = 4;

            for (int i = 1; i <= 4; i++)
            {
                _model.PushKill(new KillfeedEntry
                {
                    KillerName = $"Player{i}",
                    WeaponLabel = "M416",
                    VictimName = $"Enemy{i}",
                    IsHeadshot = i % 2 == 0,
                    IsLocalInvolved = i == 4
                });
            }

            _view.Refresh();

            Assert.AreEqual(4, _model.Killfeed.Count);
            int initialPoolCount = _view.KillfeedPoolCount;
            Assert.GreaterOrEqual(initialPoolCount, 4);

            VisualElement[] pooledRefs = new VisualElement[initialPoolCount];
            for (int i = 0; i < initialPoolCount; i++)
            {
                pooledRefs[i] = _view.GetKillfeedRowElement(i);
                Assert.IsNotNull(pooledRefs[i]);
            }

            // Push 5 more kills (total 9 pushed -> only #6..#9 should remain)
            for (int i = 5; i <= 9; i++)
            {
                _model.PushKill(new KillfeedEntry
                {
                    KillerName = $"Player{i}",
                    WeaponLabel = "Kar98k",
                    VictimName = $"Enemy{i}",
                    IsHeadshot = i == 9,
                    IsLocalInvolved = i == 7
                });
            }

            _view.Refresh();

            Assert.AreEqual(4, _model.Killfeed.Count);
            Assert.AreEqual(initialPoolCount, _view.KillfeedPoolCount, "Killfeed pool should not allocate extra rows.");

            for (int i = 0; i < initialPoolCount; i++)
            {
                Assert.IsTrue(
                    ReferenceEquals(pooledRefs[i], _view.GetKillfeedRowElement(i)),
                    $"Pooled row {i} must reuse the exact same VisualElement instance.");
            }

            // Row 0 -> Kill #6, Row 1 -> Kill #7 (me), Row 3 -> Kill #9 (headshot)
            VisualElement row0 = _view.GetKillfeedRowElement(0);
            VisualElement row1 = _view.GetKillfeedRowElement(1);
            VisualElement row3 = _view.GetKillfeedRowElement(3);

            Assert.AreEqual("Player6", row0.Q<Label>(className: "b-feed-killer").text);
            Assert.AreEqual("Enemy6", row0.Q<Label>(className: "b-feed-victim").text);
            Assert.IsFalse(row0.ClassListContains("me"));

            Assert.IsTrue(row1.ClassListContains("me"));
            Assert.AreEqual("Kar98k · vào đầu", row3.Q<Label>(className: "b-feed-weapon").text);

            // Any extra pooled rows beyond N remain hidden
            for (int i = 4; i < initialPoolCount; i++)
            {
                Assert.AreEqual(DisplayStyle.None, _view.GetKillfeedRowElement(i).style.display.value);
            }
        }

        [Test]
        public void Alerts_ToastProgressOutsideZoneAndKillerBanner_UpdateCorrectly()
        {
            VisualElement root = _document.rootVisualElement;
            VisualElement toastBox = root.Q<VisualElement>("toast-box");
            Label toastLabel = root.Q<Label>("toast-label");
            VisualElement progressBox = root.Q<VisualElement>("action-progress");
            Label progressLabel = root.Q<Label>("action-progress-label");
            VisualElement outsideNotice = root.Q<VisualElement>("outside-notice");
            Label outsideText = root.Q<Label>("outside-text");
            VisualElement killerBanner = root.Q<VisualElement>("killer-banner");
            Label killerName = root.Q<Label>("killer-name");
            Label killerSub = root.Q<Label>("killer-sub");

            _model.ShowToast("Phe mình chiếm Đồn A", 1.8f);
            _model.ActionProgressText = "Đang thay đạn…";
            _model.OutsideZoneDistanceMeters = 45.2f;
            _view.Refresh();

            Assert.AreEqual(DisplayStyle.Flex, toastBox.style.display.value);
            Assert.AreEqual("Phe mình chiếm Đồn A", toastLabel.text);
            Assert.AreEqual(DisplayStyle.Flex, progressBox.style.display.value);
            Assert.AreEqual("Đang thay đạn…", progressLabel.text);
            Assert.AreEqual(DisplayStyle.Flex, outsideNotice.style.display.value);
            StringAssert.Contains("45 m", outsideText.text);

            // Expire timers and die with killer banner
            _model.TickTimers(2.0f);
            _model.IsAlive = false;
            _model.KillerBanner = new KillerBannerState
            {
                Active = true,
                KillerName = "SniperX",
                WeaponLabel = "AWM",
                IsHeadshot = true,
                RankName = "Thượng sĩ"
            };
            _view.Refresh();

            Assert.AreEqual(DisplayStyle.None, toastBox.style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, killerBanner.style.display.value);
            Assert.AreEqual("SniperX", killerName.text);
            Assert.AreEqual("AWM · phát vào đầu · Thượng sĩ", killerSub.text);
        }

        [Test]
        public void MinimapElement_RendersFlagLabelsFromModel_AndAssetPanelSettingsExists()
        {
            PanelSettings assetPs = AssetDatabase.LoadAssetAtPath<PanelSettings>(HudPanelSettingsPath);
            Assert.IsNotNull(assetPs, $"Missing {HudPanelSettingsPath}");

            VisualElement root = _document.rootVisualElement;
            MinimapElement minimap = root.Q<MinimapElement>("minimap-canvas");
            Assert.IsNotNull(minimap, "MinimapElement must be mounted inside minimap-frame.");

            _model.Flags.Clear();
            _model.Flags.Add(new FlagState { Id = "A", WorldX = 0f, WorldZ = 0f, Radius = 25f, Owner = TeamSide.Blue });
            _model.Flags.Add(new FlagState { Id = "B", WorldX = 50f, WorldZ = -30f, Radius = 25f, Owner = TeamSide.Red });
            _model.Teammates.Clear();
            _model.Teammates.Add(new MinimapMate { WorldX = 15f, WorldZ = 20f });
            _model.MarkMinimapDirty();
            _view.Refresh();

            Assert.AreEqual(HudModel.MaxFlags, minimap.childCount);
            Label flagA = minimap[0] as Label;
            Label flagB = minimap[1] as Label;
            Label flagUnused = minimap[2] as Label;

            Assert.IsNotNull(flagA);
            Assert.AreEqual(DisplayStyle.Flex, flagA.style.display.value);
            Assert.AreEqual("A", flagA.text);
            Assert.AreEqual(DisplayStyle.Flex, flagB.style.display.value);
            Assert.AreEqual("B", flagB.text);
            Assert.AreEqual(DisplayStyle.None, flagUnused.style.display.value);
        }
    }
}
