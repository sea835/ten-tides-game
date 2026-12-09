using System;
using TenTides.Core.Weapons;
using TenTides.Settings;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Mô phỏng thuần (không có GameObject) của nòng nóng ở súng trước mặt: bọc <see cref="BarrelHeat"/> của Core, trả mức khí nóng
    /// làm méo hình, mức nòng đỏ sau băng dài và các làn khói mỏng bay ra từ đầu nòng/cửa thoát vỏ. BarrelHeatFx vẽ kết quả.
    /// Khói sinh ra trong thế giới, mang theo một phần vận tốc người chơi rồi chậm dần (đi tới thì khói lùi về sau).
    /// </summary>
    // TS: apps/client/src/game/battle/BarrelFx.tsx dòng 158–335 (update của BarrelFx), barrelHeat.ts
    public sealed class BarrelHeatSim
    {
        /// <summary>Số làn khói tối đa (mức Cao).</summary>
        public const int MaxWisps = 28;

        public const float SmokeLife = 2.2f;

        /// <summary>Số làn khói tối đa theo mức đồ hoạ (Thấp 8, Trung bình 18, Cao 28).</summary>
        public static int SmokeCap(GraphicsQuality q) => q == GraphicsQuality.High ? 28 : q == GraphicsQuality.Medium ? 18 : 8;

        /// <summary>Hệ số tốc độ sinh khói theo mức đồ hoạ.</summary>
        public static float SmokeRateScale(GraphicsQuality q) => q == GraphicsQuality.High ? 1f : q == GraphicsQuality.Medium ? 0.75f : 0.45f;

        public struct Wisp
        {
            public Vector3 Pos;
            public Vector3 Vel;
            public float Age;
            public float Life;
            public float Seed;
            public float Size;

            public bool Alive => Age < Life;

            /// <summary>Tiến độ 0–1 của làn khói.</summary>
            public float T => Life > 0f ? Mathf.Clamp01(Age / Life) : 1f;

            /// <summary>Độ đậm 0–1: hiện nhanh, tan chậm.</summary>
            public float Density
            {
                get
                {
                    float t = T;
                    return Mathf.Min(1f, t * 8f) * (1f - t) * (1f - t);
                }
            }

            /// <summary>Kích thước hiện tại (nở dần).</summary>
            public float CurrentSize => Size * (1f + T * 3.2f);
        }

        public readonly BarrelHeat Heat = new BarrelHeat();
        public readonly Wisp[] Wisps = new Wisp[MaxWisps];

        /// <summary>Mức khí nóng đã mượt (0–1), đưa thẳng vào shader.</summary>
        public float ShimmerLevel { get; private set; }

        /// <summary>Mức nòng đỏ (0–1): chỉ có sau loạt rất dài (&gt; ~16 viên), đầy ở ~44 viên.</summary>
        public float GlowLevel { get; private set; }

        /// <summary>Số làn khói đang sống sau lần Step cuối.</summary>
        public int LiveCount { get; private set; }

        /// <summary>Tốc độ sinh khói (làn/giây) của lần Step cuối, đã nhân hệ số.</summary>
        public float LastSmokeRate { get; private set; }

        private readonly System.Random _rng;
        private float _emit;
        private int _next;

        public BarrelHeatSim(int seed = 12345)
        {
            _rng = new System.Random(seed);
            for (int i = 0; i < Wisps.Length; i++)
            {
                Wisps[i].Age = 1f;
                Wisps[i].Life = 0f;
            }
        }

        /// <summary>Ghi nhận <paramref name="n"/> phát bắn lúc <paramref name="nowSec"/>; <paramref name="heavy"/> là súng phát to (sniper/shotgun/DMR).</summary>
        public void Shot(double nowSec, int n, bool heavy)
        {
            Heat.Shot(nowSec, n, heavy);
        }

        /// <summary>
        /// Một bước mô phỏng. <paramref name="visible"/>: súng trước mặt đang hiện (ẩn thì mức khí nóng về 0 và ngừng sinh khói).
        /// <paramref name="shimmerOn"/>: cho phép khí nóng (tắt ở đồ hoạ Thấp). <paramref name="smokeScale"/> nhân tốc độ sinh khói
        /// (cường độ cài đặt × hệ số đồ hoạ); 0 là không sinh khói.
        /// </summary>
        public void Step(
            float dt,
            double nowSec,
            bool visible,
            bool muzzleValid,
            Vector3 muzzle,
            bool ejectValid,
            Vector3 eject,
            Vector3 ejectRight,
            Vector3 playerVel,
            int cap,
            float smokeScale,
            bool shimmerOn,
            float shimmerScale)
        {
            dt = Mathf.Clamp(dt, 0f, 0.1f);
            cap = Mathf.Clamp(cap, 1, MaxWisps);

            // ---------------------------------------------------------------- khí nóng + nòng đỏ
            float rawShimmer = (float)Heat.ShimmerLevel(nowSec);
            float want = visible && muzzleValid && shimmerOn ? rawShimmer * shimmerScale : 0f;
            ShimmerLevel += (want - ShimmerLevel) * Mathf.Min(1f, dt * 6f);
            if (ShimmerLevel < 0.002f) ShimmerLevel = 0f;

            float wantGlow = visible && muzzleValid ? rawShimmer * FeelMath.Smooth(16f, 44f, Heat.Streak) * Mathf.Min(1f, shimmerScale) : 0f;
            GlowLevel += (wantGlow - GlowLevel) * Mathf.Min(1f, dt * 4f);
            if (GlowLevel < 0.002f) GlowLevel = 0f;

            // ---------------------------------------------------------------- khói
            float rate = visible && muzzleValid ? (float)Heat.SmokeRateAt(nowSec) * smokeScale : 0f;
            LastSmokeRate = rate;
            _emit += rate * dt;
            while (_emit >= 1f)
            {
                _emit -= 1f;
                int slot = -1;
                for (int k = 0; k < cap; k++)
                {
                    int idx = (_next + k) % cap;
                    if (!Wisps[idx].Alive)
                    {
                        slot = idx;
                        _next = (idx + 1) % cap;
                        break;
                    }
                }

                if (slot < 0) break;

                // Bảy phần từ đầu nòng, ba phần từ cửa thoát vỏ.
                bool fromPort = ejectValid && _rng.NextDouble() < 0.3;
                ref Wisp w = ref Wisps[slot];
                w.Pos = fromPort ? eject : muzzle;
                w.Vel = new Vector3(
                    playerVel.x * 0.75f + ((float)_rng.NextDouble() - 0.5f) * 0.04f + (fromPort ? ejectRight.x * 0.03f : 0f),
                    playerVel.y * 0.5f + 0.05f + (float)_rng.NextDouble() * 0.05f,
                    playerVel.z * 0.75f + ((float)_rng.NextDouble() - 0.5f) * 0.04f + (fromPort ? ejectRight.z * 0.03f : 0f));
                w.Age = 0f;
                w.Life = SmokeLife * (0.7f + (float)_rng.NextDouble() * 0.5f);
                w.Seed = (float)_rng.NextDouble();
                w.Size = fromPort ? 0.035f : 0.045f;
            }

            if (rate <= 0f) _emit = 0f;

            float drag = Mathf.Exp(-dt * 1.8f);
            float now = (float)nowSec;
            int live = 0;
            for (int k = 0; k < Wisps.Length; k++)
            {
                ref Wisp w = ref Wisps[k];
                if (!w.Alive) continue;
                w.Age += dt;
                if (!w.Alive) continue;
                // Lực nổi kéo khói lên, sức cản làm chậm dần (mất quán tính người chơi), gió xoáy nhẹ cho uốn lượn.
                float swirl = Mathf.Sin(now * 2.3f + w.Seed * 40f) * 0.07f;
                w.Vel.x = w.Vel.x * drag + swirl * dt * 3f;
                w.Vel.z = w.Vel.z * drag + Mathf.Cos(now * 1.9f + w.Seed * 25f) * 0.07f * dt * 3f;
                w.Vel.y = w.Vel.y * drag + 0.11f * dt;
                w.Pos += w.Vel * dt;
                live++;
            }

            LiveCount = live;
        }

        /// <summary>Xoá hết khói và nòng nguội (đổi súng, chết).</summary>
        public void Clear()
        {
            for (int i = 0; i < Wisps.Length; i++)
            {
                Wisps[i].Age = 1f;
                Wisps[i].Life = 0f;
            }

            Heat.Streak = 0;
            Heat.LastShot = -1e9;
            Heat.ShimmerUntil = 0;
            Heat.SmokeUntil = 0;
            ShimmerLevel = 0f;
            GlowLevel = 0f;
            LiveCount = 0;
            _emit = 0f;
        }
    }
}
