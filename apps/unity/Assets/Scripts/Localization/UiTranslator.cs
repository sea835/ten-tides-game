using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine.UIElements;

namespace TenTides.Localization
{
    /// <summary>
    /// Duyệt cây UI Toolkit và đổi chuỗi theo <see cref="Loc.Language"/> bằng bảng chuỗi (<see cref="LocIndex"/>): chữ của Label/Button/Toggle/
    /// Foldout/Tab (mọi <see cref="TextElement"/>), tooltip và placeholder của ô nhập. Mã giao diện cứ gán chuỗi tiếng Việt như cũ;
    /// bộ dịch nhận ra dòng của bảng, ghi nhớ trên từng phần tử nên đổi qua lại vi/en không mất chữ gốc, và thấy chữ mới do mã gán thì dịch tiếp.
    /// Không đụng chữ trong ô nhập (người chơi gõ). Không cấp phát khi không có gì đổi.
    /// Luật chữ tiếng Anh sẵn có: gặp lần đầu khi đang ở tiếng Việt thì giữ nguyên (cố ý để tiếng Anh); gặp khi đang ở tiếng Anh
    /// (vd MetaText dựng sẵn bản en) thì đổi sang tiếng Việt khi người chơi chuyển ngôn ngữ.
    /// </summary>
    public static class UiTranslator
    {
        private sealed class Slot
        {
            public string Shown;
            public LocIndex.Match Match;
            public string Lang;
        }

        private sealed class Rec
        {
            public readonly Slot Text = new Slot();
            public Slot Tip;
            public Slot Placeholder;
        }

        /// <summary>Tên ngôn ngữ viết bằng chính ngôn ngữ đó (nút chọn ngôn ngữ), không đếm là sót.</summary>
        private static readonly HashSet<string> NativeNames = new HashSet<string> { "Tiếng Việt" };

        /// <summary>
        /// Lớp USS đánh dấu "đừng dịch": phần tử mang lớp này và mọi phần tử con bị bộ dịch bỏ qua (chữ, tooltip, placeholder).
        /// Dùng cho nhãn là ký hiệu chứ không phải câu chữ (nhãn cờ A–G, mã phím...). Thêm bằng <see cref="MarkNoTranslate"/>.
        /// </summary>
        public const string NoTranslateClass = "tt-notranslate";

        /// <summary>Lớp của nhãn la bàn: chỉ phần tử này được phép dịch khoá "common.compass.*" (B → N khi ra tiếng Anh).</summary>
        public const string CompassMarkClass = "b-compass-mark";

        /// <summary>Tiền tố khoá của bốn hướng la bàn trong bảng chuỗi.</summary>
        private const string CompassKeyPrefix = "common.compass.";

        /// <summary>
        /// Lớp nhãn cờ đã có sẵn trong HUD (chữ cờ A–G trên thanh cờ, bản đồ nhỏ, bản đồ chỉ huy): luôn bỏ qua dù chưa gắn <see cref="NoTranslateClass"/>.
        /// Nhãn cờ "B" trùng chữ la bàn "B" (Bắc) trong bảng nên trước đây bị dịch thành "N".
        /// </summary>
        private static readonly string[] FlagLetterClasses = { "w-flag-letter", "bm-flag-letter", "wc-flag-letter" };

        private static readonly ConditionalWeakTable<VisualElement, Rec> Recs = new ConditionalWeakTable<VisualElement, Rec>();

        /// <summary>Số phần tử đã duyệt ở lần gọi gần nhất (đo chi phí).</summary>
        public static int Visited { get; private set; }

        /// <summary>Số chuỗi đã đổi ở lần gọi gần nhất.</summary>
        public static int Changed { get; private set; }

        /// <summary>
        /// Dịch cả cây dưới root sang ngôn ngữ hiện tại. force=true dựng lại mọi chuỗi đã nhận diện (khi vừa đổi ngôn ngữ);
        /// false chỉ xử lý chuỗi mới hoặc chuỗi do mã vừa gán lại.
        /// </summary>
        public static void TranslateTree(VisualElement root, bool force = false)
        {
            Visited = 0;
            Changed = 0;
            if (root == null) return;
            Walk(root, Loc.Language, Loc.Index, force);
        }

        /// <summary>Đánh dấu phần tử (và con) không được dịch: nhãn ký hiệu như chữ cờ.</summary>
        public static void MarkNoTranslate(VisualElement ve)
        {
            if (ve != null) ve.AddToClassList(NoTranslateClass);
        }

        /// <summary>True nếu bộ dịch phải bỏ qua phần tử này cùng cây con.</summary>
        public static bool IsNoTranslate(VisualElement ve)
        {
            if (ve.ClassListContains(NoTranslateClass)) return true;
            for (int i = 0; i < FlagLetterClasses.Length; i++)
            {
                if (ve.ClassListContains(FlagLetterClasses[i])) return true;
            }

            return false;
        }

        private static void Walk(VisualElement ve, string lang, LocIndex index, bool force)
        {
            Visited++;
            if (IsNoTranslate(ve)) return;
            if (ve is TextElement te)
            {
                if (!IsTypedText(ve) && !string.IsNullOrEmpty(te.text))
                {
                    Rec rec = Recs.GetOrCreateValue(ve);
                    string cur = te.text;
                    bool compass = ve.ClassListContains(CompassMarkClass);
                    if (Apply(rec.Text, cur, lang, index, force, compass, out string next)) te.text = next;
                }
            }

            if (ve is TextField tf)
            {
                string ph = tf.textEdition.placeholder;
                if (!string.IsNullOrEmpty(ph))
                {
                    Rec rec = Recs.GetOrCreateValue(ve);
                    rec.Placeholder = rec.Placeholder ?? new Slot();
                    if (Apply(rec.Placeholder, ph, lang, index, force, false, out string next)) tf.textEdition.placeholder = next;
                }
            }

            string tip = ve.tooltip;
            if (!string.IsNullOrEmpty(tip))
            {
                Rec rec = Recs.GetOrCreateValue(ve);
                rec.Tip = rec.Tip ?? new Slot();
                if (Apply(rec.Tip, tip, lang, index, force, false, out string next)) ve.tooltip = next;
            }

            int n = ve.hierarchy.childCount;
            for (int i = 0; i < n; i++)
            {
                Walk(ve.hierarchy[i], lang, index, force);
            }
        }

        /// <summary>Phần tử chứa chữ người chơi gõ (ô nhập bên trong TextField...): không dịch. TextElement thường (Label, Button) cũng hiện thực ITextEdition nên không dùng giao diện đó để phân biệt.</summary>
        private static bool IsTypedText(VisualElement ve) => ve.ClassListContains("unity-base-text-field__input");

        /// <summary>Quyết định chuỗi hiển thị của một ô; trả true nếu phải gán next vào phần tử.</summary>
        private static bool Apply(Slot slot, string cur, string lang, LocIndex index, bool force, bool compass, out string next)
        {
            next = null;
            if (slot.Shown != null && (ReferenceEquals(cur, slot.Shown) || cur == slot.Shown))
            {
                // Chữ vẫn là chữ mình đã đặt: chỉ cần dựng lại khi đổi ngôn ngữ.
                if (slot.Match == null || (!force && slot.Lang == lang)) return false;
                string again = index.Render(slot.Match, lang);
                slot.Lang = lang;
                slot.Shown = again;
                if (again == cur) return false;
                next = again;
                Changed++;
                return true;
            }

            // Chữ mới do mã (hoặc UXML) gán.
            LocIndex.Match m = index.Resolve(cur);
            slot.Lang = lang;
            // Chữ hướng la bàn (B/Đ/N/T) chỉ có nghĩa trên nhãn la bàn; nhãn khác (cờ "B", cột "N"...) trùng chữ thì giữ nguyên.
            if (m != null && !compass && m.Row != null && m.Row.Key != null && m.Row.Key.StartsWith(CompassKeyPrefix, System.StringComparison.Ordinal)) m = null;
            // Chữ tiếng Anh gặp lần đầu khi đang ở tiếng Việt, hoặc chữ tiếng Anh IN HOA (vd "DOUBLE KILL" trong UXML), là chữ cố ý để tiếng Anh: giữ nguyên ở mọi ngôn ngữ.
            if (m != null && !m.FromVi && (lang == Loc.Vi || m.Upper)) m = null;
            slot.Match = m;
            if (m == null)
            {
                slot.Shown = cur;
                return false;
            }

            string shown = index.Render(m, lang);
            slot.Shown = shown;
            if (shown == cur) return false;
            next = shown;
            Changed++;
            return true;
        }

        /// <summary>
        /// Liệt kê chuỗi còn tiếng Việt trong cây (chữ, tooltip, placeholder) để đếm sót khi đang ở en.
        /// Chuỗi trong ô nhập do người dùng gõ không tính.
        /// </summary>
        public static void CollectVietnamese(VisualElement root, List<string> found)
        {
            if (root == null) return;
            if (root is TextElement te)
            {
                if (!IsTypedText(root) && IsLeftover(te.text)) found.Add(te.text);
            }

            if (root is TextField tf && IsLeftover(tf.textEdition.placeholder)) found.Add(tf.textEdition.placeholder);

            if (IsLeftover(root.tooltip)) found.Add(root.tooltip);
            int n = root.hierarchy.childCount;
            for (int i = 0; i < n; i++) CollectVietnamese(root.hierarchy[i], found);
        }

        /// <summary>
        /// Còn tiếng Việt thật: có dấu tiếng Việt và không phải chuỗi mà bảng đã chốt giữ nguyên ở en
        /// (tên riêng như "Bãi Omaha" có en trùng vi).
        /// </summary>
        private static bool IsLeftover(string s)
        {
            if (!Loc.LooksVietnamese(s) || NativeNames.Contains(s)) return false;
            LocIndex.Match m = Loc.Index.Resolve(s);
            return m == null || Loc.Index.Render(m, Loc.En) != s;
        }
    }
}
