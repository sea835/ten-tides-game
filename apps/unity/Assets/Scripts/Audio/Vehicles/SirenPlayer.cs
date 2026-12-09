using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Còi báo động phòng không (mưa pháo sắp rơi): vòng "siren" lặp, lên 0,6 s, giữ, xuống 0,8 s cuối.
    /// TS: streaks.ts playSiren. Gọi Tick mỗi khung.
    /// </summary>
    public sealed class SirenPlayer
    {
        private sealed class Siren
        {
            public SampleLoop Loop;
            public Vector3 Position;
            public float Hearing;
            public float Duration;
            public float Age;
        }

        public const int MaxSirens = 3;

        private readonly AudioEngine _engine;
        private readonly List<Siren> _active = new List<Siren>(MaxSirens);

        public int ActiveCount => _active.Count;

        public SirenPlayer(AudioEngine engine)
        {
            _engine = engine;
        }

        /// <summary>Bắt đầu còi ở `position`, kéo dài `seconds` (kẹp 1–7,5 s). Trả false nếu không có mẫu / kho vòng đầy.</summary>
        public bool Start(Vector3 position, float seconds, float hearing)
        {
            if (_engine == null || _active.Count >= MaxSirens)
            {
                return false;
            }

            SampleLoop loop = _engine.CreateSirenLoop();
            if (loop == null)
            {
                return false;
            }

            var s = new Siren { Loop = loop, Position = position, Hearing = hearing, Duration = SirenEnvelope.Duration(seconds), Age = 0f };
            _active.Add(s);
            loop.Set(0f, 1f, position, hearing);
            return true;
        }

        public void Tick(float dt)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                Siren s = _active[i];
                s.Age += dt;
                if (s.Age >= s.Duration || s.Loop.IsDisposed || s.Loop.IsStopped)
                {
                    s.Loop.Stop();
                    _active.RemoveAt(i);
                    continue;
                }

                s.Loop.Set(SirenEnvelope.At(s.Age, s.Duration), 1f, s.Position, s.Hearing);
            }
        }

        public void StopAll()
        {
            for (int i = 0; i < _active.Count; i++)
            {
                _active[i].Loop.Stop();
            }

            _active.Clear();
        }
    }
}
