using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Một bộ màu phe/trạng thái của HUD. Mặc định khớp các biến <c>--tt-*</c> khai báo ở <c>:root</c> của BattleHud.uss.
    /// Agent trợ năng (mù màu) tạo bộ riêng rồi gọi <see cref="HudPalette.Apply"/>.
    /// </summary>
    public sealed class PaletteSet
    {
        /// <summary>Phe mình / phe Xanh (--tt-friend).</summary>
        public Color Friend = new Color32(110, 168, 255, 255);
        /// <summary>Địch / phe Đỏ (--tt-enemy).</summary>
        public Color Enemy = new Color32(255, 120, 104, 255);
        /// <summary>Đồng đội cùng tổ (--tt-squad).</summary>
        public Color Squad = new Color32(126, 214, 138, 255);
        /// <summary>Cờ trung lập, chữ phụ (--tt-neutral).</summary>
        public Color Neutral = new Color32(196, 200, 192, 255);
        /// <summary>Số sát thương, trúng (--tt-hit).</summary>
        public Color Hit = new Color32(255, 232, 196, 255);
        /// <summary>Hạ gục, máu thấp (--tt-kill).</summary>
        public Color Kill = new Color32(255, 84, 64, 255);
        /// <summary>Cảnh báo: hết đạn, ngoài vùng, giằng co (--tt-warn).</summary>
        public Color Warn = new Color32(255, 178, 64, 255);
        /// <summary>Màu nhấn: ô đang chọn, dòng của mình (--tt-accent).</summary>
        public Color Accent = new Color32(238, 184, 82, 255);

        /// <summary>Bộ mặc định (bản sao mới, sửa thoải mái).</summary>
        public static PaletteSet Default() => new PaletteSet();

        public PaletteSet Clone() => (PaletteSet)MemberwiseClone();

        public bool SameAs(PaletteSet o) =>
            o != null && Friend == o.Friend && Enemy == o.Enemy && Squad == o.Squad && Neutral == o.Neutral &&
            Hit == o.Hit && Kill == o.Kill && Warn == o.Warn && Accent == o.Accent;
    }

    /// <summary>Ô màu trong <see cref="PaletteSet"/>.</summary>
    public enum PaletteSlot
    {
        Friend,
        Enemy,
        Squad,
        Neutral,
        Hit,
        Kill,
        Warn,
        Accent,
    }

    /// <summary>
    /// Chỗ chung cho màu phe của HUD: mã C# đọc màu ở đây thay vì tự viết <c>new Color(...)</c>.
    /// USS dùng biến <c>var(--tt-friend)</c>…; USS không cho C# đổi biến lúc chạy, nên <see cref="Apply"/> ghi màu inline lên các
    /// phần tử có lớp phe (bảng <see cref="Rules"/>) qua <see cref="Paint"/>. Bộ mặc định thì gỡ inline để biến USS (kể cả bản ghi đè
    /// mù màu trong USS) có hiệu lực.
    /// </summary>
    public static class HudPalette
    {
        /// <summary>Thuộc tính kiểu bị tô.</summary>
        public enum Prop
        {
            Text,
            Background,
            Border,
            BorderLeft,
            /// <summary>-unity-background-image-tint-color: màu vạch nhấn của khung vát (TacticalFrame).</summary>
            Tint,
        }

        /// <summary>Một luật tô: phần tử có lớp <see cref="ClassName"/> lấy màu <see cref="Slot"/> cho thuộc tính <see cref="Property"/>.</summary>
        public readonly struct Rule
        {
            public readonly string ClassName;
            public readonly Prop Property;
            public readonly PaletteSlot Slot;

            public Rule(string className, Prop property, PaletteSlot slot)
            {
                ClassName = className;
                Property = property;
                Slot = slot;
            }
        }

        /// <summary>Tên biến USS theo ô màu (giữ đúng tên: agent u4-access ghi đè chúng).</summary>
        public static readonly string[] VarNames =
        {
            "--tt-friend", "--tt-enemy", "--tt-squad", "--tt-neutral", "--tt-hit", "--tt-kill", "--tt-warn", "--tt-accent",
        };

        /// <summary>
        /// Lớp USS mang màu phe → thuộc tính + ô màu. Khớp các luật dùng var(--tt-*) trong BattleHud.uss / CommsHud.uss / NavalHud.uss
        /// và lớp bảng điểm, killfeed, tổng kết trận.
        /// </summary>
        public static readonly Rule[] Rules =
        {
            new Rule("blue-text", Prop.Text, PaletteSlot.Friend),
            new Rule("red-text", Prop.Text, PaletteSlot.Enemy),
            new Rule("blue-fill", Prop.Background, PaletteSlot.Friend),
            new Rule("red-fill", Prop.Background, PaletteSlot.Enemy),
            new Rule("w-capture-fill-blue", Prop.Background, PaletteSlot.Friend),
            new Rule("w-capture-fill-red", Prop.Background, PaletteSlot.Enemy),
            new Rule("tt-side-blue", Prop.Tint, PaletteSlot.Friend),
            new Rule("tt-side-red", Prop.Tint, PaletteSlot.Enemy),
            new Rule("b-feed-victim", Prop.Text, PaletteSlot.Enemy),
            new Rule("b-mate-fill", Prop.Background, PaletteSlot.Squad),
            new Rule("b-mate-role", Prop.Text, PaletteSlot.Squad),
            new Rule("b-squad-title", Prop.Text, PaletteSlot.Squad),
            new Rule("tt-sb-team-blue", Prop.Text, PaletteSlot.Friend),
            new Rule("tt-sb-team-red", Prop.Text, PaletteSlot.Enemy),
            new Rule("tt-dot-blue", Prop.Background, PaletteSlot.Friend),
            new Rule("tt-dot-red", Prop.Background, PaletteSlot.Enemy),
            new Rule("tt-dot-none", Prop.Background, PaletteSlot.Neutral),
        };

        private static PaletteSet _current = PaletteSet.Default();
        private static readonly PaletteSet DefaultSet = PaletteSet.Default();

        /// <summary>Nền khung HUD (phải khớp --tt-fill trong BattleHud.uss).</summary>
        public static readonly Color PanelFill = new Color(8f / 255f, 11f / 255f, 14f / 255f, 0.99f);
        /// <summary>Chữ chính và chữ phụ trên khung.</summary>
        public static readonly Color TextMain = new Color32(238, 240, 234, 255);
        public static readonly Color TextDim = new Color32(184, 190, 180, 255);

        /// <summary>
        /// Tỉ số tương phản WCAG của chữ <paramref name="text"/> trên <paramref name="fill"/> phủ lên <paramref name="behind"/>.
        /// Dự án dùng không gian tuyến tính nên UI trộn alpha theo ánh sáng tuyến tính: nền mờ trên trời sáng sáng hơn nhiều so với nhìn số alpha.
        /// </summary>
        public static float Contrast(Color text, Color fill, Color behind)
        {
            float bg = Mathf.Lerp(Luminance(behind), Luminance(fill), fill.a);
            float fg = Luminance(text);
            return (Mathf.Max(fg, bg) + 0.05f) / (Mathf.Min(fg, bg) + 0.05f);
        }

        private static float Luminance(Color c) => 0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);
        private static float Linear(float v) => v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);

        /// <summary>Phát khi bộ màu đổi (HudView tô lại cây HUD).</summary>
        public static event Action Changed;

        /// <summary>Tăng mỗi lần <see cref="Apply"/> đổi màu.</summary>
        public static int Version { get; private set; }

        /// <summary>Bộ màu đang dùng (bản sao, đừng giữ để sửa).</summary>
        public static PaletteSet Current => _current.Clone();

        /// <summary>Đang dùng bộ mặc định (khi đó màu đến từ biến USS).</summary>
        public static bool IsDefault => _current.SameAs(DefaultSet);

        public static Color Friend => _current.Friend;
        public static Color Enemy => _current.Enemy;
        public static Color Squad => _current.Squad;
        public static Color Neutral => _current.Neutral;
        public static Color Hit => _current.Hit;
        public static Color Kill => _current.Kill;
        public static Color Warn => _current.Warn;
        public static Color Accent => _current.Accent;

        /// <summary>Màu theo ô.</summary>
        public static Color Get(PaletteSlot slot)
        {
            switch (slot)
            {
                case PaletteSlot.Friend: return _current.Friend;
                case PaletteSlot.Enemy: return _current.Enemy;
                case PaletteSlot.Squad: return _current.Squad;
                case PaletteSlot.Neutral: return _current.Neutral;
                case PaletteSlot.Hit: return _current.Hit;
                case PaletteSlot.Kill: return _current.Kill;
                case PaletteSlot.Warn: return _current.Warn;
                default: return _current.Accent;
            }
        }

        /// <summary>Màu của phe theo mã server ("blue"/"red"; khác thì trung lập).</summary>
        public static Color Side(string team) => team == "blue" ? Friend : team == "red" ? Enemy : Neutral;

        /// <summary>Đặt bộ màu mới (null = mặc định) rồi báo <see cref="Changed"/>.</summary>
        public static void Apply(PaletteSet set)
        {
            PaletteSet next = set != null ? set.Clone() : PaletteSet.Default();
            if (next.SameAs(_current)) return;
            _current = next;
            Version++;
            Changed?.Invoke();
        }

        /// <summary>Về bộ mặc định.</summary>
        public static void Reset() => Apply(null);

        /// <summary>
        /// Tô màu inline cho mọi phần tử có lớp phe dưới <paramref name="root"/> (kể cả root). Bộ mặc định thì gỡ inline
        /// (StyleKeyword.Null) để biến USS quyết. Gọi sau khi dựng lại các hàng (bảng điểm, killfeed).
        /// </summary>
        public static void Paint(VisualElement root)
        {
            if (root == null) return;
            bool def = IsDefault;
            for (int i = 0; i < Rules.Length; i++)
            {
                Rule r = Rules[i];
                StyleColor c = def ? new StyleColor(StyleKeyword.Null) : new StyleColor(Get(r.Slot));
                root.Query(className: r.ClassName).ForEach(e => Set(e, r.Property, c));
            }
        }

        private static void Set(VisualElement e, Prop p, StyleColor c)
        {
            switch (p)
            {
                case Prop.Text:
                    e.style.color = c;
                    break;
                case Prop.Background:
                    e.style.backgroundColor = c;
                    break;
                case Prop.BorderLeft:
                    e.style.borderLeftColor = c;
                    break;
                case Prop.Tint:
                    e.style.unityBackgroundImageTintColor = c;
                    e.MarkDirtyRepaint();
                    break;
                default:
                    e.style.borderTopColor = c;
                    e.style.borderRightColor = c;
                    e.style.borderBottomColor = c;
                    e.style.borderLeftColor = c;
                    break;
            }
        }
    }
}
