using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Đo một lần mỗi mẫu (AUD-FIX): số mẫu im ở đầu (như trimSilence của web, ngưỡng 1e-4) và độ to phần đầu tiếng (RMS 150 ms
    /// sau chỗ hết im, dB). Dùng để (1) bỏ đoạn im đầu khi phát (tiếng súng không trễ lệch nhau giữa các biến thể) và (2) chuẩn
    /// độ to các biến thể của cùng một khẩu về mức trung bình của bộ mẫu (trước đây m416 xen kẽ hai mẫu lệch 7,7 dB).
    /// Clip không đọc được (Streaming, chưa nạp) thì Lead = 0, AttackDb = NaN và bên gọi không chỉnh gì.
    /// TS: apps/client/src/game/sound/samples.ts dòng 21–43 (trimSilence/trimmed)
    /// </summary>
    public sealed class SampleLoudness
    {
        /// <summary>Ngưỡng "im" ở đầu mẫu (TS: trimSilence threshold = 1e-4).</summary>
        public const float SilenceThreshold = 1e-4f;
        /// <summary>Độ dài cửa sổ đo độ to phần đầu (giây).</summary>
        public const float AttackSeconds = 0.15f;
        /// <summary>Chỉ dò đoạn im trong chừng này giây đầu (mẫu có hơn thế là lỗi, không cắt).</summary>
        public const float MaxLeadSeconds = 0.5f;

        private struct Info
        {
            public int Lead;
            public float AttackDb;
        }

        /// <summary>Bộ nhớ dùng chung cho cả AudioEngine (mẫu là asset tĩnh).</summary>
        public static readonly SampleLoudness Shared = new SampleLoudness();

        private readonly Dictionary<AudioClip, Info> _cache = new Dictionary<AudioClip, Info>();
        private float[] _buf = new float[0];

        public int Count => _cache.Count;

        /// <summary>Số khung im ở đầu mẫu (0 nếu không đọc được).</summary>
        public int LeadSamples(AudioClip clip) => clip != null ? Get(clip).Lead : 0;

        /// <summary>RMS 150 ms đầu (sau đoạn im), dB; NaN nếu không đọc được.</summary>
        public float AttackDb(AudioClip clip) => clip != null ? Get(clip).AttackDb : float.NaN;

        public void Clear() => _cache.Clear();

        private Info Get(AudioClip clip)
        {
            if (_cache.TryGetValue(clip, out Info hit)) return hit;
            Info info = Measure(clip, out bool final);
            if (final) _cache[clip] = info;
            return info;
        }

        private Info Measure(AudioClip clip, out bool final)
        {
            var info = new Info { Lead = 0, AttackDb = float.NaN };
            final = true;
            if (clip.samples <= 1 || clip.channels <= 0 || clip.frequency <= 0) return info;
            if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData())
            {
                return info;
            }
            if (clip.loadState != AudioDataLoadState.Loaded)
            {
                final = clip.loadState != AudioDataLoadState.Loading;
                return info;
            }

            int ch = clip.channels;
            int frames = Mathf.Min(clip.samples, Mathf.CeilToInt(clip.frequency * (MaxLeadSeconds + AttackSeconds)));
            int len = frames * ch;
            if (_buf.Length < len) _buf = new float[len];
            float[] data = len == _buf.Length ? _buf : new float[len];
            if (!clip.GetData(data, 0)) return info;

            int maxLead = Mathf.Min(frames, Mathf.CeilToInt(clip.frequency * MaxLeadSeconds));
            int lead = 0;
            while (lead < maxLead)
            {
                bool loud = false;
                for (int c = 0; c < ch; c++)
                {
                    if (Mathf.Abs(data[lead * ch + c]) >= SilenceThreshold)
                    {
                        loud = true;
                        break;
                    }
                }
                if (loud) break;
                lead++;
            }
            if (lead >= maxLead) lead = 0; // im quá lâu: không cắt (mẫu lạ)

            int win = Mathf.Min(frames - lead, Mathf.CeilToInt(clip.frequency * AttackSeconds));
            double sum = 0;
            for (int f = lead; f < lead + win; f++)
            {
                float m = 0f;
                for (int c = 0; c < ch; c++) m += data[f * ch + c];
                m /= ch;
                sum += m * m;
            }
            info.Lead = lead;
            info.AttackDb = win > 0 ? 10f * Mathf.Log10((float)(sum / win) + 1e-12f) : float.NaN;
            return info;
        }
    }
}
