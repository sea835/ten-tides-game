using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Khung vát góc 45° kiểu HUD tactical FPS cho mọi phần tử có lớp USS <c>tt-frame</c> (nền tối bán trong suốt, viền 1 px, vạch nhấn, dấu góc).
    /// Phần vẽ nằm ở <see cref="FramePainter"/> (assembly TenTides.UI.Frame, thấp hơn để màn sảnh/meta dùng được); lớp này giữ API cũ
    /// và thêm <see cref="StyleTree"/> (tô màu phe theo <see cref="HudPalette"/>).
    /// </summary>
    public static class TacticalFrame
    {
        public const string ClassName = FramePainter.ClassName;

        /// <summary>Phần tử đã gắn khung chưa (cho test).</summary>
        public static bool IsAttached(VisualElement e) => FramePainter.IsAttached(e);

        /// <summary>Gắn khung cho phần tử (thêm lớp tt-frame nếu chưa có). Gọi lại không gắn hai lần.</summary>
        public static void Attach(VisualElement e) => FramePainter.Attach(e);

        /// <summary>Gắn khung cho mọi phần tử có lớp tt-frame dưới root (kể cả root).</summary>
        public static int AttachAll(VisualElement root) => FramePainter.AttachAll(root);

        /// <summary>Kiểu tactical cho một cây dựng bằng mã: gắn khung vát (lớp tt-frame) và tô màu phe theo HudPalette.</summary>
        public static void StyleTree(VisualElement root)
        {
            if (root == null) return;
            FramePainter.AttachAll(root);
            HudPalette.Paint(root);
        }
    }
}
