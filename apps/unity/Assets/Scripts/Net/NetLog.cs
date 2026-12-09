using System.Diagnostics;
using System.Text.RegularExpressions;
using Debug = UnityEngine.Debug;

namespace TenTides.Net
{
    /// <summary>
    /// Log mạng an toàn: che token khách/session/reconnection (NEXT-PLAN B-NET-1) và log "nói nhiều" chỉ biên dịch khi bật
    /// ký hiệu <c>TT_VERBOSE</c> (B-PERF-1). Không có TS tương ứng (Unity thuần).
    /// </summary>
    public static class NetLog
    {
        /// <summary>Chuỗi thay cho bí mật trong log.</summary>
        public const string Mask = "****";

        // Token khách = 32 hex (server nhận 16–64 ký tự); JWT = 3 đoạn base64url bắt đầu bằng eyJ.
        private static readonly Regex SecretShapes = new Regex(
            @"\beyJ[\w-]+\.[\w-]+\.[\w-]+|\b[0-9a-fA-F]{32,64}\b",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        // "token=abc", "\"token\":\"abc\"", "Authorization: Bearer abc", "password: abc" (bắt buộc có dấu : hoặc =).
        private static readonly Regex NamedSecrets = new Regex(
            @"\b(?<key>(?:reconnection)?token|session(?:Id)?|authorization|password|secret)(?<sep>[""']?\s*[:=]\s*[""']?)(?:Bearer\s+)?(?<val>[^\s""',;&}\]]+)",
            RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        private static readonly Regex BearerValue = new Regex(
            @"\bBearer\s+[^\s""',;]+", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        /// <summary>Che hẳn một bí mật đã biết (token, session id): rỗng thì giữ rỗng, còn lại thành <see cref="Mask"/>.</summary>
        public static string Hide(string secret)
        {
            return string.IsNullOrEmpty(secret) ? "" : Mask;
        }

        /// <summary>
        /// Che bí mật trong một thông điệp lỗi tự do: các giá trị đã biết (cho vào <paramref name="known"/>), chuỗi hex dài 32–64,
        /// JWT và các cặp "token=…", "Bearer …", "password: …". Không cấp phát khi thông điệp rỗng.
        /// </summary>
        public static string Scrub(string text, params string[] known)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? "";
            }

            if (known != null)
            {
                for (int i = 0; i < known.Length; i++)
                {
                    string k = known[i];
                    if (!string.IsNullOrEmpty(k) && k.Length >= 4)
                    {
                        text = text.Replace(k, Mask);
                    }
                }
            }

            text = SecretShapes.Replace(text, Mask);
            text = NamedSecrets.Replace(text, m => m.Groups["key"].Value + m.Groups["sep"].Value + Mask);
            text = BearerValue.Replace(text, "Bearer " + Mask);
            return text;
        }

        /// <summary>
        /// Log chi tiết đường nóng (mỗi phát bắn, mỗi lần hiệu chỉnh, mỗi giây). Lệnh gọi, kể cả việc dựng chuỗi nội suy ở đối số,
        /// bị bỏ hẳn khi không định nghĩa <c>TT_VERBOSE</c> ở assembly gọi.
        /// </summary>
        [Conditional("TT_VERBOSE")]
        public static void Verbose(string message)
        {
            Debug.Log(message);
        }
    }
}
