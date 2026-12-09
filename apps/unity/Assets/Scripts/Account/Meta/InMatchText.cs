// Chuỗi giao diện của phần meta trong trận (bảng điểm cuối trận, băng rôn kẻ hạ mình, nút Kho Quân Nhu ở sảnh phòng), vi và en.
// Chuỗi MỚI chưa có trong Localization/strings.csv nằm ở Localization/pending/skins-ingame.csv (cùng header key,vi,en,source), sinh từ bảng này
// bằng SkinsStringsExport.Write (Editor); test so khớp hai bên. Cặp vi+en đã có ở strings.csv thì dùng lại khoá cũ (Reused = true, không vào pending).
// Ngôn ngữ theo MetaText.Language.
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace TenTides.Account.Meta
{
    public static class InMatchText
    {
        public sealed class Entry
        {
            public string Key, Vi, En;
            /// <summary>Dòng trong InMatchText.cs nơi chuỗi được khai báo (cột source của CSV).</summary>
            public int Line;
            /// <summary>Đã có y nguyên (cùng khoá, vi, en) trong strings.csv: không ghi vào pending.</summary>
            public bool Reused;
        }

        public const string SourceFile = "apps/unity/Assets/Scripts/Account/Meta/InMatchText.cs";

        private static readonly Dictionary<string, Entry> ByKey = new Dictionary<string, Entry>();
        private static readonly List<Entry> Ordered = new List<Entry>();

        static InMatchText()
        {
            // Bảng cuối trận (thứ tự cột như bản web: # · Người chơi · Hạ · Trợ · Gục · Cứ điểm · Hỗ trợ · Điểm).
            E("match.mvp.kills", "MVP Hạ gục", "Kills MVP");
            E("match.mvp.captures", "MVP Chiếm cứ điểm", "Captures MVP");
            E("match.mvp.support", "MVP Hỗ trợ", "Support MVP");
            E("match.mvp.valueCaptures", "{0} lần chiếm", "{0} captures");
            E("match.mvp.valueSupport", "{0} lượt hỗ trợ", "{0} support actions");
            E("match.mvp.none", "Chưa ai đạt", "Nobody yet");
            E("match.mvp.line", "{0} hạ · {1} trợ giúp · {2} gục", "{0} K · {1} A · {2} D");
            E("match.row.bot", "Máy", "Bot");
            E("match.row.guest", "Khách", "Guest");
            E("match.col.kills", "Hạ", "K");
            E("match.col.assists", "Trợ", "A");
            E("match.col.deaths", "Gục", "D");
            E("match.col.captures", "Cứ điểm", "Caps");
            E("match.col.support", "Hỗ trợ", "Supp");
            R("match.summary.score", "Điểm", "Score");
            E("match.col.place", "#", "#");
            E("match.summary.showAll", "Xem cả {0} người", "Show all {0} players");
            E("match.summary.collapse", "Thu gọn", "Collapse");
            E("lobby.armory.title", "Kho Quân Nhu (Gunsmith)", "Armory (Gunsmith)");
            E("lobby.armory.sub", "Tháo lắp ống ngắm, nòng, băng đạn, sơn skin", "Swap sights, muzzles, mags, skin paint");
            // Dùng lại khoá đã có trong strings.csv.
            R("hud.battle.kills", "{0} hạ gục", "{0} kills");
            R("lobby.player.players", "Người chơi", "Players");
            R("common.label.team", "Đội", "Team");
        }

        /// <summary>Mọi chuỗi theo thứ tự khai báo (gồm cả chuỗi dùng lại).</summary>
        public static IReadOnlyList<Entry> All => Ordered;

        public static bool Has(string key) => ByKey.ContainsKey(key);

        /// <summary>Chuỗi theo khoá (khoá lạ thì trả lại chính khoá). Có đối số thì định dạng kiểu string.Format.</summary>
        public static string T(string key, params object[] args)
        {
            if (!ByKey.TryGetValue(key, out Entry e)) return key;
            string s = MetaText.Language == "en" ? e.En : e.Vi;
            return args == null || args.Length == 0 ? s : string.Format(CultureInfo.InvariantCulture, s, args);
        }

        private static void E(string key, string vi, string en, [CallerLineNumber] int line = 0)
        {
            Add(new Entry { Key = key, Vi = vi, En = en, Line = line });
        }

        private static void R(string key, string vi, string en, [CallerLineNumber] int line = 0)
        {
            Add(new Entry { Key = key, Vi = vi, En = en, Line = line, Reused = true });
        }

        private static void Add(Entry e)
        {
            ByKey[e.Key] = e;
            Ordered.Add(e);
        }
    }
}
