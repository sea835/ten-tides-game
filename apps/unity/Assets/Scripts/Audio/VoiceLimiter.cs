using System;
using System.Collections.Generic;

namespace TenTides.Audio
{
    /// <summary>Active voice slot tracked by VoiceLimiter (port of VoiceSlot in voices.ts).</summary>
    public interface IVoiceSlot
    {
        VoicePriority Prio { get; }
        double Level { get; }
        double End { get; }
        double Score(double now);
        void Kill();
    }

    /// <summary>Result of VoiceLimiter.Admit.</summary>
    public readonly struct Admission
    {
        public readonly bool Ok;
        public readonly IVoiceSlot Victim;

        private Admission(bool ok, IVoiceSlot victim)
        {
            Ok = ok;
            Victim = victim;
        }

        public static Admission Reject => new Admission(false, null);
        public static Admission Free => new Admission(true, null);
        public static Admission Steal(IVoiceSlot victim) => new Admission(true, victim);
    }

    /// <summary>
    /// Global voice limiter matching apps/client/src/game/sound/voices.ts.
    /// Limits concurrent one-shot voices to MAX_VOICES (32), stealing lowest-priority / lowest-score slots.
    /// </summary>
    public sealed class VoiceLimiter
    {
        public const int MAX_VOICES = 32;
        public const float DISTANT_GUNFIRE = 150f;
        public const double INAUDIBLE = 0.004;

        private readonly List<IVoiceSlot> _slots = new List<IVoiceSlot>();

        public int Cap { get; }
        public int Stolen { get; private set; }
        public int Dropped { get; private set; }
        public int Count => _slots.Count;

        public VoiceLimiter(int cap = MAX_VOICES)
        {
            Cap = cap;
        }

        private void Prune(double now)
        {
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                if (_slots[i].End + 0.1 < now)
                {
                    _slots.RemoveAt(i);
                }
            }
        }

        public Admission Admit(VoicePriority prio, double level, double now)
        {
            if (!(level >= INAUDIBLE))
            {
                Dropped++;
                return Admission.Reject;
            }

            Prune(now);
            if (_slots.Count < Cap)
            {
                return Admission.Free;
            }

            IVoiceSlot victim = null;
            double victimScore = double.PositiveInfinity;
            for (int i = 0; i < _slots.Count; i++)
            {
                IVoiceSlot s = _slots[i];
                double sc = s.Score(now);
                if (victim == null || (int)s.Prio > (int)victim.Prio || ((int)s.Prio == (int)victim.Prio && sc < victimScore))
                {
                    victim = s;
                    victimScore = sc;
                }
            }

            if (victim == null || (int)victim.Prio < (int)prio || ((int)victim.Prio == (int)prio && victimScore > level * 1.5))
            {
                Dropped++;
                return Admission.Reject;
            }

            return Admission.Steal(victim);
        }

        public void Add(IVoiceSlot slot, IVoiceSlot victim)
        {
            if (victim != null && _slots.Contains(victim))
            {
                Stolen++;
                victim.Kill();
                Remove(victim);
            }

            _slots.Add(slot);
        }

        /// <summary>
        /// AUD-FIX: tính `victim` là bị cướp và bỏ khỏi danh sách nhưng KHÔNG Kill: AudioEngine cho nó mờ dần 30 ms trên một
        /// AudioSource dự phòng thay vì Stop() đột ngột (tiếng "tách" khi cướp). Trả false nếu victim không còn trong danh sách.
        /// </summary>
        public bool MarkStolen(IVoiceSlot victim)
        {
            int idx = victim != null ? _slots.IndexOf(victim) : -1;
            if (idx < 0) return false;
            _slots.RemoveAt(idx);
            Stolen++;
            return true;
        }

        public void Remove(IVoiceSlot slot)
        {
            int idx = _slots.IndexOf(slot);
            if (idx >= 0)
            {
                _slots.RemoveAt(idx);
            }
        }

        public void Clear()
        {
            _slots.Clear();
        }

        public static VoicePriority DefaultPriority(Bus bus, float? distance)
        {
            return DefaultPriority(AudioDefaults.ToBusString(bus), distance.HasValue ? (double?)distance.Value : null);
        }

        public static VoicePriority DefaultPriority(string bus, double? distance)
        {
            if (string.Equals(bus, "ambience", StringComparison.Ordinal))
            {
                return VoicePriority.Distant;
            }

            if (!distance.HasValue)
            {
                return VoicePriority.Vital;
            }

            return distance.Value > DISTANT_GUNFIRE ? VoicePriority.Distant : VoicePriority.Combat;
        }
    }
}
