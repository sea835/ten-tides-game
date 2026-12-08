using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Draws the diagonal X hitmarker around the center reticle using UI Toolkit Painter2D.
    /// </summary>
    public sealed class HitmarkerElement : VisualElement
    {
        private static readonly Color NormalColor = Color.white;
        private static readonly Color HeadshotColor = new Color(1f, 0.80f, 0f, 1f); // #ffcc00
        private static readonly Color KillColor = new Color(1f, 0.231f, 0.184f, 1f); // #ff3b2f
        private static readonly Color ArmorColor = new Color(0.624f, 0.706f, 0.780f, 1f); // #9fb4c7

        private HitmarkerKind _kind;
        private bool _armor;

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

            if (_kind != kind || _armor != armor)
            {
                _kind = kind;
                _armor = armor;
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
            float inner = _kind == HitmarkerKind.Kill ? 6f : 5f;
            float outer = _kind == HitmarkerKind.Kill ? 15f : 11f;

            Color col = _kind == HitmarkerKind.Kill
                ? KillColor
                : (_armor ? ArmorColor : (_kind == HitmarkerKind.Headshot ? HeadshotColor : NormalColor));

            Painter2D painter = mgc.painter2D;
            painter.strokeColor = col;
            painter.lineWidth = _kind == HitmarkerKind.Kill ? 3f : 2.2f;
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
        }
    }
}
