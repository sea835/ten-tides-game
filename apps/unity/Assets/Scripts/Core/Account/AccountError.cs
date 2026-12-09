// Mã lỗi của server tài khoản (apps/server/src/api/api.ts, AccountError) ánh xạ thành enum,
// cùng mã HTTP tương ứng, để client Unity xử lý thay vì chuỗi thô.
// Chỉ liệt kê mã server thật sự gửi (fail(...) trong api.ts và AccountError(...) trong api.ts, db/accounts.ts).
using System;

namespace TenTides.Core.Account
{
    /// <summary>Mã lỗi server. Unknown chỉ là giá trị dự phòng phía client cho mã lạ, server không gửi mã này.</summary>
    public enum AccountErrorCode
    {
        Unknown,
        BadJson,
        Invalid,
        TooLarge,
        Unauthorized,
        NotFound,
        RateLimited,
        AccountsDisabled,
        ServerError,
        UsernameTaken,
        BadCredentials,
        Locked,
        SkinMismatch,
        NotOwned,
        NotEnoughCoins,
    }

    /// <summary>Chuyển chuỗi mã lỗi của server sang enum và ngược lại sang mã HTTP.</summary>
    public static class AccountErrorCodes
    {
        public static AccountErrorCode FromString(string code)
        {
            switch (code ?? "")
            {
                case "bad_json": return AccountErrorCode.BadJson;
                case "invalid": return AccountErrorCode.Invalid;
                case "too_large": return AccountErrorCode.TooLarge;
                case "rate_limited": return AccountErrorCode.RateLimited;
                case "unauthorized": return AccountErrorCode.Unauthorized;
                case "not_found": return AccountErrorCode.NotFound;
                case "accounts_disabled": return AccountErrorCode.AccountsDisabled;
                case "server_error": return AccountErrorCode.ServerError;
                case "username_taken": return AccountErrorCode.UsernameTaken;
                case "bad_credentials": return AccountErrorCode.BadCredentials;
                case "locked": return AccountErrorCode.Locked;
                case "skin_mismatch": return AccountErrorCode.SkinMismatch;
                case "not_owned": return AccountErrorCode.NotOwned;
                case "not_enough_coins": return AccountErrorCode.NotEnoughCoins;
                default: return AccountErrorCode.Unknown;
            }
        }

        public static int StatusCode(AccountErrorCode code)
        {
            switch (code)
            {
                case AccountErrorCode.TooLarge: return 413;
                case AccountErrorCode.RateLimited: return 429;
                case AccountErrorCode.Unauthorized:
                case AccountErrorCode.BadCredentials: return 401;
                case AccountErrorCode.Locked:
                case AccountErrorCode.NotOwned: return 403;
                case AccountErrorCode.NotFound: return 404;
                case AccountErrorCode.UsernameTaken: return 409;
                case AccountErrorCode.NotEnoughCoins: return 402;
                case AccountErrorCode.AccountsDisabled: return 503;
                case AccountErrorCode.ServerError: return 500;
                case AccountErrorCode.BadJson:
                case AccountErrorCode.Invalid:
                case AccountErrorCode.SkinMismatch: return 400;
                default: return 500;
            }
        }
    }

    public sealed class AccountException : Exception
    {
        public AccountErrorCode Code { get; }
        public int StatusCode { get; }
        public AccountException(AccountErrorCode code, int statusCode, string message) : base(message ?? "")
        {
            Code = code;
            StatusCode = statusCode;
        }
    }

    public sealed class AccountTransportException : Exception
    {
        public AccountTransportException(string message) : base(message ?? "") { }
        public AccountTransportException(string message, Exception inner) : base(message ?? "", inner) { }
    }
}
