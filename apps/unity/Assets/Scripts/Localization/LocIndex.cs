using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace TenTides.Localization
{
    /// <summary>
    /// Chỉ mục tra chuỗi của bảng: theo khoá, theo chuỗi vi/en nguyên văn, theo mẫu có {n} (nhận cả chuỗi đã định dạng sẵn)
    /// và theo dạng CHỮ HOA. Lõi của bộ dịch cây UI: nhận một chuỗi bất kỳ, biết nó thuộc dòng nào và đang ở ngôn ngữ nào.
    /// Thuần C# (không dùng UnityEngine) để test được.
    /// </summary>
    public sealed class LocIndex
    {
        /// <summary>Mẫu chuỗi: phần chữ cố định xen kẽ vị trí {n}. Lits.Length = Args.Length + 1.</summary>
        public sealed class Template
        {
            public string Text;
            public string[] Lits;
            public int[] Args;
            public int LitLength;

            public bool HasArgs => Args.Length > 0;

            public static Template Parse(string text)
            {
                var lits = new List<string>();
                var args = new List<int>();
                var cur = new StringBuilder();
                int i = 0;
                while (i < text.Length)
                {
                    char c = text[i];
                    if (c == '{' && TryBrace(text, i, out int n, out int len))
                    {
                        lits.Add(cur.ToString());
                        cur.Length = 0;
                        args.Add(n);
                        i += len;
                        continue;
                    }

                    cur.Append(c);
                    i++;
                }

                lits.Add(cur.ToString());
                int total = 0;
                foreach (string l in lits) total += l.Length;
                return new Template { Text = text, Lits = lits.ToArray(), Args = args.ToArray(), LitLength = total };
            }

            private static bool TryBrace(string s, int at, out int n, out int len)
            {
                n = 0;
                len = 0;
                int j = at + 1;
                int digits = 0;
                while (j < s.Length && s[j] >= '0' && s[j] <= '9')
                {
                    n = n * 10 + (s[j] - '0');
                    j++;
                    digits++;
                }

                if (digits == 0 || j >= s.Length || s[j] != '}') return false;
                len = j - at + 1;
                return true;
            }

            /// <summary>Khớp văn bản với mẫu; vals[n] nhận phần ứng với {n}. Mẫu có hai {n} liền nhau không khớp được (mơ hồ).</summary>
            public bool TryMatch(string text, string[] vals)
            {
                int n = Args.Length;
                string first = Lits[0];
                string last = Lits[n];
                if (text.Length < first.Length + last.Length + n) return false;
                if (!text.StartsWith(first, StringComparison.Ordinal)) return false;
                if (!text.EndsWith(last, StringComparison.Ordinal)) return false;
                int pos = first.Length;
                int end = text.Length - last.Length;
                for (int k = 1; k < n; k++)
                {
                    int from = pos + 1;
                    if (from > end) return false;
                    int at = text.IndexOf(Lits[k], from, end - from, StringComparison.Ordinal);
                    if (at < 0) return false;
                    int arg = Args[k - 1];
                    if (vals[arg] == null) vals[arg] = text.Substring(pos, at - pos);
                    pos = at + Lits[k].Length;
                }

                if (end - pos < 1) return false;
                int lastArg = Args[n - 1];
                if (vals[lastArg] == null) vals[lastArg] = text.Substring(pos, end - pos);
                return true;
            }

            public string Render(string[] vals)
            {
                if (Args.Length == 0) return Text;
                var sb = new StringBuilder(Text.Length + 16);
                for (int k = 0; k < Lits.Length; k++)
                {
                    sb.Append(Lits[k]);
                    if (k < Args.Length)
                    {
                        int a = Args[k];
                        sb.Append(a < vals.Length && vals[a] != null ? vals[a] : "{" + a.ToString(CultureInfo.InvariantCulture) + "}");
                    }
                }

                return sb.ToString();
            }
        }

        /// <summary>Một dòng của bảng.</summary>
        public sealed class Row
        {
            public string Key;
            public Template Vi;
            public Template En;

            public Template For(string lang) => lang == Loc.En ? En : Vi;
        }

        /// <summary>Kết quả nhận diện một chuỗi: thuộc dòng nào, đang ở ngôn ngữ nào, các đối số đã tách.</summary>
        public sealed class Match
        {
            public Row Row;
            /// <summary>Chuỗi gốc đang ở tiếng Việt (false = đang ở tiếng Anh).</summary>
            public bool FromVi;
            public string[] Vals;
            public bool Upper;
            /// <summary>Chuỗi ghép từ nhiều mảnh (chuỗi nối " · ", tiền tố + giá trị + hậu tố); null nếu là một dòng đơn.</summary>
            public List<Part> Parts;
            public string Lead = "";
            public string Trail = "";
        }

        /// <summary>Một mảnh của chuỗi ghép: chữ giữ nguyên hoặc một kết quả nhận diện.</summary>
        public sealed class Part
        {
            public string Literal;
            public Match Match;
        }

        private static readonly string[] Joints = { " · ", ", " };

        private readonly Dictionary<string, Row> _byKey = new Dictionary<string, Row>(StringComparer.Ordinal);
        private readonly List<Row> _rows = new List<Row>();
        private readonly Dictionary<string, Row> _exactVi = new Dictionary<string, Row>(StringComparer.Ordinal);
        private readonly Dictionary<string, Row> _exactEn = new Dictionary<string, Row>(StringComparer.Ordinal);
        private readonly Dictionary<string, Row> _upperVi = new Dictionary<string, Row>(StringComparer.Ordinal);
        private readonly Dictionary<string, Row> _upperEn = new Dictionary<string, Row>(StringComparer.Ordinal);
        private readonly Dictionary<string, Row> _anyVi = new Dictionary<string, Row>(StringComparer.Ordinal);
        private readonly List<Row> _patternRows = new List<Row>();
        private readonly List<Row> _prefixFrags = new List<Row>();
        private readonly List<Row> _suffixFrags = new List<Row>();
        private readonly Dictionary<string, Match> _cache = new Dictionary<string, Match>(StringComparer.Ordinal);
        private readonly HashSet<string> _noMatch = new HashSet<string>(StringComparer.Ordinal);
        private const int CacheLimit = 2048;
        private int _maxVals;

        public int Count => _rows.Count;
        public IReadOnlyList<Row> Rows => _rows;

        public LocIndex(IEnumerable<LocEntry> entries)
        {
            if (entries == null) return;
            foreach (LocEntry e in entries)
            {
                if (e == null || string.IsNullOrEmpty(e.key) || _byKey.ContainsKey(e.key)) continue;
                var row = new Row { Key = e.key, Vi = Template.Parse(e.vi ?? ""), En = Template.Parse(e.en ?? "") };
                _byKey[e.key] = row;
                _rows.Add(row);
                foreach (int a in row.Vi.Args) if (a > _maxVals) _maxVals = a;
                foreach (int a in row.En.Args) if (a > _maxVals) _maxVals = a;
                if (!_anyVi.ContainsKey(row.Vi.Text)) _anyVi[row.Vi.Text] = row;
                bool same = row.Vi.Text == row.En.Text;
                if (!row.Vi.HasArgs && !row.En.HasArgs)
                {
                    if (!_exactVi.ContainsKey(row.Vi.Text)) _exactVi[row.Vi.Text] = row;
                    if (!_exactEn.ContainsKey(row.En.Text)) _exactEn[row.En.Text] = row;
                    if (IsPrefixFragment(row.Vi.Text) && IsPrefixFragment(row.En.Text)) _prefixFrags.Add(row);
                    if (IsSuffixFragment(row.Vi.Text) && IsSuffixFragment(row.En.Text)) _suffixFrags.Add(row);
                    string uv = row.Vi.Text.ToUpperInvariant();
                    string ue = row.En.Text.ToUpperInvariant();
                    if (!_upperVi.ContainsKey(uv)) _upperVi[uv] = row;
                    if (!_upperEn.ContainsKey(ue)) _upperEn[ue] = row;
                }
                else if (!same && UsablePattern(row.Vi) && UsablePattern(row.En))
                {
                    _patternRows.Add(row);
                }
            }

            // Mẫu có nhiều chữ cố định hơn thử trước (cụ thể hơn thắng).
            _prefixFrags.Sort((a, b) => b.Vi.Text.Length.CompareTo(a.Vi.Text.Length));
            _suffixFrags.Sort((a, b) => b.Vi.Text.Length.CompareTo(a.Vi.Text.Length));
            _patternRows.Sort((a, b) => (b.Vi.LitLength + b.En.LitLength).CompareTo(a.Vi.LitLength + a.En.LitLength));
        }

        /// <summary>Mảnh đầu câu để nối với giá trị phía sau (vd "Mã phòng  ", "Server từ chối: ").</summary>
        private static bool IsPrefixFragment(string t) => t.Length >= 3 && (t[t.Length - 1] == ' ' || t[t.Length - 1] == ':') && t.Trim().Length >= 2;

        /// <summary>Mảnh cuối câu nối sau giá trị (vd ". Gửi cho bạn bè để họ vào.").</summary>
        private static bool IsSuffixFragment(string t) => t.Length >= 4 && (t[0] == '.' || t[0] == ',' || t[0] == ' ' || t[0] == ')' || t[0] == ';') && t.Trim().Length >= 3;

        /// <summary>Mẫu quá ngắn / toàn ký hiệu (vd "{0}/{1}") sẽ khớp bừa nên không dùng để nhận diện.</summary>
        private static bool UsablePattern(Template t)
        {
            if (t.Args.Length == 0) return false;
            if (t.LitLength < 3) return false;
            for (int k = 1; k < t.Lits.Length - 1; k++)
            {
                if (t.Lits[k].Length == 0) return false;
            }

            bool letter = false;
            foreach (string l in t.Lits)
            {
                foreach (char c in l)
                {
                    if (char.IsLetter(c)) { letter = true; break; }
                }
            }

            return letter;
        }

        public bool Has(string key) => key != null && _byKey.ContainsKey(key);

        public Row Get(string key) => key != null && _byKey.TryGetValue(key, out Row r) ? r : null;

        /// <summary>Chuỗi theo khoá và ngôn ngữ (chưa định dạng {n}); null nếu không có khoá.</summary>
        public string Text(string key, string lang)
        {
            Row r = Get(key);
            return r == null ? null : r.For(lang).Text;
        }

        /// <summary>
        /// Mẫu tiếng Việt nguyên văn (có thể còn {n}) → mẫu cùng dòng ở ngôn ngữ đích; null nếu bảng không có.
        /// Dùng cho Loc.Tr: chỗ mã gán chuỗi cứng kèm string.Format.
        /// </summary>
        public string TemplateByVi(string vi, string lang)
        {
            return vi != null && _anyVi.TryGetValue(vi, out Row r) ? r.For(lang).Text : null;
        }

        /// <summary>Nhận diện chuỗi; null nếu không thuộc dòng nào của bảng.</summary>
        public Match Resolve(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (_cache.TryGetValue(text, out Match cached)) return cached;
            if (_noMatch.Contains(text)) return null;
            Match m = ResolveUncached(text);
            if (_cache.Count + _noMatch.Count >= CacheLimit)
            {
                _cache.Clear();
                _noMatch.Clear();
            }

            if (m != null) _cache[text] = m;
            else _noMatch.Add(text);
            return m;
        }

        private Match ResolveUncached(string text)
        {
            Match m = ResolveCore(text);
            if (m != null) return m;

            // Khoảng trắng/xuống dòng ở hai đầu và biểu tượng đầu dòng ("▲ Đột Kích", "⚠ Đứt xích"): nhận diện phần lõi rồi gắn lại.
            int a = 0;
            int b = text.Length;
            while (a < b && (char.IsWhiteSpace(text[a]) || char.GetUnicodeCategory(text[a]) == UnicodeCategory.OtherSymbol)) a++;
            while (b > a && char.IsWhiteSpace(text[b - 1])) b--;
            if (a == 0 && b == text.Length) return ResolveComposite(text);
            if (a == b) return null;
            string core = text.Substring(a, b - a);
            m = ResolveCore(core) ?? ResolveComposite(core);
            if (m == null) return null;
            m.Lead = text.Substring(0, a);
            m.Trail = text.Substring(b);
            return m;
        }

        /// <summary>
        /// Chuỗi mã ghép từ nhiều mảnh mà bảng đã tách riêng: "A · B · C" (mỗi mảnh nhận diện được thì dịch, còn lại giữ nguyên),
        /// hoặc tiền tố + giá trị + hậu tố ("Mã phòng  " + mã, "Đã chép mã phòng " + mã + ". Gửi cho…").
        /// </summary>
        private Match ResolveComposite(string text)
        {
            foreach (string joint in Joints)
            {
                if (text.IndexOf(joint, StringComparison.Ordinal) < 0) continue;
                string[] pieces = text.Split(new[] { joint }, StringSplitOptions.None);
                var parts = new List<Part>();
                bool any = false;
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (i > 0) parts.Add(new Part { Literal = joint });
                    Match pm = pieces[i].Length == 0 ? null : (ResolveCore(pieces[i]) ?? ResolveFragments(pieces[i]));
                    if (pm != null) any = true;
                    parts.Add(pm != null ? new Part { Match = pm } : new Part { Literal = pieces[i] });
                }

                if (any) return new Match { Parts = parts };
            }

            return ResolveFragments(text);
        }

        private Match ResolveFragments(string text)
        {
            Row pre = null;
            bool preVi = true;
            foreach (Row r in _prefixFrags)
            {
                if (text.Length > r.Vi.Text.Length && text.StartsWith(r.Vi.Text, StringComparison.Ordinal)) { pre = r; preVi = true; break; }
                if (text.Length > r.En.Text.Length && text.StartsWith(r.En.Text, StringComparison.Ordinal)) { pre = r; preVi = false; break; }
            }

            string rest = pre == null ? text : text.Substring((preVi ? pre.Vi.Text : pre.En.Text).Length);
            Row suf = null;
            bool sufVi = true;
            foreach (Row r in _suffixFrags)
            {
                if (rest.Length > r.Vi.Text.Length && rest.EndsWith(r.Vi.Text, StringComparison.Ordinal)) { suf = r; sufVi = true; break; }
                if (rest.Length > r.En.Text.Length && rest.EndsWith(r.En.Text, StringComparison.Ordinal)) { suf = r; sufVi = false; break; }
            }

            if (pre == null && suf == null) return null;
            string mid = suf == null ? rest : rest.Substring(0, rest.Length - (sufVi ? suf.Vi.Text : suf.En.Text).Length);
            var parts = new List<Part>();
            if (pre != null) parts.Add(new Part { Match = new Match { Row = pre, FromVi = preVi } });
            if (mid.Length > 0)
            {
                Match mm = ResolveCore(mid);
                parts.Add(mm != null ? new Part { Match = mm } : new Part { Literal = mid });
            }

            if (suf != null) parts.Add(new Part { Match = new Match { Row = suf, FromVi = sufVi } });
            return new Match { Parts = parts };
        }

        private Match ResolveCore(string text)
        {
            if (_exactVi.TryGetValue(text, out Row row)) return new Match { Row = row, FromVi = true };
            if (_exactEn.TryGetValue(text, out row)) return new Match { Row = row, FromVi = false };

            bool letters = false;
            foreach (char c in text)
            {
                if (char.IsLetter(c)) { letters = true; break; }
            }

            if (!letters) return null;

            if (_patternRows.Count > 0)
            {
                foreach (Row p in _patternRows)
                {
                    var vals = new string[_maxVals + 1];
                    if (p.Vi.TryMatch(text, vals)) return new Match { Row = p, FromVi = true, Vals = vals };
                    vals = new string[_maxVals + 1];
                    if (p.En.TryMatch(text, vals)) return new Match { Row = p, FromVi = false, Vals = vals };
                }
            }

            string up = text.ToUpperInvariant();
            if (up == text)
            {
                if (_upperVi.TryGetValue(up, out row)) return new Match { Row = row, FromVi = true, Upper = true };
                if (_upperEn.TryGetValue(up, out row)) return new Match { Row = row, FromVi = false, Upper = true };
            }

            return null;
        }

        /// <summary>Dựng chuỗi của một kết quả nhận diện ở ngôn ngữ đích.</summary>
        public string Render(Match m, string lang)
        {
            if (m.Parts != null)
            {
                var sb = new StringBuilder();
                foreach (Part p in m.Parts) sb.Append(p.Match != null ? Render(p.Match, lang) : p.Literal);
                string joined = sb.ToString();
                if (m.Upper) joined = joined.ToUpperInvariant();
                return m.Lead.Length == 0 && m.Trail.Length == 0 ? joined : m.Lead + joined + m.Trail;
            }

            Template t = m.Row.For(lang);
            string s;
            if (m.Vals == null)
            {
                s = t.Text;
            }
            else
            {
                // Đối số là chuỗi nguyên văn trong bảng (vd tên xe) thì dịch theo, chỉ một cấp.
                var vals = new string[m.Vals.Length];
                for (int k = 0; k < vals.Length; k++)
                {
                    string v = m.Vals[k];
                    vals[k] = v == null ? null : TranslateExact(v, lang);
                }

                s = t.Render(vals);
            }

            if (m.Upper) s = s.ToUpperInvariant();
            return m.Lead.Length == 0 && m.Trail.Length == 0 ? s : m.Lead + s + m.Trail;
        }

        private string TranslateExact(string v, string lang)
        {
            Row r;
            if (lang == Loc.En)
            {
                if (_exactVi.TryGetValue(v, out r)) return r.En.Text;
            }
            else if (_exactEn.TryGetValue(v, out r))
            {
                return r.Vi.Text;
            }

            return v;
        }

        /// <summary>Dịch một chuỗi bất kỳ sang ngôn ngữ đích; không thuộc bảng thì giữ nguyên.</summary>
        public string Translate(string text, string lang)
        {
            Match m = Resolve(text);
            return m == null ? text : Render(m, lang);
        }
    }
}
