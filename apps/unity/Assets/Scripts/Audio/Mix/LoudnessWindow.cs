// Cửa sổ độ to kiểu "HDR audio" (B-AUD-13a): tiếng to nhất trong 300 ms gần đây quyết định "đỉnh"; tiếng mới nhỏ hơn đỉnh quá
// nhiều thì bị giảm, quá nhỏ (và không quan trọng) thì bỏ hẳn, để trận đông vẫn nghe rõ súng mình, bị trúng, bước chân gần, đạn rít.
// Kèm luật nâng ưu tiên tiếng gần. Thuần C# để test EditMode; không cấp phát khi chạy.
using System;

namespace TenTides.Audio.Mix
{
    public sealed class LoudnessWindow
    {
        public const int Capacity = 48;

        /// <summary>Độ dài cửa sổ (giây).</summary>
        public double WindowSeconds = 0.30;
        /// <summary>Thấp hơn đỉnh từ mức này (dB) thì bắt đầu giảm.</summary>
        public float DuckStartDb = 24f;
        /// <summary>Thấp hơn đỉnh từ mức này (dB) thì bỏ (chỉ với tiếng Combat / Distant).</summary>
        public float CullBelowDb = 42f;
        /// <summary>Giảm nhiều nhất (dB) trong khoảng giữa DuckStartDb và CullBelowDb.</summary>
        public float MaxDuckDb = 6f;
        /// <summary>Tiếng nhỏ hơn mức tuyệt đối này không tính vào đỉnh (lặng thì không có đỉnh).</summary>
        public float FloorDb = -60f;

        private readonly double[] _at = new double[Capacity];
        private readonly float[] _db = new float[Capacity];
        private readonly int[] _src = new int[Capacity];
        private int _next;

        public int Culled { get; private set; }
        public int Ducked { get; private set; }

        /// <summary>Đỉnh (dB) trong cửa sổ quanh `now`; float.NegativeInfinity khi không có tiếng nào.</summary>
        public float TopDb(double now) => TopDb(now, 0);

        /// <summary>
        /// Như TopDb nhưng bỏ qua tiếng của cùng nguồn `source` (≠ 0): đuôi / phát kế tiếp của một khẩu không bị chính phát trước
        /// của nó đè xuống (AUD-FIX).
        /// </summary>
        public float TopDb(double now, int source)
        {
            float top = float.NegativeInfinity;
            for (int i = 0; i < Capacity; i++)
            {
                double t = _at[i];
                if (t <= 0 || t > now || now - t > WindowSeconds) continue;
                if (source != 0 && _src[i] == source) continue;
                if (_db[i] > top) top = _db[i];
            }
            return top;
        }

        /// <summary>Ghi một tiếng vào cửa sổ. `startsAt` là lúc tiếng thực sự tới tai (đã cộng trễ tốc độ âm thanh).</summary>
        public void Register(float gain, double startsAt) => Register(gain, startsAt, 0);

        /// <summary>Như Register, kèm khoá nguồn (0: không rõ nguồn).</summary>
        public void Register(float gain, double startsAt, int source)
        {
            float db = ToDb(gain);
            if (db < FloorDb) return;
            _at[_next] = startsAt;
            _db[_next] = db;
            _src[_next] = source;
            _next = (_next + 1) % Capacity;
        }

        /// <summary>
        /// Hệ số nhân cho tiếng mới (độ to `gain`, ưu tiên `prio`) lúc `startsAt`. cull = true: bỏ tiếng. Self/Vital không bao giờ
        /// bị giảm hay bỏ.
        /// </summary>
        public float Evaluate(VoicePriority prio, float gain, double startsAt, out bool cull) => Evaluate(prio, gain, startsAt, 0, out cull);

        /// <summary>
        /// Như Evaluate, bỏ qua đỉnh của cùng nguồn `source`. AUD-FIX: chỉ Distant (súng &gt; 150 m, đuôi vang, nền) mới bị bỏ;
        /// Combat (súng địch &lt; 150 m, va chạm, bước chân 12–25 m) chỉ bị giảm tối đa MaxDuckDb — trước đây tiếng địch sau
        /// 2–4 lớp tường trong 150 m bị bỏ hẳn mỗi khi súng mình nổ (thấp hơn đỉnh ≥ 42 dB).
        /// </summary>
        public float Evaluate(VoicePriority prio, float gain, double startsAt, int source, out bool cull)
        {
            cull = false;
            if (prio == VoicePriority.Self || prio == VoicePriority.Vital) return 1f;
            float top = TopDb(startsAt, source);
            if (float.IsNegativeInfinity(top)) return 1f;
            float below = top - ToDb(gain);
            if (below <= DuckStartDb) return 1f;
            if (below >= CullBelowDb && prio == VoicePriority.Combat)
            {
                Ducked++;
                return (float)Math.Pow(10.0, -MaxDuckDb / 20.0);
            }
            if (below >= CullBelowDb)
            {
                cull = true;
                Culled++;
                return 0f;
            }
            float t = (below - DuckStartDb) / Math.Max(1e-3f, CullBelowDb - DuckStartDb);
            Ducked++;
            return (float)Math.Pow(10.0, -MaxDuckDb * t / 20.0);
        }

        public void Clear()
        {
            Array.Clear(_at, 0, Capacity);
            Array.Clear(_db, 0, Capacity);
            Array.Clear(_src, 0, Capacity);
            _next = 0;
            Culled = 0;
            Ducked = 0;
        }

        public static float ToDb(float gain) => gain <= 1e-6f ? -120f : 20f * (float)Math.Log10(gain);
    }

    /// <summary>Luật ưu tiên của lớp trộn (thêm vào ưu tiên mặc định của VoiceLimiter, không đổi bản port voices.ts).</summary>
    public static class MixPriority
    {
        /// <summary>Tiếng có vị trí gần hơn chừng này mét (bước chân, va chạm, súng sát bên) được nâng lên Vital.</summary>
        public const float NearMeters = 12f;

        /// <summary>
        /// Thứ tự mong muốn: súng mình / bị trúng (Self) &gt; bước chân gần, đạn rít, nổ gần (Vital) &gt; súng tầm trung (Combat) &gt;
        /// súng xa, nền (Distant). Chỉ nâng Combat → Vital cho tiếng SFX/Weapons ở gần; nền môi trường giữ Distant.
        /// </summary>
        public static VoicePriority Resolve(Bus bus, VoicePriority prio, float? distance)
        {
            if (prio != VoicePriority.Combat || !distance.HasValue) return prio;
            if (bus != Bus.Sfx && bus != Bus.Weapons) return prio;
            return distance.Value < NearMeters ? VoicePriority.Vital : prio;
        }
    }
}
