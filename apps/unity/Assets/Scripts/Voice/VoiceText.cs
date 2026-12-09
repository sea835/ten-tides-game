using System;
using System.Collections.Generic;

namespace TenTides.Voice
{
    /// <summary>
    /// Chuỗi giao diện giọng nói (vi/en). Khoá khớp tệp Localization/pending/voice.csv (riêng common.label.off đã có sẵn trong strings.csv); khi hệ bản địa hoá (U4) gộp chuỗi vào
    /// strings.csv thì gắn <see cref="Resolver"/> để lấy từ đó, còn lại dùng bảng mặc định này.
    /// </summary>
    public static class VoiceText
    {
        /// <summary>Tra chuỗi theo khoá từ hệ bản địa hoá; trả null nếu không có.</summary>
        public static Func<string, string> Resolver;

        /// <summary>"vi" hoặc "en".</summary>
        public static string Language = "vi";

        private static readonly Dictionary<string, (string vi, string en)> Table = new Dictionary<string, (string, string)>
        {
            ["voice.hud.speaking"] = ("Đang nói", "Speaking"),
            ["voice.hud.radio"] = ("Bộ đàm", "Radio"),
            ["voice.hud.hintPtt"] = ("Giữ {0} để nói", "Hold {0} to talk"),
            ["voice.hud.hintOpen"] = ("Micro mở", "Mic open"),
            ["voice.hud.hintRadio"] = ("{0} bộ đàm", "{0} radio"),
            ["voice.hud.noMates"] = ("Không có đồng đội là người để nói qua bộ đàm", "No human teammates to use the radio with"),
            ["voice.err.noMic"] = ("Không dùng được micro (chưa cho phép hoặc không có micro).", "Cannot use the microphone (not allowed or none found)."),
            ["voice.err.noTransport"] = ("Giọng nói không khả dụng trên máy này.", "Voice chat is not available on this device."),
            ["voice.settings.title"] = ("Giọng nói", "Voice chat"),
            ["voice.settings.enable"] = ("Bật trò chuyện bằng giọng nói", "Enable voice chat"),
            ["voice.settings.openMic"] = ("Mở micro luôn (tự phát khi có tiếng nói)", "Open mic (transmit when you speak)"),
            ["voice.settings.pttKey"] = ("Phím nói (gần)", "Talk key (nearby)"),
            ["voice.settings.radioKey"] = ("Phím bộ đàm (đội)", "Radio key (team)"),
            ["voice.settings.volume"] = ("Âm lượng giọng nói", "Voice volume"),
            ["common.label.off"] = ("Tắt", "Off"),
            ["voice.settings.mic"] = ("Micro", "Microphone"),
            ["voice.settings.micDefault"] = ("Mặc định của hệ thống", "System default"),
            ["voice.settings.micLevel"] = ("Mức micro", "Mic level"),
            ["voice.settings.pressKey"] = ("Nhấn phím…", "Press a key…"),
            ["voice.settings.defaults"] = ("Phím và âm lượng giọng nói mặc định", "Reset voice keys and volume"),
            ["voice.settings.nobody"] = ("Chưa có ai khác trong phòng để nghe.", "Nobody else is in the room yet."),
            ["voice.settings.peers"] = ("Người trong phòng", "Players in the room"),
            ["voice.settings.mute"] = ("Tắt tiếng người này", "Mute this player"),
            ["voice.settings.unmute"] = ("Bật lại tiếng", "Unmute"),
            ["common.action.close"] = ("Đóng", "Close"),
        };

        public static string Get(string key)
        {
            string r = Resolver?.Invoke(key);
            if (!string.IsNullOrEmpty(r)) return r;
            if (Table.TryGetValue(key, out var v)) return Language == "en" ? v.en : v.vi;
            return key;
        }

        public static string Format(string key, params object[] args) => string.Format(Get(key), args);

        /// <summary>Toàn bộ khoá và chuỗi mặc định (dùng cho test và để sinh csv).</summary>
        public static IEnumerable<KeyValuePair<string, (string vi, string en)>> All => Table;
    }
}
