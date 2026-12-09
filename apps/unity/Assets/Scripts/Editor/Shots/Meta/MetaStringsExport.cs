// Ghi bảng chuỗi mới của các màn meta ra Localization/pending/meta-ui.csv (header key,vi,en,source) cho Claude gộp vào strings.csv.
// Nguồn duy nhất là MetaText; test MetaTextTests so tệp này với bảng trong mã.
// Chạy: unity_exec.sh <worktree> TenTides.EditorTools.Shots.MetaStringsExport.Write
using System.IO;
using System.Text;
using TenTides.Account.Meta;
using UnityEngine;

namespace TenTides.EditorTools.Shots
{
    public static class MetaStringsExport
    {
        /// <summary>Đường dẫn tệp CSV chờ gộp (trong thư mục Localization cạnh Assets).</summary>
        public static string PendingPath() => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Localization", "pending", "meta-ui.csv"));

        public static string Build()
        {
            var sb = new StringBuilder();
            sb.Append("key,vi,en,source\n");
            foreach (MetaText.Entry e in MetaText.All)
                sb.Append(Field(e.Key)).Append(',').Append(Field(e.Vi)).Append(',').Append(Field(e.En)).Append(',').Append(Field(MetaText.SourceFile + ":" + e.Line)).Append('\n');
            return sb.ToString();
        }

        public static void Write()
        {
            string path = PendingPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, Build(), new UTF8Encoding(false));
            Debug.Log("[MetaStringsExport] " + MetaText.All.Count + " chuỗi -> " + path);
        }

        /// <summary>Ô CSV: bọc nháy kép khi có dấu phẩy, nháy kép hoặc xuống dòng.</summary>
        public static string Field(string s)
        {
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
