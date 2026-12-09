using System;
using TenTides.Localization;
using UnityEngine.InputSystem;

namespace TenTides.Voice
{
    /// <summary>
    /// Đổi qua lại giữa mã phím của bản web (KeyboardEvent.code, vd "KeyL", "Backquote") và <see cref="Key"/> của Input System,
    /// để cài đặt phím nói dùng chung định dạng với web.
    /// </summary>
    // TS: apps/client/src/game/voice/voiceSettings.ts dòng 66–74 (keyLabel)
    public static class VoiceKeys
    {
        private static readonly (string code, Key key)[] Named =
        {
            ("Backquote", Key.Backquote), ("CapsLock", Key.CapsLock), ("AltLeft", Key.LeftAlt), ("AltRight", Key.RightAlt),
            ("Backslash", Key.Backslash), ("Semicolon", Key.Semicolon), ("Quote", Key.Quote), ("Comma", Key.Comma),
            ("Period", Key.Period), ("Slash", Key.Slash), ("Minus", Key.Minus), ("Equal", Key.Equals),
            ("BracketLeft", Key.LeftBracket), ("BracketRight", Key.RightBracket), ("Space", Key.Space), ("Tab", Key.Tab),
            ("ControlLeft", Key.LeftCtrl), ("ControlRight", Key.RightCtrl), ("ShiftLeft", Key.LeftShift), ("ShiftRight", Key.RightShift),
            ("Enter", Key.Enter), ("Backspace", Key.Backspace), ("Insert", Key.Insert), ("Delete", Key.Delete),
            ("Home", Key.Home), ("End", Key.End), ("PageUp", Key.PageUp), ("PageDown", Key.PageDown),
            ("ArrowUp", Key.UpArrow), ("ArrowDown", Key.DownArrow), ("ArrowLeft", Key.LeftArrow), ("ArrowRight", Key.RightArrow),
        };

        /// <summary>Mã web → phím Unity. False nếu không biết phím đó.</summary>
        public static bool TryParse(string code, out Key key)
        {
            key = Key.None;
            if (string.IsNullOrEmpty(code)) return false;
            if (code.Length == 4 && code.StartsWith("Key", StringComparison.Ordinal) && code[3] >= 'A' && code[3] <= 'Z')
            {
                return Enum.TryParse(code.Substring(3), out key);
            }
            if (code.Length == 6 && code.StartsWith("Digit", StringComparison.Ordinal) && code[5] >= '0' && code[5] <= '9')
            {
                return Enum.TryParse("Digit" + code[5], out key);
            }
            if (code.Length >= 2 && code.Length <= 3 && code[0] == 'F' && int.TryParse(code.Substring(1), out int fn) && fn >= 1 && fn <= 12)
            {
                return Enum.TryParse(code, out key);
            }
            for (int i = 0; i < Named.Length; i++)
            {
                if (Named[i].code == code)
                {
                    key = Named[i].key;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Phím Unity → mã web ("" nếu không hỗ trợ làm phím nói).</summary>
        public static string ToCode(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return "Key" + key;
            // Trong enum Key, Digit0 đứng sau Digit9.
            if (key == Key.Digit0 || (key >= Key.Digit1 && key <= Key.Digit9)) return key.ToString();
            if (key >= Key.F1 && key <= Key.F12) return key.ToString();
            for (int i = 0; i < Named.Length; i++)
            {
                if (Named[i].key == key) return Named[i].code;
            }
            return "";
        }

        /// <summary>Tên phím dễ đọc từ mã web.</summary>
        public static string Label(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            if (code.StartsWith("Key", StringComparison.Ordinal)) return code.Substring(3);
            if (code.StartsWith("Digit", StringComparison.Ordinal)) return code.Substring(5);
            switch (code)
            {
                case "Backquote": return "`";
                case "CapsLock": return "Caps Lock";
                case "AltLeft": return Loc.Tr("Alt trái");
                case "AltRight": return Loc.Tr("Alt phải");
                case "Backslash": return "\\";
                case "Semicolon": return ";";
                case "Quote": return "'";
                case "Comma": return ",";
                case "Period": return ".";
                case "Slash": return "/";
                default: return code;
            }
        }
    }
}
