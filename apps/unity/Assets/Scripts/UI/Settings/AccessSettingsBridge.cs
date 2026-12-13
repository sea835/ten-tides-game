using TenTides.Settings;
using UnityEngine;

namespace TenTides.UI.Settings
{
    /// <summary>
    /// Cầu nối cài đặt trợ năng (U4-ACCESS): đẩy GameSettings sang trạng thái tĩnh của assembly UI
    /// (<see cref="ColorblindPalette"/>, <see cref="SoundCaptionBus"/>) vì TenTides.UI không tham chiếu TenTides.Settings.
    /// Tự đăng ký lúc khởi động và mỗi khi GameSettings.Changed.
    /// </summary>
    public static class AccessSettingsBridge
    {
        /// <summary>Chế độ mù màu hiệu lực: công tắc tắt thì Off, bật thì theo <c>colorblindKind</c>.</summary>
        public static ColorblindMode ModeOf(in GameSettingsData data)
        {
            if (!data.colorblindMode) return ColorblindMode.Off;
            switch (data.colorblindKind)
            {
                case ColorblindKind.Protanopia: return ColorblindMode.Protanopia;
                case ColorblindKind.Tritanopia: return ColorblindMode.Tritanopia;
                default: return ColorblindMode.Deuteranopia;
            }
        }

        /// <summary>Áp cài đặt lên bảng màu và cổng phụ đề / chỉ báo hướng.</summary>
        public static void Apply(in GameSettingsData data)
        {
            ColorblindPalette.SetMode(ModeOf(in data));
            SoundCaptionBus.CaptionsEnabled = data.captionsEnabled;
            SoundCaptionBus.DirectionEnabled = data.soundDirectionEnabled;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitializeOnLoad() => Install();

        /// <summary>Nối GameSettings.Changed và áp cài đặt hiện tại ngay. Gọi lại an toàn.</summary>
        public static void Install()
        {
            GameSettings.Changed -= OnChanged;
            GameSettings.Changed += OnChanged;
            GameSettingsData current = GameSettings.Current;
            Apply(in current);
        }

        /// <summary>Gỡ khỏi GameSettings.Changed (test).</summary>
        public static void Uninstall() => GameSettings.Changed -= OnChanged;

        private static void OnChanged(GameSettingsData data) => Apply(in data);
    }
}
