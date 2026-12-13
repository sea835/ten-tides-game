using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Đo chữ tràn trên cây UI đã có bố cục (sau khi panel chạy UpdatePanels): mỗi Label/Button đang hiện được đo bằng <c>MeasureTextSize</c>
    /// và so với ô nội dung của chính nó. Chữ không xuống dòng (white-space nowrap) mà rộng hơn ô là tràn ngang; chữ xuống dòng mà cao hơn ô cố định là tràn dọc.
    /// Dùng trong test bố cục ở 1280×720 / 2560×1440, công cụ chụp ảnh và snippet đo trong trận thật.
    /// </summary>
    public static class TextFit
    {
        /// <summary>Dung sai pixel (làm tròn bố cục).</summary>
        public const float Tolerance = 1.5f;

        /// <summary>Duyệt root, thêm một dòng mô tả cho mỗi phần tử tràn vào report. Trả số phần tử tràn.</summary>
        public static int FindOverflow(VisualElement root, List<string> report, int maxReport = 40)
        {
            int count = 0;
            Walk(root, report, maxReport, ref count);
            return count;
        }

        private static void Walk(VisualElement ve, List<string> report, int max, ref int count)
        {
            if (ve == null || ve.resolvedStyle.display == DisplayStyle.None) return;
            if (ve is TextElement te && !string.IsNullOrEmpty(te.text) && IsMeasurable(te))
            {
                string why = Check(te);
                if (why != null)
                {
                    count++;
                    if (report != null && report.Count < max) report.Add(Describe(te) + ": " + why);
                }
            }

            int n = ve.hierarchy.childCount;
            for (int i = 0; i < n; i++) Walk(ve.hierarchy[i], report, max, ref count);
        }

        private static bool IsMeasurable(TextElement te)
        {
            // Ô nhập chữ do người dùng gõ và phần tử chưa có bố cục thì bỏ qua.
            if (te.ClassListContains("unity-base-text-field__input")) return false;
            Rect r = te.layout;
            return !float.IsNaN(r.width) && r.width > 0.5f && r.height > 0.5f && te.resolvedStyle.visibility == Visibility.Visible;
        }

        /// <summary>Mô tả vì sao tràn, hoặc null nếu vừa.</summary>
        public static string Check(TextElement te)
        {
            Rect c = te.contentRect;
            if (te.resolvedStyle.whiteSpace == WhiteSpace.NoWrap)
            {
                float need = te.MeasureTextSize(te.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                if (need > c.width + Tolerance) return "ngang cần " + need.ToString("0.#") + " có " + c.width.ToString("0.#");
                return null;
            }

            float h = te.MeasureTextSize(te.text, c.width, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined).y;
            if (h > c.height + Tolerance) return "dọc cần " + h.ToString("0.#") + " có " + c.height.ToString("0.#");
            return null;
        }

        private static string Describe(VisualElement ve)
        {
            string name = string.IsNullOrEmpty(ve.name) ? "" : "#" + ve.name;
            string cls = ve.GetClasses().GetEnumerator().MoveNext() ? "." + string.Join(".", new List<string>(ve.GetClasses())) : "";
            string text = ve is TextElement te ? te.text : "";
            if (text.Length > 28) text = text.Substring(0, 28) + "…";
            return ve.GetType().Name + name + cls + " \"" + text + "\"";
        }
    }
}
