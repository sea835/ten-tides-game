// Điểm truy cập dùng chung: một AccountSession cho cả ứng dụng, dựng bằng bản Unity của codec, transport và kho mã phiên.
// Các màn khác (gacha, kho skin, thẻ tên...) lấy AccountServices.Session để dùng cùng phiên đăng nhập.
using TenTides.Core.Account;

namespace TenTides.Account
{
    public static class AccountServices
    {
        private static AccountSession _session;

        /// <summary>Phiên dùng chung, tạo ở lần gọi đầu.</summary>
        public static AccountSession Session => _session ??= Create();

        /// <summary>Thay phiên (test dùng transport giả). null để lần sau tạo lại bản thật.</summary>
        public static void Override(AccountSession session)
        {
            _session = session;
        }

        private static AccountSession Create()
        {
            var tokens = new PlayerPrefsTokenStore();
            var client = new AccountClient(new UnityJsonCodec(), new UnityWebRequestTransport(), tokens);
            return new AccountSession(client, tokens);
        }
    }
}
