// Kho mã phiên PlayerPrefs. Test giữ và khôi phục mã phiên thật của máy (PlayerPrefs của Editor là của người dùng).
using NUnit.Framework;
using TenTides.Account;
using UnityEngine;

namespace TenTides.Tests.Account
{
    public sealed class PlayerPrefsTokenStoreTests
    {
        private bool _had;
        private string _saved;

        [SetUp]
        public void SetUp()
        {
            _had = PlayerPrefs.HasKey(PlayerPrefsTokenStore.SessionKey);
            _saved = PlayerPrefs.GetString(PlayerPrefsTokenStore.SessionKey, "");
            PlayerPrefs.DeleteKey(PlayerPrefsTokenStore.SessionKey);
        }

        [TearDown]
        public void TearDown()
        {
            if (_had) PlayerPrefs.SetString(PlayerPrefsTokenStore.SessionKey, _saved);
            else PlayerPrefs.DeleteKey(PlayerPrefsTokenStore.SessionKey);
            PlayerPrefs.Save();
        }

        [Test]
        public void Key_GiongBanWeb()
        {
            // TS: apps/client/src/account/account.ts dòng 17
            Assert.AreEqual("tentides.session", PlayerPrefsTokenStore.SessionKey);
        }

        [Test]
        public void ChuaCoToken_TraNull()
        {
            Assert.IsNull(new PlayerPrefsTokenStore().GetToken());
        }

        [Test]
        public void LuuRoiDoc_DungToken()
        {
            var s = new PlayerPrefsTokenStore();
            s.SaveToken("abc.def-123");
            Assert.AreEqual("abc.def-123", s.GetToken());
            // Dựng store mới vẫn thấy (lưu thật vào PlayerPrefs, không giữ trong bộ nhớ).
            Assert.AreEqual("abc.def-123", new PlayerPrefsTokenStore().GetToken());
            Assert.AreEqual("abc.def-123", PlayerPrefs.GetString("tentides.session"));
        }

        [Test]
        public void Xoa_VeNull()
        {
            var s = new PlayerPrefsTokenStore();
            s.SaveToken("t");
            s.ClearToken();
            Assert.IsNull(s.GetToken());
            Assert.IsFalse(PlayerPrefs.HasKey(PlayerPrefsTokenStore.SessionKey));
        }

        [Test]
        public void LuuChuoiRong_LaXoa()
        {
            var s = new PlayerPrefsTokenStore();
            s.SaveToken("t");
            s.SaveToken("");
            Assert.IsNull(s.GetToken());
            s.SaveToken("t");
            s.SaveToken(null);
            Assert.IsNull(s.GetToken());
        }
    }
}
