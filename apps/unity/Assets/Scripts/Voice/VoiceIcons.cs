using System;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>
    /// Hình biểu tượng micro / bộ đàm / loa tắt tiếng, vẽ bằng mã vào Texture2D (không cần tệp ảnh nên bản build luôn có).
    /// Micro theo canvas của bản web (VoiceHeads.tsx micTexture): nền tròn tối, thân micro, gọng và chân đỡ màu trắng.
    /// </summary>
    // TS: apps/client/src/game/voice/VoiceHeads.tsx dòng 17–44 (micTexture)
    public static class VoiceIcons
    {
        public const int Size = 64;
        private static Texture2D s_mic, s_radio, s_muted;

        public static Texture2D Mic => s_mic != null ? s_mic : (s_mic = Make("voice_icon_mic", MicAlpha, true));
        public static Texture2D Radio => s_radio != null ? s_radio : (s_radio = Make("voice_icon_radio", RadioAlpha, false));
        public static Texture2D Muted => s_muted != null ? s_muted : (s_muted = Make("voice_icon_muted", MutedAlpha, false));

        /// <summary>Phủ (0..1) của hình trắng tại điểm (x, y) theo toạ độ canvas 64x64 (y hướng xuống).</summary>
        public delegate float Coverage(float x, float y);

        /// <summary>Tạo texture từ hàm phủ. <paramref name="disc"/>: thêm nền tròn tối như web.</summary>
        public static Texture2D Make(string name, Coverage cover, bool disc)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[Size * Size];
            for (int row = 0; row < Size; row++)
            {
                for (int col = 0; col < Size; col++)
                {
                    float x = col + 0.5f, y = row + 0.5f;
                    float bg = disc ? Smooth(30f - Dist(x, y, 32f, 32f)) * 0.78f : 0f;
                    float fg = Mathf.Clamp01(cover(x, y));
                    // Chồng chữ trắng lên nền tối (alpha "over").
                    float a = fg + bg * (1f - fg);
                    float c = a > 0f ? fg / a : 0f;
                    byte v = (byte)Mathf.RoundToInt(Mathf.Lerp(disc ? 0.04f : 0f, 1f, c) * 255f);
                    // Texture lật dọc: hàng 0 của canvas là hàng trên cùng.
                    px[(Size - 1 - row) * Size + col] = new Color32(v, v, v, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        private static float MicAlpha(float x, float y)
        {
            float a = 0f;
            // Thân micro: hình chữ nhật bo góc (25,13)–(39,37), bán kính 7.
            a = Mathf.Max(a, Smooth(-RoundBox(x - 32f, y - 25f, 7f, 12f, 7f)));
            // Gọng: cung tròn tâm (32,30) bán kính 12, từ 0.15π đến 0.85π (nửa dưới), nét 4.
            a = Mathf.Max(a, Smooth(2f - ArcDist(x, y, 32f, 30f, 12f, 0.15f * Mathf.PI, 0.85f * Mathf.PI)));
            // Chân và đế: (32,42)-(32,50), (25,51)-(39,51), nét 4 tròn đầu.
            a = Mathf.Max(a, Smooth(2f - SegDist(x, y, 32f, 42f, 32f, 50f)));
            a = Mathf.Max(a, Smooth(2f - SegDist(x, y, 25f, 51f, 39f, 51f)));
            return a;
        }

        /// <summary>Bộ đàm: thân chữ nhật, ăng-ten, ba vạch loa.</summary>
        private static float RadioAlpha(float x, float y)
        {
            float a = 0f;
            a = Mathf.Max(a, Smooth(-RoundBox(x - 32f, y - 38f, 12f, 16f, 3f)));
            a = Mathf.Max(a, Smooth(1.8f - SegDist(x, y, 38f, 22f, 44f, 8f)));
            a = Mathf.Max(a, Smooth(3f - Dist(x, y, 44f, 8f)));
            return a * (CutOut(x, y) ? 0f : 1f);
        }

        private static bool CutOut(float x, float y)
        {
            // Khoét ba vạch loa khỏi thân.
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(x - 32f) < 6f && Mathf.Abs(y - (33f + i * 4f)) < 0.9f) return true;
            }
            return false;
        }

        /// <summary>Loa bị gạch chéo (đã tắt tiếng).</summary>
        private static float MutedAlpha(float x, float y)
        {
            float a = 0f;
            a = Mathf.Max(a, Smooth(-RoundBox(x - 24f, y - 32f, 6f, 8f, 1.5f)));
            // Phễu loa: tam giác nối từ (28,24)-(28,40) ra (40,16)-(40,48).
            float t = Mathf.Clamp01((x - 28f) / 12f);
            float half = Mathf.Lerp(8f, 16f, t);
            float inside = Mathf.Min(x - 28f, 40f - x);
            if (x >= 28f && x <= 40f) a = Mathf.Max(a, Smooth(Mathf.Min(half - Mathf.Abs(y - 32f), inside)));
            a = Mathf.Max(a, Smooth(2.2f - SegDist(x, y, 44f, 22f, 56f, 42f)));
            a = Mathf.Max(a, Smooth(2.2f - SegDist(x, y, 56f, 22f, 44f, 42f)));
            return a;
        }

        private static float Smooth(float signedDist) => Mathf.Clamp01(signedDist + 0.5f);

        private static float Dist(float x, float y, float cx, float cy) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));

        /// <summary>Khoảng cách có dấu tới hộp bo góc (âm = bên trong). (px,py) là toạ độ so với tâm hộp.</summary>
        private static float RoundBox(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - (hx - r);
            float qy = Mathf.Abs(py) - (hy - r);
            return Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f)) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float SegDist(float x, float y, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float len2 = dx * dx + dy * dy;
            float t = len2 > 0f ? Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / len2) : 0f;
            return Dist(x, y, ax + t * dx, ay + t * dy);
        }

        /// <summary>Khoảng cách tới đường tâm của cung tròn (góc đo từ +x, chiều kim đồng hồ khi y hướng xuống).</summary>
        private static float ArcDist(float x, float y, float cx, float cy, float r, float a0, float a1)
        {
            float ang = Mathf.Atan2(y - cy, x - cx);
            if (ang < 0f) ang += 2f * Mathf.PI;
            if (ang >= a0 && ang <= a1) return Mathf.Abs(Dist(x, y, cx, cy) - r);
            float d0 = Dist(x, y, cx + r * Mathf.Cos(a0), cy + r * Mathf.Sin(a0));
            float d1 = Dist(x, y, cx + r * Mathf.Cos(a1), cy + r * Mathf.Sin(a1));
            return Mathf.Min(d0, d1);
        }

        /// <summary>Phông chữ hệ thống có dấu tiếng Việt cho các UIDocument giọng nói (như WarCommandController.ApplyFont).</summary>
        public static Font UiFont
        {
            get
            {
                if (s_font == null)
                {
                    s_font = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Arial", "Segoe UI", "Liberation Sans", "DejaVu Sans" }, 14);
                }
                return s_font;
            }
        }

        private static Font s_font;
    }
}
