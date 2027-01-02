using System;
using System.Collections.Generic;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.UI.Settings
{
    public readonly struct KeybindEntrySpec
    {
        public readonly string Category;
        public readonly string MapName;
        public readonly string ActionName;
        public readonly string CompositePart;
        public readonly string Label;

        public KeybindEntrySpec(string category, string mapName, string actionName, string label, string compositePart = null)
        {
            Category = category;
            MapName = mapName;
            ActionName = actionName;
            Label = label;
            CompositePart = compositePart;
        }
    }

    public readonly struct ResolutionOption : IEquatable<ResolutionOption>
    {
        public readonly int Width;
        public readonly int Height;
        public readonly string Label;

        public ResolutionOption(int width, int height, string label)
        {
            Width = width;
            Height = height;
            Label = label;
        }

        public bool Equals(ResolutionOption other) => Width == other.Width && Height == other.Height;
        public override bool Equals(object obj) => obj is ResolutionOption other && Equals(other);
        public override int GetHashCode() => (Width * 397) ^ Height;
    }

    /// <summary>
    /// Danh mục nhãn tiếng Việt cho phím tắt (Player + Vehicle) và danh sách độ phân giải hiển thị.
    /// </summary>
    public static class SettingsCatalog
    {
        public static readonly KeybindEntrySpec[] KeybindSpecs =
        {
            // Di chuyển
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Move", "Đi tới", "up"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Move", "Đi lùi", "down"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Move", "Sang trái", "left"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Move", "Sang phải", "right"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Jump", "Nhảy / Vượt rào"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Sprint", "Chạy nhanh"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Crouch", "Ngồi"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Prone", "Nằm"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Dive", "Lướt / Nằm nhanh"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Lean", "Nghiêng trái", "negative"),
            new KeybindEntrySpec("DI CHUYỂN", "Player", "Lean", "Nghiêng phải", "positive"),

            // Chiến đấu
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Fire", "Bắn"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Aim", "Ngắm (ADS)"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Reload", "Nạp đạn"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Melee", "Cận chiến"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Holster", "Cất súng"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Inspect", "Xem súng"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "Drop", "Vứt súng"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "ZeroUp", "Tăng thước ngắm"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "ZeroDown", "Giảm thước ngắm"),
            new KeybindEntrySpec("CHIẾN ĐẤU", "Player", "NextWeapon", "Đổi vũ khí kế"),

            // Trang bị & Ô đồ
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Interact", "Tương tác / Lên xuống xe"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Aid", "Garô (giữ)"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Drag", "Kéo đồng đội (giữ)"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot1", "Vũ khí chính 1"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot2", "Vũ khí chính 2"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot3", "Súng lục"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot4", "Lựu đạn nổ"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot5", "Lựu đạn khói"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot6", "Lựu đạn choáng"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot7", "Mìn chống tăng"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot8", "Băng gạc"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Slot9", "Túi y tế"),
            new KeybindEntrySpec("TRANG BỊ & Ô ĐỒ", "Player", "Gadget", "Trang bị lớp lính"),

            // Giao tiếp & Giao diện
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Ping", "Đánh dấu (Ping)"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "RadioWheel", "Vòng lệnh Radio"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "PushToTalk", "Nói gần"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "RadioTalk", "Nói bộ đàm"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "SquadMove", "Lệnh đội: Tiến lên"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "SquadHold", "Lệnh đội: Giữ vị trí"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "SquadFollow", "Lệnh đội: Theo tôi"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "CameraView", "Đổi góc nhìn 1P / 3P"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "BuyMenu", "Mở cửa hàng"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Bag", "Túi đồ"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Light", "Bật / tắt đèn súng"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "StreakMenu", "Chi viện chiến thuật"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Map", "Bản đồ lớn"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Scoreboard", "Bảng điểm"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Chat", "Mở khung chat"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "CycleQuality", "Đổi nhanh chất lượng đồ hoạ"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "ToggleStats", "Hiện thông số hiệu năng"),
            new KeybindEntrySpec("GIAO TIẾP & GIAO DIỆN", "Player", "Pause", "Tạm dừng"),

            // Phương tiện
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "EnterExit", "Lên / Rời xe"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Fire", "Bắn vũ khí xe"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Zoom", "Phóng đại kính ngắm xe"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Seat1", "Ghế 1 (Lái)"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Seat2", "Ghế 2 (Pháo thủ)"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Seat3", "Ghế 3"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Seat4", "Ghế 4"),
            new KeybindEntrySpec("PHƯƠNG TIỆN", "Vehicle", "Seat5", "Ghế 5"),
        };

        private static readonly Dictionary<string, string> ActionLabels = BuildActionLabelLookup();

        private static Dictionary<string, string> BuildActionLabelLookup()
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < KeybindSpecs.Length; i++)
            {
                KeybindEntrySpec spec = KeybindSpecs[i];
                string key = $"{spec.MapName}/{spec.ActionName}";
                if (!dict.ContainsKey(key))
                {
                    dict[key] = spec.Label;
                }
            }
            return dict;
        }

        /// <summary>Nhãn hiển thị của một dòng phím theo ngôn ngữ hiện tại (Label của spec là bản tiếng Việt, cũng là khoá tra bảng).</summary>
        public static string DisplayLabel(in KeybindEntrySpec spec) => Loc.Tr(spec.Label);

        /// <summary>Tiêu đề nhóm phím (IN HOA) theo ngôn ngữ hiện tại.</summary>
        public static string DisplayCategory(string category) => Loc.Tr(category);

        public static string GetActionLabel(string mapName, string actionName)
        {
            if (ActionLabels.TryGetValue($"{mapName}/{actionName}", out string label))
            {
                return Loc.Tr(label);
            }
            return actionName ?? string.Empty;
        }

        public static int FindBindingIndex(InputAction action, bool wantGamepad, string compositePart = null)
        {
            if (action == null)
            {
                return -1;
            }

            var bindings = action.bindings;
            if (!string.IsNullOrEmpty(compositePart))
            {
                string wantGroup = wantGamepad ? "Gamepad" : "Keyboard&Mouse";
                for (int i = 0; i < bindings.Count; i++)
                {
                    InputBinding b = bindings[i];
                    if (b.isPartOfComposite && string.Equals(b.name, compositePart, StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrEmpty(b.groups) || b.groups.IndexOf(wantGroup, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return i;
                        }
                    }
                }
                return -1;
            }

            string targetGroup = wantGamepad ? "Gamepad" : "Keyboard&Mouse";
            for (int i = 0; i < bindings.Count; i++)
            {
                InputBinding b = bindings[i];
                if (b.isComposite || b.isPartOfComposite)
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(b.groups) && b.groups.IndexOf(targetGroup, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }

            return -1;
        }

        public static List<ResolutionOption> BuildResolutionOptions(int currentWidth, int currentHeight)
        {
            var list = new List<ResolutionOption>
            {
                new ResolutionOption(0, 0, Loc.Tr("Theo màn hình"))
            };

            var seen = new HashSet<(int, int)> { (0, 0) };
            (int w, int h)[] presets =
            {
                (1280, 720),
                (1600, 900),
                (1920, 1080),
                (2560, 1440),
                (3840, 2160),
            };

            for (int i = 0; i < presets.Length; i++)
            {
                if (seen.Add(presets[i]))
                {
                    list.Add(new ResolutionOption(presets[i].w, presets[i].h, $"{presets[i].w} × {presets[i].h}"));
                }
            }

            Resolution[] systemResolutions = Screen.resolutions;
            if (systemResolutions != null)
            {
                for (int i = 0; i < systemResolutions.Length; i++)
                {
                    int rw = systemResolutions[i].width;
                    int rh = systemResolutions[i].height;
                    if (rw >= 640 && rh >= 360 && seen.Add((rw, rh)))
                    {
                        list.Add(new ResolutionOption(rw, rh, $"{rw} × {rh}"));
                    }
                }
            }

            if (currentWidth > 0 && currentHeight > 0 && seen.Add((currentWidth, currentHeight)))
            {
                list.Add(new ResolutionOption(currentWidth, currentHeight, $"{currentWidth} × {currentHeight}"));
            }

            list.Sort((a, b) =>
            {
                if (a.Width == 0 && b.Width != 0) return -1;
                if (b.Width == 0 && a.Width != 0) return 1;
                int cmpW = a.Width.CompareTo(b.Width);
                return cmpW != 0 ? cmpW : a.Height.CompareTo(b.Height);
            });

            return list;
        }
    }
}
