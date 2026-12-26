// Hàm dựng phần tử UI Toolkit dùng chung cho các màn meta, và nạp bảng kiểu MetaScreens.uss từ Resources (chạy được trong bản build).
using System;
using TenTides.Core.Meta;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public static class MetaUi
    {
        /// <summary>Tên tệp (không đuôi) trong Assets/UI/Meta/Resources.</summary>
        public const string StyleResource = "MetaScreens";

        private static StyleSheet _sheet;

        /// <summary>Bảng kiểu chung; null (kèm cảnh báo) nếu thiếu tệp.</summary>
        public static StyleSheet Sheet
        {
            get
            {
                if (_sheet == null) _sheet = Resources.Load<StyleSheet>(StyleResource);
                if (_sheet == null) Debug.LogWarning("[Meta] Không tìm thấy Resources/" + StyleResource + ".uss: màn meta sẽ không có kiểu.");
                return _sheet;
            }
        }

        /// <summary>Gắn bảng kiểu vào phần tử (một lần).</summary>
        public static void ApplyStyle(VisualElement root)
        {
            StyleSheet s = Sheet;
            if (s != null && !root.styleSheets.Contains(s)) root.styleSheets.Add(s);
            // Ngôn ngữ tactical chung (biến --tt-*, khung vát tt-frame, tab, nút) của UI ngoài trận.
            TacticalUi.Apply(root);
        }

        public static VisualElement V(params string[] classes)
        {
            var e = new VisualElement();
            AddClasses(e, classes);
            return e;
        }

        public static Label L(string text, params string[] classes)
        {
            var e = new Label(text) { pickingMode = PickingMode.Ignore };
            AddClasses(e, classes);
            return e;
        }

        public static Button B(string text, Action onClick, params string[] classes)
        {
            var b = new Button { text = text };
            if (onClick != null) b.clicked += onClick;
            AddClasses(b, classes);
            return b;
        }

        private static void AddClasses(VisualElement e, string[] classes)
        {
            if (classes == null) return;
            foreach (string c in classes)
                if (!string.IsNullOrEmpty(c)) e.AddToClassList(c);
            // Phần tử có lớp tt-frame tự vẽ khung vát (dựng sau lúc ApplyStyle nên phải gắn ở đây).
            if (e.ClassListContains(FramePainter.ClassName)) FramePainter.Attach(e);
        }

        /// <summary>Thanh phím tắt ở đáy màn meta: [ESC] Đóng.</summary>
        public static VisualElement CloseHintBar()
        {
            VisualElement bar = V("tt-hintbar", "mt-hintbar");
            bar.pickingMode = PickingMode.Ignore;
            bar.Add(TacticalUi.KeyHint("ESC", MetaText.T("common.action.close")));
            return bar;
        }

        public static void Show(VisualElement e, bool shown)
        {
            e.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>Ảnh skin (hình súng phủ màu skin). skinId rỗng là ô "Mặc định".</summary>
        public static Image SkinImage(string skinId, params string[] classes) => SkinImageForWeapon(skinId, null, classes);

        /// <summary>Ảnh skin theo hình bóng riêng của từng khẩu súng.</summary>
        public static Image SkinImageForWeapon(string skinId, string weaponId, params string[] classes)
        {
            var img = new Image { image = SkinArt.Get(skinId, weaponId), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            AddClasses(img, classes);
            return img;
        }

        /// <summary>Viền và nền ô theo độ hiếm.</summary>
        public static void TintRarity(VisualElement e, SkinRarity rarity, float border = 0.55f, float fill = 0.14f)
        {
            Color c = MetaColor.OfRarity(rarity);
            e.style.borderTopColor = e.style.borderBottomColor = e.style.borderLeftColor = e.style.borderRightColor = new Color(c.r, c.g, c.b, border);
            e.style.backgroundColor = new Color(c.r * fill + 0.03f, c.g * fill + 0.04f, c.b * fill + 0.05f, 1f);
        }

        /// <summary>Xoá hết con của phần tử.</summary>
        public static void Clear(VisualElement e) => e.Clear();

        /// <summary>Số có dấu chấm ngăn nghìn (như toLocaleString("vi-VN")).</summary>
        public static string Num(long n) => AccountFormat.Number(n);
    }
}
