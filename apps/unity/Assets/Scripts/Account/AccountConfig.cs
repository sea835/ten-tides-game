// Địa chỉ HTTP của server tài khoản: cùng máy, cùng cổng với Colyseus (xem SERVER_URL trong apps/client/src/net.ts).
using System;
using UnityEngine;

namespace TenTides.Account
{
    public static class AccountConfig
    {
        /// <summary>TS: packages/protocol/src DEFAULT_SERVER_PORT.</summary>
        public const int DefaultServerPort = 2567;

        /// <summary>Biến môi trường đổi địa chỉ server (ws://host:cổng hoặc http://host:cổng), như VITE_SERVER_URL của bản web.</summary>
        public const string ServerUrlEnv = "TENTIDES_SERVER_URL";

        /// <summary>Khoá PlayerPrefs để người dùng đổi server (đặt tay hoặc từ màn cài đặt sau này).</summary>
        public const string ServerUrlPref = "tentides.server";

        /// <summary>Thời gian chờ mỗi yêu cầu (giây).</summary>
        public const int TimeoutSeconds = 10;

        private static string _override;

        /// <summary>Đặt địa chỉ tay (test, hoặc NetClient truyền serverUrl của nó). null để dùng mặc định.</summary>
        public static void SetBaseUrl(string url)
        {
            _override = url;
        }

        /// <summary>Thứ tự ưu tiên: SetBaseUrl, biến môi trường, PlayerPrefs, http://localhost:2567.</summary>
        // TS: apps/client/src/account/account.ts dòng 8–12 (apiBase)
        public static string BaseUrl()
        {
            string raw = _override;
            if (string.IsNullOrWhiteSpace(raw)) raw = Environment.GetEnvironmentVariable(ServerUrlEnv);
            if (string.IsNullOrWhiteSpace(raw)) raw = PlayerPrefs.GetString(ServerUrlPref, "");
            return Normalize(raw);
        }

        /// <summary>ws:// thành http://, wss:// thành https://, bỏ dấu / cuối; rỗng thì về localhost.</summary>
        public static string Normalize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "http://localhost:" + DefaultServerPort;
            string u = raw.Trim();
            if (u.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u.Substring(6);
            else if (u.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) u = "http://" + u.Substring(5);
            else if (!u.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                u = "http://" + u;
            return u.TrimEnd('/');
        }
    }
}
