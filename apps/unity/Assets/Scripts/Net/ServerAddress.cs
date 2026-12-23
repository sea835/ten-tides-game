using System;
using System.IO;
using UnityEngine;

namespace TenTides.Net
{
    /// <summary>
    /// Địa chỉ server cho bản build: tham số <c>-server wss://…</c>, biến môi trường TENTIDES_SERVER_URL, tệp
    /// StreamingAssets/server.txt (sửa được cạnh bản build, không cần build lại), rồi mới tới giá trị serialize của NetClient.
    /// </summary>
    public static class ServerAddress
    {
        public const string Arg = "-server";
        public const string EnvVar = "TENTIDES_SERVER_URL";
        public const string FileName = "server.txt";

        /// <summary>Đọc các nguồn thật của tiến trình.</summary>
        public static string Resolve(string fallback)
        {
            string file = null;
            try
            {
                string path = Path.Combine(Application.streamingAssetsPath, FileName);
                if (File.Exists(path)) file = File.ReadAllText(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ServerAddress] Không đọc được " + FileName + ": " + e.Message);
            }
            return Pick(Environment.GetCommandLineArgs(), Environment.GetEnvironmentVariable(EnvVar), file, fallback);
        }

        /// <summary>Hàm thuần: tham số dòng lệnh > biến môi trường > dòng đầu không rỗng của tệp > fallback.</summary>
        public static string Pick(string[] args, string env, string fileText, string fallback)
        {
            if (args != null)
            {
                for (int i = 0; i + 1 < args.Length; i++)
                {
                    if (string.Equals(args[i], Arg, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(args[i + 1]))
                        return args[i + 1].Trim();
                }
            }
            if (!string.IsNullOrWhiteSpace(env)) return env.Trim();
            if (fileText != null)
            {
                foreach (string line in fileText.Split('\n'))
                {
                    string t = line.Trim();
                    if (t.Length > 0 && !t.StartsWith("#", StringComparison.Ordinal)) return t;
                }
            }
            return fallback;
        }
    }
}
