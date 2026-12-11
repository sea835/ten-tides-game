using System;
using UnityEngine;

namespace TenTides.RainGlass
{
    /// <summary>
    /// Mô phỏng giọt mưa đọng trên "mặt kính" màn hình (A17 / B-VIS-4), port thẳng từ bản web.
    /// Toạ độ tính bằng pixel của khung nửa độ phân giải (giống canvas web: W = rộng/2, H = cao/2, y hướng xuống).
    /// Mảng cố định 48 giọt, RNG có seed (mulberry32), không cấp phát sau khi tạo.
    /// </summary>
    public sealed class RainGlassSim
    {
        // TS: RainGlass.tsx dòng 9–10
        /// <summary>Số giọt tối đa cùng lúc.</summary>
        public const int MaxDrops = 48;

        /// <summary>Khoảng bước mô phỏng (giây), ~30 bước/giây.</summary>
        public const float StepSeconds = 0.033f;

        /// <summary>Dưới ngưỡng này coi như không mưa (không sinh, nghỉ khi hết giọt).</summary>
        public const float MinAmount = 0.02f;

        /// <summary>Một giọt (đơn vị pixel nửa độ phân giải).</summary>
        public struct Drop
        {
            public float X;
            public float Y;
            public float R;
            /// <summary>Đang trượt xuống (px/giây), 0 là còn bám.</summary>
            public float Vy;
            /// <summary>Bám thêm chừng này giây nữa thì trượt.</summary>
            public float Hold;
            /// <summary>Đuôi vệt nước phía trên giọt đang trượt (y bắt đầu).</summary>
            public float Tail;
            public float Life;
            /// <summary>Độ đậm khi vẽ (0,55 × fade), tính ở bước gần nhất.</summary>
            public float Alpha;
            public bool Alive;
        }

        private readonly Drop[] _drops = new Drop[MaxDrops];
        private float _spawn;
        private float _acc;
        private uint _rng;

        /// <summary>Rộng/cao (px nửa độ phân giải) ở bước gần nhất.</summary>
        public float Width { get; private set; } = 1f;
        public float Height { get; private set; } = 1f;

        /// <summary>Không còn giọt và không mưa: không cần vẽ gì.</summary>
        public bool Idle { get; private set; } = true;

        /// <summary>Số giọt đang sống.</summary>
        public int AliveCount { get; private set; }

        /// <summary>Số bước đã chạy (test).</summary>
        public int Steps { get; private set; }

        public RainGlassSim(uint seed = 0x2F6E2B1u)
        {
            Reset(seed);
        }

        /// <summary>Xoá hết giọt, đặt lại seed.</summary>
        public void Reset(uint seed)
        {
            Array.Clear(_drops, 0, _drops.Length);
            _spawn = 0f;
            _acc = 0f;
            _rng = seed;
            Idle = true;
            AliveCount = 0;
            Steps = 0;
        }

        /// <summary>Đọc một giọt (test, ảnh).</summary>
        public Drop Get(int slot) => _drops[slot];

        // TS: RainGlass.tsx dòng 51
        /// <summary>Lượng giọt mới: mưa × (1 − trong nhà) × (dưới nước ? 0 : 1) × (ống ngắm ? 0 : 1).</summary>
        public static float Amount(float rain, float indoor, bool underwater, bool scoped)
        {
            return rain * (1f - indoor) * (underwater ? 0f : 1f) * (scoped ? 0f : 1f);
        }

        // TS: RainGlass.tsx dòng 45–49
        /// <summary>
        /// Cộng thời gian khung; đủ 33 ms thì chạy một bước với dt = min(0,1; thời gian đã trôi). Trả true nếu đã bước.
        /// </summary>
        public bool Advance(float frameDt, float amount, float width, float height)
        {
            _acc += Math.Max(0f, frameDt);
            if (_acc < StepSeconds) return false;
            float dt = Math.Min(0.1f, _acc);
            _acc = 0f;
            Step(dt, amount, width, height);
            return true;
        }

        // TS: RainGlass.tsx dòng 52–104
        /// <summary>Một bước mô phỏng dt giây ở khung W×H (px nửa độ phân giải).</summary>
        public void Step(float dt, float amount, float width, float height)
        {
            Steps++;
            bool any = false;
            for (int i = 0; i < MaxDrops; i++) if (_drops[i].Alive) { any = true; break; }
            if (amount < MinAmount && !any)
            {
                Idle = true;
                AliveCount = 0;
                return;
            }
            Idle = false;
            float W = Math.Max(1f, width);
            float H = Math.Max(1f, height);
            Width = W;
            Height = H;
            float scale = H / 360f;

            _spawn += dt * amount * 14f;
            while (_spawn >= 1f)
            {
                _spawn -= 1f;
                int slot = -1;
                for (int i = 0; i < MaxDrops; i++) if (!_drops[i].Alive) { slot = i; break; }
                if (slot < 0) break;
                ref Drop n = ref _drops[slot];
                n.Alive = true;
                n.X = Next() * W;
                n.Y = Next() * H * 0.9f;
                float a = Next();
                n.R = (2.2f + a * Next() * 6f) * scale;
                n.Vy = 0f;
                n.Hold = 0.4f + Next() * 2.5f;
                n.Tail = n.Y;
                n.Life = 0f;
                n.Alpha = 0f;
            }

            int alive = 0;
            for (int i = 0; i < MaxDrops; i++)
            {
                ref Drop d = ref _drops[i];
                if (!d.Alive) continue;
                d.Life += dt;
                if (d.Vy == 0f)
                {
                    d.Hold -= dt;
                    // Giọt to thì nặng, trượt sớm hơn.
                    if (d.Hold <= 0f) d.Vy = (40f + d.R * 18f + Next() * 30f) * scale;
                }
                else
                {
                    d.Y += d.Vy * dt;
                    d.X += (float)Math.Sin(d.Y * 0.05f + d.R) * 0.3f;
                    // Đuôi vệt nước co dần lại phía sau giọt.
                    d.Tail += (d.Y - d.Tail) * Math.Min(1f, dt * 1.6f);
                    d.R *= 1f - dt * 0.18f;
                }
                // Giọt bám lâu thì khô dần; trượt khỏi màn hình hay quá nhỏ thì bỏ.
                float fade = Math.Min(1f, d.Life * 4f) * (d.Vy == 0f ? Math.Min(1f, (d.Hold + 0.6f) / 0.6f) : 1f);
                if (d.Y - d.R > H || d.R < 0.6f || fade <= 0f)
                {
                    d.Alive = false;
                    continue;
                }
                d.Alpha = 0.55f * fade;
                alive++;
            }
            AliveCount = alive;
        }

        /// <summary>
        /// Ghi các giọt sống (dồn về đầu mảng) cho shader: drop = (x, y, r, alpha) px; tail = (tailY, có đuôi 0/1, 0, 0).
        /// Hai mảng phải dài ≥ <see cref="MaxDrops"/>. Trả số giọt đã ghi.
        /// </summary>
        public int Fill(Vector4[] drop, Vector4[] tail)
        {
            int n = 0;
            for (int i = 0; i < MaxDrops; i++)
            {
                ref Drop d = ref _drops[i];
                if (!d.Alive) continue;
                // TS: RainGlass.tsx dòng 105 (chỉ vẽ đuôi khi đang trượt và dài hơn 2 px)
                bool hasTail = d.Vy > 0f && d.Y - d.Tail > 2f;
                drop[n] = new Vector4(d.X, d.Y, d.R, d.Alpha);
                tail[n] = new Vector4(d.Tail, hasTail ? 1f : 0f, 0f, 0f);
                n++;
            }
            for (int i = n; i < MaxDrops; i++)
            {
                drop[i] = Vector4.zero;
                tail[i] = Vector4.zero;
            }
            return n;
        }

        /// <summary>mulberry32: số ngẫu nhiên [0, 1) thay Math.random.</summary>
        private float Next()
        {
            unchecked
            {
                uint t = _rng += 0x6D2B79F5u;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                t ^= t >> 14;
                return (t >> 8) * (1f / 16777216f);
            }
        }
    }
}
