using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Vòng chỉ hướng âm thanh quanh tâm màn hình (Painter2D): tám cung 45°, mỗi cung đậm theo độ mạnh 0–1 và có mũi nhọn ra ngoài,
    /// nên phân biệt được bằng hình chứ không chỉ bằng màu. Cung 0 = phía trước (đỉnh vòng), tăng theo chiều kim đồng hồ.
    /// </summary>
    public sealed class SoundDirectionElement : VisualElement
    {
        private readonly float[] _sectors = new float[SoundDirection.SectorCount];
        private int _paletteVersion = -1;

        public SoundDirectionElement()
        {
            name = "access-direction";
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            style.left = 0f;
            style.right = 0f;
            style.top = 0f;
            style.bottom = 0f;
            style.display = DisplayStyle.None;
            generateVisualContent += OnGenerateVisualContent;
        }

        /// <summary>Độ đậm hiện tại của cung (0–1).</summary>
        public float SectorValue(int sector) => _sectors[sector];

        /// <summary>Cập nhật độ đậm tám cung; vẽ lại khi có đổi đáng kể hoặc bảng màu đổi. Hết sáng thì ẩn phần tử.</summary>
        public void SetSectors(float[] values, bool any)
        {
            bool changed = ColorblindPalette.Version != _paletteVersion;
            for (int i = 0; i < _sectors.Length; i++)
            {
                float v = any ? values[i] : 0f;
                if (Mathf.Abs(v - _sectors[i]) > 0.02f || (v == 0f && _sectors[i] != 0f))
                {
                    _sectors[i] = v;
                    changed = true;
                }
            }

            DisplayStyle d = any ? DisplayStyle.Flex : DisplayStyle.None;
            if (style.display != d) style.display = d;
            if (changed && any)
            {
                _paletteVersion = ColorblindPalette.Version;
                MarkDirtyRepaint();
            }
        }

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            float w = contentRect.width, h = contentRect.height;
            if (w <= 1f || h <= 1f) return;
            Vector2 c = new Vector2(w * 0.5f, h * 0.5f);
            float radius = Mathf.Min(w, h) * 0.24f;
            Color baseCol = ColorblindPalette.Current.Accent;
            Painter2D p = mgc.painter2D;
            p.lineCap = LineCap.Butt;
            for (int i = 0; i < _sectors.Length; i++)
            {
                float v = _sectors[i];
                if (v <= 0.02f) continue;
                float mid = -90f + i * 45f; // 0° của Painter2D = +x, y xuống: -90 = đỉnh
                Color col = new Color(baseCol.r, baseCol.g, baseCol.b, Mathf.Clamp01(0.25f + v * 0.75f));
                p.strokeColor = col;
                p.lineWidth = 5f + 5f * v;
                p.BeginPath();
                p.Arc(c, radius, mid - 17f, mid + 17f);
                p.Stroke();

                // Mũi nhọn ra ngoài ở giữa cung.
                float rad = mid * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                Vector2 perp = new Vector2(-dir.y, dir.x);
                Vector2 b = c + dir * (radius + 8f + 6f * v);
                p.fillColor = col;
                p.BeginPath();
                p.MoveTo(b + dir * (10f + 6f * v));
                p.LineTo(b + perp * (6f + 3f * v));
                p.LineTo(b - perp * (6f + 3f * v));
                p.ClosePath();
                p.Fill();
            }
        }
    }

    /// <summary>Mũi tên nhỏ trong dòng phụ đề (Painter2D), xoay theo cung hướng 0–7 (0 = lên).</summary>
    public sealed class CaptionArrowElement : VisualElement
    {
        private int _sector = -1;
        private Color _color = Color.white;

        public CaptionArrowElement()
        {
            pickingMode = PickingMode.Ignore;
            style.width = 18f;
            style.height = 18f;
            style.marginRight = 6f;
            generateVisualContent += OnGenerateVisualContent;
        }

        public int Sector => _sector;

        public void Set(int sector, Color color)
        {
            if (sector == _sector && color == _color) return;
            _sector = sector;
            _color = color;
            MarkDirtyRepaint();
        }

        private void OnGenerateVisualContent(MeshGenerationContext mgc)
        {
            if (_sector < 0) return;
            float w = contentRect.width, h = contentRect.height;
            if (w <= 1f || h <= 1f) return;
            Vector2 c = new Vector2(w * 0.5f, h * 0.5f);
            float a = SoundDirection.SectorCenterDegrees(_sector) * Mathf.Deg2Rad;
            float cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector2 Rot(float x, float y) => new Vector2(c.x + x * cos - y * sin, c.y + x * sin + y * cos);
            Painter2D p = mgc.painter2D;
            p.fillColor = _color;
            p.BeginPath();
            p.MoveTo(Rot(0f, -8f));
            p.LineTo(Rot(6f, 6f));
            p.LineTo(Rot(0f, 2.5f));
            p.LineTo(Rot(-6f, 6f));
            p.ClosePath();
            p.Fill();
        }
    }
}
