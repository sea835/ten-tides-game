using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Gắn / gỡ stylesheet bảng màu mù màu ở gốc một cây UI. Stylesheet nằm trong Resources (bản build không có AssetDatabase) và ghi đè
    /// biến <c>--tt-friend … --tt-accent</c> trên lớp <c>tt-cb-&lt;chế độ&gt;</c> ở gốc; biến được các phần tử con thừa kế.
    /// </summary>
    public static class ColorblindStyles
    {
        private static readonly StyleSheet[] Sheets = new StyleSheet[4];

        /// <summary>Stylesheet của chế độ (nạp một lần từ Resources); null cho chế độ Tắt hoặc khi thiếu tệp.</summary>
        public static StyleSheet SheetFor(ColorblindMode mode)
        {
            string path = ColorblindPalette.StyleSheetPath(mode);
            if (path == null) return null;
            int i = (int)mode;
            if (Sheets[i] == null) Sheets[i] = Resources.Load<StyleSheet>(path);
            return Sheets[i];
        }

        /// <summary>
        /// Áp chế độ lên gốc: gỡ stylesheet và lớp của các chế độ khác, gắn của chế độ này (chế độ Tắt thì chỉ gỡ). Gọi lại với cùng chế độ không đổi gì.
        /// </summary>
        public static void Apply(VisualElement root, ColorblindMode mode)
        {
            if (root == null) return;
            for (int m = (int)ColorblindMode.Deuteranopia; m <= (int)ColorblindMode.Tritanopia; m++)
            {
                var cm = (ColorblindMode)m;
                bool on = cm == mode;
                StyleSheet sheet = SheetFor(cm);
                if (sheet != null)
                {
                    bool has = root.styleSheets.Contains(sheet);
                    if (on && !has) root.styleSheets.Add(sheet);
                    else if (!on && has) root.styleSheets.Remove(sheet);
                }

                root.EnableInClassList(ColorblindPalette.ClassName(cm), on);
            }
        }

        /// <summary>Chế độ đang gắn ở gốc (đọc lớp USS); Off nếu không có.</summary>
        public static ColorblindMode Current(VisualElement root)
        {
            if (root == null) return ColorblindMode.Off;
            for (int m = (int)ColorblindMode.Deuteranopia; m <= (int)ColorblindMode.Tritanopia; m++)
            {
                if (root.ClassListContains(ColorblindPalette.ClassName((ColorblindMode)m))) return (ColorblindMode)m;
            }

            return ColorblindMode.Off;
        }
    }
}
