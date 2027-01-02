using TenTides.Core.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    public enum BodyPart { Head, Torso, ArmL, ArmR, LegL, LegR }

    public enum BodyState { Ok, Wounded, Bleeding, Lost, Tourniquet }

    /// <summary>
    /// Hình người nhỏ cạnh thanh máu, nhìn từ sau lưng (trái của mình ở bên trái màn hình). Mỗi trạng thái khác cả hình lẫn màu:
    /// lành = khối đặc xám; bị thương = vạch chéo; chảy máu = có giọt; mất = chỉ còn viền và dấu ✕; đã garô = viền và băng trắng.
    /// </summary>
    public sealed class BodyElement : VisualElement
    {
        public const float Width = 36f, Height = 54f;

        // Khung từng phần (x, y, rộng, cao) trong ô 36×54.
        private static readonly Rect[] Parts =
        {
            new Rect(13f, 0f, 10f, 10f),
            new Rect(11f, 11f, 14f, 20f),
            new Rect(3f, 12f, 7f, 20f),
            new Rect(26f, 12f, 7f, 20f),
            new Rect(11f, 32f, 6.5f, 22f),
            new Rect(18.5f, 32f, 6.5f, 22f),
        };

        private int _wounds = -1;
        private int _palette = -1;

        public BodyElement()
        {
            name = "body-figure";
            pickingMode = PickingMode.Ignore;
            style.width = Width;
            style.height = Height;
            style.flexShrink = 0f;
            generateVisualContent += Draw;
        }

        public void Set(int wounds)
        {
            if (wounds == _wounds && _palette == HudPalette.Version) return;
            _wounds = wounds;
            _palette = HudPalette.Version;
            MarkDirtyRepaint();
        }

        public static BodyState StateOf(int wounds, BodyPart part)
        {
            bool bleeding = WoundState.BleedLevel(wounds) > 0;
            if (part == BodyPart.Head) return BodyState.Ok;
            if (part == BodyPart.Torso)
                return (wounds & WoundState.Bits.Torso) == 0 ? BodyState.Ok : bleeding ? BodyState.Bleeding : BodyState.Wounded;

            int i = (int)part - (int)BodyPart.ArmL; // ArmL, ArmR, LegL, LegR: đúng thứ tự bit 0–3 và 6–9
            if ((wounds & (WoundState.Bits.LostArmL << i)) != 0)
                return (wounds & WoundState.Bits.Tourniquet) != 0 ? BodyState.Tourniquet : bleeding ? BodyState.Bleeding : BodyState.Lost;
            return (wounds & (WoundState.Bits.ArmL << i)) != 0 ? BodyState.Wounded : BodyState.Ok;
        }

        private static bool Lost(int wounds, BodyPart part) =>
            part >= BodyPart.ArmL && (wounds & (WoundState.Bits.LostArmL << ((int)part - (int)BodyPart.ArmL))) != 0;

        /// <summary>Có chi đã mất, đang chảy máu và chưa buộc garô.</summary>
        public static bool NeedsTourniquet(int wounds)
        {
            for (BodyPart p = BodyPart.ArmL; p <= BodyPart.LegR; p++)
                if (Lost(wounds, p) && StateOf(wounds, p) == BodyState.Bleeding) return true;
            return false;
        }

        private void Draw(MeshGenerationContext mgc)
        {
            Painter2D p = mgc.painter2D;
            int wounds = Mathf.Max(0, _wounds);
            for (var part = BodyPart.Head; part <= BodyPart.LegR; part++)
            {
                Rect r = Parts[(int)part];
                BodyState state = StateOf(wounds, part);
                bool lost = Lost(wounds, part);

                Box(p, r);
                if (lost)
                {
                    p.strokeColor = HudPalette.Kill;
                    p.lineWidth = 1.2f;
                    p.Stroke();
                }
                else
                {
                    p.fillColor = state == BodyState.Ok ? HudPalette.TextDim : state == BodyState.Wounded ? HudPalette.Warn : HudPalette.Kill;
                    p.Fill();
                }

                switch (state)
                {
                    case BodyState.Wounded: // vạch chéo tối trên khối
                        p.strokeColor = Color.black;
                        p.lineWidth = 1.6f;
                        p.BeginPath();
                        for (float y = r.yMin + 5f; y < r.yMax; y += 5f)
                        {
                            p.MoveTo(new Vector2(r.xMin, y));
                            p.LineTo(new Vector2(r.xMax, y - 4f));
                        }

                        p.Stroke();
                        break;
                    case BodyState.Bleeding:
                        Drop(p, r.center);
                        break;
                    case BodyState.Lost:
                        p.strokeColor = HudPalette.Kill;
                        p.lineWidth = 1.5f;
                        p.BeginPath();
                        p.MoveTo(new Vector2(r.xMin, r.center.y - 4f));
                        p.LineTo(new Vector2(r.xMax, r.center.y + 4f));
                        p.MoveTo(new Vector2(r.xMax, r.center.y - 4f));
                        p.LineTo(new Vector2(r.xMin, r.center.y + 4f));
                        p.Stroke();
                        break;
                    case BodyState.Tourniquet:
                        Box(p, new Rect(r.xMin - 2f, r.yMin + 3f, r.width + 4f, 4f));
                        p.fillColor = Color.white;
                        p.Fill();
                        break;
                }
            }
        }

        private static void Box(Painter2D p, Rect r)
        {
            p.BeginPath();
            p.MoveTo(new Vector2(r.xMin, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMin));
            p.LineTo(new Vector2(r.xMax, r.yMax));
            p.LineTo(new Vector2(r.xMin, r.yMax));
            p.ClosePath();
        }

        private static void Drop(Painter2D p, Vector2 c)
        {
            p.BeginPath();
            p.MoveTo(c + new Vector2(0f, -6f));
            p.LineTo(c + new Vector2(3.5f, 1f));
            p.Arc(c + new Vector2(0f, 1f), 3.5f, 0f, 180f);
            p.ClosePath();
            p.fillColor = Color.white;
            p.Fill();
            p.strokeColor = Color.black;
            p.lineWidth = 1f;
            p.Stroke();
        }
    }
}
