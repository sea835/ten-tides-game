using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Điểm vào chung của giao diện tactical NGOÀI trận: nạp bảng kiểu <c>Resources/TacticalUi</c> (biến <c>--tt-*</c>, khung vát <c>tt-frame</c>,
    /// tiêu đề, tab, nút, thẻ, ô phím tắt), gắn khung vát cho phần tử có lớp <c>tt-frame</c>, và vài hàm dựng nhỏ (hàng phím tắt, lớp cuối hàng).
    /// Nằm ở assembly thấp nhất để Lobby, Account/Meta, Settings, màn tải cùng gọi.
    /// </summary>
    public static class TacticalUi
    {
        /// <summary>Tên tệp (không đuôi) trong Assets/UI/Shared/Resources.</summary>
        public const string SheetResource = "TacticalUi";

        /// <summary>Lớp USS thay cho :last-child (UI Toolkit không hỗ trợ giả lớp đó).</summary>
        public const string LastClass = "tt-last";

        /// <summary>Tên tệp theme (không đuôi) trong Assets/UI/Shared/Resources: chỉ nhập theme mặc định của UI Toolkit.</summary>
        public const string ThemeResource = "TenTidesTheme";

        private static StyleSheet _sheet;
        private static ThemeStyleSheet _theme;

        /// <summary>
        /// Gắn theme cho PanelSettings tạo lúc chạy (ScriptableObject.CreateInstance không có theme nên Unity cảnh báo
        /// "No Theme Style Sheet set to PanelSettings ..." và vẽ điều khiển mặc định sai). Đã có theme thì giữ nguyên. Trả true nếu có theme sau khi gọi.
        /// </summary>
        public static bool EnsureTheme(PanelSettings settings)
        {
            if (settings == null) return false;
            if (settings.themeStyleSheet != null) return true;
            if (_theme == null) _theme = Resources.Load<ThemeStyleSheet>(ThemeResource);
            if (_theme == null) return false;
            settings.themeStyleSheet = _theme;
            return true;
        }

        /// <summary>Bảng kiểu chung; null nếu thiếu tệp.</summary>
        public static StyleSheet Sheet
        {
            get
            {
                if (_sheet == null) _sheet = Resources.Load<StyleSheet>(SheetResource);
                return _sheet;
            }
        }

        /// <summary>Gắn bảng kiểu (một lần) và khung vát cho mọi phần tử tt-frame dưới root. Trả số khung mới gắn.</summary>
        public static int Apply(VisualElement root)
        {
            if (root == null) return 0;
            StyleSheet s = Sheet;
            if (s != null && !root.styleSheets.Contains(s)) root.styleSheets.Add(s);
            return FramePainter.AttachAll(root);
        }

        /// <summary>Một ô phím tắt: <c>[ESC] Đóng</c>. Chữ mô tả do nơi gọi dịch.</summary>
        public static VisualElement KeyHint(string key, string text) => KeyHints(text, key);

        /// <summary>Nhiều phím cho cùng một việc: <c>[B] [ESC] Đóng</c>.</summary>
        public static VisualElement KeyHints(string text, params string[] keys)
        {
            var hint = new VisualElement { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("tt-hint");
            foreach (string key in keys)
            {
                var k = new Label(key) { pickingMode = PickingMode.Ignore };
                k.AddToClassList("tt-key");
                // Tên phím là ký hiệu, không phải câu chữ: bộ dịch bỏ qua.
                k.AddToClassList("tt-notranslate");
                hint.Add(k);
            }

            var t = new Label(text) { pickingMode = PickingMode.Ignore };
            t.AddToClassList("tt-hint-text");
            hint.Add(t);
            return hint;
        }

        /// <summary>Thay :last-child: gỡ lớp tt-last khỏi mọi con rồi gắn cho con cuối đang hiện.</summary>
        public static void MarkLast(VisualElement parent)
        {
            if (parent == null) return;
            VisualElement last = null;
            for (int i = 0; i < parent.childCount; i++)
            {
                VisualElement c = parent[i];
                c.RemoveFromClassList(LastClass);
                if (c.resolvedStyle.display != DisplayStyle.None && c.style.display != DisplayStyle.None) last = c;
            }

            last?.AddToClassList(LastClass);
        }
    }
}
