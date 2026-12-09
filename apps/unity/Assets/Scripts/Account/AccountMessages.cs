// Thông báo lỗi tiếng Việt cho màn tài khoản. Server đã gửi sẵn câu tiếng Việt trong "message" (api.ts, accounts.ts)
// nên ưu tiên câu đó; thiếu thì dùng câu theo mã lỗi.
using System;
using TenTides.Core.Account;

namespace TenTides.Account
{
    public static class AccountMessages
    {
        /// <summary>Câu báo lỗi hiển thị cho người chơi, từ ngoại lệ do AccountClient ném ra.</summary>
        // TS: apps/client/src/account/account.ts dòng 74–76 (câu "Không kết nối được tới server...")
        public static string Describe(Exception e)
        {
            switch (e)
            {
                case AccountValidationException v:
                    return v.Message;
                case AccountException a:
                    return DescribeServer(a);
                case AccountTransportException t:
                    return t.Message.StartsWith("Hết thời gian", StringComparison.Ordinal)
                        ? "Server không trả lời kịp. Thử lại sau."
                        : "Không kết nối được tới server. Server đã chạy chưa?";
                default:
                    return "Có lỗi không mong muốn. Thử lại sau.";
            }
        }

        private static string DescribeServer(AccountException a)
        {
            // Mã lạ: thân phản hồi có thể là trang HTML của proxy, không đưa nguyên văn ra màn hình.
            if (a.Code == AccountErrorCode.Unknown) return "Lỗi server (mã " + a.StatusCode + ").";
            if (!string.IsNullOrWhiteSpace(a.Message)) return a.Message;
            return ByCode(a.Code);
        }

        /// <summary>Câu mặc định theo mã lỗi khi server không kèm "message".</summary>
        public static string ByCode(AccountErrorCode code)
        {
            switch (code)
            {
                case AccountErrorCode.BadJson: return "Dữ liệu không phải JSON.";
                case AccountErrorCode.Invalid: return "Dữ liệu không hợp lệ.";
                case AccountErrorCode.TooLarge: return "Dữ liệu gửi lên quá lớn.";
                case AccountErrorCode.Unauthorized: return "Chưa đăng nhập hoặc phiên đã hết hạn.";
                case AccountErrorCode.NotFound: return "Không có đường này.";
                case AccountErrorCode.RateLimited: return "Thử quá nhiều lần, đợi một phút rồi thử lại.";
                case AccountErrorCode.AccountsDisabled: return "Server chưa bật tài khoản (chưa có database).";
                case AccountErrorCode.ServerError: return "Server gặp lỗi, thử lại sau.";
                case AccountErrorCode.UsernameTaken: return "Tên này đã có người dùng.";
                case AccountErrorCode.BadCredentials: return "Sai tên đăng nhập hoặc mật khẩu.";
                case AccountErrorCode.Locked: return "Mục này chưa mở khoá.";
                case AccountErrorCode.SkinMismatch: return "Skin này không lắp được lên khẩu đó.";
                case AccountErrorCode.NotOwned: return "Bạn chưa có skin này.";
                case AccountErrorCode.NotEnoughCoins: return "Không đủ xu.";
                default: return "Có lỗi không mong muốn. Thử lại sau.";
            }
        }
    }
}
