using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TenTides.Account.Meta;
using TenTides.Localization;
using TenTides.Localization.Bridge;
using TenTides.Voice;
using UnityEngine;

namespace TenTides.Tests.EditMode.LocMeta
{
    /// <summary>
    /// Nền chung cho test chuỗi NGOÀI TRẬN ở ngôn ngữ en. Bảng = strings.csv + mọi Localization/pending/*.csv
    /// (chuỗi mới chưa gộp vẫn được kiểm; không sửa strings.csv). Cuối test trả ngôn ngữ và bảng về như cũ.
    /// </summary>
    public abstract class LocMetaTestBase
    {
        private string _lang;
        private string _metaLang;
        private string _voiceLang;

        [SetUp]
        public void SetUpLoc()
        {
            _lang = Loc.Language;
            _metaLang = MetaText.Language;
            _voiceLang = VoiceText.Language;
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization"));
            var entries = new List<LocEntry>(CsvReader.ParseEntries(File.ReadAllText(Path.Combine(dir, "strings.csv")), "strings.csv"));
            string pending = Path.Combine(dir, "pending");
            if (Directory.Exists(pending))
            {
                foreach (string f in Directory.GetFiles(pending, "*.csv"))
                {
                    entries.AddRange(CsvReader.ParseEntries(File.ReadAllText(f), f));
                }
            }

            Loc.UseTable(LocalizationTable.Create(entries));
            LocalizationBridge.Hook();
            Loc.SetLanguage(Loc.En, persist: false);
        }

        [TearDown]
        public void TearDownLoc()
        {
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
            // Gỡ nối để test khác (vd VoiceLogicTests) thấy lại bảng khai báo riêng như trước.
            LocalizationBridge.Unhook();
            MetaText.Language = _metaLang;
            VoiceText.Language = _voiceLang;
        }

        private readonly List<string> _misses = new List<string>();

        /// <summary>Ghi nhận chuỗi hiển thị ở en còn chữ Việt hoặc rỗng; gom hết rồi báo một lần ở <see cref="AssertNoMisses"/>.</summary>
        protected void AssertEnglish(string shown, string what)
        {
            if (string.IsNullOrEmpty(shown)) _misses.Add(what + ": rỗng");
            else if (Loc.LooksVietnamese(shown)) _misses.Add(what + " vẫn là tiếng Việt: \"" + shown + "\"");
        }

        /// <summary>Gọi cuối mỗi test: liệt kê mọi chuỗi còn sót.</summary>
        protected void AssertNoMisses()
        {
            Assert.IsEmpty(_misses, string.Join("\n", _misses));
        }
    }
}
