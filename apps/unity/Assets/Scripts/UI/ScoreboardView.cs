using System;
using System.Collections.Generic;
using TenTides.Account.Meta;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>Một dòng bảng điểm Tab (MatchFlow chuyển từ ScoreRow của Game).</summary>
    public struct ScoreboardRowData
    {
        public string Id;
        public string Name;
        /// <summary>"blue" / "red" / rỗng (solo).</summary>
        public string Team;
        public string ClassName;
        public int Kills;
        public bool Alive;
        public bool IsMe;
        public int Rank;
        /// <summary>Chữ trạng thái đã dịch ("còn sống" / "đã gục").</summary>
        public string StatusText;
    }

    /// <summary>
    /// Dựng bảng điểm Tab kiểu tactical: chiến trường/tổ thì hai cột phe cạnh nhau, mỗi cột có tiêu đề phe khung vát + vạch màu phe,
    /// hàng tiêu đề cột, hàng kẻ mảnh, cột số canh phải, dòng của mình nổi bật (lớp me), người đã gục mờ đi.
    /// Solo: một cột. Không biết mạng; MatchFlow gọi <see cref="Build"/> mỗi 0,25 s khi giữ Tab.
    /// </summary>
    public static class ScoreboardView
    {
        public const string TeamClass = "tt-sb-team";
        public const string RowClass = "tt-sb-row";
        public const string NumClass = "tt-num-col";

        /// <summary>Dựng lại toàn bộ nội dung <paramref name="body"/>. sideName đổi mã phe sang tên đã dịch.</summary>
        public static void Build(VisualElement body, IReadOnlyList<ScoreboardRowData> rows, bool teamMode, Func<string, string> sideName)
        {
            if (body == null) return;
            body.Clear();
            if (rows == null) return;

            if (!teamMode)
            {
                VisualElement col = Column(null, rows, null, sideName, true);
                body.Add(col);
            }
            else
            {
                var teams = new VisualElement { name = "sb-teams", pickingMode = PickingMode.Ignore };
                teams.AddToClassList("tt-sb-teams");
                var order = new List<string>(3);
                for (int i = 0; i < rows.Count; i++)
                {
                    string t = rows[i].Team ?? string.Empty;
                    if (!order.Contains(t)) order.Add(t);
                }

                for (int i = 0; i < order.Count; i++)
                {
                    VisualElement col = Column(order[i], rows, order[i], sideName, i == order.Count - 1);
                    teams.Add(col);
                }

                body.Add(teams);
            }

            TacticalFrame.StyleTree(body);
        }

        private static VisualElement Column(string team, IReadOnlyList<ScoreboardRowData> rows, string filter, Func<string, string> sideName, bool last)
        {
            var col = new VisualElement { name = "sb-col-" + (string.IsNullOrEmpty(team) ? "all" : team), pickingMode = PickingMode.Ignore };
            col.AddToClassList("tt-sb-col");
            if (last) col.AddToClassList("last");

            int total = 0, alive = 0, kills = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (filter != null && (rows[i].Team ?? string.Empty) != filter) continue;
                total++;
                if (rows[i].Alive) alive++;
                kills += rows[i].Kills;
            }

            if (filter != null)
            {
                var head = new VisualElement { name = "sb-team-" + (string.IsNullOrEmpty(team) ? "none" : team), pickingMode = PickingMode.Ignore };
                head.AddToClassList(TeamClass);
                head.AddToClassList("tt-frame");
                if (team == "blue") head.AddToClassList("tt-side-blue");
                else if (team == "red") head.AddToClassList("tt-side-red");
                string title = string.IsNullOrEmpty(team) ? HudText.T("hud.tac.noTeam", "KHÔNG ĐỘI", "NO TEAM") : (sideName != null ? sideName(team) : team);
                var name = new Label((title ?? string.Empty).ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("tt-sb-team-name");
                if (team == "blue") name.AddToClassList("tt-sb-team-blue");
                else if (team == "red") name.AddToClassList("tt-sb-team-red");
                head.Add(name);
                var info = new Label(alive + "/" + total + "  ·  " + kills) { name = "sb-team-info", pickingMode = PickingMode.Ignore };
                info.AddToClassList("tt-sb-team-info");
                info.AddToClassList("tt-num");
                head.Add(info);
                col.Add(head);
            }

            col.Add(HeaderRow(filter != null));
            for (int i = 0; i < rows.Count; i++)
            {
                ScoreboardRowData r = rows[i];
                if (filter != null && (r.Team ?? string.Empty) != filter) continue;
                col.Add(Row(r, filter != null));
            }

            return col;
        }

        private static VisualElement HeaderRow(bool teamMode)
        {
            var h = new VisualElement { name = "sb-head", pickingMode = PickingMode.Ignore };
            h.AddToClassList("tt-sb-head");
            var player = new Label(HudText.ColPlayer) { pickingMode = PickingMode.Ignore };
            player.style.flexGrow = 1;
            h.Add(player);
            if (teamMode) h.Add(Cell(HudText.ColClass, "tt-sb-cls"));
            Label k = Cell(HudText.ColKills, NumClass);
            h.Add(k);
            var gap = new VisualElement { pickingMode = PickingMode.Ignore };
            gap.AddToClassList("tt-sb-status");
            h.Add(gap);
            return h;
        }

        private static VisualElement Row(ScoreboardRowData r, bool teamMode)
        {
            var entry = new VisualElement { name = "sb-row-" + r.Id, pickingMode = PickingMode.Ignore };
            entry.AddToClassList("m-entry");
            entry.AddToClassList(RowClass);
            if (r.IsMe) entry.AddToClassList("me");
            if (!r.Alive) entry.AddToClassList("dead");

            var nameCell = new VisualElement { pickingMode = PickingMode.Ignore };
            nameCell.AddToClassList("tt-sb-name");
            // Phù hiệu quân hàm cạnh tên (web: RankBadge trong bảng điểm); 0 là khách hay máy: không vẽ.
            var badge = new RankBadgeElement(r.Rank, 16f) { name = "rank-badge" };
            badge.style.marginRight = 6;
            nameCell.Add(badge);
            nameCell.Add(Cell(r.Name ?? string.Empty, null));
            entry.Add(nameCell);
            if (teamMode) entry.Add(Cell(r.ClassName ?? string.Empty, "tt-sb-cls"));
            Label kills = Cell(r.Kills.ToString(System.Globalization.CultureInfo.InvariantCulture), NumClass);
            kills.name = "sb-kills";
            kills.AddToClassList("tt-num");
            entry.Add(kills);
            // Trạng thái: ô vuông nhỏ (còn sống: màu tổ; đã gục: màu hạ gục), chữ đầy đủ ở tooltip.
            var status = new VisualElement { name = "sb-status", pickingMode = PickingMode.Ignore, tooltip = r.StatusText ?? string.Empty };
            status.AddToClassList("tt-sb-status");
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("tt-sb-dot");
            if (!r.Alive) status.AddToClassList("dead");
            status.Add(dot);
            entry.Add(status);
            return entry;
        }

        private static Label Cell(string text, string cls)
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("m-cell");
            if (!string.IsNullOrEmpty(cls)) l.AddToClassList(cls);
            return l;
        }
    }
}
