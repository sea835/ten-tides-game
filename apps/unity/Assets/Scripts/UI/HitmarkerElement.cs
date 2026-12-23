using TenTides.Core.Combat;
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
        /// <summary>Dấu trúng ĐỒNG ĐỘI: xanh dương nhạt (bên cạnh màu, hình là vòng mảnh để người mù màu vẫn phân biệt).</summary>
        public static readonly Color FriendlyColor = new Color(0.36f, 0.68f, 1f, 1f);

        private HitmarkerKind _kind;
        private bool _armor;
        private bool _friendly;
        private float _age = -1f;
        private int _damage;
        private int _paletteVersion = -1;

        /// <summary>Hình của loại hitmarker (không phụ thuộc màu). Hạ gục to hơn và dày hơn (W23); đồng đội = X mảnh trong vòng.</summary>
        public static HitmarkerGlyph GlyphFor(HitmarkerKind kind, bool armor, bool friendly = false)
        {
            if (friendly) return new HitmarkerGlyph(5f, 10f, 1.6f, ring: true, topPip: false, centerBox: false);
            if (kind == HitmarkerKind.Kill) return new HitmarkerGlyph(7f, 18f, 5.5f, ring: true, topPip: false, centerBox: false);
            return new HitmarkerGlyph(5f, 11f, 2.2f, ring: false, topPip: kind == HitmarkerKind.Headshot && !armor, centerBox: armor);
        }

        /// <summary>Màu của loại hitmarker theo bảng màu hiện tại (hạ gục = Kill, giáp = xám, headshot = Warn, thường = Hit, đồng đội = xanh).</summary>
        public static Color ColorFor(HitmarkerKind kind, bool armor, in PaletteColors pal, bool friendly)
        {
            return friendly ? FriendlyColor : ColorFor(kind, armor, in pal);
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

        /// <summary>
        /// `ageSec` &lt; 0: không biết tuổi (không nảy). Có tuổi thì dấu nảy 1,0→1,25→1,0 trong ~90 ms (hạ gục: vọt rồi xoay về, ~240 ms)
        /// và nét dày theo `damage`. `friendly`: trúng đồng đội (vòng xanh mảnh).
        /// </summary>
        public void SetState(HitmarkerKind kind, bool armor, float opacity, float ageSec = -1f, int damage = 0, bool friendly = false)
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

            bool animating = ageSec >= 0f && ageSec < (kind == HitmarkerKind.Kill ? HitFeel.KillPopSeconds : HitFeel.PopSeconds);
            bool wasAnimating = _age >= 0f && _age < (_kind == HitmarkerKind.Kill ? HitFeel.KillPopSeconds : HitFeel.PopSeconds);
            if (_kind != kind || _armor != armor || _friendly != friendly || _damage != damage
                || _paletteVersion != ColorblindPalette.Version || animating || wasAnimating)
            {
                _kind = kind;
                _armor = armor;
                _friendly = friendly;
                _damage = damage;
                _age = ageSec;
                _paletteVersion = ColorblindPalette.Version;
                MarkDirtyRepaint();
            }
            else
            {
                _age = ageSec;
            }
        }

        /// <summary>Hệ số phóng và góc xoay (độ) của dấu ở tuổi `ageSec` (test được, không cần vẽ).</summary>
        public static void PoseAt(HitmarkerKind kind, float ageSec, out float scale, out float rotDeg)
        {
            rotDeg = 0f;
            if (ageSec < 0f) { scale = 1f; return; }
            if (kind == HitmarkerKind.Kill) { HitFeel.KillPose(ageSec, out scale, out rotDeg); return; }
            scale = HitFeel.MarkerScale(ageSec);
        }

        private static Vector2 Rot(float cx, float cy, float x, float y, float cs, float sn)
        {
            return new Vector2(cx + x * cs - y * sn, cy + x * sn + y * cs);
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
            HitmarkerGlyph glyph = GlyphFor(_kind, _armor, _friendly);
            PoseAt(_kind, _age, out float scale, out float rotDeg);
            float inner = glyph.InnerRadius * scale;
            float outer = glyph.OuterRadius * scale;

            PaletteColors pal = ColorblindPalette.Current;
            Color col = ColorFor(_kind, _armor, in pal, _friendly);

            Painter2D painter = mgc.painter2D;
            painter.strokeColor = col;
            painter.lineWidth = HitFeel.MarkerLineWidth(glyph.LineWidth, _damage) * (_kind == HitmarkerKind.Kill ? 1f : scale);
            painter.lineCap = _kind == HitmarkerKind.Kill ? LineCap.Round : LineCap.Butt;

            // Bốn nhánh chéo, xoay quanh tâm khi hạ gục.
            float rad = rotDeg * Mathf.Deg2Rad;
            float cs = Mathf.Cos(rad);
            float sn = Mathf.Sin(rad);
            painter.BeginPath();
            for (int q = 0; q < 4; q++)
            {
                float sx = (q & 1) == 0 ? -1f : 1f;
                float sy = (q & 2) == 0 ? -1f : 1f;
                painter.MoveTo(Rot(cx, cy, sx * outer, sy * outer, cs, sn));
                painter.LineTo(Rot(cx, cy, sx * inner, sy * inner, cs, sn));
            }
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
