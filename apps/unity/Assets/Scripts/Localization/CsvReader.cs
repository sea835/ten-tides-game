using System;
using System.Collections.Generic;

namespace TenTides.Localization
{
    /// <summary>
    /// Đọc CSV theo RFC 4180 (trường trong nháy kép, "" là một nháy, CRLF hoặc LF). Cùng luật với scripts/unity/check-strings.ts.
    /// </summary>
    public static class CsvReader
    {
        public static readonly string[] Header = { "key", "vi", "en", "source" };

        /// <summary>Tách văn bản CSV thành các dòng; ném FormatException nếu có BOM, nháy lệch hoặc thiếu nháy đóng.</summary>
        public static List<string[]> Parse(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (text.Length > 0 && text[0] == '\uFEFF') throw new FormatException("CSV có BOM UTF-8; cần lưu không BOM");
            var rows = new List<string[]>();
            var row = new List<string>();
            var field = new System.Text.StringBuilder();
            bool quoted = false;
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            field.Append('"');
                            i += 2;
                            continue;
                        }

                        quoted = false;
                        i++;
                        continue;
                    }

                    field.Append(c);
                    i++;
                    continue;
                }

                if (c == '"')
                {
                    if (field.Length != 0) throw new FormatException("dòng " + (rows.Count + 1) + ": dấu nháy nằm giữa trường không nháy");
                    quoted = true;
                    i++;
                }
                else if (c == ',')
                {
                    row.Add(field.ToString());
                    field.Length = 0;
                    i++;
                }
                else if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    row.Add(field.ToString());
                    rows.Add(row.ToArray());
                    row.Clear();
                    field.Length = 0;
                    i += 2;
                }
                else if (c == '\n')
                {
                    row.Add(field.ToString());
                    rows.Add(row.ToArray());
                    row.Clear();
                    field.Length = 0;
                    i++;
                }
                else
                {
                    field.Append(c);
                    i++;
                }
            }

            if (quoted) throw new FormatException("CSV thiếu dấu nháy đóng");
            if (field.Length != 0 || row.Count > 0)
            {
                row.Add(field.ToString());
                rows.Add(row.ToArray());
            }

            return rows;
        }

        /// <summary>Đọc CSV có header key,vi,en,source thành các <see cref="LocEntry"/>.</summary>
        public static List<LocEntry> ParseEntries(string text, string origin = "csv")
        {
            List<string[]> rows = Parse(text);
            if (rows.Count == 0 || string.Join(",", rows[0]) != string.Join(",", Header))
            {
                throw new FormatException(origin + ": header sai, cần " + string.Join(",", Header));
            }

            var list = new List<LocEntry>(rows.Count - 1);
            for (int r = 1; r < rows.Count; r++)
            {
                string[] f = rows[r];
                if (f.Length != Header.Length) throw new FormatException(origin + " dòng " + (r + 1) + ": có " + f.Length + " cột, cần " + Header.Length);
                list.Add(new LocEntry(f[0], f[1], f[2], f[3]));
            }

            return list;
        }

        /// <summary>Ghi một trường CSV (thêm nháy khi có dấu phẩy, nháy hoặc xuống dòng).</summary>
        public static string Quote(string s)
        {
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
