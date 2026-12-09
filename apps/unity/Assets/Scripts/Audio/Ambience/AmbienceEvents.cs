using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio.Ambience
{
    public enum AmbienceEventKind
    {
        Bird = 0,
        Gull = 1,
        Drip = 2,
        /// <summary>Phát súng trường xa (gun_distant).</summary>
        DistantRifle = 3,
        /// <summary>Một viên trong loạt súng máy xa (gun_distant, nhanh).</summary>
        DistantMachineGun = 4,
        /// <summary>Pháo nổ xa (explosion_far).</summary>
        DistantArtillery = 5
    }

    /// <summary>Một tiếng lẻ cần phát: vị trí tương đối với người nghe (m), âm lượng mong muốn tại tai, trễ, tốc độ phát.</summary>
    public struct AmbienceEvent
    {
        public AmbienceEventKind Kind;
        public Vector3 Offset;
        /// <summary>Âm lượng ở tai (đã tính khoảng cách); bên phát bù suy giảm khoảng cách của engine.</summary>
        public float Volume;
        public float Delay;
        public float Rate;
    }

    /// <summary>
    /// Bộ hẹn tiếng lẻ của nền âm (chim, hải âu, giọt nước, chiến trường xa định vị 3D). Quá trình Poisson theo tốc độ trong
    /// AmbienceLevels; RNG có seed để test lặp lại được. Chiến trường xa đến từ một "hướng mặt trận" cố định mỗi trận (±70°
    /// ở 70% số loạt), cách 700–1600 m, luôn ngoài tầm nghe súng thật (≤ 600 m) để không lẫn với địch thật.
    /// </summary>
    public sealed class AmbienceScheduler
    {
        public const float BattleMinDistance = 700f;
        public const float BattleMaxDistance = 1600f;

        private readonly System.Random _rng;

        /// <summary>Hướng mặt trận (radian, quanh trục đứng).</summary>
        public float FrontYaw { get; set; }

        public AmbienceScheduler(int seed)
        {
            _rng = new System.Random(seed);
            FrontYaw = Range(0f, Mathf.PI * 2f);
        }

        private float Range(float a, float b) => a + (float)_rng.NextDouble() * (b - a);

        private bool Chance(float rate, float dt)
        {
            if (rate <= 0f || dt <= 0f) return false;
            float p = 1f - Mathf.Exp(-rate * dt);
            return _rng.NextDouble() < p;
        }

        /// <summary>Bước `dt` giây: thêm các tiếng cần phát vào `output` (không xoá nội dung cũ).</summary>
        public void Step(float dt, in AmbienceLevels lv, AmbienceProfile profile, List<AmbienceEvent> output)
        {
            dt = Mathf.Clamp(dt, 0f, 0.25f);
            if (Chance(lv.BirdRate, dt))
            {
                output.Add(new AmbienceEvent
                {
                    Kind = AmbienceEventKind.Bird,
                    Offset = Around(8f, 40f, 3f, 10f),
                    Volume = Range(0.05f, 0.12f),
                    Rate = Range(0.92f, 1.1f),
                });
            }

            if (Chance(lv.GullRate, dt))
            {
                output.Add(new AmbienceEvent
                {
                    Kind = AmbienceEventKind.Gull,
                    Offset = Around(20f, 60f, 12f, 30f),
                    Volume = Range(0.05f, 0.1f),
                    Rate = Range(0.9f, 1.08f),
                });
            }

            if (Chance(lv.DripRate, dt))
            {
                output.Add(new AmbienceEvent
                {
                    Kind = AmbienceEventKind.Drip,
                    Offset = Around(1f, 4f, 0.5f, 2.5f),
                    Volume = Range(0.12f, 0.25f),
                    Rate = Range(0.9f, 1.15f),
                });
            }

            if (Chance(lv.BattleRate, dt))
            {
                AddBattle(profile, output);
            }
        }

        private Vector3 Around(float minR, float maxR, float minY, float maxY)
        {
            float a = Range(0f, Mathf.PI * 2f);
            float r = Range(minR, maxR);
            return new Vector3(Mathf.Cos(a) * r, Range(minY, maxY), Mathf.Sin(a) * r);
        }

        /// <summary>Một loạt chiến trường xa: chọn loại, hướng (lệch quanh mặt trận), khoảng cách, rồi số phát và nhịp.</summary>
        private void AddBattle(AmbienceProfile p, List<AmbienceEvent> output)
        {
            float art = p != null ? Mathf.Clamp01(p.Artillery) : 0.3f;
            float mg = p != null ? Mathf.Clamp01(p.MachineGun) : 0.35f;
            double roll = _rng.NextDouble();
            AmbienceEventKind kind = roll < art ? AmbienceEventKind.DistantArtillery
                : roll < art + mg ? AmbienceEventKind.DistantMachineGun
                : AmbienceEventKind.DistantRifle;

            float yaw = _rng.NextDouble() < 0.7 ? FrontYaw + Range(-1.22f, 1.22f) : Range(0f, Mathf.PI * 2f);
            float dist = Range(BattleMinDistance, BattleMaxDistance);
            // Lệch nhẹ giữa các phát trong loạt (cùng một chỗ đánh nhau).
            var at = new Vector3(Mathf.Cos(yaw) * dist, Range(20f, 45f), Mathf.Sin(yaw) * dist);
            float near = 1f - (dist - BattleMinDistance) / (BattleMaxDistance - BattleMinDistance);

            int shots;
            float delay = 0f;
            switch (kind)
            {
                case AmbienceEventKind.DistantArtillery:
                    shots = 1 + _rng.Next(3);
                    for (int i = 0; i < shots; i++)
                    {
                        output.Add(Shot(kind, at + Jitter(25f), (0.1f + 0.08f * near) * Range(0.75f, 1f), delay, Range(0.8f, 0.95f)));
                        delay += Range(0.8f, 2.6f);
                    }
                    break;
                case AmbienceEventKind.DistantMachineGun:
                    int bursts = 1 + _rng.Next(2);
                    for (int b = 0; b < bursts; b++)
                    {
                        shots = 4 + _rng.Next(7);
                        float gap = Range(0.075f, 0.12f);
                        float vol = (0.05f + 0.05f * near) * Range(0.8f, 1f);
                        for (int i = 0; i < shots; i++)
                        {
                            output.Add(Shot(kind, at, vol * Range(0.85f, 1f), delay, Range(0.94f, 1.04f)));
                            delay += gap * Range(0.9f, 1.1f);
                        }

                        delay += Range(0.4f, 1.4f);
                    }
                    break;
                default:
                    shots = 1 + _rng.Next(3);
                    for (int i = 0; i < shots; i++)
                    {
                        output.Add(Shot(kind, at + Jitter(15f), (0.05f + 0.05f * near) * Range(0.75f, 1f), delay, Range(0.92f, 1.05f)));
                        delay += Range(0.25f, 1.3f);
                    }
                    break;
            }
        }

        private Vector3 Jitter(float r) => new Vector3(Range(-r, r), 0f, Range(-r, r));

        private static AmbienceEvent Shot(AmbienceEventKind kind, Vector3 offset, float volume, float delay, float rate)
        {
            return new AmbienceEvent { Kind = kind, Offset = offset, Volume = volume, Delay = delay, Rate = rate };
        }
    }
}
