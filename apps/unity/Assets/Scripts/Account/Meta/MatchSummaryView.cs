// Bảng vinh danh cuối trận: ba thẻ MVP (Hạ gục, Chiếm cứ điểm, Hỗ trợ) với thẻ tên, huy hiệu, quân hàm của người được vinh danh,
// rồi bảng điểm đầy đủ có phù hiệu quân hàm cạnh tên. Dữ liệu từ MatchSummaryMessage (rank, card, emblem của từng dòng).
// Chiến trường 100 người: mặc định 12 dòng đầu (cộng dòng của mình), bấm nút để xem hết. Kiểu dáng đặt trực tiếp (không phụ thuộc USS của HUD)
// nhưng dùng thêm lớp m-entry / m-cell / me của HUD trận để ăn theo font, màu hàng của mình.
// TS: apps/client/src/progress/MatchShowcase.tsx dòng 19–138 (MvpCard, MatchShowcase)
using System.Collections.Generic;
using TenTides.Core.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class MatchSummaryView
    {
        public const int RowLimit = 12;
        private const string BotPrefix = "🤖 ";

        private static readonly Color TeamBlue = new Color(0.184f, 0.42f, 1f);
        private static readonly Color TeamRed = new Color(0.878f, 0.2f, 0.169f);
        private static readonly Color TeamNone = new Color(0.6f, 0.667f, 0.667f);

        private readonly VisualElement _host;
        private readonly List<CallingCardElement> _mvpCards = new List<CallingCardElement>();
        private MatchSummaryMessage _msg;
        private string _me = "";
        private bool _all;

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
            col.style.flexGrow = 1;
            col.style.flexBasis = 0;
            col.style.marginRight = 8;
            col.style.paddingTop = tall ? 10 : 4;
            col.style.paddingBottom = 6;
            col.style.paddingLeft = col.style.paddingRight = 6;
            col.style.borderTopLeftRadius = col.style.borderTopRightRadius = 8;
            col.style.borderTopWidth = 2;
            col.style.borderTopColor = tall ? new Color(1f, 0.82f, 0.3f, 0.9f) : new Color(1f, 1f, 1f, 0.25f);
            col.style.backgroundColor = new Color(1f, 1f, 1f, tall ? 0.07f : 0.04f);

            Label title = MetaUi.L(InMatchText.T("match.mvp." + kind));
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 13;
            title.style.marginBottom = 4;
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
            Label val = MetaUi.L(kind == "kills" ? InMatchText.T("hud.battle.kills", v) : InMatchText.T(kind == "captures" ? "match.mvp.valueCaptures" : "match.mvp.valueSupport", v));
            val.style.fontSize = 15;
            val.style.unityFontStyleAndWeight = FontStyle.Bold;
            val.style.marginTop = 6;
            col.Add(val);

            Label line = MetaUi.L(InMatchText.T("match.mvp.line", (int)row.kills, (int)row.assists, (int)row.deaths));
            line.style.fontSize = 11;
            line.style.opacity = 0.75f;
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
                var dot = new VisualElement { name = "team-dot", pickingMode = PickingMode.Ignore };
                dot.style.width = dot.style.height = 8;
                dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = 4;
                dot.style.marginRight = 6;
                dot.style.backgroundColor = r.team == "blue" ? TeamBlue : r.team == "red" ? TeamRed : TeamNone;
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
                Label tag = MetaUi.L("MVP");
                tag.name = "mvp-tag";
                tag.style.fontSize = 10;
                tag.style.unityFontStyleAndWeight = FontStyle.Bold;
                tag.style.color = new Color(0.1f, 0.08f, 0f);
                tag.style.backgroundColor = new Color(1f, 0.82f, 0.3f);
                tag.style.borderTopLeftRadius = tag.style.borderTopRightRadius = tag.style.borderBottomLeftRadius = tag.style.borderBottomRightRadius = 3;
                tag.style.paddingLeft = tag.style.paddingRight = 4;
                tag.style.marginLeft = 6;
                nameCell.Add(tag);
            }

            row.Add(nameCell);
            row.Add(Cell(((int)r.kills).ToString(), 52f, false));
            row.Add(Cell(((int)r.assists).ToString(), 52f, false));
            row.Add(Cell(((int)r.deaths).ToString(), 52f, false));
            if (war) row.Add(Cell(((int)r.captures).ToString(), 70f, false));
            row.Add(Cell(((int)r.support).ToString(), 62f, false));
            Label score = Cell(((int)r.score).ToString(), 62f, false);
            score.style.unityFontStyleAndWeight = FontStyle.Bold;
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
            Label l = MetaUi.L(text, "m-cell");
            if (width > 0f) l.style.width = width;
            l.style.flexShrink = 0;
            l.style.unityTextAlign = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            if (head)
            {
                l.style.unityFontStyleAndWeight = FontStyle.Bold;
                l.style.opacity = 0.7f;
            }

            return l;
        }
    }
}
