using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>Phần tử phủ kín cha, không bắt chuột, để vẽ bằng Painter2D.</summary>
    public abstract class OverlayCanvas : VisualElement
    {
        protected OverlayCanvas()
        {
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.right = 0f;
            style.top = 0f;
            style.bottom = 0f;
            generateVisualContent += Draw;
        }

        protected abstract void Draw(MeshGenerationContext mgc);

        /// <summary>Đường elip khép kín gồm <paramref name="segments"/> đoạn (Painter2D không có cung elip).</summary>
        protected static void EllipsePath(Painter2D p, float cx, float cy, float rx, float ry, int segments = 64)
        {
            p.MoveTo(new Vector2(cx + rx, cy));
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                p.LineTo(new Vector2(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry));
            }

            p.ClosePath();
        }
    }

    /// <summary>
    /// Lớp tối mép màn hình dạng elip (áp chế, quầng đỏ khi trúng đòn). Vẽ bằng các vành elip chồng đồng tâm,
    /// màu nội suy giữa các mốc (t là tỉ lệ so với elip đi qua góc màn hình, như "farthest-corner" của CSS).
    /// // TS: apps/client/src/game/battle/Suppression.tsx dòng 46–52; battle.css dòng 126–133.
    /// </summary>
    public sealed class VignetteElement : OverlayCanvas
    {
        public struct Stop
        {
            public float T;
            public Color Color;
        }

        private const int Bands = 40;

        private readonly List<Stop> _stops = new List<Stop>(4);
        private float _opacity;

        public VignetteElement(params Stop[] stops)
        {
            name = "vignette";
            _stops.AddRange(stops);
            style.display = DisplayStyle.None;
        }

        /// <summary>Đặt độ đậm cả lớp (0 ẩn hẳn). Chỉ vẽ lại khi giá trị đổi.</summary>
        public void SetOpacity(float opacity)
        {
            opacity = Mathf.Clamp01(opacity);
            if (Mathf.Approximately(opacity, _opacity) && (opacity > 0f) == (style.display == DisplayStyle.Flex))
            {
                return;
            }

            _opacity = opacity;
            style.display = opacity > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            style.opacity = opacity;
        }

        public static Color Lerp(IReadOnlyList<Stop> stops, float t)
        {
            if (stops.Count == 0)
            {
                return Color.clear;
            }

            if (t <= stops[0].T)
            {
                Color c0 = stops[0].Color;
                return new Color(c0.r, c0.g, c0.b, 0f);
            }

            for (int i = 1; i < stops.Count; i++)
            {
                if (t <= stops[i].T)
                {
                    float k = (t - stops[i - 1].T) / Mathf.Max(0.0001f, stops[i].T - stops[i - 1].T);
                    return Color.Lerp(stops[i - 1].Color, stops[i].Color, k);
                }
            }

            return stops[stops.Count - 1].Color;
        }

        protected override void Draw(MeshGenerationContext mgc)
        {
            float w = contentRect.width;
            float h = contentRect.height;
            if (w <= 1f || h <= 1f || _stops.Count == 0 || _opacity <= 0f)
            {
                return;
            }

            Painter2D p = mgc.painter2D;
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            float rx = cx * Mathf.Sqrt(2f);
            float ry = cy * Mathf.Sqrt(2f);
            float t0 = _stops[0].T;
            float t1 = _stops[_stops.Count - 1].T;
            for (int i = 0; i < Bands; i++)
            {
                float ta = Mathf.Lerp(t0, t1, i / (float)Bands);
                float tb = Mathf.Lerp(t0, t1, (i + 1) / (float)Bands);
                p.fillColor = Lerp(_stops, (ta + tb) * 0.5f);
                p.BeginPath();
                EllipsePath(p, cx, cy, rx * tb, ry * tb);
                EllipsePath(p, cx, cy, rx * ta, ry * ta);
                p.Fill(FillRule.OddEven);
            }
        }
    }

    /// <summary>Cung đỏ quanh tâm màn hình chỉ hướng vừa bị bắn từ đâu tới (mờ dần 1,4 s).</summary>
    public sealed class HurtArrowsElement : OverlayCanvas
    {
        private const float RadiusRef = 130f;
        private const float HalfSpanDeg = 24f;
        private const int Segments = 10;

        private readonly List<HurtMark> _marks = new List<HurtMark>(HurtTracker.MaxMarks);
        private float _lookYawRad;

        public HurtArrowsElement()
        {
            name = "hurt-arrows";
        }

        public int MarkCount => _marks.Count;

        public void SetState(IReadOnlyList<HurtMark> marks, float lookYawRad)
        {
            if (marks.Count == 0 && _marks.Count == 0)
            {
                return;
            }

            _marks.Clear();
            for (int i = 0; i < marks.Count; i++) _marks.Add(marks[i]);
            _lookYawRad = lookYawRad;
            MarkDirtyRepaint();
        }

        protected override void Draw(MeshGenerationContext mgc)
        {
            float w = contentRect.width;
            float h = contentRect.height;
            if (w <= 1f || h <= 1f || _marks.Count == 0)
            {
                return;
            }

            Painter2D p = mgc.painter2D;
            Vector2 c = new Vector2(w * 0.5f, h * 0.5f);
            float scale = Mathf.Min(w, h) / 1080f;
            float radius = RadiusRef * scale;
            p.lineWidth = Mathf.Max(3f, 6f * scale);
            p.lineCap = LineCap.Butt;
            for (int i = 0; i < _marks.Count; i++)
            {
                HurtMark m = _marks[i];
                float fade = HurtTracker.ArrowOpacity(m.Age);
                if (fade <= 0.01f)
                {
                    continue;
                }

                // Cung vẽ ở phía trên (−90°) rồi xoay theo góc tương đối với hướng nhìn.
                float centerDeg = -90f + HurtTracker.ScreenRotationDeg(m.Angle, _lookYawRad);
                for (int s = 0; s < Segments; s++)
                {
                    float u0 = s / (float)Segments * 2f - 1f;
                    float u1 = (s + 1) / (float)Segments * 2f - 1f;
                    float um = (u0 + u1) * 0.5f;
                    float bump = Mathf.Clamp01((1f - Mathf.Abs(um)) / 0.6f);
                    p.strokeColor = new Color(1f, 0.157f, 0.118f, 0.85f * fade * bump);
                    p.BeginPath();
                    p.Arc(c, radius, centerDeg + u0 * HalfSpanDeg, centerDeg + u1 * HalfSpanDeg);
                    p.Stroke();
                }
            }
        }
    }

    /// <summary>Một đầu lâu kim loại, viền vàng khi trúng đầu và đỏ khi trúng thân (vẽ lại SVG của web).</summary>
    public sealed class SkullIconElement : OverlayCanvas
    {
        public static readonly Color Gold = new Color(0.949f, 0.710f, 0.110f, 1f);
        public static readonly Color Red = new Color(0.878f, 0.196f, 0.180f, 1f);
        private static readonly Color Bone = new Color(0.82f, 0.85f, 0.88f, 1f);
        private static readonly Color BoneShade = new Color(0.35f, 0.38f, 0.42f, 0.55f);
        private static readonly Color Dark = new Color(0.051f, 0.059f, 0.071f, 1f);

        private bool _head;
        private float _glint;

        public SkullIconElement()
        {
            name = "skull";
            style.position = Position.Relative;
            style.left = StyleKeyword.Null;
            style.right = StyleKeyword.Null;
            style.top = StyleKeyword.Null;
            style.bottom = StyleKeyword.Null;
            style.width = 30f;
            style.height = 30f;
        }

        public bool Head => _head;

        public void Configure(bool head, float glint)
        {
            if (_head == head && Mathf.Abs(_glint - glint) < 0.02f)
            {
                return;
            }

            _head = head;
            _glint = glint;
            MarkDirtyRepaint();
        }

        protected override void Draw(MeshGenerationContext mgc)
        {
            float size = Mathf.Min(contentRect.width, contentRect.height);
            if (size <= 1f)
            {
                return;
            }

            Painter2D p = mgc.painter2D;
            float k = size / 64f;
            Vector2 P(float x, float y) => new Vector2(x * k, y * k);
            Color edge = _head ? Gold : Red;

            void Outline()
            {
                p.BeginPath();
                p.MoveTo(P(32, 5));
                p.BezierCurveTo(P(17, 5), P(8, 15), P(8, 28));
                p.BezierCurveTo(P(8, 36), P(12, 41), P(17, 44));
                p.LineTo(P(17, 51));
                p.BezierCurveTo(P(17, 54), P(19, 56), P(22, 56));
                p.LineTo(P(42, 56));
                p.BezierCurveTo(P(45, 56), P(47, 54), P(47, 51));
                p.LineTo(P(47, 44));
                p.BezierCurveTo(P(52, 41), P(56, 36), P(56, 28));
                p.BezierCurveTo(P(56, 15), P(47, 5), P(32, 5));
                p.ClosePath();
            }

            // Quầng sáng dưới viền (web: drop-shadow vàng / đỏ), đậm hơn lúc lóe.
            p.lineJoin = LineJoin.Round;
            p.lineWidth = 8f * k;
            p.strokeColor = new Color(edge.r, edge.g, edge.b, 0.30f + 0.35f * _glint);
            Outline();
            p.Stroke();

            p.fillColor = Color.Lerp(Bone, Color.white, _glint * 0.6f);
            Outline();
            p.Fill();

            // Dải tối ở hàm (xấp xỉ dải kim loại dọc của web).
            p.fillColor = BoneShade;
            p.BeginPath();
            p.MoveTo(P(15, 41));
            p.BezierCurveTo(P(12, 40), P(10, 38), P(9, 36));
            p.BezierCurveTo(P(12, 41), P(14, 43), P(17, 44));
            p.LineTo(P(17, 51));
            p.BezierCurveTo(P(17, 54), P(19, 56), P(22, 56));
            p.LineTo(P(42, 56));
            p.BezierCurveTo(P(45, 56), P(47, 54), P(47, 51));
            p.LineTo(P(47, 44));
            p.BezierCurveTo(P(50, 43), P(53, 41), P(55, 38));
            p.LineTo(P(47, 41));
            p.LineTo(P(17, 41));
            p.ClosePath();
            p.Fill();

            p.lineWidth = 3.2f * k;
            p.strokeColor = edge;
            Outline();
            p.Stroke();

            p.fillColor = Dark;
            p.BeginPath();
            EllipseAt(p, P(22, 30), 6f * k, 7f * k);
            p.Fill();
            p.BeginPath();
            EllipseAt(p, P(42, 30), 6f * k, 7f * k);
            p.Fill();

            p.BeginPath();
            p.MoveTo(P(32, 37));
            p.LineTo(P(28, 44));
            p.LineTo(P(36, 44));
            p.ClosePath();
            p.Fill();

            p.lineWidth = 2f * k;
            p.strokeColor = Dark;
            p.BeginPath();
            for (int i = 0; i < 3; i++)
            {
                float x = 25f + i * 7f;
                p.MoveTo(P(x, 49));
                p.LineTo(P(x, 56));
            }

            p.Stroke();

            p.lineWidth = 2.5f * k;
            p.lineCap = LineCap.Round;
            p.strokeColor = new Color(1f, 1f, 1f, 0.75f);
            p.BeginPath();
            p.MoveTo(P(14, 22));
            p.BezierCurveTo(P(17, 13), P(24, 9), P(32, 9));
            p.Stroke();
        }

        private static void EllipseAt(Painter2D p, Vector2 c, float rx, float ry)
        {
            p.MoveTo(new Vector2(c.x + rx, c.y));
            for (int i = 1; i <= 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                p.LineTo(new Vector2(c.x + Mathf.Cos(a) * rx, c.y + Mathf.Sin(a) * ry));
            }

            p.ClosePath();
        }
    }

    /// <summary>Dãy đầu lâu dưới tâm ngắm (tối đa 5), nảy lên khi mới hạ và mờ dần sau 1,6 s.</summary>
    public sealed class SkullRowElement : VisualElement
    {
        private readonly SkullIconElement[] _icons = new SkullIconElement[KillSkullTracker.MaxSkulls];

        public SkullRowElement()
        {
            name = "kill-skulls";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.right = 0f;
            style.top = new StyleLength(new Length(50f, LengthUnit.Percent));
            style.marginTop = 22f;
            style.flexDirection = FlexDirection.Row;
            style.justifyContent = Justify.Center;
            style.display = DisplayStyle.None;
            for (int i = 0; i < _icons.Length; i++)
            {
                var icon = new SkullIconElement();
                icon.style.marginLeft = i == 0 ? 0f : 4f;
                icon.style.display = DisplayStyle.None;
                _icons[i] = icon;
                Add(icon);
            }
        }

        public int VisibleCount { get; private set; }

        public void SetState(KillSkullTracker tracker)
        {
            IReadOnlyList<SkullMark> skulls = tracker.Skulls;
            VisibleCount = skulls.Count;
            bool show = skulls.Count > 0;
            style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                return;
            }

            style.opacity = tracker.GroupOpacity;
            for (int i = 0; i < _icons.Length; i++)
            {
                SkullIconElement icon = _icons[i];
                if (i >= skulls.Count)
                {
                    icon.style.display = DisplayStyle.None;
                    continue;
                }

                SkullMark s = skulls[i];
                icon.style.display = DisplayStyle.Flex;
                KillSkullTracker.PopFrame(s.Age, out float op, out float dy, out float sc);
                icon.style.opacity = op;
                icon.style.translate = new Translate(0f, dy);
                icon.style.scale = new Scale(new Vector3(sc, sc, 1f));
                icon.Configure(s.Head, s.Head ? KillSkullTracker.GlintOf(s.Age) : 0f);
            }
        }
    }
}
