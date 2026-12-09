// Huy hiệu (emblem) vẽ bằng Painter2D: nền tròn, hình biểu tượng ở giữa. Toạ độ trong khung 64 × 64 như SVG của bản web.
// TS: apps/client/src/progress/Emblem.tsx dòng 1–93
using System.Collections.Generic;
using System.Globalization;
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class EmblemElement : VisualElement
    {
        private const float View = 64f;
        private static readonly Color Ink = new Color(0.067f, 0.067f, 0.067f, 1f);

        private string _id = "";

        public EmblemElement(string id = "", float size = 32f)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("mt-emblem");
            generateVisualContent += OnGenerate;
            SetSize(size);
            SetEmblem(id);
        }

        public string EmblemId => _id;

        /// <summary>Id huy hiệu (rỗng hoặc lạ thì không vẽ gì và phần tử ẩn).</summary>
        public void SetEmblem(string id)
        {
            _id = id ?? "";
            bool ok = Emblems.ById.TryGetValue(_id, out EmblemDef def);
            tooltip = ok ? MetaText.EmblemName(def) : "";
            style.display = ok ? DisplayStyle.Flex : DisplayStyle.None;
            MarkDirtyRepaint();
        }

        public void SetSize(float size)
        {
            style.width = size;
            style.height = size;
            style.flexShrink = 0;
        }

        private void OnGenerate(MeshGenerationContext mgc)
        {
            if (!Emblems.ById.TryGetValue(_id, out EmblemDef def)) return;
            Rect r = contentRect;
            if (r.width < 1f || r.height < 1f) return;
            Painter2D p = mgc.painter2D;
            var f = new ArtFrame(r, View, View);
            Draw(p, f, def);
        }

        /// <summary>Vẽ huy hiệu vào khung f (dùng được ngoài phần tử, vd. trong test).</summary>
        public static void Draw(Painter2D p, ArtFrame f, EmblemDef def)
        {
            Color c = MetaColor.Hex(def.Color);
            VectorArt.FillCircle(p, f, 32f, 32f, 31f, MetaColor.Hex(def.Back));
            VectorArt.StrokeCircle(p, f, 32f, 32f, 31f, new Color(c.r, c.g, c.b, 0.55f), 2f);
            Shape(p, f, def.Shape, c);
        }

        private static List<Vector2> Poly(string points)
        {
            var list = new List<Vector2>();
            foreach (string pair in points.Split(' '))
            {
                string[] xy = pair.Split(',');
                list.Add(new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture), float.Parse(xy[1], CultureInfo.InvariantCulture)));
            }

            return list;
        }

        private static void Shape(Painter2D p, ArtFrame f, EmblemShape kind, Color c)
        {
            switch (kind)
            {
                case EmblemShape.Anchor:
                    VectorArt.StrokeCircle(p, f, 32f, 14f, 5f, c, 4f);
                    VectorArt.StrokePath(p, f, "M32 19 V52 M22 27 H42 M14 38 Q16 52 32 52 Q48 52 50 38", c, 4f);
                    VectorArt.StrokePath(p, f, "M10 42 L14 37 L19 41 M54 42 L50 37 L45 41", c, 4f);
                    break;
                case EmblemShape.Star:
                    VectorArt.FillPolygon(p, f, Poly("32,8 38.5,25 56,25 42,36 47.5,54 32,43 16.5,54 22,36 8,25 25.5,25"), c);
                    break;
                case EmblemShape.Crosshair:
                    VectorArt.StrokeCircle(p, f, 32f, 32f, 16f, c, 3.5f);
                    VectorArt.FillCircle(p, f, 32f, 32f, 3f, c);
                    VectorArt.StrokePath(p, f, "M32 6 V20 M32 44 V58 M6 32 H20 M44 32 H58", c, 3.5f);
                    break;
                case EmblemShape.Shield:
                    VectorArt.FillPath(p, f, "M32 7 L52 14 V31 Q52 49 32 58 Q12 49 12 31 V14 Z", c);
                    VectorArt.FillPath(p, f, "M32 14 L45 19 V31 Q45 44 32 51 Z", new Color(0f, 0f, 0f, 0.22f));
                    break;
                case EmblemShape.Wings:
                    VectorArt.FillPath(p, f, "M30 30 Q18 16 4 18 Q10 22 12 26 Q6 27 4 30 Q12 31 14 34 Q9 37 9 40 Q20 40 30 36 Z", c);
                    VectorArt.FillPath(p, f, "M34 30 Q46 16 60 18 Q54 22 52 26 Q58 27 60 30 Q52 31 50 34 Q55 37 55 40 Q44 40 34 36 Z", c);
                    VectorArt.FillCircle(p, f, 32f, 32f, 5f, c);
                    VectorArt.FillPath(p, f, "M28 38 L32 50 L36 38 Z", c);
                    break;
                case EmblemShape.Skull:
                    VectorArt.FillPath(p, f, "M32 9 C18 9 12 19 12 29 C12 36 16 40 20 42 V50 H44 V42 C48 40 52 36 52 29 C52 19 46 9 32 9 Z", c);
                    VectorArt.FillEllipse(p, f, 24f, 30f, 5f, 6f, Ink);
                    VectorArt.FillEllipse(p, f, 40f, 30f, 5f, 6f, Ink);
                    VectorArt.FillPath(p, f, "M32 36 L29 42 H35 Z", Ink);
                    VectorArt.StrokePath(p, f, "M26 46 V50 M32 46 V50 M38 46 V50", Ink, 2f);
                    break;
                case EmblemShape.Lightning:
                    VectorArt.FillPolygon(p, f, Poly("36,5 14,36 29,36 24,59 50,26 35,26 42,5"), c);
                    break;
                case EmblemShape.Crown:
                    VectorArt.FillPath(p, f, "M10 46 L8 18 L21 31 L32 12 L43 31 L56 18 L54 46 Z", c);
                    VectorArt.FillRect(p, f, 10f, 48f, 44f, 6f, c);
                    VectorArt.FillCircle(p, f, 8f, 17f, 3f, c);
                    VectorArt.FillCircle(p, f, 32f, 11f, 3f, c);
                    VectorArt.FillCircle(p, f, 56f, 17f, 3f, c);
                    break;
                case EmblemShape.Wave:
                    VectorArt.StrokePath(p, f, "M6 40 Q14 30 22 40 T38 40 T54 40 T62 38", c, 4.5f);
                    VectorArt.StrokePath(p, f, "M8 28 Q14 14 26 18 Q20 22 22 28 Q30 18 40 24", c, 4.5f);
                    VectorArt.StrokePath(p, f, "M6 50 Q14 44 22 50 T38 50 T56 50", new Color(c.r, c.g, c.b, 0.6f), 4.5f);
                    break;
                case EmblemShape.Dragon:
                    VectorArt.FillPath(p, f, "M14 50 Q8 36 20 28 Q30 22 26 12 Q38 16 40 26 L52 22 L46 30 L56 34 L44 36 Q40 48 26 46 Q20 46 20 52 Z", c);
                    VectorArt.FillCircle(p, f, 42f, 28f, 1.8f, Ink);
                    break;
            }
        }
    }
}
