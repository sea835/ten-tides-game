// Thông báo lỗi cho màn tài khoản (vi/en theo Loc). Server gửi sẵn câu tiếng Việt trong "message" (api.ts, accounts.ts)
// nên ưu tiên câu đó (dịch qua bảng chuỗi khi ngôn ngữ en; câu lạ không có trong bảng thì dùng câu theo mã lỗi);
// thiếu thì dùng câu theo mã lỗi. Câu của Core (AccountValidator, AccountClient) giữ nguyên tiếng Việt ở Core, dịch tại đây lúc hiển thị.
using System;
using TenTides.Core.Account;
using TenTides.Localization;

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
                    return Loc.Tr(v.Message);
                case AccountException a:
                    return DescribeServer(a);
                case AccountTransportException t:
                    return t.Message.StartsWith("Hết thời gian", StringComparison.Ordinal)
                        ? Loc.Tr("Server không trả lời kịp. Thử lại sau.")
                        : Loc.Tr("Không kết nối được tới server. Server đã chạy chưa?");
                default:
                    return Loc.Tr("Có lỗi không mong muốn. Thử lại sau.");
            }
        }

        private static string DescribeServer(AccountException a)
        {
            // Mã lạ: thân phản hồi có thể là trang HTML của proxy, không đưa nguyên văn ra màn hình.
            if (a.Code == AccountErrorCode.Unknown) return Loc.Tr("Lỗi server (mã {0}).", a.StatusCode);
            if (!string.IsNullOrWhiteSpace(a.Message))
            {
                string shown = Loc.Tr(a.Message);
                // Server chỉ gửi tiếng Việt: câu chưa có trong bảng thì dùng câu theo mã lỗi (đã có bản en) thay vì lộ tiếng Việt.
                return Loc.IsEnglish && Loc.LooksVietnamese(shown) ? ByCode(a.Code) : shown;
            }

            return ByCode(a.Code);
        }

        /// <summary>Câu mặc định theo mã lỗi khi server không kèm "message".</summary>
        public static string ByCode(AccountErrorCode code)
        {
            switch (code)
            {
                case AccountErrorCode.BadJson: return Loc.Tr("Dữ liệu không phải JSON.");
                case AccountErrorCode.Invalid: return Loc.Tr("Dữ liệu không hợp lệ.");
                case AccountErrorCode.TooLarge: return Loc.Tr("Dữ liệu gửi lên quá lớn.");
                case AccountErrorCode.Unauthorized: return Loc.Tr("Chưa đăng nhập hoặc phiên đã hết hạn.");
                case AccountErrorCode.NotFound: return Loc.Tr("Không có đường này.");
                case AccountErrorCode.RateLimited: return Loc.Tr("Thử quá nhiều lần, đợi một phút rồi thử lại.");
                case AccountErrorCode.AccountsDisabled: return Loc.Tr("Server chưa bật tài khoản (chưa có database).");
                case AccountErrorCode.ServerError: return Loc.Tr("Server gặp lỗi, thử lại sau.");
                case AccountErrorCode.UsernameTaken: return Loc.Tr("Tên này đã có người dùng.");
                case AccountErrorCode.BadCredentials: return Loc.Tr("Sai tên đăng nhập hoặc mật khẩu.");
                case AccountErrorCode.Locked: return Loc.Tr("Mục này chưa mở khoá.");
                case AccountErrorCode.SkinMismatch: return Loc.Tr("Skin này không lắp được lên khẩu đó.");
                case AccountErrorCode.NotOwned: return Loc.Tr("Bạn chưa có skin này.");
                case AccountErrorCode.NotEnoughCoins: return Loc.Tr("Không đủ xu.");
                default: return Loc.Tr("Có lỗi không mong muốn. Thử lại sau.");
            }
        }
    }
}
