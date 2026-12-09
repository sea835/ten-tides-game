using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace TenTides.Voice
{
    /// <summary>Một máy chủ STUN/TURN (RTCIceServer): danh sách URL, tài khoản và mật khẩu TURN nếu có.</summary>
    public sealed class VoiceIceServer
    {
        public string[] Urls = Array.Empty<string>();
        public string Username;
        public string Credential;
    }

    /// <summary>
    /// Đọc cấu hình máy chủ ICE. Cùng định dạng biến VITE_VOICE_ICE_SERVERS của bản web: danh sách URL cách nhau dấu phẩy,
    /// hoặc JSON mảng RTCIceServer ({"urls": "..." hoặc [...], "username", "credential"}). Không đọc được thì dùng STUN mặc định.
    /// </summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 13–26
    public static class VoiceIceConfig
    {
        public static List<VoiceIceServer> Default() => new List<VoiceIceServer> { new VoiceIceServer { Urls = new[] { VoiceConstants.DefaultStun } } };

        /// <summary>Đọc từ biến môi trường TENTIDES_VOICE_ICE_SERVERS (hoặc VITE_VOICE_ICE_SERVERS).</summary>
        public static List<VoiceIceServer> FromEnvironment()
        {
            string raw = Environment.GetEnvironmentVariable(VoiceConstants.IceEnvVar);
            if (string.IsNullOrWhiteSpace(raw)) raw = Environment.GetEnvironmentVariable(VoiceConstants.IceEnvVarWeb);
            return Parse(raw);
        }

        public static List<VoiceIceServer> Parse(string raw)
        {
            raw = raw?.Trim();
            if (string.IsNullOrEmpty(raw)) return Default();
            try
            {
                if (raw.StartsWith("[", StringComparison.Ordinal))
                {
                    var list = new List<VoiceIceServer>();
                    foreach (JToken t in JArray.Parse(raw))
                    {
                        if (!(t is JObject o)) continue;
                        JToken urls = o["urls"];
                        var u = new List<string>();
                        if (urls is JArray arr)
                        {
                            foreach (JToken x in arr) if (x.Type == JTokenType.String) u.Add((string)x);
                        }
                        else if (urls != null && urls.Type == JTokenType.String) u.Add((string)urls);
                        if (u.Count == 0) continue;
                        list.Add(new VoiceIceServer
                        {
                            Urls = u.ToArray(),
                            Username = o["username"]?.Type == JTokenType.String ? (string)o["username"] : null,
                            Credential = o["credential"]?.Type == JTokenType.String ? (string)o["credential"] : null,
                        });
                    }
                    return list.Count > 0 ? list : Default();
                }
                var urlList = new List<string>();
                foreach (string part in raw.Split(','))
                {
                    string p = part.Trim();
                    if (p.Length > 0) urlList.Add(p);
                }
                return urlList.Count > 0 ? new List<VoiceIceServer> { new VoiceIceServer { Urls = urlList.ToArray() } } : Default();
            }
            catch (Exception)
            {
                // Web: console.warn rồi dùng STUN mặc định.
                return Default();
            }
        }
    }
}
