// Dữ liệu súng: lớp thuần, trường trùng tên khoá trong Tables/weapons.json (bên gọi tự điền, Core không đọc JSON).
// Port từ packages/content/src/battleItems.ts (WeaponDef). Trường tuỳ chọn trong TS là kiểu nullable hoặc giá trị 0 = không có.
namespace TenTides.Core.Weapons
{
    /// <summary>Nổ khi chạm (súng phóng chống tăng): bán kính, sát thương nổ vào người, giáp xuyên.</summary>
    public sealed class ExplosiveSpec
    {
        public double Radius;
        public double Damage;
        public double Armor;
    }

    public sealed class WeaponDef
    {
        public string Id;
        public string Name;
        /// <summary>pistol | smg | ar | lmg | dmr | sniper | shotgun | launcher</summary>
        public string Class;
        public string Ammo;
        /// <summary>Băng đạn.</summary>
        public int Mag;
        /// <summary>Sức chứa khi lắp băng mở rộng; 0 = cộng theo phần trăm của phụ kiện.</summary>
        public int ExtMag;
        /// <summary>Phát mỗi phút.</summary>
        public double Rpm;
        /// <summary>Sát thương mỗi viên (thân).</summary>
        public double Damage;
        public int Pellets = 1;
        /// <summary>Tầm bắn hiệu quả (m).</summary>
        public double Range;
        public double HipSpread;
        public double AdsSpread;
        public double Recoil;
        public double RecoilSide;
        public bool Auto;
        /// <summary>Thời gian thay đạn (giây).</summary>
        public double Reload;
        public double Zoom;
        /// <summary>Sơ tốc đầu nòng (m/s).</summary>
        public double Velocity;
        public double Speed = 1;
        public int Price;
        public double Headshot = 2.2;
        public bool Rare;
        /// <summary>null nếu không phải súng phóng đạn nổ.</summary>
        public ExplosiveSpec Explosive;
        /// <summary>null nếu không có động cơ.</summary>
        public TenTides.Core.Combat.Boost? Boost;
        /// <summary>Nạp từng viên (S1897): giây mỗi viên; 0 = thay cả băng.</summary>
        public double Shell;
        public bool Pump;
        /// <summary>Thời gian đưa súng lên ngắm; null thì theo nhóm súng.</summary>
        public double? Ads;
    }
}
