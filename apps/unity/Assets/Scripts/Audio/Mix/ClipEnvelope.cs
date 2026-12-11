using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    /// <summary>
    /// AUD-OVERHAUL (A): đường bao độ to của mẫu (RMS mỗi khối 25 ms, mono, tuyến tính), đo một lần mỗi clip. Dùng để biết một
    /// voice còn nghe được không: gain hiệu dụng = âm lượng nguồn × HostGain × RMS mẫu tại đầu đọc. Clip không đọc được
    /// (Streaming, chưa nạp) thì không có đường bao và bên gọi coi như luôn nghe được (không thu hồi).
    /// </summary>
    public sealed class ClipEnvelope
    {
        public const float BlockSeconds = 0.025f;

        public static readonly ClipEnvelope Shared = new ClipEnvelope();

        private readonly Dictionary<AudioClip, float[]> _cache = new Dictionary<AudioClip, float[]>();
        private float[] _buf = new float[0];

        public int Count => _cache.Count;

        public void Clear() => _cache.Clear();

        /// <summary>Đường bao (null nếu không đọc được).</summary>
        public float[] Of(AudioClip clip)
        {
            if (clip == null) return null;
            if (_cache.TryGetValue(clip, out float[] hit)) return hit;
            float[] env = Measure(clip, out bool final);
            if (final) _cache[clip] = env;
            return env;
        }

        /// <summary>RMS của mẫu tại giây `t` (đã tính tốc độ phát); sau hết mẫu: 0; không đọc được: 1.</summary>
        public float At(AudioClip clip, float t)
        {
            float[] env = Of(clip);
            if (env == null) return 1f;
            if (t < 0f) t = 0f;
            int i = (int)(t / BlockSeconds);
            if (i >= env.Length) return 0f;
            // Lấy max khối hiện tại và khối kế (đỡ thu hồi nhầm giữa hai đợt dội).
            float a = env[i];
            float b = i + 1 < env.Length ? env[i + 1] : 0f;
            return a > b ? a : b;
        }

        /// <summary>RMS lớn nhất của mẫu (cho kiểm lúc nhận tiếng mới).</summary>
        public float Peak(AudioClip clip)
        {
            float[] env = Of(clip);
            if (env == null) return 1f;
            float m = 0f;
            for (int i = 0; i < env.Length; i++) if (env[i] > m) m = env[i];
            return m;
        }

        private float[] Measure(AudioClip clip, out bool final)
        {
            final = true;
            if (clip.samples <= 1 || clip.channels <= 0 || clip.frequency <= 0) return null;
            if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData()) return null;
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                final = clip.loadState != AudioDataLoadState.Loading;
                return null;
            }
            int ch = clip.channels;
            int len = clip.samples * ch;
            if (_buf.Length < len) _buf = new float[len];
            float[] data = len == _buf.Length ? _buf : new float[len];
            if (!clip.GetData(data, 0)) return null;
            int block = Mathf.Max(1, Mathf.RoundToInt(clip.frequency * BlockSeconds));
            int n = (clip.samples + block - 1) / block;
            var env = new float[n];
            for (int b = 0; b < n; b++)
            {
                int f0 = b * block;
                int f1 = Mathf.Min(clip.samples, f0 + block);
                double sum = 0;
                for (int f = f0; f < f1; f++)
                {
                    float m = 0f;
                    for (int c = 0; c < ch; c++) m += data[f * ch + c];
                    m /= ch;
                    sum += m * m;
                }
                env[b] = f1 > f0 ? Mathf.Sqrt((float)(sum / (f1 - f0))) : 0f;
            }
            return env;
        }
    }
}
