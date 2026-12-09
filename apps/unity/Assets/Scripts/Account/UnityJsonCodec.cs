// Bản Unity của IJsonCodec, dùng Newtonsoft.Json (gói com.unity.nuget.newtonsoft-json của Unity).
//
// Vì sao không dùng JsonUtility (đã thử trong Unity 6000.3): JsonUtility chỉ đọc/ghi lớp lồng nhau khi lớp đó có [Serializable],
// và không hỗ trợ Dictionary. DTO của Core không có [Serializable] (Core không được phụ thuộc Unity) nên "user", "skins", "pity"
// ... đều đọc ra rỗng và "loadout" bị rơi khỏi thân gửi đi. Newtonsoft đọc trường public theo đúng tên (camelCase khớp server),
// xử lý List, Dictionary<string, T> ("equipped", "loadouts", "costs") và bỏ qua khoá lạ (vd. "finish" của skin).
using System;
using Newtonsoft.Json;
using TenTides.Core.Account;

namespace TenTides.Account
{
    /// <summary>JSON đúng định dạng server: khoá giữ nguyên tên trường (camelCase), gọn không thụt dòng.</summary>
    public sealed class UnityJsonCodec : IJsonCodec
    {
        private static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            Formatting = Formatting.None,
            // JSON "null" không được ghi đè giá trị mặc định của DTO (danh sách, từ điển rỗng) bằng null.
            NullValueHandling = NullValueHandling.Ignore,
            MissingMemberHandling = MissingMemberHandling.Ignore,
            DateParseHandling = DateParseHandling.None,
        };

        public string Serialize<T>(T v)
        {
            return JsonConvert.SerializeObject(v, Settings);
        }

        /// <summary>Chuỗi rỗng hay "null" trả về DTO mặc định (không trả null) để code gọi không dính NullReference.</summary>
        public T Deserialize<T>(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return Create<T>();
            T value = JsonConvert.DeserializeObject<T>(s, Settings);
            return value != null ? value : Create<T>();
        }

        private static T Create<T>()
        {
            return (T)Activator.CreateInstance(typeof(T));
        }
    }
}
