// Bảng tra súng / phụ kiện / ống ngắm cho các hàm lắp ráp. Bên gọi điền từ Tables/weapons.json, attachments.json, sights.json.
// Thứ tự id (AttachmentOrder, SightOrder) là thứ tự khai báo trong battleItems.ts: UI và danh sách lựa chọn dựa vào thứ tự này.
using System.Collections.Generic;

namespace TenTides.Core.Weapons
{
    /// <summary>Phụ kiện. Trường null = không tác dụng (giống thiếu khoá trong TS). Các hệ số mặc định 1 khi tính.</summary>
    public sealed class AttachmentDef
    {
        public string Id;
        public string Name;
        /// <summary>muzzle | grip | mag | stock | light</summary>
        public string Slot;
        public int Price;
        public double? RecoilV;
        public double? RecoilH;
        public double? Spread;
        public double? MagBonus;
        public double? Reload;
        public bool Suppressed;
        public bool Flashless;
        public double? ProneRecoil;
        public bool DualMag;
    }

    /// <summary>Ống ngắm (khoá trong sights.json).</summary>
    public sealed class SightDef
    {
        public string Id;
        public string Name;
        public double Zoom;
        public bool Scope;
        public int Price;
        public string Reticle;
    }

    public sealed class WeaponCatalog
    {
        /// <summary>Thứ tự id phụ kiện của battleItems.ts (ATTACHMENT_IDS).</summary>
        public static readonly string[] DefaultAttachmentOrder =
        {
            "comp", "suppressor", "flashhider", "choke", "vgrip", "agrip", "halfgrip", "bipod",
            "extmag", "quickmag", "extquick", "dualmag", "tacstock", "cheekpad",
            "flashlight",
        };

        /// <summary>Thứ tự id ống ngắm của battleItems.ts (SIGHT_IDS).</summary>
        public static readonly string[] DefaultSightOrder = { "reddot", "holo", "x2", "x4", "x8", "x15", "x20" };

        /// <summary>WEAPON: cả WEAPONS lẫn STREAK_WEAPONS, khoá theo id.</summary>
        public Dictionary<string, WeaponDef> Weapons = new Dictionary<string, WeaponDef>();
        public Dictionary<string, AttachmentDef> Attachments = new Dictionary<string, AttachmentDef>();
        public Dictionary<string, SightDef> Sights = new Dictionary<string, SightDef>();
        public string[] AttachmentOrder = DefaultAttachmentOrder;
        public string[] SightOrder = DefaultSightOrder;
        /// <summary>SKIN_WEAPON_IDS: các khẩu chỉnh được trong Gunsmith.</summary>
        public string[] GunsmithWeaponIds = new string[0];
    }
}
