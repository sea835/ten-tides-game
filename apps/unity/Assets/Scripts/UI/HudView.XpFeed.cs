using System;
using TenTides.Account.Meta;
using TenTides.Core.Meta;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Phần HudView lo dòng XP giữa màn hình: "+100 XP · Hạ gục" (1,8 s) và "Lên quân hàm …!" (3,2 s).
    /// Dữ liệu ở <see cref="HudModel.XpFeed"/> (<see cref="XpFeedState"/>); phần tử dựng bằng mã, bốn hàng dùng lại, không cấp phát khi rảnh.
    /// TS: apps/client/src/progress/BattleProgress.tsx dòng 61–105, apps/client/src/progress/progress.css dòng 327–376.
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Khoá chuỗi "Lên quân hàm {0}!" (vi/en nằm ở Localization/pending/xp-feed.csv cho tới khi người gộp nhập vào strings.csv).</summary>
        public const string XpRankUpKey = "hud.xp.rankup";

        private sealed class XpRowRefs
        {
            public VisualElement Root;
            public Label Amount;
            public Label Text;
            /// <summary>Phù hiệu quân hàm mới (chỉ hiện ở dòng lên quân hàm; TS: BattleProgress.tsx dòng 96 &lt;RankBadge size={30}/&gt;).</summary>
            public RankBadgeElement Badge;
        }

        private static readonly Color XpGold = new Color(1f, 0.878f, 0.541f, 1f);
        private static readonly Color XpLoss = new Color(1f, 0.36f, 0.3f, 1f); // bắn nhầm đồng đội: đỏ, không "thưởng"
        /// <summary>Lớp USS của dòng lên quân hàm (khung vát vàng, BattleHud.uss .tt-xp-rankup).</summary>
        public const string XpRankUpClass = "tt-xp-rankup";
        /// <summary>Lớp USS của dòng "+N XP" (khung vát tối nhẹ để đọc được trên tuyết).</summary>
        public const string XpLineClass = "tt-xp-line";

        private VisualElement _xpRoot;
        private readonly XpRowRefs[] _xpRows = new XpRowRefs[XpFeedState.MaxLines];
        private int _xpShownVersion = -1;
        private int _xpShownCount;

        /// <summary>Đồng hồ (giây) cho dòng XP; null thì dùng Time.unscaledTimeAsDouble. Test và ảnh chụp đặt hàm riêng để chạy ở Edit mode.</summary>
        public Func<double> XpClock { get; set; }

        /// <summary>Hộp chứa các dòng XP (null khi chưa gắn UXML).</summary>
        public VisualElement XpFeedRoot => _xpRoot;

        /// <summary>Phù hiệu quân hàm của hàng thứ index (null nếu chưa dựng); chỉ hiện ở dòng lên quân hàm.</summary>
        public RankBadgeElement XpRowBadge(int index) => index >= 0 && index < _xpRows.Length ? _xpRows[index]?.Badge : null;

        /// <summary>Số dòng XP đang hiện trên màn hình.</summary>
        public int XpVisibleRows => _xpShownCount;

        /// <summary>Chữ của hàng thứ index ("+100 XP · Hạ gục" hoặc "Lên quân hàm …!"); rỗng nếu hàng đang ẩn.</summary>
        public string XpRowText(int index)
        {
            if (index < 0 || index >= _xpShownCount || _xpRows[index] == null) return string.Empty;
            XpRowRefs r = _xpRows[index];
            return r.Amount.style.display == DisplayStyle.None ? r.Text.text : r.Amount.text + r.Text.text;
        }

        private void BuildXpFeed()
        {
            _xpRoot?.RemoveFromHierarchy();
            _xpRoot = new VisualElement { name = "xp-feed", pickingMode = PickingMode.Ignore };
            IStyle s = _xpRoot.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.right = 0f;
            s.top = new StyleLength(new Length(58f, LengthUnit.Percent));
            s.flexDirection = FlexDirection.Column;
            s.alignItems = Align.Center;
            s.display = DisplayStyle.None;
            for (int i = 0; i < _xpRows.Length; i++)
            {
                var row = new VisualElement { name = "xp-row-" + i, pickingMode = PickingMode.Ignore };
                row.style.flexDirection = FlexDirection.Row;
                row.style.alignItems = Align.Center;
                row.style.marginTop = i == 0 ? 0f : 2f;
                row.style.display = DisplayStyle.None;
                Label amount = XpLabel(15f, XpGold);
                amount.AddToClassList("tt-num");
                Label text = XpLabel(13f, XpGold);
                var badge = new RankBadgeElement(0, 30f) { name = "xp-rank-badge" };
                badge.style.marginRight = 8f;
                badge.style.display = DisplayStyle.None;
                row.Add(badge);
                row.Add(amount);
                row.Add(text);
                _xpRoot.Add(row);
                TacticalFrame.Attach(row);
                _xpRows[i] = new XpRowRefs { Root = row, Amount = amount, Text = text, Badge = badge };
            }

            _xpShownVersion = -1;
            _xpShownCount = 0;
            // Dưới cửa hàng (lớp trên cùng), trên các lớp phủ khác.
            if (_overlays?.Buy != null && _overlays.Buy.parent == _hudRoot) _hudRoot.Insert(_hudRoot.IndexOf(_overlays.Buy), _xpRoot);
            else _hudRoot.Add(_xpRoot);
        }

        private static Label XpLabel(float size, Color color)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.color = color;
            l.style.marginLeft = 0f;
            l.style.marginRight = 0f;
            l.style.marginTop = 0f;
            l.style.marginBottom = 0f;
            l.style.paddingLeft = 0f;
            l.style.paddingRight = 0f;
            l.style.paddingTop = 0f;
            l.style.paddingBottom = 0f;
            l.style.textShadow = new TextShadow { offset = new Vector2(0f, 1f), blurRadius = 3f, color = new Color(0f, 0f, 0f, 0.85f) };
            return l;
        }

        private void UpdateXpFeed(HudModel m)
        {
            if (_xpRoot == null || m == null) return;
            XpFeedState feed = m.XpFeed;
            if (feed.Lines.Count == 0 && _xpShownCount == 0) return; // rảnh: không việc gì

            double now = XpClock != null ? XpClock() : Time.unscaledTimeAsDouble;
            feed.Expire(now);
            if (feed.Version != _xpShownVersion) RebuildXpRows(feed);
            for (int i = 0; i < _xpShownCount; i++)
            {
                XpFeedLine line = feed.Lines[i];
                XpFeedState.Pose(now - line.BornAt, line.ExpireAt - line.BornAt, out float opacity, out float offsetY);
                IStyle rs = _xpRows[i].Root.style;
                rs.opacity = opacity;
                rs.translate = new StyleTranslate(new Translate(0f, offsetY));
            }
        }

        private void RebuildXpRows(XpFeedState feed)
        {
            _xpShownVersion = feed.Version;
            int n = Math.Min(feed.Lines.Count, _xpRows.Length);
            for (int i = 0; i < _xpRows.Length; i++)
            {
                XpRowRefs r = _xpRows[i];
                if (i >= n)
                {
                    r.Root.style.display = DisplayStyle.None;
                    continue;
                }

                XpFeedLine line = feed.Lines[i];
                r.Root.style.display = DisplayStyle.Flex;
                bool rankUp = line.RankUp > 0;
                r.Root.EnableInClassList(XpRankUpClass, rankUp);
                r.Root.EnableInClassList(XpLineClass, !rankUp);
                r.Root.MarkDirtyRepaint();
                if (rankUp)
                {
                    r.Badge.SetRank(line.RankUp);
                    r.Amount.style.display = DisplayStyle.None;
                    r.Text.style.fontSize = 17f;
                    r.Text.style.color = Color.white;
                    r.Text.text = XpRankUpText(line.RankUp);
                }
                else
                {
                    r.Badge.SetRank(0);
                    r.Amount.style.display = DisplayStyle.Flex;
                    r.Text.style.fontSize = 13f;
                    bool loss = line.Amount < 0 || line.Kind == TeamkillKind;
                    r.Text.style.color = loss ? XpLoss : XpGold;
                    r.Amount.style.color = loss ? XpLoss : XpGold;
                    r.Amount.style.display = line.Amount == 0 && loss ? DisplayStyle.None : DisplayStyle.Flex; // server không còn XP để trừ
                    r.Amount.text = XpAmountText(line.Amount);
                    r.Text.text = " · " + XpKindLabel(line.Kind);
                }
            }

            _xpShownCount = n;
            _xpRoot.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>"+100 XP" (dùng lại khoá meta.record.xpEach).</summary>
        public static string XpAmountText(int amount) => amount < 0
            ? XpText("wire.xp.lossEach", "−{0} XP", "−{0} XP", -amount)
            : XpText("meta.record.xpEach", "+{0} XP", "+{0} XP", amount);

        /// <summary>Loại XP server gửi khi trừ điểm vì bắn nhầm đồng đội (amount âm).</summary>
        public const string TeamkillKind = "teamkill";

        /// <summary>Nhãn loại XP theo ngôn ngữ (khoá meta.xp.*); loại lạ thì giữ nguyên chữ server gửi.</summary>
        public static string XpKindLabel(string kind)
        {
            if (kind == TeamkillKind) return Loc.TryGet("wire.xp.teamkill", out string tk) ? tk : Loc.IsEnglish ? "Friendly fire" : "Bắn nhầm đồng đội";
            if (string.IsNullOrEmpty(kind) || !Xp.IsXpKind(kind)) return kind ?? string.Empty;
            if (Loc.TryGet("meta.xp." + kind.ToLowerInvariant(), out string text)) return text;
            return Enum.TryParse(kind, true, out XpKind k) ? Xp.LabelOf(k) : kind;
        }

        /// <summary>"Lên quân hàm {tên}!" / "Promoted to {tên}!".</summary>
        public static string XpRankUpText(int rank)
        {
            RankDef def = Ranks.RankDefOf(rank);
            string name = def == null ? rank.ToString(System.Globalization.CultureInfo.InvariantCulture) : Loc.IsEnglish ? def.En : def.Name;
            return XpText(XpRankUpKey, "Lên quân hàm {0}!", "Promoted to {0}!", name);
        }

        /// <summary>Tra khoá; chưa có trong bảng (pending chưa nhập) thì dùng chữ dự phòng theo ngôn ngữ, nên đúng cả trước và sau khi nhập.</summary>
        private static string XpText(string key, string fallbackVi, string fallbackEn, object arg)
        {
            string f = Loc.TryGet(key, out string t) ? t : Loc.IsEnglish ? fallbackEn : fallbackVi;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, f, arg);
        }
    }
}
