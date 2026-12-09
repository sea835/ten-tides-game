using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>Mẫu đã giải mã (mono) để <see cref="GunLayerFx"/> trộn thêm trên luồng âm thanh. Không đổi sau khi tạo.</summary>
    public sealed class GunPcm
    {
        public readonly float[] Data;
        public readonly int Frequency;

        public GunPcm(float[] data, int frequency)
        {
            Data = data;
            Frequency = frequency;
        }

        public float Seconds => Frequency > 0 && Data != null ? (float)Data.Length / Frequency : 0f;
    }

    /// <summary>
    /// Giải mã mẫu ngắn (cơ khí, thump, tiếng rít) một lần rồi giữ lại. Chỉ nhận mẫu ngắn (≤ 2 s) để khỏi tốn bộ nhớ; clip chưa
    /// nạp xong hoặc không đọc được (Streaming, CompressedInMemory) thì trả null và bên gọi bỏ lớp đó.
    /// </summary>
    public sealed class GunPcmCache
    {
        public const float MaxSeconds = 2f;

        private readonly Dictionary<AudioClip, GunPcm> _cache = new Dictionary<AudioClip, GunPcm>();

        public int Count => _cache.Count;

        public GunPcm Get(AudioClip clip)
        {
            if (clip == null) return null;
            if (_cache.TryGetValue(clip, out GunPcm hit)) return hit;
            GunPcm pcm = Decode(clip);
            // Đang nạp dở thì lần sau thử lại; còn lại (đọc được hay không) nhớ luôn.
            if (pcm != null || clip.loadState != AudioDataLoadState.Loading) _cache[clip] = pcm;
            return pcm;
        }

        public void Clear() => _cache.Clear();

        private static GunPcm Decode(AudioClip clip)
        {
            if (clip.length > MaxSeconds || clip.samples <= 1 || clip.channels <= 0) return null;
            if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData()) return null;
            if (clip.loadState != AudioDataLoadState.Loaded) return null;
            int ch = clip.channels;
            var raw = new float[clip.samples * ch];
            if (!clip.GetData(raw, 0)) return null;
            if (ch == 1) return new GunPcm(raw, clip.frequency);
            var mono = new float[clip.samples];
            float inv = 1f / ch;
            for (int i = 0; i < mono.Length; i++)
            {
                float s = 0f;
                for (int c = 0; c < ch; c++) s += raw[i * ch + c];
                mono[i] = s * inv;
            }
            return new GunPcm(mono, clip.frequency);
        }
    }
}
