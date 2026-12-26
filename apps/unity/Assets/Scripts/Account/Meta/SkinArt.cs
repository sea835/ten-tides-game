// Ô xem trước skin: hình bóng khẩu súng (mặt nạ) phủ màu/hoa văn của skin, nướng sẵn thành Texture2D 360×120 (mỗi skin một lần).
// Hoa văn là bản điểm ảnh của các lớp gradient CSS bên web; chu kỳ tính theo "điểm ảnh CSS" của ô rộng 96 px.
// TS: apps/client/src/gacha/swatch.ts dòng 8–83 (swatchBackground), gacha/gacha.css dòng 106–113 (mặt nạ hình súng)
using System.Collections.Generic;
using TenTides.Core.Meta;
using UnityEngine;

namespace TenTides.Account.Meta
{
    public static class SkinArt
    {
        public const int Width = 360;
        public const int Height = 120;

        /// <summary>Số điểm ảnh nướng trên một điểm ảnh CSS của ô rộng 96 px.</summary>
        private const float PxPerCss = Width / 96f;

        private const string DefaultKey = "(default)";
        private const string DefaultWeaponId = "m416";
        private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, float[]> Masks = new Dictionary<string, float[]>();

        /// <summary>Số ô đã nướng (cho test).</summary>
        public static int CachedCount => Cache.Count;

        /// <summary>Ô của skin; id rỗng hoặc lạ thì ô "Mặc định" (xám trơn). Skin riêng của súng tự dùng hình súng đó.</summary>
        public static Texture2D Get(string skinId) => Get(skinId, null);

        /// <summary>Ô của skin theo hình bóng khẩu <paramref name="weaponId"/> (mặc định M416 nếu trống).</summary>
        public static Texture2D Get(string skinId, string weaponId)
        {
            SkinDef def = !string.IsNullOrEmpty(skinId) && Skins.ById.TryGetValue(skinId, out SkinDef found) ? found : null;
            string skinKey = def != null ? def.Id : DefaultKey;
            string normWeapon = NormalizeWeaponId(weaponId);
            string resolvedWeapon = normWeapon ?? NormalizeWeaponId(def?.Weapon) ?? DefaultWeaponId;
            // Giữ khoá cache bare khi dùng hình mặc định để SkinArt.Get("") == SkinArt.Get("khong-co") và tương thích test cũ.
            string cacheKey = resolvedWeapon == DefaultWeaponId ? skinKey : $"{skinKey}@{resolvedWeapon}";
            if (Cache.TryGetValue(cacheKey, out Texture2D t) && t != null) return t;
            t = Bake(def?.Finish, resolvedWeapon);
            t.name = "skin_" + cacheKey;
            Cache[cacheKey] = t;
            return t;
        }

        private static string NormalizeWeaponId(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId)) return null;
            string norm = weaponId.Trim().ToLowerInvariant();
            if (norm == "akm" || norm == "rpg7" || norm == "m416") return norm;
            return DefaultWeaponId;
        }

        /// <summary>
        /// Ô vuông lặp được (wrap Repeat) của hoa văn/rằn ri/chuyển màu, dùng làm hình dán lên mô hình súng 3D (xem trước Gunsmith).
        /// Mỗi cạnh ứng với 48 điểm ảnh CSS của hoa văn.
        /// </summary>
        public static Texture2D BakeTile(SkinFinish finish, int size = 128)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color c = Shade(finish, (x + 0.5f) / size * 48f, (size - 1 - y + 0.5f) / size * 48f);
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            }

            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(px);
            tex.Apply(true, false);
            return tex;
        }

        // ------------------------------------------------------------------ mặt nạ hình súng

        // Đường bao trong khung 120 × 40 (như SVG --gun của web): M416 mặc định.
        private static readonly Vector2[] GunPoly =
        {
            new Vector2(2, 14), new Vector2(22, 11), new Vector2(22, 10), new Vector2(78, 10), new Vector2(78, 13), new Vector2(118, 13),
            new Vector2(118, 17), new Vector2(78, 17), new Vector2(78, 22), new Vector2(61, 22), new Vector2(63, 36), new Vector2(52, 36),
            new Vector2(49, 22), new Vector2(38, 22), new Vector2(35, 34), new Vector2(27, 34), new Vector2(30, 24), new Vector2(22, 25),
            new Vector2(4, 31),
        };

        // AKM trong khung 120 × 40: báng gỗ xuôi xuống, thân dập thép + đầu ruồi cao, ốp lót tay trước và băng đạn cong hình chuối.
        private static readonly Vector2[] AkmPoly =
        {
            new Vector2(2, 20), new Vector2(26, 13), new Vector2(26, 12), new Vector2(43, 12), new Vector2(45, 10), new Vector2(77, 10),
            new Vector2(79, 13), new Vector2(93, 13), new Vector2(95, 7), new Vector2(98, 7), new Vector2(99, 14), new Vector2(115, 14),
            new Vector2(115, 17), new Vector2(98, 17), new Vector2(96, 18), new Vector2(79, 18), new Vector2(79, 22), new Vector2(61, 22),
            new Vector2(64, 27), new Vector2(69, 32), new Vector2(75, 36), new Vector2(68, 39), new Vector2(58, 34), new Vector2(54, 28),
            new Vector2(52, 22), new Vector2(41, 22), new Vector2(38, 34), new Vector2(29, 34), new Vector2(32, 23), new Vector2(26, 23),
            new Vector2(3, 33), new Vector2(2, 24),
        };

        // RPG-7 trong khung 120 × 40: loa phụt loe sau, ống phóng dài kèm vỏ bọc nhiệt giữa, hai tay nắm và đầu đạn chống tăng nhọn nhô ở mũi.
        private static readonly Vector2[] Rpg7Poly =
        {
            new Vector2(4, 13), new Vector2(14, 15), new Vector2(30, 15), new Vector2(30, 12), new Vector2(34, 12), new Vector2(34, 14),
            new Vector2(64, 14), new Vector2(64, 15), new Vector2(86, 15), new Vector2(86, 12), new Vector2(89, 12), new Vector2(89, 15),
            new Vector2(94, 15), new Vector2(98, 16), new Vector2(105, 11), new Vector2(119, 18), new Vector2(105, 25), new Vector2(98, 20),
            new Vector2(94, 21), new Vector2(70, 21), new Vector2(70, 31), new Vector2(65, 31), new Vector2(65, 21), new Vector2(64, 21),
            new Vector2(64, 22), new Vector2(53, 22), new Vector2(51, 32), new Vector2(45, 32), new Vector2(47, 22), new Vector2(34, 22),
            new Vector2(34, 21), new Vector2(14, 21), new Vector2(4, 23),
        };

        /// <summary>Độ phủ 0–1 của hình súng mặc định (M416) tại điểm (x, y) trong khung 120 × 40.</summary>
        public static bool InsideGun(float x, float y) => InsideGun(DefaultWeaponId, x, y);

        /// <summary>Độ phủ 0–1 của hình súng theo mã khẩu <paramref name="weaponId"/> tại điểm (x, y) trong khung 120 × 40.</summary>
        public static bool InsideGun(string weaponId, float x, float y)
        {
            string id = NormalizeWeaponId(weaponId) ?? DefaultWeaponId;
            if (id == DefaultWeaponId && x >= 40f && x <= 62f && y >= 4f && y <= 9f) return true;
            Vector2[] poly = id == "akm" ? AkmPoly : id == "rpg7" ? Rpg7Poly : GunPoly;
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }

            return inside;
        }

        private static float[] Mask(string weaponId)
        {
            string id = NormalizeWeaponId(weaponId) ?? DefaultWeaponId;
            if (Masks.TryGetValue(id, out float[] cached)) return cached;
            var m = new float[Width * Height];
            const int ss = 3;
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int hit = 0;
                    for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float vx = (x + (sx + 0.5f) / ss) / 3f;
                        float vy = (y + (sy + 0.5f) / ss) / 3f;
                        if (InsideGun(id, vx, vy)) hit++;
                    }

                    m[y * Width + x] = hit / (float)(ss * ss);
                }
            }

            Masks[id] = m;
            return m;
        }

        /// <summary>Nướng ô cho một kiểu hoàn thiện (null là ô "Mặc định") theo hình bóng khẩu súng.</summary>
        public static Texture2D Bake(SkinFinish finish, string weaponId = null)
        {
            float[] mask = Mask(weaponId);
            var px = new Color32[Width * Height];
            for (int by = 0; by < Height; by++)
            {
                for (int bx = 0; bx < Width; bx++)
                {
                    float cov = mask[by * Width + bx];
                    if (cov <= 0f) continue;
                    // Điểm ảnh CSS (y xuống, gốc ở góc trên trái của ô).
                    float cx = (bx + 0.5f) / PxPerCss;
                    float cy = (by + 0.5f) / PxPerCss;
                    Color c = finish == null ? DefaultLook(cx, cy) : Shade(finish, cx, cy);
                    c.a = cov;
                    // Texture2D gốc ở góc dưới: dòng 0 của mặt nạ là phía trên của hình.
                    px[(Height - 1 - by) * Width + bx] = c;
                }
            }

            var tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        // ------------------------------------------------------------------ màu từng kiểu

        private const float W = 96f;
        private const float H = 32f;

        private static Color Over(Color dst, Color src, float a)
        {
            float k = Mathf.Clamp01(a);
            return new Color(dst.r + (src.r - dst.r) * k, dst.g + (src.g - dst.g) * k, dst.b + (src.b - dst.b) * k, 1f);
        }

        /// <summary>Vị trí 0–1 dọc đường gradient góc deg (CSS) của ô rộng W × cao H tại (x, y).</summary>
        private static float GradT(float deg, float x, float y, out float lengthPx)
        {
            float a = deg * Mathf.Deg2Rad;
            float dx = Mathf.Sin(a), dy = -Mathf.Cos(a);
            lengthPx = Mathf.Abs(W * dx) + Mathf.Abs(H * dy);
            return ((x - W * 0.5f) * dx + (y - H * 0.5f) * dy) / lengthPx + 0.5f;
        }

        /// <summary>Khoảng cách (px) dọc đường gradient từ điểm bắt đầu.</summary>
        private static float GradPx(float deg, float x, float y)
        {
            float t = GradT(deg, x, y, out float len);
            return t * len;
        }

        private static Color Stops(float t, params (float at, string hex)[] stops)
        {
            if (t <= stops[0].at) return MetaColor.Hex(stops[0].hex);
            for (int i = 1; i < stops.Length; i++)
            {
                if (t <= stops[i].at)
                {
                    float k = (t - stops[i - 1].at) / (stops[i].at - stops[i - 1].at);
                    return Color.Lerp(MetaColor.Hex(stops[i - 1].hex), MetaColor.Hex(stops[i].hex), k);
                }
            }

            return MetaColor.Hex(stops[stops.Length - 1].hex);
        }

        private static Color DefaultLook(float x, float y)
        {
            Color baseC = MetaColor.Hex("#2b2d30");
            float t = GradT(160f, x, y, out _);
            return Over(baseC, Color.white, t < 0.4f ? 0.14f * (1f - t / 0.4f) : 0f);
        }

        private static Color Pal(IReadOnlyList<string> list, int i)
        {
            if (list == null || list.Count == 0) return MetaColor.Hex("#444444");
            return MetaColor.Hex(list[i % list.Count]);
        }

        private static float Mod(float a, float m)
        {
            float r = a % m;
            return r < 0f ? r + m : r;
        }

        /// <summary>Elip phần trăm của ô: bán kính rx, ry và tâm (cx, cy) tính theo tỉ lệ ô; trả độ phủ có mép mềm 96–100%.</summary>
        private static float Blob(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x / W - cx) / rx;
            float dy = (y / H - cy) / ry;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            if (d <= 0.96f) return 1f;
            return d < 1f ? (1f - d) / 0.04f : 0f;
        }

        public static Color Shade(SkinFinish f, float x, float y)
        {
            switch (f.Kind)
            {
                case SkinFinishKind.Solid:
                {
                    // Kim loại thì vệt sáng rõ hơn.
                    float sheen = 0.08f + (float)f.Metalness * 0.3f;
                    float t = GradT(160f, x, y, out _);
                    Color c = MetaColor.Hex(f.Color);
                    c = Over(c, Color.white, t < 0.38f ? sheen * (1f - t / 0.38f) : 0f);
                    c = Over(c, Color.black, t > 0.38f ? (0.12f + (float)f.Roughness * 0.15f) * ((t - 0.38f) / 0.62f) : 0f);
                    return c;
                }
                case SkinFinishKind.Camo:
                {
                    IReadOnlyList<string> p = f.Palette;
                    Color c = Pal(p, 0);
                    c = Over(c, Pal(p, 1), Blob(x, y, 0.22f, 0.30f, 0.30f, 0.22f));
                    c = Over(c, Pal(p, 2), Blob(x, y, 0.70f, 0.62f, 0.26f, 0.30f));
                    c = Over(c, Pal(p, 3), Blob(x, y, 0.48f, 0.18f, 0.22f, 0.16f));
                    c = Over(c, Pal(p, 2), Blob(x, y, 0.88f, 0.20f, 0.18f, 0.24f));
                    c = Over(c, Pal(p, 3), Blob(x, y, 0.30f, 0.84f, 0.28f, 0.18f));
                    c = Over(c, Pal(p, 1), Blob(x, y, 0.58f, 0.42f, 0.14f, 0.12f));
                    return c;
                }
                case SkinFinishKind.Gradient:
                {
                    Color c = Color.Lerp(MetaColor.Hex(f.From), MetaColor.Hex(f.To), Mathf.Clamp01(GradT(115f, x, y, out _)));
                    float t = GradT(160f, x, y, out _);
                    return Over(c, Color.white, t < 0.4f ? 0.18f * (1f - t / 0.4f) : 0f);
                }
                case SkinFinishKind.Pattern:
                    return Pattern(f, x, y);
                case SkinFinishKind.Gold:
                    return Stops(GradT(125f, x, y, out _), (0f, "#7a5410"), (0.22f, "#f7d774"), (0.42f, "#b8860b"), (0.58f, "#ffecb0"), (0.78f, "#a47414"), (1f, "#f3cf63"));
                case SkinFinishKind.Chrome:
                    return Stops(GradT(160f, x, y, out _), (0f, "#fbfbfc"), (0.36f, "#8a929c"), (0.52f, "#eef1f4"), (0.76f, "#3b4048"), (1f, "#cfd5db"));
                case SkinFinishKind.Neon:
                    return Neon(f, x, y);
                default:
                    return MetaColor.Hex("#444444");
            }
        }

        private static Color Neon(SkinFinish f, float x, float y)
        {
            bool accent = !string.IsNullOrEmpty(f.Accent);
            Color c = MetaColor.Hex(accent ? "#0a0612" : "#0a0e14");
            Color main = MetaColor.Hex(f.Color);
            // radial-gradient(ellipse 70% 60% at 50% 55%, main55 -> transparent 70%)
            float ex = (x / W - 0.5f) / 0.7f, ey = (y / H - 0.55f) / 0.6f;
            float d = Mathf.Sqrt(ex * ex + ey * ey);
            if (d < 0.7f) c = Over(c, main, 0.85f * (1f - d / 0.7f));
            if (accent)
            {
                Color acc = MetaColor.Hex(f.Accent);
                float ax = (x / W - 0.72f) / 0.5f, ay = (y / H - 0.40f) / 0.45f;
                float ad = Mathf.Sqrt(ax * ax + ay * ay);
                if (ad < 0.7f) c = Over(c, acc, 0.6f * (1f - ad / 0.7f));
                float m = Mod(x, 21f);
                if (m >= 10f && m < 11f) c = Over(c, main, 0.5f);
                else if (m >= 20f) c = Over(c, acc, 0.5f);
            }
            else
            {
                if (Mod(x, 11f) >= 10f) c = Over(c, main, 0.5f);
            }

            return c;
        }

        private static Color Pattern(SkinFinish f, float x, float y)
        {
            IReadOnlyList<string> k = f.Colors;
            switch (f.Pattern)
            {
                case SkinPattern.Tiger:
                {
                    float m = Mod(GradPx(112f, x, y), 26f);
                    return (m >= 9f && m < 12f) || (m >= 17f && m < 18f) ? Pal(k, 1) : Pal(k, 0);
                }
                case SkinPattern.Hex:
                {
                    // Hai lưới chấm tròn 14×12, lưới thứ hai lệch (7, 6); vòng ở 58–64% bán kính tới góc xa nhất.
                    float ref_ = Mathf.Sqrt(7f * 7f + 6f * 6f);
                    float d1 = Dist(Mod(x, 14f) - 7f, Mod(y, 12f) - 6f);
                    if (d1 < ref_ * 0.55f) return Pal(k, 0);
                    if (d1 >= ref_ * 0.58f && d1 < ref_ * 0.64f) return Pal(k, 1);
                    float d2 = Dist(Mod(x + 7f, 14f) - 7f, Mod(y + 6f, 12f) - 6f);
                    if (d2 >= ref_ * 0.58f && d2 < ref_ * 0.64f) return Pal(k, 1);
                    return Pal(k, 0);
                }
                case SkinPattern.Digital:
                    return Pal(k, Quadrant(Mod(x, 12f) - 6f, Mod(y, 12f) - 6f, 0, 1, 2, 3));
                case SkinPattern.Carbon:
                {
                    float m = Mod(GradPx(45f, x, y), 8f);
                    return m >= 3f && m < 5f ? Pal(k, 1) : Pal(k, 0);
                }
                case SkinPattern.Damascus:
                {
                    float rx = 1.4f * W, ry = 0.6f * H;
                    float dx = x - W * 0.2f, dy = (y - H * 0.3f) * (rx / ry);
                    float m = Mod(Mathf.Sqrt(dx * dx + dy * dy), 8f);
                    return m < 3f ? Pal(k, 0) : m < 5f ? Pal(k, 1) : Pal(k, k != null && k.Count > 2 ? 2 : 0);
                }
                case SkinPattern.Woodland:
                {
                    Color c = Pal(k, 0);
                    c = Over(c, Pal(k, 1), Blob(x, y, 0.25f, 0.35f, 0.34f, 0.26f));
                    c = Over(c, Pal(k, 2), Blob(x, y, 0.72f, 0.66f, 0.30f, 0.30f));
                    c = Over(c, Pal(k, 1), Blob(x, y, 0.80f, 0.22f, 0.26f, 0.20f));
                    c = Over(c, Pal(k, 2), Blob(x, y, 0.30f, 0.82f, 0.22f, 0.26f));
                    // Vệt chéo 28° trong ô 34×22.
                    float u = Mod(x, 34f) / 34f, v = Mod(y, 22f) / 22f;
                    float a = 28f * Mathf.Deg2Rad;
                    float len = Mathf.Abs(34f * Mathf.Sin(a)) + Mathf.Abs(22f * Mathf.Cos(a));
                    float t = ((u - 0.5f) * 34f * Mathf.Sin(a) + (v - 0.5f) * 22f * -Mathf.Cos(a)) / len + 0.5f;
                    if (t >= 0.46f && t < 0.52f) c = Pal(k, 3);
                    return c;
                }
                case SkinPattern.Chip:
                {
                    Color c = Pal(k, 0);
                    c = Over(c, Pal(k, 1), Blob(x, y, 0.30f, 0.40f, 0.40f, 0.22f));
                    c = Over(c, Pal(k, 2), Blob(x, y, 0.70f, 0.72f, 0.34f, 0.20f));
                    if (Dist(Mod(x, 13f) - 13f * 0.46f, Mod(y, 11f) - 11f * 0.30f) < 1.4f) c = Pal(k, 4);
                    if (Dist(Mod(x, 13f) - 13f * 0.30f, Mod(y, 11f) - 11f * 0.40f) < 1.8f) c = Pal(k, 3);
                    return c;
                }
                case SkinPattern.Marpat:
                    return Pal(k, Quadrant(Mod(x, 6f) - 3f, Mod(y, 6f) - 3f, 1, 0, 2, 3));
                case SkinPattern.Snow:
                {
                    float m = Mod(GradPx(-28f, x, y), 21f);
                    Color c = Pal(k, 0);
                    if (m >= 7f && m < 11f) c = Over(c, Pal(k, 1), 0.53f);
                    else if (m >= 19f) c = Over(c, Pal(k, 2), 0.33f);
                    return c;
                }
                case SkinPattern.Filigree:
                {
                    float m = Mod(Dist(Mod(x, 16f) - 4f, Mod(y, 16f) - 8f), 5f);
                    return m < 3f ? Pal(k, 0) : m < 4f ? Pal(k, 1) : Pal(k, 2);
                }
                default:
                    return Pal(k, 0);
            }
        }

        private static float Dist(float dx, float dy) => Mathf.Sqrt(dx * dx + dy * dy);

        /// <summary>conic-gradient 4 màu từ đỉnh theo chiều kim đồng hồ: phải-trên a, phải-dưới b, trái-dưới c, trái-trên d.</summary>
        private static int Quadrant(float dx, float dy, int a, int b, int c, int d)
        {
            if (dx >= 0f) return dy < 0f ? a : b;
            return dy >= 0f ? c : d;
        }
    }
}
