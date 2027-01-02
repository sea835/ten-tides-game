using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>Biểu tượng đèn pin cạnh ô đạn khi đèn gắn súng đang bật.</summary>
    public sealed partial class HudView
    {
        private VisualElement _lightIcon;

        private void UpdateLight(HudModel m)
        {
            if (_ammoBox == null) return;
            if (_lightIcon == null || _lightIcon.parent != _ammoBox)
            {
                if (!m.LightOn) return;
                _lightIcon = new VisualElement { name = "light-icon", pickingMode = PickingMode.Ignore };
                _lightIcon.style.position = Position.Absolute;
                _lightIcon.style.left = -34f;
                _lightIcon.style.bottom = 10f;
                _lightIcon.style.width = 28f;
                _lightIcon.style.height = 18f;
                _lightIcon.generateVisualContent += DrawLightIcon;
                _ammoBox.Add(_lightIcon);
            }

            DisplayStyle want = m.LightOn ? DisplayStyle.Flex : DisplayStyle.None;
            if (_lightIcon.style.display != want) _lightIcon.style.display = want;
        }

        private static void DrawLightIcon(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            p.fillColor = p.strokeColor = HudPalette.Accent;
            p.BeginPath(); // thân và đầu loa, chĩa sang phải
            p.MoveTo(new Vector2(0f, 6f));
            p.LineTo(new Vector2(9f, 6f));
            p.LineTo(new Vector2(15f, 3f));
            p.LineTo(new Vector2(15f, 15f));
            p.LineTo(new Vector2(9f, 12f));
            p.LineTo(new Vector2(0f, 12f));
            p.ClosePath();
            p.Fill();
            p.lineWidth = 2f;
            foreach (float dy in new[] { -6f, 0f, 6f }) // ba tia
            {
                p.BeginPath();
                p.MoveTo(new Vector2(19f, 9f + dy * 0.5f));
                p.LineTo(new Vector2(27f, 9f + dy));
                p.Stroke();
            }
        }
    }
}
