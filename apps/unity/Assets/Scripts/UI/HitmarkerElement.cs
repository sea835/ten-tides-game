using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Hình của hitmarker (U4-ACCESS): ngoài màu, mỗi loại còn khác nhau về hình để người mù màu không phải chỉ dựa vào màu.
    /// Trúng thường = X mảnh; headshot = X mảnh + chấm trên đỉnh; trúng giáp = X mảnh + ô vuông giữa; hạ gục = X dày to + vòng tròn.
    /// </summary>
    public readonly struct HitmarkerGlyph
    {
        public readonly float InnerRadius;
        public readonly float OuterRadius;
        public readonly float LineWidth;
        public readonly bool Ring;
        public readonly bool TopPip;
        public readonly bool CenterBox;

        public HitmarkerGlyph(float inner, float outer, float lineWidth, bool ring, bool topPip, bool centerBox)
        {
            InnerRadius = inner;
            OuterRadius = outer;
            LineWidth = lineWidth;
            Ring = ring;
            TopPip = topPip;
            CenterBox = centerBox;
        }
    }

    /// <summary>
    /// Draws the diagonal X hitmarker around the center reticle using UI Toolkit Painter2D.
    /// Màu lấy từ <see cref="ColorblindPalette.Current"/> (Hit / Warn / Kill), hình theo <see cref="GlyphFor"/>.
    /// </summary>
    public sealed class HitmarkerElement : VisualElement
    {
        private static readonly Color ArmorColor = new Color(0.624f, 0.706f, 0.780f, 1f); // #9fb4c7

        private HitmarkerKind _kind;
        private bool _armor;
        private int _paletteVersion = -1;

        /// <summary>Hình của loại hitmarker (không phụ thuộc màu).</summary>
        public static HitmarkerGlyph GlyphFor(HitmarkerKind kind, bool armor)
        {
            if (kind == HitmarkerKind.Kill) return new HitmarkerGlyph(6f, 15f, 4.5f, ring: true, topPip: false, centerBox: false);
            return new HitmarkerGlyph(5f, 11f, 2.2f, ring: false, topPip: kind == HitmarkerKind.Headshot && !armor, centerBox: armor);
        }

        /// <summary>Màu của loại hitmarker theo bảng màu hiện tại (hạ gục = Kill, giáp = xám, headshot = Warn, thường = Hit).</summary>
        public static Color ColorFor(HitmarkerKind kind, bool armor, in PaletteColors pal)
        {
            if (kind == HitmarkerKind.Kill) return pal.Kill;
            if (armor) return ArmorColor;
            return kind == HitmarkerKind.Headshot ? pal.Warn : pal.Hit;
        }

        public HitmarkerElement()
        {
            name = "hitmarker-canvas";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.right = 0f;
            style.top = 0f;
            style.bottom = 0f;
            generateVisualContent += OnGenerateVisualContent;
        }

        public void SetState(HitmarkerKind kind, bool armor, float opacity)
        {
            bool visible = kind != HitmarkerKind.None && opacity > 0.01f;
            DisplayStyle targetDisplay = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (style.display != targetDisplay)
            {
                style.display = targetDisplay;
            }

            if (!visible)
            {
                _kind = HitmarkerKind.None;
                return;
            }

            style.opacity = Mathf.Clamp01(opacity);

            if (_kind != kind || _armor != armor || _paletteVersion != ColorblindPalette.Version)
            {
                _kind = kind;
                _armor = armor;
                _paletteVersion = ColorblindPalette.Version;
                MarkDirtyRepaint();
            }
        }

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            if (_kind == HitmarkerKind.None)
            {
                return;
            }

            float w = contentRect.width;
            float h = contentRect.height;
            if (w <= 1f || h <= 1f)
            {
                return;
            }

            float cx = w * 0.5f;
            float cy = h * 0.5f;
            HitmarkerGlyph glyph = GlyphFor(_kind, _armor);
            float inner = glyph.InnerRadius;
            float outer = glyph.OuterRadius;

            PaletteColors pal = ColorblindPalette.Current;
            Color col = ColorFor(_kind, _armor, in pal);

            Painter2D painter = mgc.painter2D;
            painter.strokeColor = col;
            painter.lineWidth = glyph.LineWidth;
            painter.lineCap = LineCap.Butt;

            painter.BeginPath();
            painter.MoveTo(new Vector2(cx - outer, cy - outer));
            painter.LineTo(new Vector2(cx - inner, cy - inner));

            painter.MoveTo(new Vector2(cx + outer, cy - outer));
            painter.LineTo(new Vector2(cx + inner, cy - inner));

            painter.MoveTo(new Vector2(cx - outer, cy + outer));
            painter.LineTo(new Vector2(cx - inner, cy + inner));

            painter.MoveTo(new Vector2(cx + outer, cy + outer));
            painter.LineTo(new Vector2(cx + inner, cy + inner));
            painter.Stroke();

            if (glyph.Ring)
            {
                painter.lineWidth = 2f;
                painter.BeginPath();
                painter.Arc(new Vector2(cx, cy), outer + 5f, 0f, 360f);
                painter.ClosePath();
                painter.Stroke();
            }

            if (glyph.TopPip)
            {
                painter.fillColor = col;
                painter.BeginPath();
                painter.Arc(new Vector2(cx, cy - outer - 5f), 3f, 0f, 360f);
                painter.ClosePath();
                painter.Fill();
            }

            if (glyph.CenterBox)
            {
                painter.lineWidth = 1.6f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(cx - 3.5f, cy - 3.5f));
                painter.LineTo(new Vector2(cx + 3.5f, cy - 3.5f));
                painter.LineTo(new Vector2(cx + 3.5f, cy + 3.5f));
                painter.LineTo(new Vector2(cx - 3.5f, cy + 3.5f));
                painter.ClosePath();
                painter.Stroke();
            }
        }
    }
}
