// Giao diện chung của các màn meta toàn màn hình (Kho súng · Gacha, Hồ sơ quân nhân, Gunsmith), nơi đăng ký màn Gunsmith
// (nằm ở assembly riêng vì cần mô hình súng của TenTides.Weapons), và tên súng.
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    /// <summary>Một màn meta toàn màn hình, gắn trên một phần tử chủ (gốc sảnh).</summary>
    public interface IMetaScreen : IDisposable
    {
        /// <summary>Phần tử phủ kín màn.</summary>
        VisualElement Overlay { get; }

        bool IsOpen { get; }

        void Open();

        void Close();

        /// <summary>Bắn khi màn đóng (nút đóng, Esc).</summary>
        event Action Closed;
    }

    /// <summary>Đăng ký các màn do assembly khác cung cấp (Gunsmith). Assembly đó tự đăng ký lúc khởi động.</summary>
    public static class MetaScreens
    {
        /// <summary>Dựng màn Gunsmith trên phần tử chủ; null nếu chưa có assembly Gunsmith.</summary>
        public static Func<VisualElement, MetaActions, IMetaScreen> GunsmithFactory { get; set; }
    }

    /// <summary>Tên hiển thị của khẩu súng (cho danh sách ở Kho súng và Gunsmith).</summary>
    public static class MetaWeapons
    {
        /// <summary>Assembly có bảng vũ khí (Gunsmith) đặt hàm tra tên chính xác ở đây; không đặt thì dùng bảng dưới.</summary>
        public static Func<string, string> NameProvider { get; set; }

        private static readonly Dictionary<string, string> Fallback = new Dictionary<string, string>
        {
            { "p92", "P92" }, { "deagle", "Deagle" }, { "ump45", "UMP45" }, { "vector", "Vector" }, { "m416", "M416" }, { "akm", "AKM" },
            { "scar", "SCAR-L" }, { "m249", "M249" }, { "s686", "S686" }, { "sks", "SKS" }, { "kar98k", "Kar98k" }, { "awm", "AWM" },
        };

        public static string Name(string weaponId)
        {
            string n = NameProvider?.Invoke(weaponId);
            if (!string.IsNullOrEmpty(n)) return n;
            return Fallback.TryGetValue(weaponId ?? "", out string f) ? f : (weaponId ?? "").ToUpperInvariant();
        }
    }
}
