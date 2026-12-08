// Trạng thái bắn của máy mình (Shooter.tsx: `gun`, `input`, `bloom`, một phần `stance`). Mốc thời gian là ms như performance.now.
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Tư thế đọc lúc bắn (LocalPlayer ghi stance.* mỗi khung; Shooter đọc).</summary>
    public sealed class FireStance
    {
        public bool Aiming;
        public bool Crouching;
        public bool Prone;
        public bool Moving;
        public bool Sprinting;
        public bool Airborne;
        /// <summary>Tốc độ ngang (m/s): trên 6,5 thì toả gấp 1,9 lần khi chạy.</summary>
        public double Speed;
        /// <summary>Tiến độ đưa súng lên ngắm 0–1 (stance.adsT).</summary>
        public double AdsT;
        /// <summary>Ống ngắm có kính: giảm giật theo căn phóng đại (Shooter dòng 1060).</summary>
        public bool Scoped;
        /// <summary>Phóng đại đang dùng (stance.zoom).</summary>
        public double Zoom = 1;
        /// <summary>Nghiêng người (−1…1): đầu nòng lệch sang phải 0,7 × LEAN.side khi nghiêng.</summary>
        public double Lean;
        /// <summary>Cự ly chỉnh thước (stance.zero), m.</summary>
        public double Zero = 100;
        /// <summary>Góc nhìn thứ nhất: đầu nòng lấy từ camera thay vì nhân vật.</summary>
        public bool FirstPerson;
    }

    /// <summary>Súng đang cầm trên máy mình (TS `gun`).</summary>
    public sealed class FireGun
    {
        public string Slot = "";
        public string Weapon = "";
        public string Sight = "";
        /// <summary>Băng đạn dự đoán trên máy (server trả số thật sau).</summary>
        public int Mag;
        public double LastShot;
        /// <summary>Mốc phát kế tiếp theo lịch: RPM đúng ở mọi tần số khung hình (dòng 720–731).</summary>
        public double NextShotAt;
        /// <summary>Hết thời gian rút súng: trước mốc này không bắn được (dòng 553–554).</summary>
        public double ReadyAt;
        /// <summary>Vừa ngừng chạy: trong khoảng này phát bắn bị toả hơn (dòng 581, 819).</summary>
        public double RaiseUntil;
        public double ReloadUntil;
        public double ReloadDur;
        /// <summary>Lúc bắn ngắt nạp từng viên (chờ server báo thôi nạp).</summary>
        public double ReloadBreakAt;
        /// <summary>Nạp từng viên: số viên của lần nạp đang chạy (0 là thay cả băng).</summary>
        public int Shells;
        /// <summary>Hộp đạn kép: "ô|súng" có lần thay kế là lật băng nhanh.</summary>
        public string DualFlip = "";
        public string DualPending = "";
        /// <summary>Băng bó: trước mốc này không nạp, không bắn.</summary>
        public double HealUntil;
    }

    /// <summary>Lệnh bấm từ chuột / phím R (TS `input`).</summary>
    public sealed class TriggerInput
    {
        /// <summary>Chuột trái đang giữ (inp.fire).</summary>
        public bool Held;
        /// <summary>Có bấm mới chưa xử lý (inp.firePressed).</summary>
        public bool Pressed;
        /// <summary>Lúc bấm gần nhất (ms), 0 là không có.</summary>
        public double PressedAt;
        /// <summary>Bấm trong lúc nạp: bắn luôn phát đầu khi nạp xong (inp.fireAfterReload).</summary>
        public bool FireAfterReload;
        /// <summary>Phím R bấm sớm (ms), 0 là không có (inp.reloadAt).</summary>
        public double ReloadAt;
    }

    /// <summary>Trạng thái quay nòng Minigun (client, streaks.ts `spin`).</summary>
    public sealed class MinigunSpin
    {
        public double Last = double.NegativeInfinity;
        public double Start;
        public double Burst;
    }

    public sealed class FireState
    {
        public readonly FireGun Gun = new FireGun();
        public readonly TriggerInput Input = new TriggerInput();
        public readonly MinigunSpin Spin = new MinigunSpin();
        public readonly RecoilState Recoil = new RecoilState();
        /// <summary>Độ toả cộng dồn do bắn liên tiếp (Shooter `bloom`).</summary>
        public double Bloom;
        /// <summary>Độ toả đã cộng cho phát bắn kế (stance.spread, dòng 625).</summary>
        public double Spread;
    }
}
