using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Localization
{
    /// <summary>Một dòng của bảng chuỗi (khớp cột key,vi,en,source của Localization/strings.csv).</summary>
    [Serializable]
    public sealed class LocEntry
    {
        public string key;
        public string vi;
        public string en;
        /// <summary>Tệp:dòng nơi chuỗi tiếng Việt gốc nằm trong mã/UXML.</summary>
        public string source;

        public LocEntry() { }

        public LocEntry(string key, string vi, string en, string source = "")
        {
            this.key = key;
            this.vi = vi;
            this.en = en;
            this.source = source;
        }
    }

    /// <summary>
    /// Bảng chuỗi vi/en đóng vào bản build. Asset được sinh từ Localization/strings.csv (và pending/*.csv) bằng
    /// công cụ Editor (menu TenTides/Localization), test EditMode kiểm asset khớp CSV; runtime chỉ đọc asset này.
    /// </summary>
    public sealed class LocalizationTable : ScriptableObject
    {
        /// <summary>Đường dẫn Resources (không có đuôi).</summary>
        public const string ResourcePath = "Localization/LocalizationTable";

        /// <summary>Đường dẫn asset trong dự án (chỉ Editor dùng).</summary>
        public const string AssetPath = "Assets/Scripts/Localization/Resources/Localization/LocalizationTable.asset";

        [SerializeField] private LocEntry[] entries = Array.Empty<LocEntry>();

        public IReadOnlyList<LocEntry> Entries => entries;

        /// <summary>Dựng bảng trong bộ nhớ (test, công cụ Editor).</summary>
        public static LocalizationTable Create(IEnumerable<LocEntry> source)
        {
            var t = CreateInstance<LocalizationTable>();
            t.entries = new List<LocEntry>(source).ToArray();
            return t;
        }
    }
}
