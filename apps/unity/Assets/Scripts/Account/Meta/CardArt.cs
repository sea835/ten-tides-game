// Nền thẻ tên (calling card): dải màu chuyển 100° phủ hoa văn, nướng sẵn thành Texture2D (mỗi thẻ một lần, giữ trong bộ nhớ đệm).
// Hoa văn là bản điểm ảnh của các lớp CSS bên web (repeating-linear-gradient, conic, radial...), chu kỳ tính bằng "điểm ảnh CSS".
// TS: apps/client/src/progress/CallingCard.tsx dòng 12–42 (patternLayer, cardStyle)
using System;
using System.Collections.Generic;
using TenTides.Core.Meta;
using UnityEngine;

namespace TenTides.Account.Meta
{
    public static class CardArt
    {
        public const int Width = 480;
        public const int Height = 120;

        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();

        /// <summary>Thẻ mặc định khi chưa lắp thẻ nào (thẻ đầu danh mục).</summary>
        public static CallingCardDef Default => CallingCards.List[0];

        /// <summary>Thẻ theo id; rỗng hoặc lạ thì thẻ mặc định.</summary>
        public static CallingCardDef Resolve(string cardId)
        {
            return !string.IsNullOrEmpty(cardId) && CallingCards.ById.TryGetValue(cardId, out CallingCardDef d) ? d : Default;
        }

        /// <summary>Texture nền của thẻ (không huỷ; dùng chung).</summary>
        public static Texture2D Get(CallingCardDef def)
        {
            if (Cache.TryGetValue(def.Id, out Texture2D t) && t != null) return t;
            t = Bake(def);
            Cache[def.Id] = t;
            return t;
        }

        /// <summary>Số thẻ đã nướng (cho test).</summary>
        public static int CachedCount => Cache.Count;

        public static Texture2D Bake(CallingCardDef def)
        {
            var px = new Color32[Width * Height];
            Color from = MetaColor.Hex(def.From);
            Color to = MetaColor.Hex(def.To);
            Color acc = MetaColor.Hex(def.Accent);
            // linear-gradient(100deg): hướng (sin, -cos) trong toạ độ y xuống.
            float ang = 100f * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Sin(ang), -Mathf.Cos(ang));
            float len = Mathf.Abs(Width * dir.x) + Mathf.Abs(Height * dir.y);
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    // Texture2D có gốc ở góc dưới trái: đổi sang y xuống của CSS.
                    float cy = Height - 1 - y + 0.5f;
                    float cx = x + 0.5f;
                    float t = Mathf.Clamp01(((cx - Width * 0.5f) * dir.x + (cy - Height * 0.5f) * dir.y) / len + 0.5f);
                    Color c = Color.Lerp(from, to, t);
                    c.a = 1f;
                    float a = PatternAlpha(def.Pattern, cx, cy, out Color tint, acc);
                    if (a > 0f)
                    {
                        c = new Color(c.r + (tint.r - c.r) * a, c.g + (tint.g - c.g) * a, c.b + (tint.b - c.b) * a, 1f);
                    }

                    px[y * Width + x] = c;
                }
            }

            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = "card_" + def.Id,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        /// <summary>Độ phủ (0–1) và màu của hoa văn tại điểm ảnh (cx, cy) (y xuống).</summary>
        public static float PatternAlpha(CardPattern pattern, float cx, float cy, out Color tint, Color accent)
        {
            tint = accent;
            switch (pattern)
            {
                case CardPattern.Stripes:
                {
                    // repeating-linear-gradient(135deg, a2e 0 3px, transparent 3px 16px)
                    float pos = (cx - Width * 0.5f) * 0.7071f + (cy - Height * 0.5f) * 0.7071f + (Width * 0.7071f + Height * 0.7071f) * 0.5f;
                    return Mod(pos, 16f) < 3f ? 0.18f : 0f;
                }
                case CardPattern.Chevrons:
                {
                    // Hai tam giác góc 24×24: 135° ở góc trên trái và 225° ở góc trên phải, lệch -12px.
                    float u = Mod(cx + 12f, 24f);
                    float v = Mod(cy, 24f);
                    return (u + v < 12f || u - v > 12f) ? 0.15f : 0f;
                }
                case CardPattern.Grid:
                    return (Mod(cy, 14f) < 1f || Mod(cx, 14f) < 1f) ? 0.133f : 0f;
                case CardPattern.Rays:
                {
                    // repeating-conic-gradient(from 0deg at 82% 50%, a33 0 7deg, transparent 7deg 20deg)
                    float dx = cx - Width * 0.82f;
                    float dy = cy - Height * 0.5f;
                    float deg = Mathf.Atan2(dx, -dy) * Mathf.Rad2Deg;
                    if (deg < 0f) deg += 360f;
                    return Mod(deg, 20f) < 7f ? 0.2f : 0f;
                }
                case CardPattern.Waves:
                {
                    // radial-gradient(circle at 50% 120%, transparent 12px, a2a 13px 15px, transparent 16px) mỗi ô 28×16
                    float u = Mod(cx, 28f) - 14f;
                    float v = Mod(cy, 16f) - 19.2f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    if (d <= 12f || d >= 16f) return 0f;
                    float edge = d < 13f ? d - 12f : d > 15f ? 16f - d : 1f;
                    return 0.165f * edge;
                }
                case CardPattern.Camo:
                {
                    float nx = cx / Width, ny = cy / Height;
                    float a = 0f;
                    a = Mathf.Max(a, Blob(nx, ny, 0.20f, 0.30f, 0.18f, 0.40f, 0.188f));
                    a = Mathf.Max(a, Blob(nx, ny, 0.55f, 0.70f, 0.14f, 0.34f, 0.157f));
                    if (a > 0f) return a;
                    float dark = Mathf.Max(Blob(nx, ny, 0.80f, 0.25f, 0.12f, 0.30f, 0.25f), Blob(nx, ny, 0.38f, 0.80f, 0.16f, 0.36f, 0.22f));
                    if (dark > 0f) { tint = Color.black; return dark; }
                    return 0f;
                }
                case CardPattern.Stars:
                {
                    // radial-gradient(circle, a66 0 1.4px, transparent 2px) ô 18×14, và lớp thứ hai nhỏ hơn lệch (9, 7)
                    float u = Mod(cx, 18f) - 9f;
                    float v = Mod(cy, 14f) - 7f;
                    float d = Mathf.Sqrt(u * u + v * v);
                    float big = d <= 1.4f ? 0.4f : d < 2f ? 0.4f * (2f - d) / 0.6f : 0f;
                    float u2 = Mod(cx + 9f, 18f) - 9f;
                    float v2 = Mod(cy + 7f, 14f) - 7f;
                    float d2 = Mathf.Sqrt(u2 * u2 + v2 * v2);
                    float small = d2 <= 1f ? 0.2f : d2 < 1.5f ? 0.2f * (1.5f - d2) / 0.5f : 0f;
                    return Mathf.Max(big, small);
                }
                case CardPattern.Circuit:
                {
                    float lineV = Mod(cx, 23f) >= 22f ? 0.333f : 0f;
                    float lineH = Mod(cy, 16f) >= 15f ? 0.267f : 0f;
                    if (lineH > lineV && lineH > 0f) tint = MetaColor.Hex("#22e4ff");
                    float line = Mathf.Max(lineV, lineH);
                    // ellipse 60% 120% at 80% 50%: a40 -> transparent ở 70%
                    float ex = (cx - Width * 0.8f) / (Width * 0.6f);
                    float ey = (cy - Height * 0.5f) / (Height * 1.2f);
                    float d = Mathf.Sqrt(ex * ex + ey * ey);
                    float glow = d < 0.7f ? 0.25f * (1f - d / 0.7f) : 0f;
                    return Mathf.Max(line, glow);
                }
                default:
                    return 0f;
            }
        }

        private static float Blob(float nx, float ny, float cx, float cy, float rx, float ry, float alpha)
        {
            float dx = (nx - cx) / rx;
            float dy = (ny - cy) / ry;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d <= 0.95f) return alpha;
            return d < 1f ? alpha * (1f - d) / 0.05f : 0f;
        }

        private static float Mod(float a, float m)
        {
            float r = a % m;
            return r < 0f ? r + m : r;
        }
    }
}
