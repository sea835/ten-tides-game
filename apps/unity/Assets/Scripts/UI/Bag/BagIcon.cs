using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI.Bag
{
    /// <summary>Hình bóng nhìn nghiêng của phụ kiện (nòng quay sang trái như súng trên tay), vẽ trong ô 48×20.</summary>
    public sealed class BagIcon : VisualElement
    {
        private string _id = "";
        private Color _color;

        public BagIcon()
        {
            pickingMode = PickingMode.Ignore;
            style.width = 48f;
            style.height = 20f;
            generateVisualContent += Draw;
        }

        public void Set(string itemId, Color color)
        {
            _id = itemId ?? "";
            _color = color;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext ctx)
        {
            if (_id.Length == 0) return;
            Painter2D p = ctx.painter2D;
            p.fillColor = _color;
            switch (_id)
            {
                case "reddot":
                    Box(p, 12, 15, 24, 4); // đế
                    Shape(p, 14, 15, 16, 3, 24, 3, 22, 15);
                    Box(p, 28, 9, 6, 6);
                    break;
                case "holo":
                    Box(p, 8, 14, 32, 5);
                    Shape(p, 10, 14, 10, 3, 16, 3, 16, 14);
                    Box(p, 10, 2, 22, 3);
                    Box(p, 28, 5, 12, 9);
                    break;
                case "comp":
                    Box(p, 12, 6, 30, 8);
                    Box(p, 6, 5, 6, 10);
                    Box(p, 16, 3, 3, 3);
                    Box(p, 23, 3, 3, 3);
                    Box(p, 30, 3, 3, 3);
                    break;
                case "flashhider":
                    Box(p, 20, 6, 22, 8);
                    Box(p, 4, 5, 16, 2);
                    Box(p, 4, 9, 16, 2);
                    Box(p, 4, 13, 16, 2);
                    break;
                case "suppressor":
                    Box(p, 2, 5, 40, 10);
                    Box(p, 42, 7, 5, 6);
                    break;
                case "flashlight":
                    Box(p, 16, 6, 22, 8); // thân
                    Shape(p, 16, 6, 8, 3, 8, 17, 16, 14);
                    Box(p, 38, 8, 5, 4);
                    Box(p, 22, 14, 10, 4); // kẹp ray
                    break;
                case "choke":
                    Shape(p, 10, 4, 38, 7, 38, 13, 10, 16);
                    Box(p, 38, 6, 6, 8);
                    break;
                case "vgrip":
                    Box(p, 10, 2, 28, 4);
                    Shape(p, 19, 6, 29, 6, 28, 20, 20, 20);
                    break;
                case "halfgrip":
                    Box(p, 10, 3, 28, 4);
                    Shape(p, 17, 7, 31, 7, 28, 15, 20, 15);
                    break;
                case "agrip":
                    Box(p, 6, 3, 36, 4);
                    Shape(p, 8, 7, 40, 7, 40, 10, 30, 17);
                    break;
                case "bipod":
                    Box(p, 16, 1, 16, 4);
                    Shape(p, 18, 5, 22, 5, 10, 20, 6, 20);
                    Shape(p, 26, 5, 30, 5, 42, 20, 38, 20);
                    break;
                case "extmag":
                    Shape(p, 20, 0, 30, 0, 24, 20, 13, 18);
                    break;
                case "quickmag":
                    Shape(p, 20, 1, 30, 1, 27, 15, 17, 14);
                    Box(p, 14, 15, 16, 4); // dây rút
                    break;
                case "extquick":
                    Shape(p, 21, 0, 31, 0, 25, 17, 15, 15);
                    Box(p, 12, 17, 17, 3);
                    break;
                case "dualmag":
                    Shape(p, 13, 1, 22, 1, 19, 19, 9, 18);
                    Shape(p, 28, 1, 37, 1, 34, 19, 24, 18);
                    Box(p, 16, 7, 18, 3);
                    break;
                case "tacstock":
                    Box(p, 4, 4, 30, 5);
                    Shape(p, 12, 9, 18, 9, 36, 17, 36, 20);
                    Box(p, 36, 3, 7, 17);
                    break;
                case "cheekpad":
                    Shape(p, 10, 12, 14, 5, 34, 5, 40, 12);
                    Box(p, 6, 12, 38, 5);
                    break;
                default: // x2..x20: ống kính, càng phóng lớn càng dài
                    float len = _id == "x2" ? 24 : _id == "x4" ? 30 : _id == "x8" ? 36 : 42;
                    float x = 24 - len / 2;
                    Shape(p, x, 2, x + 8, 5, x + 8, 12, x, 15);
                    Box(p, x + 8, 5, len - 14, 7);
                    Box(p, x + len - 6, 3, 6, 11);
                    Box(p, 20, 12, 8, 3);
                    Box(p, 17, 15, 14, 4);
                    Box(p, 21, 2, 6, 3); // núm chỉnh
                    break;
            }
        }

        private static void Box(Painter2D p, float x, float y, float w, float h) => Shape(p, x, y, x + w, y, x + w, y + h, x, y + h);

        private static void Shape(Painter2D p, float x0, float y0, float x1, float y1, float x2, float y2, float x3, float y3)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(x0, y0));
            p.LineTo(new Vector2(x1, y1));
            p.LineTo(new Vector2(x2, y2));
            p.LineTo(new Vector2(x3, y3));
            p.ClosePath();
            p.Fill();
        }
    }
}
