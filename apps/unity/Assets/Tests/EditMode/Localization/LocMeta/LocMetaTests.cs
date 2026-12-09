using System;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Core.Account;
using TenTides.Core.Gadgets;
using TenTides.Core.Meta;
using TenTides.Input;
using TenTides.Lobby;
using TenTides.Localization;
using TenTides.UI.Settings;
using TenTides.Voice;
using UnityEngine.InputSystem;

namespace TenTides.Tests.EditMode.LocMeta
{
    /// <summary>Mọi chuỗi ngoài trận (meta, sảnh, tài khoản, voice, cài đặt, phím) qua hàm view ở en không còn chữ Việt.</summary>
    public class LocMetaTests : LocMetaTestBase
    {
        [Test]
        public void Progression_RanksCardsEmblemsXpAndUnlocks_AreEnglish()
        {
            foreach (RankDef r in Ranks.List) AssertEnglish(MetaText.RankName(r), "quân hàm " + r.Rank);
            foreach (RankGroup g in Enum.GetValues(typeof(RankGroup))) AssertEnglish(MetaText.GroupName(g), "nhóm quân hàm " + g);
            foreach (XpKind k in Enum.GetValues(typeof(XpKind))) AssertEnglish(MetaText.XpLabel(k), "XP " + k);
            foreach (CallingCardDef c in CallingCards.List)
            {
                AssertEnglish(MetaText.CardName(c), "thẻ tên " + c.Id);
                AssertEnglish(MetaText.UnlockText(c.Unlock), "mở khoá thẻ " + c.Id);
            }

            foreach (EmblemDef e in Emblems.List)
            {
                AssertEnglish(MetaText.EmblemName(e), "huy hiệu " + e.Id);
                AssertEnglish(MetaText.UnlockText(e.Unlock), "mở khoá huy hiệu " + e.Id);
            }
            AssertNoMisses();
        }

        [Test]
        public void Skins_NamesAndRarities_AreEnglish()
        {
            foreach (SkinDef s in Skins.List) AssertEnglish(MetaText.SkinName(s.Id), "skin " + s.Id);
            foreach (SkinRarity r in SkinRarities.List) AssertEnglish(MetaText.RarityName(r), "độ hiếm " + r);
            AssertNoMisses();
        }

        [Test]
        public void LobbyRules_Titles_AreEnglish()
        {
            foreach (string m in LobbyRules.Modes) AssertEnglish(LobbyRules.ModeTitle(m), "chế độ " + m);
            foreach (string w in LobbyRules.Weathers) AssertEnglish(LobbyRules.WeatherName(w), "thời tiết " + w);
            foreach (string t in LobbyRules.Times) AssertEnglish(LobbyRules.TimeName(t), "giờ " + t);
            // Tên bản đồ là tên riêng (en giữ nguyên tên): chỉ cần có chữ, không đòi bỏ dấu.
            foreach (string id in LobbyRules.MapIds) Assert.IsNotEmpty(LobbyRules.MapName(id), "bản đồ " + id);
            AssertEnglish(LobbyRules.SideName("blue"), "phe xanh");
            AssertEnglish(LobbyRules.SideName("red"), "phe đỏ");
            foreach (string id in ClassCatalog.SoldierClassIds) AssertEnglish(LobbyRules.ClassName(id), "lớp " + id);
            AssertEnglish(LobbyRules.ErrorText("Room not found"), "lỗi không thấy phòng");
            AssertEnglish(LobbyRules.ErrorText("room is full"), "lỗi phòng đầy");
            AssertEnglish(LobbyRules.ErrorText("connection refused"), "lỗi kết nối");
            AssertEnglish(LobbyRules.ErrorText(""), "lỗi chung");
            AssertNoMisses();
        }

        [Test]
        public void AccountMessages_ByCodeAndValidatorAndServerText_AreEnglish()
        {
            foreach (AccountErrorCode c in Enum.GetValues(typeof(AccountErrorCode))) AssertEnglish(AccountMessages.ByCode(c), "mã lỗi " + c);

            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidateUsername(""))), "tên rỗng");
            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidateUsername(new string('a', 40)))), "tên dài");
            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidateUsername("a b!!!"))), "tên sai ký tự");
            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidatePassword("1"))), "mật khẩu ngắn");
            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidatePassword(new string('p', 500)))), "mật khẩu dài");
            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidateLogin("", "x"))), "đăng nhập thiếu tên");
            AssertEnglish(AccountMessages.Describe(new AccountValidationException(AccountValidator.ValidateLogin("abc", ""))), "đăng nhập thiếu mật khẩu");

            AssertEnglish(AccountMessages.Describe(new AccountException(AccountErrorCode.BadCredentials, 401, "Sai tên đăng nhập hoặc mật khẩu.")), "câu server");
            AssertEnglish(AccountMessages.Describe(new AccountException(AccountErrorCode.NotEnoughCoins, 402, "Không đủ xu (cần 900).")), "không đủ xu");
            AssertEnglish(AccountMessages.Describe(new AccountException(AccountErrorCode.UsernameTaken, 409, "Một câu lạ chưa có trong bảng.")), "câu lạ của server");
            AssertEnglish(AccountMessages.Describe(new AccountException(AccountErrorCode.Unknown, 502, "")), "mã lạ");
            AssertEnglish(AccountMessages.Describe(new AccountTransportException("Hết thời gian chờ")), "hết giờ");
            AssertEnglish(AccountMessages.Describe(new AccountTransportException("lỗi mạng")), "mất mạng");
            AssertEnglish(AccountMessages.Describe(new InvalidOperationException("x")), "lỗi lạ");
            AssertEnglish(AccountFormat.Coins(1000), "xu");
            AssertNoMisses();
        }

        [Test]
        public void VoiceText_AllKeysAndKeyLabels_AreEnglish()
        {
            foreach (var kv in VoiceText.All) AssertEnglish(VoiceText.Get(kv.Key), "voice " + kv.Key);
            AssertEnglish(VoiceText.Format("voice.hud.hintPtt", "V"), "voice gợi ý");
            AssertEnglish(VoiceKeys.Label("AltLeft"), "Alt trái");
            AssertEnglish(VoiceKeys.Label("AltRight"), "Alt phải");
            AssertNoMisses();
        }

        [Test]
        public void SettingsCatalog_CategoriesAndActionLabels_AreEnglish()
        {
            foreach (KeybindEntrySpec spec in SettingsCatalog.KeybindSpecs)
            {
                AssertEnglish(SettingsCatalog.DisplayCategory(spec.Category), "nhóm phím " + spec.Category);
                AssertEnglish(SettingsCatalog.DisplayLabel(in spec), "nhãn phím " + spec.Label);
                AssertEnglish(SettingsCatalog.GetActionLabel(spec.MapName, spec.ActionName), "tên lệnh " + spec.MapName + "/" + spec.ActionName);
            }
            AssertNoMisses();
        }

        [Test]
        public void InputRebindStore_UnboundAndMouseNames_AreEnglish()
        {
            AssertEnglish(InputRebindStore.FormatBindingDisplay(null, 0), "chưa gán (không có action)");
            foreach (string path in new[] { "", "<Mouse>/leftButton", "<Mouse>/rightButton", "<Mouse>/middleButton", "<Mouse>/forwardButton", "<Mouse>/backButton", "<Mouse>/scroll/y" })
            {
                var action = new InputAction("t", InputActionType.Button, string.IsNullOrEmpty(path) ? null : path);
                try
                {
                    string shown = InputRebindStore.FormatBindingDisplay(action, 0);
                    if (string.IsNullOrEmpty(path) && action.bindings.Count == 0) shown = InputRebindStore.FormatBindingDisplay(action, -1);
                    AssertEnglish(shown, "phím " + (path == "" ? "(trống)" : path));
                }
                finally
                {
                    action.Dispose();
                }
            }
            AssertNoMisses();
        }
    }
}
