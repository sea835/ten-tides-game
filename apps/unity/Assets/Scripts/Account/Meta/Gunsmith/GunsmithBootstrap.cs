// Nối Gunsmith vào các màn meta và tìm kho vũ khí (WeaponDatabase) cho màn này. Assembly riêng vì cần mô hình súng của TenTides.Weapons
// mà TenTides.AccountView (gắn vào sảnh) không được phụ thuộc vào.
using System;
using TenTides.Core.Weapons;
using TenTides.Weapons;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta.Gunsmith
{
    public static class GunsmithBootstrap
    {
        /// <summary>Đặt kho vũ khí tay (test, ảnh chụp trong Edit mode). null để tự tìm trong cảnh.</summary>
        public static WeaponDatabase DatabaseOverride { get; set; }

        /// <summary>Kho vũ khí: bản đặt tay, hoặc của WeaponController trong cảnh (cùng cảnh với sảnh).</summary>
        public static WeaponDatabase Database
        {
            get
            {
                if (DatabaseOverride != null) return DatabaseOverride;
                var wc = UnityEngine.Object.FindFirstObjectByType<WeaponController>();
                return wc != null ? wc.Database : null;
            }
        }

        private static WeaponTables _fallback;

        /// <summary>Bảng vũ khí/phụ kiện/ống ngắm. Không có kho trong cảnh thì đọc Data/Tables (chỉ có ở Editor); không đọc được thì null.</summary>
        public static WeaponTables Tables
        {
            get
            {
                WeaponDatabase db = Database;
                if (db != null) return db.Tables;
                if (_fallback != null) return _fallback;
                try
                {
                    _fallback = WeaponTables.LoadDefault();
                }
                catch (Exception)
                {
                    _fallback = null;
                }

                return _fallback;
            }
        }

        /// <summary>Tên khẩu theo bảng vũ khí (null nếu chưa có bảng hay không có khẩu đó).</summary>
        public static string WeaponName(string id)
        {
            WeaponTables t = Tables;
            return t != null && t.Catalog.Weapons.TryGetValue(id, out WeaponDef d) ? d.Name : null;
        }

        /// <summary>Đăng ký màn Gunsmith và tra tên súng. Tự chạy lúc khởi động; test và ảnh chụp gọi tay.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Register()
        {
            MetaScreens.GunsmithFactory = (host, actions) => new GunsmithScreen(host, actions);
            MetaWeapons.NameProvider = WeaponName;
        }

        /// <summary>Gỡ đăng ký (test).</summary>
        public static void Unregister()
        {
            MetaScreens.GunsmithFactory = null;
            MetaWeapons.NameProvider = null;
            DatabaseOverride = null;
            _fallback = null;
        }
    }
}
