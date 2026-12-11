using System;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>
    /// Chế độ mù màu của HUD. Giá trị trùng thứ tự <c>TenTides.Settings.ColorblindKind</c> cộng 1 (0 = tắt); cầu nối nằm ở
    /// <c>TenTides.UI.Settings.AccessSettingsBridge</c> vì assembly UI không tham chiếu Settings.
    /// </summary>
    public enum ColorblindMode
    {
        Off = 0,
        Deuteranopia = 1,
        Protanopia = 2,
        Tritanopia = 3
    }

    /// <summary>
    /// Tám màu vai trò của HUD (cùng tên với biến USS <c>--tt-friend --tt-enemy --tt-squad --tt-neutral --tt-hit --tt-kill --tt-warn --tt-accent</c>).
    /// Phe Xanh dùng <see cref="Friend"/> và phe Đỏ dùng <see cref="Enemy"/> theo danh tính phe (không đổi khi mình ở phe Đỏ),
    /// còn đồng đội / địch thật được phân biệt thêm bằng hình (tròn / tam giác).
    /// </summary>
    public readonly struct PaletteColors
    {
        public readonly Color Friend;
        public readonly Color Enemy;
        public readonly Color Squad;
        public readonly Color Neutral;
        public readonly Color Hit;
        public readonly Color Kill;
        public readonly Color Warn;
        public readonly Color Accent;

        public PaletteColors(Color friend, Color enemy, Color squad, Color neutral, Color hit, Color kill, Color warn, Color accent)
        {
            Friend = friend;
            Enemy = enemy;
            Squad = squad;
            Neutral = neutral;
            Hit = hit;
            Kill = kill;
            Warn = warn;
            Accent = accent;
        }

        /// <summary>Màu của một phe: Xanh → Friend, Đỏ → Enemy, còn lại → Neutral.</summary>
        public Color TeamColor(TeamSide side)
        {
            switch (side)
            {
                case TeamSide.Blue: return Friend;
                case TeamSide.Red: return Enemy;
                default: return Neutral;
            }
        }
    }

    /// <summary>
    /// Bảng màu theo chế độ mù màu (U4-ACCESS). Web không có tính năng này; bảng chọn theo Okabe–Ito và đo bằng mô phỏng
    /// Machado 2009 (độ nặng 1,0) trong không gian CIE Lab: khoảng cách ΔE76 giữa Friend và Enemy sau mô phỏng đều lớn hơn 25
    /// (xem test Access/ColorblindPaletteTests). Chế độ Tắt giữ đúng các màu cứng cũ của minimap / hitmarker.
    /// </summary>
    public static class ColorblindPalette
    {
        private static Color Rgb(int hex) => new Color32((byte)((hex >> 16) & 255), (byte)((hex >> 8) & 255), (byte)(hex & 255), 255);

        private static readonly PaletteColors OffColors = new PaletteColors(
            Rgb(0x2F6BFF), Rgb(0xE0332B), Rgb(0x3D8BFF), Rgb(0xC8C8BE), Rgb(0xFFFFFF), Rgb(0xFF3B2F), Rgb(0xFFCC00), Rgb(0xFFD23A));

        // Đỏ–lục (thiếu nón lục): xanh da trời với cam đỏ, nền sáng nên cả hai đều đủ chói.
        private static readonly PaletteColors DeuteranopiaColors = new PaletteColors(
            Rgb(0x56B4E9), Rgb(0xE8650A), Rgb(0x9FE8D0), Rgb(0xC8C8BE), Rgb(0xFFFFFF), Rgb(0xFF5A1F), Rgb(0xF0E442), Rgb(0xFFD23A));

        // Đỏ–lục (thiếu nón đỏ): đỏ bị tối đi nên màu hạ gục đẩy sáng hơn.
        private static readonly PaletteColors ProtanopiaColors = new PaletteColors(
            Rgb(0x56B4E9), Rgb(0xE8650A), Rgb(0x9FE8D0), Rgb(0xC8C8BE), Rgb(0xFFFFFF), Rgb(0xFF9A40), Rgb(0xF0E442), Rgb(0xFFD23A));

        // Xanh dương–vàng (thiếu nón lam): ngả sang trục lục–đỏ, ngọc lam với đỏ tươi.
        private static readonly PaletteColors TritanopiaColors = new PaletteColors(
            Rgb(0x3FD0E0), Rgb(0xFF4A3D), Rgb(0xB8FFF0), Rgb(0xC8C8BE), Rgb(0xFFFFFF), Rgb(0xFF2E63), Rgb(0xFFB000), Rgb(0xFFD23A));

        private static ColorblindMode _mode = ColorblindMode.Off;

        /// <summary>Báo sau khi chế độ đổi (luồng chính). Chỗ gộp có thể nối <c>HudPalette.Apply</c> vào đây.</summary>
        public static event Action Changed;

        /// <summary>Chế độ hiện tại (do cầu nối cài đặt đặt).</summary>
        public static ColorblindMode Mode => _mode;

        /// <summary>Tăng mỗi lần chế độ đổi; phần tử vẽ tay so với số này để biết cần vẽ lại.</summary>
        public static int Version { get; private set; }

        /// <summary>Bảng màu của chế độ hiện tại.</summary>
        public static PaletteColors Current => For(_mode);

        public static PaletteColors For(ColorblindMode mode)
        {
            switch (mode)
            {
                case ColorblindMode.Deuteranopia: return DeuteranopiaColors;
                case ColorblindMode.Protanopia: return ProtanopiaColors;
                case ColorblindMode.Tritanopia: return TritanopiaColors;
                default: return OffColors;
            }
        }

        /// <summary>Đổi chế độ; trả true nếu có đổi thật.</summary>
        public static bool SetMode(ColorblindMode mode)
        {
            if (!Enum.IsDefined(typeof(ColorblindMode), mode)) mode = ColorblindMode.Off;
            if (mode == _mode) return false;
            _mode = mode;
            Version++;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Tên stylesheet trong Resources (không đuôi), vd "Access/Colorblind-Deuteranopia"; null cho chế độ Tắt.</summary>
        public static string StyleSheetPath(ColorblindMode mode) => mode == ColorblindMode.Off ? null : "Access/Colorblind-" + mode;

        /// <summary>Lớp USS đặt ở gốc HUD khi dùng chế độ này (stylesheet định nghĩa biến trên lớp này); null cho chế độ Tắt.</summary>
        public static string ClassName(ColorblindMode mode) => mode == ColorblindMode.Off ? null : "tt-cb-" + mode.ToString().ToLowerInvariant();

        /// <summary>"rgb(r, g, b)" của một màu (USS).</summary>
        public static string UssRgb(Color c)
        {
            Color32 b = c;
            return "rgb(" + b.r + ", " + b.g + ", " + b.b + ")";
        }

        /// <summary>Nội dung tệp USS của chế độ (tệp Assets/UI/Access/Resources/Access/Colorblind-*.uss phải khớp, có test đối chiếu).</summary>
        public static string ToUss(ColorblindMode mode)
        {
            PaletteColors p = For(mode);
            string cls = ClassName(mode) ?? "tt-cb-off";
            return "/* Bảng màu mù màu " + mode + " (U4-ACCESS). Sinh từ ColorblindPalette.ToUss; khớp bởi test ColorblindPaletteTests. */\n"
                + "." + cls + " {\n"
                + "    --tt-friend: " + UssRgb(p.Friend) + ";\n"
                + "    --tt-enemy: " + UssRgb(p.Enemy) + ";\n"
                + "    --tt-squad: " + UssRgb(p.Squad) + ";\n"
                + "    --tt-neutral: " + UssRgb(p.Neutral) + ";\n"
                + "    --tt-hit: " + UssRgb(p.Hit) + ";\n"
                + "    --tt-kill: " + UssRgb(p.Kill) + ";\n"
                + "    --tt-warn: " + UssRgb(p.Warn) + ";\n"
                + "    --tt-accent: " + UssRgb(p.Accent) + ";\n"
                + "}\n";
        }
    }

    /// <summary>
    /// Mô phỏng thị giác mù màu (Machado, Oliveira, Fernandes 2009, độ nặng 1,0, ma trận trong không gian RGB tuyến tính)
    /// và khoảng cách màu CIE76 trong Lab (D65). Dùng cho test bảng màu; không chạy lúc chơi.
    /// </summary>
    public static class ColorblindSim
    {
        // Hàng-ưu-tiên: out = M · in (RGB tuyến tính).
        private static readonly float[] Protan =
        {
            0.152286f, 1.052583f, -0.204868f,
            0.114503f, 0.786281f, 0.099216f,
            -0.003882f, -0.048116f, 1.051998f
        };

        private static readonly float[] Deutan =
        {
            0.367322f, 0.860646f, -0.227968f,
            0.280085f, 0.672501f, 0.047413f,
            -0.011820f, 0.042940f, 0.968881f
        };

        private static readonly float[] Tritan =
        {
            1.255528f, -0.076749f, -0.178779f,
            -0.078411f, 0.930809f, 0.147602f,
            0.004733f, 0.691367f, 0.303900f
        };

        public static Color Simulate(Color c, ColorblindMode mode)
        {
            float[] m;
            switch (mode)
            {
                case ColorblindMode.Deuteranopia: m = Deutan; break;
                case ColorblindMode.Protanopia: m = Protan; break;
                case ColorblindMode.Tritanopia: m = Tritan; break;
                default: return c;
            }

            float r = ToLinear(c.r), g = ToLinear(c.g), b = ToLinear(c.b);
            float outR = m[0] * r + m[1] * g + m[2] * b;
            float outG = m[3] * r + m[4] * g + m[5] * b;
            float outB = m[6] * r + m[7] * g + m[8] * b;
            return new Color(FromLinear(outR), FromLinear(outG), FromLinear(outB), c.a);
        }

        /// <summary>ΔE CIE76 giữa hai màu sRGB (không mô phỏng).</summary>
        public static float DeltaE(Color a, Color b)
        {
            ToLab(a, out float l1, out float a1, out float b1);
            ToLab(b, out float l2, out float a2, out float b2);
            float dl = l1 - l2, da = a1 - a2, db = b1 - b2;
            return Mathf.Sqrt(dl * dl + da * da + db * db);
        }

        /// <summary>ΔE CIE76 giữa hai màu sau khi người mù màu <paramref name="mode"/> nhìn qua mô phỏng.</summary>
        public static float DeltaE(Color a, Color b, ColorblindMode mode) => DeltaE(Simulate(a, mode), Simulate(b, mode));

        private static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);

        private static float FromLinear(float c)
        {
            c = Mathf.Clamp01(c);
            return c <= 0.0031308f ? 12.92f * c : 1.055f * Mathf.Pow(c, 1f / 2.4f) - 0.055f;
        }

        private static void ToLab(Color c, out float l, out float a, out float b)
        {
            float r = ToLinear(c.r), g = ToLinear(c.g), bl = ToLinear(c.b);
            float x = 0.4124564f * r + 0.3575761f * g + 0.1804375f * bl;
            float y = 0.2126729f * r + 0.7151522f * g + 0.0721750f * bl;
            float z = 0.0193339f * r + 0.1191920f * g + 0.9503041f * bl;
            float fx = LabF(x / 0.95047f), fy = LabF(y), fz = LabF(z / 1.08883f);
            l = 116f * fy - 16f;
            a = 500f * (fx - fy);
            b = 200f * (fy - fz);
        }

        private static float LabF(float t) => t > 216f / 24389f ? Mathf.Pow(t, 1f / 3f) : (24389f / 27f * t + 16f) / 116f;
    }
}
