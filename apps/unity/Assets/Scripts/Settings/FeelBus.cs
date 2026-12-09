using System;
using UnityEngine;

namespace TenTides.Settings
{
    /// <summary>
    /// Bảng trạng thái dùng chung cho hiệu ứng cảm giác. Settings không tham chiếu Net/Weapons/Camera nên các hệ đó ghi vào đây
    /// (CameraDirector ghi máu/choáng/xung trúng-nổ, WeaponController ghi ngắm/súng hiện), còn FeelPostFx chỉ đọc.
    /// Mỗi nhóm có mốc thời gian: quá <see cref="StaleSeconds"/> không cập nhật (đổi cảnh, hệ bị tắt) thì coi như 0,
    /// nên hiệu ứng tự tắt thay vì kẹt ở giá trị cũ.
    /// </summary>
    public static class FeelBus
    {
        /// <summary>Quá chừng này (giây, thời gian không co giãn) không ghi mới thì nhóm dữ liệu bị coi là cũ.</summary>
        public const float StaleSeconds = 0.5f;

        // --- Người chơi cục bộ (CameraDirector ghi) ---
        public static float PlayerStamp = -1e9f;
        public static float Hp;
        public static float MaxHp = 100f;
        public static bool Alive = true;
        public static float Stun01;
        public static bool OnFoot = true;
        public static Camera ViewCamera;

        // --- Súng (WeaponController ghi) ---
        public static float WeaponStamp = -1e9f;
        public static float AdsT;
        public static bool Scoped;
        public static bool GunVisible;

        private static float _pendingPulse;

        /// <summary>
        /// WeaponController phát khi người chơi cục bộ tự bắn (đối số: cường độ rung vai 0–1 đã tính theo cài đặt);
        /// CameraDirector nhận và phát Impulse. Tách bằng sự kiện vì asmdef Weapons không tham chiếu Camera.
        /// </summary>
        public static event Action<float> FireShake;

        public static void RaiseFireShake(float strength)
        {
            if (strength > 0f)
            {
                FireShake?.Invoke(strength);
            }
        }

        /// <summary>Ghi nhận xung 0–1 (trúng đạn, nổ gần); FeelPostFx lấy giá trị lớn nhất mỗi khung rồi tan dần.</summary>
        public static void NotifyPulse(float pulse)
        {
            if (pulse > _pendingPulse)
            {
                _pendingPulse = pulse;
            }
        }

        /// <summary>Lấy và xoá xung đang chờ.</summary>
        public static float TakePulse()
        {
            float p = _pendingPulse;
            _pendingPulse = 0f;
            return p;
        }

        public static bool PlayerFresh(float now) => now - PlayerStamp <= StaleSeconds;

        public static bool WeaponFresh(float now) => now - WeaponStamp <= StaleSeconds;

        /// <summary>Đưa về trạng thái ban đầu (test, đổi cảnh).</summary>
        public static void Reset()
        {
            PlayerStamp = -1e9f;
            Hp = 0f;
            MaxHp = 100f;
            Alive = true;
            Stun01 = 0f;
            OnFoot = true;
            ViewCamera = null;
            WeaponStamp = -1e9f;
            AdsT = 0f;
            Scoped = false;
            GunVisible = false;
            _pendingPulse = 0f;
        }
    }
}
