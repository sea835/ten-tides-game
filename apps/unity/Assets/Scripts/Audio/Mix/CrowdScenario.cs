// Kịch bản "trận đông" để nghe và đo lớp trộn (B-AUD-13, B-PERF-3): N bot đứng rải 15–350 m quanh người nghe, bắn từng loạt
// theo nhịp ngẫu nhiên (seed cố định), thỉnh thoảng có nổ, đạn rít ngang tai, đạn găm gần, bước chân đồng đội gần; người nghe tự
// bắn liên thanh. Dùng chung cho AudioLab (F8) và hàm đo headless (AudioMixBench).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    public sealed class CrowdScenario
    {
        private sealed class Bot
        {
            public Vector3 Offset;
            public string Weapon;
            public double NextBurst;
            public int ShotsLeft;
            public double NextShot;
            public float Interval;
        }

        private static readonly string[] Weapons = { "m416", "akm", "scar", "ump45", "m249", "sks", "kar98k", "p92", "s686" };

        private readonly List<Bot> _bots = new List<Bot>();
        private readonly System.Random _rng;
        private double _nextSelf;
        private int _selfLeft;
        private double _nextSelfBurst;
        private double _nextBoom;
        private double _nextStep;

        public int Gunshots { get; private set; }
        public int SelfShots { get; private set; }
        public int Explosions { get; private set; }
        public int Others { get; private set; }

        /// <summary>Người nghe tự bắn liên thanh (m416) xen kẽ.</summary>
        public bool SelfFire = true;

        public CrowdScenario(int bots, int seed, double now)
        {
            _rng = new System.Random(seed);
            for (int i = 0; i < bots; i++)
            {
                float ang = (float)(_rng.NextDouble() * Math.PI * 2);
                // Phân bố khoảng cách thiên về gần–trung (trận thật: phần lớn tiếng ở 30–200 m).
                float d = Mathf.Lerp(15f, 350f, (float)Math.Pow(_rng.NextDouble(), 1.6));
                _bots.Add(new Bot
                {
                    Offset = new Vector3(Mathf.Sin(ang) * d, (float)(_rng.NextDouble() * 4 - 1), Mathf.Cos(ang) * d),
                    Weapon = Weapons[_rng.Next(Weapons.Length)],
                    NextBurst = now + _rng.NextDouble() * 2.0,
                    Interval = 0.08f + (float)_rng.NextDouble() * 0.06f,
                });
            }
            _nextSelfBurst = now + 0.5;
            _nextBoom = now + 1.5;
            _nextStep = now + 0.3;
        }

        /// <summary>Phát các tiếng đến hạn quanh `listener` lúc `now`.</summary>
        public void Step(AudioEngine engine, Vector3 listener, double now)
        {
            for (int i = 0; i < _bots.Count; i++)
            {
                Bot b = _bots[i];
                if (b.ShotsLeft <= 0 && now >= b.NextBurst)
                {
                    b.ShotsLeft = 2 + _rng.Next(8);
                    b.NextShot = now;
                }
                if (b.ShotsLeft > 0 && now >= b.NextShot)
                {
                    engine.PlayGunshot(b.Weapon, listener + b.Offset, isLocal: false);
                    Gunshots++;
                    b.ShotsLeft--;
                    b.NextShot = now + b.Interval;
                    if (b.ShotsLeft == 0) b.NextBurst = now + 0.8 + _rng.NextDouble() * 3.0;
                }
            }

            if (SelfFire)
            {
                if (_selfLeft <= 0 && now >= _nextSelfBurst)
                {
                    _selfLeft = 6 + _rng.Next(10);
                    _nextSelf = now;
                }
                if (_selfLeft > 0 && now >= _nextSelf)
                {
                    engine.PlayGunshot("m416", null, isLocal: true);
                    SelfShots++;
                    _selfLeft--;
                    _nextSelf = now + 0.086;
                    if (_selfLeft == 0) _nextSelfBurst = now + 0.6 + _rng.NextDouble() * 1.5;
                }
            }

            if (now >= _nextBoom)
            {
                // Phần lớn nổ ở xa; khoảng 1/5 nổ gần (10–25 m) để thử ducking.
                bool near = _rng.NextDouble() < 0.2;
                float d = near ? 10f + (float)_rng.NextDouble() * 15f : 40f + (float)_rng.NextDouble() * 200f;
                float a = (float)(_rng.NextDouble() * Math.PI * 2);
                engine.PlayExplosion(listener + new Vector3(Mathf.Sin(a) * d, 0f, Mathf.Cos(a) * d), "frag");
                Explosions++;
                _nextBoom = now + 1.2 + _rng.NextDouble() * 2.5;
            }

            if (now >= _nextStep)
            {
                float a = (float)(_rng.NextDouble() * Math.PI * 2);
                Vector3 near = listener + new Vector3(Mathf.Sin(a) * 4f, -1.5f, Mathf.Cos(a) * 4f);
                switch (_rng.Next(3))
                {
                    case 0: engine.PlaySample("step_concrete", near, 0.8f, Bus.Sfx, null, null, null, 70f); break;
                    case 1: engine.PlayBulletWhiz(listener + new Vector3(Mathf.Sin(a) * 2f, 0f, Mathf.Cos(a) * 2f), 2f, 0f, true); break;
                    default: engine.PlayImpact(listener + new Vector3(Mathf.Sin(a) * 6f, -1f, Mathf.Cos(a) * 6f), "impact_concrete"); break;
                }
                Others++;
                _nextStep = now + 0.25 + _rng.NextDouble() * 0.35;
            }
        }
    }
}
