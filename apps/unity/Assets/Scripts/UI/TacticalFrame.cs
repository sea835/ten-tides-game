using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Khung vát góc 45° kiểu HUD tactical FPS vẽ bằng Painter2D cho mọi phần tử có lớp USS <c>tt-frame</c>:
    /// nền tối bán trong suốt, viền 1 px sáng nhẹ, góc trên-trái và dưới-phải cắt chéo, tuỳ chọn vạch nhấn bên trái và dấu góc.
    /// Thông số đọc từ USS (thuộc tính tuỳ biến, chỉ nhận giá trị trực tiếp):
    /// <c>--tt-cut</c> (px, mặc định 7), <c>--tt-fill</c> (màu nền), <c>--tt-line</c> (màu viền), <c>--tt-stripe</c> (độ rộng vạch nhấn, 0 = không),
    /// <c>--tt-tick</c> (dài dấu góc, 0 = không). Màu vạch nhấn lấy từ <c>-unity-background-image-tint-color</c> (thuộc tính chuẩn nên
    /// nhận <c>var(--tt-friend)</c>… và chế độ mù màu ghi đè được).
    /// </summary>
    public static class TacticalFrame
    {
        public const string ClassName = "tt-frame";

        private static readonly CustomStyleProperty<float> CutProp = new CustomStyleProperty<float>("--tt-cut");
        private static readonly CustomStyleProperty<Color> FillProp = new CustomStyleProperty<Color>("--tt-fill");
        private static readonly CustomStyleProperty<Color> LineProp = new CustomStyleProperty<Color>("--tt-line");
        private static readonly CustomStyleProperty<float> StripeProp = new CustomStyleProperty<float>("--tt-stripe");
        private static readonly CustomStyleProperty<float> TickProp = new CustomStyleProperty<float>("--tt-tick");

        private static readonly Color DefaultFill = new Color(0.035f, 0.047f, 0.059f, 0.80f);
        private static readonly Color DefaultLine = new Color(1f, 1f, 1f, 0.16f);

        private sealed class State
        {
            public float Cut = 7f;
            public Color Fill = DefaultFill;
            public Color Line = DefaultLine;
            public float Stripe;
            public float Tick;
        }

        private static readonly ConditionalWeakTable<VisualElement, State> States = new ConditionalWeakTable<VisualElement, State>();

        /// <summary>Phần tử đã gắn khung chưa (cho test).</summary>
        public static bool IsAttached(VisualElement e) => e != null && States.TryGetValue(e, out _);

        /// <summary>Gắn khung cho phần tử (thêm lớp tt-frame nếu chưa có). Gọi lại không gắn hai lần.</summary>
        public static void Attach(VisualElement e)
        {
            if (e == null || States.TryGetValue(e, out _)) return;
            var s = new State();
            States.Add(e, s);
            e.AddToClassList(ClassName);
            e.RegisterCallback<CustomStyleResolvedEvent>(evt => OnStyle(e, s));
            e.generateVisualContent += mgc => Draw(e, s, mgc);
            e.MarkDirtyRepaint();
        }

        /// <summary>Gắn khung cho mọi phần tử có lớp tt-frame dưới root (kể cả root).</summary>
        public static int AttachAll(VisualElement root)
        {
            if (root == null) return 0;
            int n = 0;
            root.Query(className: ClassName).ForEach(e =>
            {
                if (!IsAttached(e))
                {
                    Attach(e);
                    n++;
                }
            });
            return n;
        }

        /// <summary>Kiểu tactical cho một cây dựng bằng mã: gắn khung vát (lớp tt-frame) và tô màu phe theo HudPalette.</summary>
        public static void StyleTree(VisualElement root)
        {
            if (root == null) return;
            AttachAll(root);
            HudPalette.Paint(root);
        }

        private static void OnStyle(VisualElement e, State s)
        {
            ICustomStyle cs = e.customStyle;
            s.Cut = cs.TryGetValue(CutProp, out float cut) ? cut : 7f;
            s.Fill = cs.TryGetValue(FillProp, out Color fill) ? fill : DefaultFill;
            s.Line = cs.TryGetValue(LineProp, out Color line) ? line : DefaultLine;
            s.Stripe = cs.TryGetValue(StripeProp, out float st) ? st : 0f;
            s.Tick = cs.TryGetValue(TickProp, out float tk) ? tk : 0f;
            e.MarkDirtyRepaint();
        }

        private static void Draw(VisualElement e, State s, MeshGenerationContext mgc)
        {
            // Gỡ lớp tt-frame (vd dòng XP thường) thì thôi vẽ khung.
            if (!e.ClassListContains(ClassName)) return;
            // Khung phủ cả padding (layout, không phải contentRect).
            float w = e.layout.width;
            float h = e.layout.height;
            if (w < 2f || h < 2f || float.IsNaN(w) || float.IsNaN(h)) return;
            float c = Mathf.Clamp(s.Cut, 0f, Mathf.Min(w, h) * 0.5f);
            Painter2D p = mgc.painter2D;

            if (s.Fill.a > 0.001f)
            {
                p.fillColor = s.Fill;
                Path(p, 0f, 0f, w, h, c);
                p.Fill();
            }

            if (s.Stripe > 0.01f)
            {
                Color sc = e.resolvedStyle.unityBackgroundImageTintColor;
                p.fillColor = sc;
                float sw = Mathf.Min(s.Stripe, w);
                p.BeginPath();
                p.MoveTo(new Vector2(0f, c + sw));
                p.LineTo(new Vector2(sw, c));
                p.LineTo(new Vector2(sw, h));
                p.LineTo(new Vector2(0f, h));
                p.ClosePath();
                p.Fill();
            }

            if (s.Line.a > 0.001f)
            {
                p.strokeColor = s.Line;
                p.lineWidth = 1f;
                p.lineJoin = LineJoin.Miter;
                Path(p, 0.5f, 0.5f, w - 0.5f, h - 0.5f, Mathf.Max(0f, c - 0.2f));
                p.Stroke();
            }

            if (s.Tick > 0.01f)
            {
                // Dấu góc ở hai góc không vát (trên-phải, dưới-trái), sáng hơn viền.
                Color tc = s.Line;
                tc.a = Mathf.Min(1f, tc.a * 3f + 0.15f);
                p.strokeColor = tc;
                p.lineWidth = 1.5f;
                float t = Mathf.Min(s.Tick, Mathf.Min(w, h) * 0.5f);
                p.BeginPath();
                p.MoveTo(new Vector2(w - t, 0.75f));
                p.LineTo(new Vector2(w - 0.75f, 0.75f));
                p.LineTo(new Vector2(w - 0.75f, t));
                p.Stroke();
                p.BeginPath();
                p.MoveTo(new Vector2(0.75f, h - t));
                p.LineTo(new Vector2(0.75f, h - 0.75f));
                p.LineTo(new Vector2(t, h - 0.75f));
                p.Stroke();
            }
        }

        /// <summary>Đa giác vát góc trên-trái và dưới-phải.</summary>
        private static void Path(Painter2D p, float x0, float y0, float x1, float y1, float c)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0 + c, y0));
            p.LineTo(new Vector2(x1, y0));
            p.LineTo(new Vector2(x1, y1 - c));
            p.LineTo(new Vector2(x1 - c, y1));
            p.LineTo(new Vector2(x0, y1));
            p.LineTo(new Vector2(x0, y0 + c));
            p.ClosePath();
        }
    }
}
