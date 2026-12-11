// Bảng vinh danh cuối trận: ba thẻ MVP (Hạ gục, Chiếm cứ điểm, Hỗ trợ) với thẻ tên, huy hiệu, quân hàm của người được vinh danh,
// rồi bảng điểm đầy đủ có phù hiệu quân hàm cạnh tên. Dữ liệu từ MatchSummaryMessage (rank, card, emblem của từng dòng).
// Chiến trường 100 người: mặc định 12 dòng đầu (cộng dòng của mình), bấm nút để xem hết. Kiểu dáng đặt trực tiếp (không phụ thuộc USS của HUD)
// nhưng dùng thêm lớp m-entry / m-cell / me của HUD trận để ăn theo font, màu hàng của mình.
// Kiểu tactical (UI-GAME-HUD): cột MVP, dải XP trận, chấm phe dùng lớp USS của BattleHud.uss (tt-frame, tt-mvp-col, tt-xp-strip,
// tt-dot-blue/red/none → var(--tt-friend/enemy/neutral)); khung vát do TenTides.UI gắn qua sự kiện Rebuilt (assembly này không tham chiếu UI).
// TS: apps/client/src/progress/MatchShowcase.tsx dòng 19–138 (MvpCard, MatchShowcase); XP trận: apps/client/src/progress/VictoryPodium.tsx dòng 121–131,
// apps/client/src/progress/matchXp.ts dòng 1–19.
using System;
using System.Collections.Generic;
using System.Globalization;
using TenTides.Core.Meta;
using TenTides.Core.Protocol;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class MatchSummaryView
    {
        public const int RowLimit = 12;
        private const string BotPrefix = "🤖 ";


        private readonly VisualElement _host;
        private readonly List<CallingCardElement> _mvpCards = new List<CallingCardElement>();
        private MatchSummaryMessage _msg;
        private string _me = "";
        private bool _all;
        private int _matchXp;
        private int _matchXpRank;

        /// <summary>Phát sau mỗi lần dựng lại (MatchFlow gắn khung vát + tô màu phe cho phần tử mới).</summary>
        public event Action Rebuilt;

        /// <summary>Tổng XP trận này của mình (0 với khách/máy), hiện ở dải XP đầu bảng.</summary>
        public int MatchXp => _matchXp;

        public MatchSummaryView(VisualElement host)
        {
            _host = host;
            MetaUi.ApplyStyle(host);
        }

        /// <summary>Thẻ MVP đã dựng, theo thứ tự trên bục (cho test).</summary>
        public IReadOnlyList<CallingCardElement> MvpCards => _mvpCards;

        /// <summary>Số dòng người chơi đang hiện trong bảng.</summary>
        public int RowCount { get; private set; }

        /// <summary>Số phù hiệu quân hàm đang vẽ trong bảng (dòng có quân hàm > 0).</summary>
        public int BadgeCount { get; private set; }

        public bool ShowAll => _all;

        /// <summary>Tên không có biểu tượng máy ở đầu (bản web: replace("🤖 ", "")).</summary>
        public static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            return name.StartsWith(BotPrefix) ? name.Substring(BotPrefix.Length) : name;
        }

        /// <summary>Dựng lại theo bảng tổng kết; myId để tô dòng của mình.</summary>
        public void Set(MatchSummaryMessage msg, string myId)
        {
            _msg = msg;
            _me = myId ?? "";
            Rebuild();
        }

        /// <summary>
        /// XP trận này (message xp: trường match) và quân hàm hiện tại của mình; dựng lại nếu đang có bảng.
        /// Cả hai bằng 0 (khách) thì dải XP chỉ nhắc đăng nhập.
        /// </summary>
        public void SetMatchXp(int total, int rank)
        {
            total = Math.Max(0, total);
            if (total == _matchXp && rank == _matchXpRank) return;
            _matchXp = total;
            _matchXpRank = rank;
            if (_msg != null) Rebuild();
        }

        public void SetShowAll(bool all)
        {
            if (_all == all) return;
            _all = all;
            Rebuild();
        }

        private void Rebuild()
        {
            _host.Clear();
            _mvpCards.Clear();
            RowCount = 0;
            BadgeCount = 0;
            if (_msg == null || _msg.rows == null) return;

            _host.Add(XpStrip());
            bool war = _msg.mode == "war";
            bool teams = war || _msg.mode == "squad";

            // Bục: MVP Hạ gục ở giữa, Chiếm cứ điểm bên trái, Hỗ trợ bên phải (chỉ chiến trường có cứ điểm).
            var podium = new VisualElement { name = "mvp-podium" };
            podium.style.flexDirection = FlexDirection.Row;
            podium.style.alignItems = Align.FlexEnd;
            podium.style.marginBottom = 10;
            string[] order = war ? new[] { "captures", "kills", "support" } : new[] { "kills", "support" };
            foreach (string kind in order)
            {
                MatchSummaryMessage.MvpEntry e = FindMvp(kind);
                MatchSummaryMessage.MatchSummaryRow row = e != null ? FindRow(e.id) : null;
                podium.Add(MvpColumn(kind, row, e != null ? e.value : 0, kind == "kills"));
            }

            _host.Add(podium);
            _host.Add(Table(war, teams));
            if (_msg.rows.Length > RowLimit)
            {
                Button more = MetaUi.B(_all ? InMatchText.T("match.summary.collapse") : InMatchText.T("match.summary.showAll", _msg.rows.Length), () => SetShowAll(!_all), "m-btn");
                more.name = "mvp-more";
                more.style.alignSelf = Align.FlexStart;
                more.style.marginTop = 6;
                _host.Add(more);
            }

            Rebuilt?.Invoke();
        }

        /// <summary>Chuỗi mới của màn cuối (khoá hud.tac.*, pending/ui-game-hud.csv): tra bảng, chưa có thì chữ dự phòng theo ngôn ngữ.</summary>
        private static string Text(string key, string vi, string en, params object[] args)
        {
            string f = Loc.TryGet(key, out string t) ? t : MetaText.Language == "en" ? en : vi;
            return args == null || args.Length == 0 ? f : string.Format(CultureInfo.InvariantCulture, f, args);
        }

        /// <summary>"+1,250 XP" (dấu phẩy nghìn kiểu máy, giống "+{0} XP" của dòng XP trong trận).</summary>
        public static string XpValueText(int xp) => "+" + xp.ToString("N0", CultureInfo.InvariantCulture) + " XP";

        /// <summary>Dải "XP TRẬN NÀY  +1,250 XP" kèm phù hiệu và tên quân hàm; khách thì nhắc đăng nhập.</summary>
        private VisualElement XpStrip()
        {
            var strip = new VisualElement { name = "match-xp", pickingMode = PickingMode.Ignore };
            strip.AddToClassList("tt-xp-strip");
            strip.AddToClassList("tt-frame");
            var badge = new RankBadgeElement(_matchXpRank, 26f) { name = "match-xp-badge" };
            badge.style.marginRight = 10;
            strip.Add(badge);
            Label cap = MetaUi.L(Text("hud.tac.matchXp", "XP TRẬN NÀY", "MATCH XP"), "tt-xp-cap");
            strip.Add(cap);
            bool guest = _matchXp <= 0 && _matchXpRank <= 0;
            Label val = MetaUi.L(guest ? Text("hud.tac.matchXpGuest", "Đăng nhập để nhận XP và lên quân hàm", "Sign in to earn XP and rank up") : XpValueText(_matchXp),
                guest ? "tt-xp-hint" : "tt-xp-value");
            val.name = "match-xp-value";
            if (!guest) val.AddToClassList("tt-num");
            strip.Add(val);
            RankDef d = Ranks.RankDefOf(_matchXpRank);
            if (d != null)
            {
                Label rn = MetaUi.L(MetaText.RankName(d).ToUpperInvariant(), "tt-xp-rank");
                rn.name = "match-xp-rank";
                strip.Add(rn);
            }

            return strip;
        }

        private MatchSummaryMessage.MvpEntry FindMvp(string kind)
        {
            if (_msg.mvp == null) return null;
            foreach (MatchSummaryMessage.MvpEntry e in _msg.mvp)
                if (e != null && e.kind == kind) return e;
            return null;
        }

        private MatchSummaryMessage.MatchSummaryRow FindRow(string id)
        {
            foreach (MatchSummaryMessage.MatchSummaryRow r in _msg.rows)
                if (r != null && r.id == id) return r;
            return null;
        }

        private VisualElement MvpColumn(string kind, MatchSummaryMessage.MatchSummaryRow row, double value, bool tall)
        {
            var col = new VisualElement { name = "mvp-" + kind };
            col.AddToClassList("tt-mvp-col");
            col.AddToClassList("tt-frame");
            if (tall) col.AddToClassList("tall");

            Label title = MetaUi.L(InMatchText.T("match.mvp." + kind).ToUpperInvariant(), "tt-mvp-title");
            col.Add(title);

            if (row == null)
            {
                Label none = MetaUi.L(InMatchText.T("match.mvp.none"));
                none.style.opacity = 0.6f;
                none.style.marginTop = 10;
                none.style.marginBottom = 10;
                col.Add(none);
                return col;
            }

            var card = new CallingCardElement(CardSize.Small) { name = "mvp-card-" + kind };
            card.style.width = Length.Percent(100);
            card.Set(row.card, row.emblem, CleanName(row.name), (int)row.rank, null, row.bot ? InMatchText.T("match.row.bot") : row.rank > 0 ? null : InMatchText.T("match.row.guest"));
            col.Add(card);
            _mvpCards.Add(card);

            string v = ((int)value).ToString();
            Label val = MetaUi.L(kind == "kills" ? InMatchText.T("hud.battle.kills", v) : InMatchText.T(kind == "captures" ? "match.mvp.valueCaptures" : "match.mvp.valueSupport", v), "tt-mvp-value");
            col.Add(val);

            Label line = MetaUi.L(InMatchText.T("match.mvp.line", (int)row.kills, (int)row.assists, (int)row.deaths), "tt-mvp-line");
            col.Add(line);
            return col;
        }

        private VisualElement Table(bool war, bool teams)
        {
            var table = new VisualElement { name = "mvp-table" };
            table.style.flexDirection = FlexDirection.Column;
            table.Add(Header(war));

            int mine = -1;
            for (int i = 0; i < _msg.rows.Length; i++)
                if (_msg.rows[i] != null && _msg.rows[i].id == _me) mine = i;

            for (int i = 0; i < _msg.rows.Length; i++)
            {
                MatchSummaryMessage.MatchSummaryRow r = _msg.rows[i];
                if (r == null || !(_all || i < RowLimit || i == mine)) continue;
                table.Add(Row(r, i + 1, war, teams));
                RowCount++;
            }

            return table;
        }

        private VisualElement Header(bool war)
        {
            VisualElement row = EntryRow(false);
            row.name = "mvp-head";
            row.AddToClassList("tt-sum-head");
            row.Add(Cell(InMatchText.T("match.col.place"), 34f, true, false));
            VisualElement name = Cell(InMatchText.T("lobby.player.players"), 0f, true, false);
            name.style.flexGrow = 1;
            row.Add(name);
            row.Add(Cell(InMatchText.T("match.col.kills"), 52f, true));
            row.Add(Cell(InMatchText.T("match.col.assists"), 52f, true));
            row.Add(Cell(InMatchText.T("match.col.deaths"), 52f, true));
            if (war) row.Add(Cell(InMatchText.T("match.col.captures"), 70f, true));
            row.Add(Cell(InMatchText.T("match.col.support"), 62f, true));
            row.Add(Cell(InMatchText.T("match.summary.score"), 62f, true));
            return row;
        }

        private VisualElement Row(MatchSummaryMessage.MatchSummaryRow r, int place, bool war, bool teams)
        {
            VisualElement row = EntryRow(r.id == _me);
            row.name = "mvp-row-" + r.id;
            row.Add(Cell(place.ToString(), 34f, false, false));

            var nameCell = new VisualElement { pickingMode = PickingMode.Ignore };
            nameCell.style.flexDirection = FlexDirection.Row;
            nameCell.style.alignItems = Align.Center;
            nameCell.style.flexGrow = 1;
            nameCell.style.flexBasis = 0;
            nameCell.style.overflow = Overflow.Hidden;
            if (teams && !string.IsNullOrEmpty(r.team))
            {
                // Vạch phe: màu từ biến USS --tt-friend / --tt-enemy / --tt-neutral (chế độ mù màu ghi đè được).
                var dot = new VisualElement { name = "team-dot", pickingMode = PickingMode.Ignore };
                dot.AddToClassList("tt-team-dot");
                dot.AddToClassList(r.team == "blue" ? "tt-dot-blue" : r.team == "red" ? "tt-dot-red" : "tt-dot-none");
                nameCell.Add(dot);
            }

            var badge = new RankBadgeElement((int)r.rank, 15f) { name = "rank-badge" };
            badge.style.marginRight = 6;
            nameCell.Add(badge);
            if (r.rank > 0) BadgeCount++;
            Label name = MetaUi.L(CleanName(r.name ?? r.id));
            name.AddToClassList("m-cell");
            name.style.overflow = Overflow.Hidden;
            nameCell.Add(name);
            if (IsMvp(r.id))
            {
                Label tag = MetaUi.L("MVP", "tt-mvp-tag");
                tag.name = "mvp-tag";
                nameCell.Add(tag);
            }

            row.Add(nameCell);
            row.Add(Cell(((int)r.kills).ToString(), 52f, false));
            row.Add(Cell(((int)r.assists).ToString(), 52f, false));
            row.Add(Cell(((int)r.deaths).ToString(), 52f, false));
            if (war) row.Add(Cell(((int)r.captures).ToString(), 70f, false));
            row.Add(Cell(((int)r.support).ToString(), 62f, false));
            Label score = Cell(((int)r.score).ToString(), 62f, false);
            score.AddToClassList("tt-score");
            row.Add(score);
            return row;
        }

        private bool IsMvp(string id)
        {
            if (_msg.mvp == null) return false;
            foreach (MatchSummaryMessage.MvpEntry e in _msg.mvp)
                if (e != null && e.id == id) return true;
            return false;
        }

        private static VisualElement EntryRow(bool me)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("m-entry");
            if (me) row.AddToClassList("me");
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.minHeight = 24;
            return row;
        }

        private static Label Cell(string text, float width, bool head, bool center = true)
        {
            Label l = MetaUi.L(head ? text.ToUpperInvariant() : text, "m-cell");
            if (width > 0f) l.style.width = width;
            l.style.flexShrink = 0;
            // Cột số canh phải (font số); cột chữ canh trái.
            l.style.unityTextAlign = center ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            if (center && !head) l.AddToClassList("tt-num");
            if (head) l.AddToClassList("tt-col-head");
            return l;
        }
    }
}
