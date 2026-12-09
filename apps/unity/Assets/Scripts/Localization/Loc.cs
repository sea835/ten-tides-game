using System;
using System.Globalization;
using UnityEngine;

namespace TenTides.Localization
{
    /// <summary>
    /// Ngôn ngữ giao diện (vi/en) và tra chuỗi cho mã C#. Nguồn duy nhất là bảng Localization/strings.csv đã đóng vào build
    /// (<see cref="LocalizationTable"/>). Ngôn ngữ lưu PlayerPrefs; lần đầu chạy theo ngôn ngữ hệ điều hành (tiếng Việt thì vi, còn lại en).
    /// Đổi ngôn ngữ có hiệu lực ngay: <see cref="Changed"/> báo cho bộ dịch cây UI (<see cref="LocalizationRuntime"/>) và các màn tự vẽ lại.
    /// </summary>
    public static class Loc
    {
        public const string Vi = "vi";
        public const string En = "en";
        public const string PrefsKey = "tt.language";

        private static string _language;
        private static LocIndex _index;
        private static LocalizationTable _table;

        /// <summary>Báo sau khi đổi ngôn ngữ (gọi trên luồng chính).</summary>
        public static event Action Changed;

        /// <summary>"vi" hoặc "en". Lần đầu đọc PlayerPrefs, chưa có thì theo hệ điều hành.</summary>
        public static string Language
        {
            get
            {
                if (_language == null)
                {
                    string saved = PlayerPrefs.GetString(PrefsKey, "");
                    _language = Normalize(saved) ?? DetectSystem(Application.systemLanguage);
                }

                return _language;
            }
        }

        public static bool IsEnglish => Language == En;

        /// <summary>"vi" nếu máy tiếng Việt, ngược lại "en".</summary>
        public static string DetectSystem(SystemLanguage sys) => sys == SystemLanguage.Vietnamese ? Vi : En;

        /// <summary>"vi"/"en" (không phân biệt hoa thường, nhận cả "vi-VN", "en-US"); null nếu không hiểu.</summary>
        public static string Normalize(string lang)
        {
            if (string.IsNullOrEmpty(lang)) return null;
            string l = lang.Trim().ToLowerInvariant();
            if (l == Vi || l.StartsWith("vi-", StringComparison.Ordinal)) return Vi;
            if (l == En || l.StartsWith("en-", StringComparison.Ordinal)) return En;
            return null;
        }

        /// <summary>Đổi ngôn ngữ. persist=false cho test và công cụ Editor (không ghi PlayerPrefs).</summary>
        public static void SetLanguage(string lang, bool persist = true)
        {
            string n = Normalize(lang);
            if (n == null) throw new ArgumentException("ngôn ngữ không hỗ trợ: " + lang, nameof(lang));
            bool changed = n != _language;
            _language = n;
            if (persist)
            {
                PlayerPrefs.SetString(PrefsKey, n);
                PlayerPrefs.Save();
            }

            if (changed) Changed?.Invoke();
        }

        /// <summary>Bỏ ngôn ngữ đã chọn trong bộ nhớ và PlayerPrefs, quay về theo hệ điều hành (test).</summary>
        public static void ResetToSystem(bool persist = true)
        {
            if (persist) PlayerPrefs.DeleteKey(PrefsKey);
            string old = _language;
            _language = null;
            if (old != Language) Changed?.Invoke();
        }

        // ------------------------------------------------------------------ bảng

        /// <summary>Chỉ mục của bảng hiện dùng (nạp từ Resources lần đầu).</summary>
        public static LocIndex Index
        {
            get
            {
                if (_index == null) _index = new LocIndex(LoadTable()?.Entries);
                return _index;
            }
        }

        /// <summary>Thay bảng (test); null để nạp lại từ Resources.</summary>
        public static void UseTable(LocalizationTable table)
        {
            _table = table;
            _index = table != null ? new LocIndex(table.Entries) : null;
        }

        private static LocalizationTable LoadTable()
        {
            if (_table == null) _table = Resources.Load<LocalizationTable>(LocalizationTable.ResourcePath);
#if UNITY_EDITOR
            // Editor chưa sinh asset (hoặc test chạy trước khi sinh) thì đọc thẳng CSV để vẫn có chuỗi.
            if (_table == null) _table = EditorFallback.LoadFromCsv();
#endif
            return _table;
        }

#if UNITY_EDITOR
        private static class EditorFallback
        {
            public static LocalizationTable LoadFromCsv()
            {
                try
                {
                    string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "Localization", "strings.csv"));
                    if (!System.IO.File.Exists(path)) return null;
                    return LocalizationTable.Create(CsvReader.ParseEntries(System.IO.File.ReadAllText(path), path));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[Loc] không đọc được strings.csv: " + e.Message);
                    return null;
                }
            }
        }
#endif

        // ------------------------------------------------------------------ tra chuỗi

        public static bool Has(string key) => Index.Has(key);

        /// <summary>Chuỗi theo khoá ở ngôn ngữ hiện tại (chưa định dạng); false nếu không có khoá.</summary>
        public static bool TryGet(string key, out string text)
        {
            text = Index.Text(key, Language);
            return text != null;
        }

        /// <summary>Chuỗi theo khoá ở ngôn ngữ cho trước (chưa định dạng); null nếu không có khoá.</summary>
        public static string Get(string key, string lang) => Index.Text(key, lang);

        /// <summary>Chuỗi theo khoá ở ngôn ngữ hiện tại; khoá lạ trả lại chính khoá (lộ ra ở test). Có đối số thì định dạng kiểu string.Format.</summary>
        public static string T(string key, params object[] args)
        {
            string s = Index.Text(key, Language);
            if (s == null) return key;
            return args == null || args.Length == 0 ? s : string.Format(CultureInfo.InvariantCulture, s, args);
        }

        /// <summary>
        /// Dịch một chuỗi tiếng Việt viết cứng trong mã sang ngôn ngữ hiện tại (qua bảng vi→en); không có trong bảng thì giữ nguyên.
        /// Dùng ở chỗ gán text: <c>label.text = Loc.Tr("Hồi sinh")</c>; có {n} thì truyền đối số như string.Format.
        /// </summary>
        public static string Tr(string vi, params object[] args)
        {
            string s = vi;
            if (Language == En && vi != null)
            {
                s = Index.TemplateByVi(vi, En) ?? Index.Translate(vi, En);
            }

            if (s == null || args == null || args.Length == 0) return s;
            return string.Format(CultureInfo.InvariantCulture, s, args);
        }

        // ------------------------------------------------------------------ tiện ích kiểm tra

        /// <summary>Chuỗi có ký tự đặc thù tiếng Việt (ă â đ ê ô ơ ư và chữ có dấu thanh); dùng để đếm chuỗi còn sót khi đang ở en.</summary>
        public static bool LooksVietnamese(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
            {
                if (c == 'đ' || c == 'Đ' || c == 'ă' || c == 'Ă' || c == 'ơ' || c == 'Ơ' || c == 'ư' || c == 'Ư') return true;
                if (c >= '\u1EA0' && c <= '\u1EF9') return true;
                if (c == 'â' || c == 'Â' || c == 'ê' || c == 'Ê' || c == 'ô' || c == 'Ô') return true;
                if ("àáãạảèéẹẻẽìíịỉĩòóọỏõùúụủũýỳỵỷỹÀÁÃẠẢÈÉẸẺẼÌÍỊỈĨÒÓỌỎÕÙÚỤỦŨÝỲỴỶỸ".IndexOf(c) >= 0) return true;
            }

            return false;
        }
    }
}
