using UnityEngine;

namespace TenTides.UI
{
    /// <summary>Số học của bản đồ nhỏ. Toạ độ màn hình: x sang phải, y xuống dưới; hướng bắc cố định thì x = web x, y = web z.</summary>
    public static class MinimapMath
    {
        /// <summary>Bề ngang vùng nhìn (m) theo ba mức phóng.</summary>
        public static readonly float[] ZoomSpans = { 400f, 240f, 140f };
        /// <summary>Lên xe / máy bay thì nhìn rộng hơn.</summary>
        public const float VehicleSpanScale = 1.8f;
        /// <summary>Dấu tiếng súng: rõ 1,5 s rồi mờ dần.</summary>
        public const float ShotHoldSeconds = 1.5f, ShotSeconds = 2.2f;
        /// <summary>Chênh cao từ mức này mới vẽ mũi tên lên / xuống (m).</summary>
        public const float LevelGap = 3f;

        public static float SpanFor(int zoom, bool inVehicle) =>
            ZoomSpans[Mathf.Clamp(zoom, 0, ZoomSpans.Length - 1)] * (inVehicle ? VehicleSpanScale : 1f);

        /// <summary>Góc xoay bản đồ (rad, cùng chiều kim đồng hồ): xoay ngược hướng nhìn để hướng nhìn chỉ lên.</summary>
        public static float MapRotationRad(float playerYawRad, bool northUp) => northUp ? 0f : -MinimapElement.ArrowAngleRad(playerYawRad);

        public static Vector2 Rotate(Vector2 v, float rad)
        {
            if (rad == 0f) return v;
            float c = Mathf.Cos(rad), s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        /// <summary>Kéo điểm ngoài khung về mép (theo tia từ tâm); true nếu phải kéo.</summary>
        public static bool ClampToFrame(ref Vector2 p, float width, float height, float margin)
        {
            var half = new Vector2(width * 0.5f, height * 0.5f);
            Vector2 d = p - half;
            float k = Mathf.Max(Mathf.Abs(d.x) / Mathf.Max(1f, half.x - margin), Mathf.Abs(d.y) / Mathf.Max(1f, half.y - margin));
            if (k <= 1f) return false;
            p = half + d / k;
            return true;
        }

        /// <summary>
        /// Dồn các dấu đã nằm trên mép (sau <see cref="ClampToFrame"/>) dọc theo chu vi để cách nhau ít nhất <paramref name="gap"/> px.
        /// </summary>
        public static void SpreadOnEdge(Vector2[] points, int count, float width, float height, float margin, float gap)
        {
            if (count < 2) return;
            float w = width - margin * 2f, h = height - margin * 2f, around = 2f * (w + h);
            var s = new float[count];
            var order = new int[count];
            for (int i = 0; i < count; i++)
            {
                s[i] = EdgeParam(points[i] - new Vector2(margin, margin), w, h);
                order[i] = i;
            }

            System.Array.Sort(s, order);
            // Cắt vòng tại khoảng trống lớn nhất rồi xử lý như một đường thẳng.
            int first = 0;
            float widest = s[0] + around - s[count - 1];
            for (int i = 1; i < count; i++)
                if (s[i] - s[i - 1] > widest)
                {
                    widest = s[i] - s[i - 1];
                    first = i;
                }

            var sum = new float[count];
            var size = new int[count];
            int groups = 0;
            for (int k = 0; k < count; k++)
            {
                int i = (first + k) % count;
                sum[groups] = s[i] + (first + k >= count ? around : 0f);
                size[groups++] = 1;
                // Nhóm chạm nhau thì gộp, đặt quanh trung bình vị trí gốc.
                while (groups > 1 && Start(groups - 2) + size[groups - 2] * gap > Start(groups - 1))
                {
                    sum[groups - 2] += sum[groups - 1];
                    size[groups - 2] += size[groups - 1];
                    groups--;
                }
            }

            int n = 0;
            for (int g = 0; g < groups; g++)
                for (int k = 0; k < size[g]; k++, n++)
                    points[order[(first + n) % count]] = new Vector2(margin, margin) + EdgeAt(Mathf.Repeat(Start(g) + k * gap, around), w, h);

            float Start(int g) => sum[g] / size[g] - (size[g] - 1) * gap * 0.5f;
        }

        /// <summary>Quãng đường trên chu vi (theo chiều kim đồng hồ từ góc trên trái) của một điểm trên mép.</summary>
        private static float EdgeParam(Vector2 p, float w, float h)
        {
            float top = Mathf.Abs(p.y), right = Mathf.Abs(w - p.x), bottom = Mathf.Abs(h - p.y), left = Mathf.Abs(p.x);
            float min = Mathf.Min(top, Mathf.Min(right, Mathf.Min(bottom, left)));
            if (min == top) return p.x;
            if (min == right) return w + p.y;
            if (min == bottom) return w + h + (w - p.x);
            return 2f * w + h + (h - p.y);
        }

        private static Vector2 EdgeAt(float s, float w, float h)
        {
            if (s <= w) return new Vector2(s, 0f);
            if (s <= w + h) return new Vector2(w, s - w);
            if (s <= 2f * w + h) return new Vector2(w - (s - w - h), h);
            return new Vector2(0f, h - (s - 2f * w - h));
        }

        /// <summary>
        /// Chỗ đặt ô số (40×18) cạnh một chấm ở mép: theo pháp tuyến vào trong, rồi lệch chéo, rồi xa gấp đôi; lấy chỗ đầu tiên
        /// không đè tâm vật cản (ô 20×20). Không còn chỗ trống thì lấy pháp tuyến đầu tiên.
        /// </summary>
        public static Vector2 PlaceBeside(Vector2 dot, float width, float height, float margin, Vector2[] obstacles, int count)
        {
            float nx = dot.x <= margin + 1f ? 1f : dot.x >= width - margin - 1f ? -1f : 0f;
            float ny = dot.y <= margin + 1f ? 1f : dot.y >= height - margin - 1f ? -1f : 0f;
            if (nx == 0f && ny == 0f) ny = 1f;
            const float dx = 32f, dy = 21f;
            var tries = new System.Collections.Generic.List<Vector2>(10);
            if (ny != 0f) tries.Add(new Vector2(0f, ny * dy));
            if (nx != 0f) tries.Add(new Vector2(nx * dx, 0f));
            if (ny != 0f)
            {
                tries.Add(new Vector2(dx, ny * dy));
                tries.Add(new Vector2(-dx, ny * dy));
                tries.Add(new Vector2(0f, ny * dy * 2f));
            }

            if (nx != 0f)
            {
                tries.Add(new Vector2(nx * dx, dy));
                tries.Add(new Vector2(nx * dx, -dy));
                tries.Add(new Vector2(nx * dx * 2f, 0f));
            }

            Vector2 first = default;
            for (int t = 0; t < tries.Count; t++)
            {
                Vector2 p = dot + tries[t];
                p.x = Mathf.Clamp(p.x, 20f, Mathf.Max(20f, width - 20f));
                p.y = Mathf.Clamp(p.y, 9f, Mathf.Max(9f, height - 9f));
                if (t == 0) first = p;
                bool free = Mathf.Abs(p.x - dot.x) >= 30f || Mathf.Abs(p.y - dot.y) >= 19f;
                for (int i = 0; free && i < count; i++)
                    free = Mathf.Abs(p.x - obstacles[i].x) >= 30f || Mathf.Abs(p.y - obstacles[i].y) >= 19f;
                if (free) return p;
            }

            return first;
        }

        /// <summary>Màu nền chấm cờ: tối bớt cho tới khi chữ trắng đọc được (≥ 4,5:1), giữ sắc độ phe.</summary>
        public static Color DotFill(Color team)
        {
            Color c = team;
            while (HudPalette.Contrast(Color.white, c, c) < 4.5f && c.maxColorComponent > 0.1f)
            {
                c.r *= 0.92f;
                c.g *= 0.92f;
                c.b *= 0.92f;
            }

            return c;
        }

        /// <summary>1 trên, −1 dưới, 0 ngang tầm.</summary>
        public static int Level(float targetY, float playerY) => targetY - playerY > LevelGap ? 1 : playerY - targetY > LevelGap ? -1 : 0;

        public static float ShotAlpha(float age) => 1f - Mathf.Clamp01((age - ShotHoldSeconds) / (ShotSeconds - ShotHoldSeconds));
    }
}
