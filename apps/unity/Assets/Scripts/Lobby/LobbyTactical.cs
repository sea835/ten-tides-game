using System;
using TenTides.Core.Gadgets;
using TenTides.Localization;
using TenTides.UI;
using UnityEngine.UIElements;

namespace TenTides.Lobby
{
    /// <summary>
    /// Phần "tactical" của sảnh (UI-GAME-META): nạp bảng kiểu chung, gắn khung vát cho thẻ, và dựng hàng phím tắt hiển thị ở đáy màn vào game
    /// và đáy sảnh phòng. LobbyView gọi <see cref="Decorate"/> một lần sau khi nạp UXML; công cụ chụp ảnh và test gọi cùng hàm này.
    /// </summary>
    public static class LobbyTactical
    {
        /// <summary>Tên phần tử chứa hàng phím tắt của màn vào game.</summary>
        public const string EntryHintsName = "entry-hints";

        /// <summary>Tên phần tử chứa hàng phím tắt của sảnh phòng.</summary>
        public const string RoomHintsName = "room-hints";

        /// <summary>Gắn kiểu tactical và hàng phím tắt vào cây sảnh. Gọi lại không dựng trùng.</summary>
        public static void Decorate(VisualElement root)
        {
            if (root == null) return;
            TacticalUi.Apply(root);
            FillHints(root.Q<VisualElement>(EntryHintsName));
            FillHints(root.Q<VisualElement>(RoomHintsName));
        }

        /// <summary>Phím có thật trong UI Toolkit: Tab chuyển ô nhập, Enter bấm nút đang chọn.</summary>
        private static void FillHints(VisualElement host)
        {
            if (host == null || host.childCount > 0) return;
            host.Add(TacticalUi.KeyHint("TAB", UiText.SwitchField));
            host.Add(TacticalUi.KeyHint("ENTER", UiText.Select));
        }

        /// <summary>
        /// Điền sảnh phòng bằng dữ liệu mẫu giống LobbyView (chip chế độ/bản đồ/thời tiết/giờ/phe/lớp, 3 người chơi, vé, số máy) mà không cần mạng.
        /// Chỉ dùng cho ảnh kiểm và test bố cục; LobbyView tự dựng chip thật.
        /// </summary>
        public static void PopulatePreview(VisualElement root)
        {
            VisualElement room = root.Q<VisualElement>("room-panel");
            room.style.display = DisplayStyle.Flex;
            root.Q<Button>("room-code").text = Loc.Tr("Mã phòng  ") + "K7QP";
            root.Q<Label>("host-note").text = Loc.Tr("Bạn là chủ phòng: chọn chế độ và cấu hình, rồi bấm Bắt đầu trận.");
            root.Q<Label>("player-title").text = Loc.Tr("Người chơi ({0} người, {1} máy)", 2, 1);
            VisualElement list = root.Q<VisualElement>("player-list");
            list.Clear();
            AddPlayer(list, "Hải Đăng · " + Loc.Tr("chủ phòng") + " · " + Loc.Tr("bạn") + " · " + LobbyRules.SideName("blue"), "blue-text");
            AddPlayer(list, "Lan · " + LobbyRules.SideName("red"), "red-text");
            AddPlayer(list, Loc.Tr("Chiến sĩ") + " · " + Loc.Tr("máy") + " · " + LobbyRules.SideName("red"), "red-text");
            Chips(root, "mode-row", Array.ConvertAll(LobbyRules.Modes, LobbyRules.ModeTitle), 1);
            Chips(root, "map-row", Array.ConvertAll(LobbyRules.MapIds, LobbyRules.MapName), 2);
            Chips(root, "weather-row", Array.ConvertAll(LobbyRules.Weathers, LobbyRules.WeatherName), 0);
            Chips(root, "time-row", Array.ConvertAll(LobbyRules.Times, LobbyRules.TimeName), 1);
            Chips(root, "side-row", new[] { Loc.Tr("Vào ") + LobbyRules.SideName("blue"), Loc.Tr("Vào ") + LobbyRules.SideName("red") }, 0);
            Chips(root, "class-row", Array.ConvertAll(ClassCatalog.SoldierClassIds, LobbyRules.ClassName), 0);
            root.Q<Label>("bots-label").text = Loc.Tr("Số máy mỗi phe");
            root.Q<Label>("bots-value").text = "20";
            root.Q<Label>("tickets-value").text = "300";
        }

        private static void AddPlayer(VisualElement list, string text, string sideClass)
        {
            var l = new Label(text);
            l.AddToClassList("lb-player");
            l.AddToClassList(sideClass);
            list.Add(l);
        }

        private static void Chips(VisualElement root, string rowName, string[] texts, int on)
        {
            VisualElement row = root.Q<VisualElement>(rowName);
            row.Clear();
            for (int i = 0; i < texts.Length; i++)
            {
                var b = new Button { text = texts[i] };
                b.AddToClassList("lb-chip");
                if (i == on) b.AddToClassList("on");
                row.Add(b);
            }
        }
    }
}
