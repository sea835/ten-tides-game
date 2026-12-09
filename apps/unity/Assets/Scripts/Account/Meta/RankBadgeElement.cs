// Phù hiệu quân hàm (cầu vai) vẽ bằng Painter2D: mỗi nhóm một kiểu nền và dấu hiệu.
// Binh sĩ: nền ô liu, vạch chữ V vàng. Hạ sĩ quan: nền đỏ, vạch V vàng. Chuẩn uý: một vạch ngang vàng.
// Cấp uý: nền vàng, một vạch dọc đỏ, 1–4 sao. Cấp tá: nền vàng, hai vạch dọc, 1–4 sao. Cấp tướng: nền đỏ thẫm viền vàng, sao vàng to.
// Bậc I/II/III là chấm nhỏ ở chân cầu vai.
// TS: apps/client/src/progress/RankBadge.tsx dòng 1–71
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class RankBadgeElement : VisualElement
    {
        private const float ViewW = 20f;
        private const float ViewH = 28f;
        private const string Board = "M2 27 V7.5 L10 1.5 L18 7.5 V27 Z";

        private struct GroupStyle
        {
            public Color BoardColor, Edge, Ink, Stripe;
        }

        private int _rank;

        public RankBadgeElement(int rank = 0, float size = 18f)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("mt-rank-badge");
            generateVisualContent += OnGenerate;
            SetSize(size);
            SetRank(rank);
        }

        /// <summary>Quân hàm 1–30; 0 hoặc ngoài khoảng thì không vẽ gì (khách, máy).</summary>
        public int Rank => _rank;

        public void SetRank(int rank)
        {
            _rank = rank;
            tooltip = Ranks.RankDefOf(rank) is RankDef d ? RankTip(d) : "";
            style.display = Ranks.RankDefOf(rank) != null ? DisplayStyle.Flex : DisplayStyle.None;
            MarkDirtyRepaint();
        }

        /// <summary>Gợi ý khi rê chuột: tiếng Việt kèm tên tiếng Anh trong ngoặc; ở en chỉ tên tiếng Anh.</summary>
        private static string RankTip(RankDef d) => MetaText.Language == "en" ? MetaText.RankName(d) : MetaText.RankName(d) + " (" + d.En + ")";

        /// <summary>Chiều cao điểm ảnh; chiều rộng theo tỉ lệ 20:28 như bản web.</summary>
        public void SetSize(float height)
        {
            style.height = height;
            style.width = height * ViewW / ViewH;
            style.flexShrink = 0;
        }

        private static GroupStyle StyleOf(RankGroup g)
        {
            switch (g)
            {
                case RankGroup.Enlisted: return Make("#55603f", "#2b3220", "#f2c94c", null);
                case RankGroup.Nco: return Make("#9b1c1c", "#4c0d0d", "#f2c94c", null);
                case RankGroup.Warrant: return Make("#3f4a5a", "#1e2530", "#f2c94c", null);
                case RankGroup.Company:
                case RankGroup.Field: return Make("#e8bd3a", "#7a5a0e", "#ffffff", "#b3261e");
                default: return Make("#7f1010", "#f5c84a", "#ffd84d", null);
            }
        }

        private static GroupStyle Make(string board, string edge, string ink, string stripe) => new GroupStyle
        {
            BoardColor = MetaColor.Hex(board),
            Edge = MetaColor.Hex(edge),
            Ink = MetaColor.Hex(ink),
            Stripe = stripe != null ? MetaColor.Hex(stripe) : Color.clear,
        };

        private void OnGenerate(MeshGenerationContext mgc)
        {
            RankDef def = Ranks.RankDefOf(_rank);
            if (def == null) return;
            Rect r = contentRect;
            if (r.width < 1f || r.height < 1f) return;
            Painter2D p = mgc.painter2D;
            var f = new ArtFrame(r, ViewW, ViewH);
            GroupStyle st = StyleOf(def.Group);
            bool general = def.Group == RankGroup.General;

            VectorArt.FillPath(p, f, Board, st.BoardColor);
            VectorArt.StrokePath(p, f, Board, st.Edge, general ? 1.6f : 1.1f);
            if (general) VectorArt.StrokePath(p, f, "M3.6 25.5 V8.3 L10 3.4 L16.4 8.3 V25.5", new Color(st.Edge.r, st.Edge.g, st.Edge.b, 0.7f), 0.6f);

            if (def.Group == RankGroup.Company) VectorArt.FillRect(p, f, 9f, 4f, 2f, 23f, st.Stripe);
            if (def.Group == RankGroup.Field)
            {
                VectorArt.FillRect(p, f, 5.6f, 6.5f, 1.8f, 20.5f, st.Stripe);
                VectorArt.FillRect(p, f, 12.6f, 6.5f, 1.8f, 20.5f, st.Stripe);
            }

            if (def.Group == RankGroup.Warrant) VectorArt.FillRect(p, f, 4f, 14f, 12f, 3f, st.Ink);

            for (int i = 0; i < def.Chevrons; i++)
            {
                float dy = i * 4.2f;
                VectorArt.StrokePath(p, f, "M4.5 " + F(11f + dy) + " L10 " + F(15f + dy) + " L15.5 " + F(11f + dy), st.Ink, 1.9f);
            }

            float starR = general ? 3.1f : 2.6f;
            float step = general ? 5.2f : 4.9f;
            float mid = general ? 15.5f : 14f;
            Color starEdge = MetaColor.Hex(general ? "#8a5a00" : "#6b3f00");
            for (int i = 0; i < def.Stars; i++)
            {
                float y = mid + ((def.Stars - 1) / 2f - i) * step;
                var pts = VectorArt.StarPoints(10f, y, starR);
                VectorArt.FillPolygon(p, f, pts, st.Ink);
                VectorArt.StrokePolygon(p, f, pts, starEdge, general ? 0.35f : 0.6f);
            }

            Color dot = def.Group == RankGroup.Company || def.Group == RankGroup.Field ? MetaColor.Hex("#3a2a00") : st.Ink;
            for (int i = 0; i < def.Grade; i++)
                VectorArt.FillCircle(p, f, 10f + (i - (def.Grade - 1) / 2f) * 3f, 25f, 0.95f, dot);
        }

        private static string F(float v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }
}
