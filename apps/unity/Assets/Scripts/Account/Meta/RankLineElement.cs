// Thanh XP gọn: phù hiệu quân hàm, tên quân hàm · nhóm, thanh tiến độ lên cấp kế và chữ "x / y XP tới ...".
// TS: apps/client/src/progress/ServiceRecord.tsx dòng 15–38 (RankLine)
using System;
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class RankLineElement : VisualElement
    {
        private readonly RankBadgeElement _badge;
        private readonly Label _name;
        private readonly Label _group;
        private readonly VisualElement _fill;
        private readonly Label _xp;

        public RankLineElement(float badgeSize = 34f)
        {
            AddToClassList("mt-rank-line");
            pickingMode = PickingMode.Ignore;
            _badge = new RankBadgeElement(0, badgeSize);
            Add(_badge);
            VisualElement text = MetaUi.V("mt-rank-line-text");
            VisualElement nameRow = MetaUi.V("mt-row");
            _name = MetaUi.L("", "mt-rank-line-name");
            _group = MetaUi.L("", "mt-rank-line-group");
            nameRow.Add(_name);
            nameRow.Add(_group);
            text.Add(nameRow);
            VisualElement track = MetaUi.V("mt-xp-track");
            _fill = MetaUi.V("mt-xp-fill");
            track.Add(_fill);
            text.Add(track);
            _xp = MetaUi.L("", "mt-rank-line-xp");
            text.Add(_xp);
            Add(text);
        }

        public int Rank => _badge.Rank;
        public string NameText => _name.text;
        public string XpText => _xp.text;
        public float FillRatio { get; private set; }

        /// <summary>Điền theo tổng XP.</summary>
        public void Set(double xp)
        {
            RankProgress p = Ranks.RankProgressOf(xp);
            RankDef def = Ranks.RankDefOf(p.Rank);
            _badge.SetRank(p.Rank);
            _name.text = MetaText.RankName(def);
            _group.text = "  ·  " + MetaText.GroupName(def.Group);
            FillRatio = (float)Math.Max(0.0, Math.Min(1.0, p.Ratio));
            _fill.style.width = Length.Percent(FillRatio * 100f);
            tooltip = MetaUi.Num((long)xp) + " XP";
            _xp.text = p.Next != null
                ? MetaText.T("meta.record.toNext", MetaUi.Num((long)p.Into), MetaUi.Num((long)p.Span), MetaText.RankName(p.Next))
                : MetaText.T("meta.record.maxRank");
        }
    }
}
