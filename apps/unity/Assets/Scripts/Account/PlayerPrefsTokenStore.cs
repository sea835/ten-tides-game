// Lưu mã phiên đăng nhập trong PlayerPrefs, khoá giống SESSION_KEY của bản web (apps/client/src/account/account.ts dòng 17).
// Lưu ý: PlayerPrefs là tệp thường của người dùng (macOS: plist, Windows: registry), không mã hoá. Mã phiên chỉ có giá trị
// với server của mình và đăng xuất là bị xoá phía server; muốn chắc hơn thì chuyển sang Keychain/DPAPI sau (đổi ở đây là đủ).
using TenTides.Core.Account;
using UnityEngine;

namespace TenTides.Account
{
    public sealed class PlayerPrefsTokenStore : ITokenStore
    {
        // TS: apps/client/src/account/account.ts dòng 17 (SESSION_KEY)
        public const string SessionKey = "tentides.session";

        public string GetToken()
        {
            string t = PlayerPrefs.GetString(SessionKey, "");
            return string.IsNullOrEmpty(t) ? null : t;
        }

        public void SaveToken(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                ClearToken();
                return;
            }

            PlayerPrefs.SetString(SessionKey, token);
            PlayerPrefs.Save();
        }

        public void ClearToken()
        {
            PlayerPrefs.DeleteKey(SessionKey);
            PlayerPrefs.Save();
        }
    }
}
