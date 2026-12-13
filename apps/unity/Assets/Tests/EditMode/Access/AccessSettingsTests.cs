using NUnit.Framework;
using TenTides.Settings;
using TenTides.UI;
using TenTides.UI.Settings;
using UnityEngine;

namespace TenTides.Tests.EditMode.Access
{
    /// <summary>Cài đặt trợ năng mới (phụ đề, chỉ báo hướng, kiểu mù màu): mặc định, lưu / đọc lại, cầu nối sang TenTides.UI.</summary>
    public class AccessSettingsTests
    {
        private const string TestKey = "tentides.settings.u4_access_test";
        private string _savedReal;
        private bool _hadReal;

        [SetUp]
        public void SetUp()
        {
            _hadReal = PlayerPrefs.HasKey(GameSettings.PlayerPrefsKey);
            _savedReal = _hadReal ? PlayerPrefs.GetString(GameSettings.PlayerPrefsKey) : null;
        }

        [TearDown]
        public void TearDown()
        {
            PlayerPrefs.DeleteKey(TestKey);
            if (_hadReal) PlayerPrefs.SetString(GameSettings.PlayerPrefsKey, _savedReal);
            else PlayerPrefs.DeleteKey(GameSettings.PlayerPrefsKey);
            PlayerPrefs.Save();
            GameSettings.Reload(applyToEngine: false, notify: false);
            ColorblindPalette.SetMode(ColorblindMode.Off);
            SoundCaptionBus.CaptionsEnabled = false;
            SoundCaptionBus.DirectionEnabled = false;
            SoundCaptionBus.Reset();
        }

        [Test]
        public void Defaults_AreAllOff()
        {
            GameSettingsData d = GameSettingsData.CreateDefault();
            Assert.IsFalse(d.captionsEnabled);
            Assert.IsFalse(d.soundDirectionEnabled);
            Assert.IsFalse(d.colorblindMode);
            Assert.AreEqual(ColorblindKind.Deuteranopia, d.colorblindKind);
            Assert.AreEqual(ColorblindMode.Off, AccessSettingsBridge.ModeOf(in d));
        }

        [Test]
        public void SaveAndLoad_KeepsCaptionsDirectionAndColorblindKind()
        {
            GameSettingsData d = GameSettingsData.CreateDefault();
            d.captionsEnabled = true;
            d.soundDirectionEnabled = true;
            d.colorblindMode = true;
            d.colorblindKind = ColorblindKind.Tritanopia;

            GameSettings.SaveToPrefs(TestKey, d, writePrefs: true, applyToEngine: false);
            GameSettings.LoadFromPrefs(TestKey + ".none", applyToEngine: false, notify: false); // đổi trạng thái bộ nhớ trước khi đọc lại
            GameSettingsData back = GameSettings.LoadFromPrefs(TestKey, applyToEngine: false, notify: false);

            Assert.IsTrue(back.captionsEnabled);
            Assert.IsTrue(back.soundDirectionEnabled);
            Assert.IsTrue(back.colorblindMode);
            Assert.AreEqual(ColorblindKind.Tritanopia, back.colorblindKind);
            Assert.IsTrue(d.Equals(back));
            Assert.IsFalse(GameSettingsData.CreateDefault().Equals(back));
        }

        [Test]
        public void Load_OldJsonWithoutNewFields_FallsBackToOff_AndKeepsTheOldColorblindSwitch()
        {
            PlayerPrefs.SetString(TestKey, "{\"colorblindMode\":true,\"hudFontScale\":1.2}");
            GameSettingsData back = GameSettings.LoadFromPrefs(TestKey, applyToEngine: false, notify: false);
            Assert.IsTrue(back.colorblindMode, "công tắc cũ giữ nguyên");
            Assert.AreEqual(ColorblindKind.Deuteranopia, back.colorblindKind, "người dùng cũ ra bảng Deuteranopia (xanh da trời / cam)");
            Assert.IsFalse(back.captionsEnabled);
            Assert.IsFalse(back.soundDirectionEnabled);
            Assert.AreEqual(ColorblindMode.Deuteranopia, AccessSettingsBridge.ModeOf(in back));
        }

        [Test]
        public void Clamped_ReplacesAnInvalidColorblindKind()
        {
            GameSettingsData d = GameSettingsData.CreateDefault();
            d.colorblindKind = (ColorblindKind)42;
            Assert.AreEqual(GameSettings.DefaultColorblindKind, d.Clamped().colorblindKind);
        }

        [Test]
        public void Bridge_MapsSettingsToThePaletteAndTheCaptionBus()
        {
            GameSettingsData d = GameSettingsData.CreateDefault();
            d.colorblindMode = true;
            d.colorblindKind = ColorblindKind.Protanopia;
            d.captionsEnabled = true;
            d.soundDirectionEnabled = false;
            AccessSettingsBridge.Apply(in d);
            Assert.AreEqual(ColorblindMode.Protanopia, ColorblindPalette.Mode);
            Assert.IsTrue(SoundCaptionBus.CaptionsEnabled);
            Assert.IsFalse(SoundCaptionBus.DirectionEnabled);

            d.colorblindMode = false; // tắt công tắc: bảng gốc, dù kind còn là Protanopia
            d.captionsEnabled = false;
            d.soundDirectionEnabled = true;
            AccessSettingsBridge.Apply(in d);
            Assert.AreEqual(ColorblindMode.Off, ColorblindPalette.Mode);
            Assert.IsFalse(SoundCaptionBus.CaptionsEnabled);
            Assert.IsTrue(SoundCaptionBus.DirectionEnabled);

            foreach (ColorblindKind k in new[] { ColorblindKind.Deuteranopia, ColorblindKind.Protanopia, ColorblindKind.Tritanopia })
            {
                d.colorblindMode = true;
                d.colorblindKind = k;
                Assert.AreEqual((int)k + 1, (int)AccessSettingsBridge.ModeOf(in d), "thứ tự enum khớp ColorblindMode");
            }
        }

        [Test]
        public void Install_AppliesTheCurrentSettings_AndFollowsLaterChanges()
        {
            GameSettingsData d = GameSettingsData.CreateDefault();
            d.captionsEnabled = true;
            GameSettings.SaveToPrefs(TestKey, d, writePrefs: false, applyToEngine: false);
            AccessSettingsBridge.Install();
            try
            {
                Assert.IsTrue(SoundCaptionBus.CaptionsEnabled, "áp ngay lúc nối");

                d.colorblindMode = true;
                d.colorblindKind = ColorblindKind.Tritanopia;
                GameSettings.SaveToPrefs(TestKey, d, writePrefs: false, applyToEngine: false);
                Assert.AreEqual(ColorblindMode.Tritanopia, ColorblindPalette.Mode, "theo GameSettings.Changed");
            }
            finally
            {
                AccessSettingsBridge.Uninstall();
            }
        }
    }
}
