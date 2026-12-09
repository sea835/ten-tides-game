// Định dạng chữ cho màn tài khoản (số có dấu chấm ngăn nghìn như toLocaleString("vi-VN") của bản web).
using System.Globalization;

namespace TenTides.Account
{
    public static class AccountFormat
    {
        /// <summary>1234567 thành "1.234.567" (không phụ thuộc ngôn ngữ máy).</summary>
        public static string Number(long n)
        {
            return n.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');
        }

        /// <summary>"1.000 xu".</summary>
        public static string Coins(int coins)
        {
            return Number(coins) + " xu";
        }

        /// <summary>Chữ cái đầu viết hoa cho ảnh đại diện; rỗng thì "?".</summary>
        public static string Initial(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            return name.Substring(0, char.IsHighSurrogate(name[0]) && name.Length > 1 ? 2 : 1).ToUpperInvariant();
        }
    }
}
