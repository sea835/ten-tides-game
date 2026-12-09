// Kiểm tra đầu vào đăng nhập/đăng ký, khớp với zod trong apps/server/src/api/schemas.ts (cả thông báo lỗi).
// Username: trim rồi 3–20 ký tự, chỉ chữ/số/. _ -. Password: 6–128 ký tự (không trim).
// zod chạy các kiểm tra theo thứ tự min, max, regex và lấy lỗi đầu tiên, nên chuỗi rỗng báo "phải từ 3 ký tự".
using System.Text.RegularExpressions;

namespace TenTides.Core.Account
{
    public static class AccountValidator
    {
        private static readonly Regex UsernameRegex = new Regex(@"^[\p{L}\p{N}_.-]+\z");

        public const int UsernameMinLength = 3;
        public const int UsernameMaxLength = 20;
        public const int PasswordMinLength = 6;
        public const int PasswordMaxLength = 128;

        /// <summary>
        /// String.trim của JavaScript (zod .trim()). Khác String.Trim của .NET: JS cắt U+FEFF nhưng không cắt U+0085.
        /// </summary>
        private static string JsTrim(string s)
        {
            int start = 0;
            int end = s.Length;
            while (start < end && IsJsWhiteSpace(s[start])) start++;
            while (end > start && IsJsWhiteSpace(s[end - 1])) end--;
            return s.Substring(start, end - start);
        }

        private static bool IsJsWhiteSpace(char c)
        {
            if (c >= '\t' && c <= '\r') return true; // tab, LF, VT, FF, CR
            switch (c)
            {
                case ' ':
                case '\u00A0':
                case '\u1680':
                case '\u2028':
                case '\u2029':
                case '\u202F':
                case '\u205F':
                case '\u3000':
                case '\uFEFF':
                    return true;
                default:
                    return c >= '\u2000' && c <= '\u200A';
            }
        }

        /// <summary>
        /// null = hợp lệ, ngược lại là lý do từ chối (khớp thông báo zod).
        /// TS: apps/server/src/api/schemas.ts dòng 7–12 (Username).
        /// </summary>
        public static string ValidateUsername(string username)
        {
            var u = JsTrim(username ?? "");
            if (u.Length < UsernameMinLength) return $"Tên đăng nhập phải từ {UsernameMinLength} ký tự.";
            if (u.Length > UsernameMaxLength) return $"Tên đăng nhập tối đa {UsernameMaxLength} ký tự.";
            if (!UsernameRegex.IsMatch(u)) return "Tên chỉ gồm chữ, số, dấu chấm, gạch dưới, gạch ngang.";
            return null;
        }

        /// <summary>null = hợp lệ. TS: apps/server/src/api/schemas.ts dòng 14 (Password).</summary>
        public static string ValidatePassword(string password)
        {
            password = password ?? "";
            if (password.Length < PasswordMinLength) return $"Mật khẩu phải từ {PasswordMinLength} ký tự.";
            if (password.Length > PasswordMaxLength) return "Mật khẩu quá dài.";
            return null;
        }

        /// <summary>
        /// Kiểm lúc đăng nhập: lỏng hơn đăng ký để tài khoản cũ không bị chặn (tên trim 1–20, mật khẩu 1–128).
        /// Chỉ chặn ca server chắc chắn từ chối; câu chữ là của client vì zod dùng thông báo mặc định ở đây.
        /// TS: apps/server/src/api/schemas.ts dòng 20 (LoginBody).
        /// </summary>
        public static string ValidateLogin(string username, string password)
        {
            var u = JsTrim(username ?? "");
            if (u.Length < 1) return "Nhập tên đăng nhập.";
            if (u.Length > UsernameMaxLength) return $"Tên đăng nhập tối đa {UsernameMaxLength} ký tự.";
            password = password ?? "";
            if (password.Length < 1) return "Nhập mật khẩu.";
            if (password.Length > PasswordMaxLength) return "Mật khẩu quá dài.";
            return null;
        }

        /// <summary>Kiểm tên rồi mật khẩu, trả lỗi đầu tiên. TS: schemas.ts dòng 16 (Credentials).</summary>
        public static string ValidateCredentials(string username, string password)
        {
            var ue = ValidateUsername(username);
            if (ue != null) return ue;
            var pe = ValidatePassword(password);
            if (pe != null) return pe;
            return null;
        }
    }
}
