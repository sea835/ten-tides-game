// Ghi Localization/pending/skins-ingame.csv từ bảng InMatchText (chỉ chuỗi MỚI; chuỗi dùng lại khoá cũ không vào). Header key,vi,en,source.
// Chạy: unity_exec.sh <worktree> TenTides.EditorTools.Shots.SkinsStringsExport.Write
using System.IO;
using System.Text;
using TenTides.Account.Meta;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    public static class SkinsStringsExport
    {
        /// <summary>Trường CSV theo RFC 4180: có dấu phẩy, nháy, xuống dòng thì bọc nháy kép.</summary>
        public static string Csv(string s)
        {
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public static string Build()
        {
            var sb = new StringBuilder("key,vi,en,source\n");
            foreach (InMatchText.Entry e in InMatchText.All)
            {
                if (e.Reused) continue;
                sb.Append(e.Key).Append(',').Append(Csv(e.Vi)).Append(',').Append(Csv(e.En)).Append(',').Append(InMatchText.SourceFile).Append(':').Append(e.Line).Append('\n');
            }

            return sb.ToString();
        }

        public static void Write()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization", "pending"));
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "skins-ingame.csv"), Build(), new UTF8Encoding(false));
            Debug.Log("[SkinsStringsExport] đã ghi " + Path.Combine(dir, "skins-ingame.csv"));
        }
    }
}
