using System;
using System.Collections.Generic;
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

        // --- Rung khi đạn sượt (B-GUN-7): WeaponController xếp hàng, CameraDirector lấy khi đến lúc ---
        private struct WhizEntry
        {
            public float Delay;
            public float Amount;
            public float Cap;
        }

        private static readonly List<WhizEntry> WhizQueue = new List<WhizEntry>(8);

        /// <summary>Số mục rung-đạn-sượt đang chờ (cho test).</summary>
        public static int PendingWhizCount => WhizQueue.Count;

        /// <summary>
        /// Xếp một cú rung do đạn sượt: sau <paramref name="delaySec"/> (trễ tiếng nứt) CameraDirector cộng <paramref name="amount"/> vào
        /// rung màn hình, không vượt <paramref name="cap"/>.
        /// </summary>
        public static void NotifyWhizShake(float amount, float cap, float delaySec = 0f)
        {
            if (amount <= 0f || cap <= 0f)
            {
                return;
            }

            if (WhizQueue.Count >= 16)
            {
                WhizQueue.RemoveAt(0);
            }

            WhizQueue.Add(new WhizEntry { Delay = Mathf.Max(0f, delaySec), Amount = amount, Cap = cap });
        }

        /// <summary>Trừ độ trễ của các mục đang chờ (giây thời gian thật).</summary>
        public static void AdvanceWhiz(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            for (int i = 0; i < WhizQueue.Count; i++)
            {
                WhizEntry e = WhizQueue[i];
                e.Delay -= dt;
                WhizQueue[i] = e;
            }
        }

        /// <summary>Lấy một mục đã hết độ trễ (false khi không còn mục nào đến hạn).</summary>
        public static bool TryPopDueWhiz(out float amount, out float cap)
        {
            for (int i = 0; i < WhizQueue.Count; i++)
            {
                if (WhizQueue[i].Delay <= 0f)
                {
                    amount = WhizQueue[i].Amount;
                    cap = WhizQueue[i].Cap;
                    WhizQueue.RemoveAt(i);
                    return true;
                }
            }

            amount = 0f;
            cap = 0f;
            return false;
        }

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
            WhizQueue.Clear();
        }
    }
}
