using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// AUD-P0-FIX (B): cắt sẵn đoạn im đầu mẫu súng thành <see cref="AudioClip"/> PCM mới (một lần mỗi clip, nhớ lại) để KHÔNG phải
    /// đặt <c>AudioSource.timeSamples</c> trước <c>Play()</c> nữa. Trước đây FixBeforePlay gán <c>src.timeSamples = lead</c> (≈ 1596
    /// mẫu = 33 ms) rồi mới Play: seek trên nguồn vừa bật lại (SetActive) không đảm bảo ra đúng mẫu đầu tiên có tiếng ở mọi
    /// trạng thái của Unity (voice mới bật, PlayDelayed, voice ảo), và là nghi phạm làm mất tiếng nổ đầu nòng. Bản đã cắt có
    /// mẫu đầu tiên là mẫu có tiếng (≥ <see cref="SampleLoudness.SilenceThreshold"/>), tên giữ nguyên tên clip gốc.
    /// Cấp phát chỉ khi gặp clip lần đầu (<see cref="Prewarm"/> lúc khởi tạo engine); mỗi phát chỉ tra từ điển.
    /// TS: apps/client/src/game/sound/samples.ts dòng 21–43 (trimSilence/trimmed)
    /// </summary>
    public sealed class GunClipTrim
    {
        /// <summary>Bộ nhớ dùng chung (mẫu là asset tĩnh).</summary>
        public static readonly GunClipTrim Shared = new GunClipTrim();

        private readonly Dictionary<AudioClip, AudioClip> _cache = new Dictionary<AudioClip, AudioClip>();

        public int Count => _cache.Count;

        /// <summary>Số clip đã thực sự được cắt thành bản mới (không tính clip không có đoạn im).</summary>
        public int TrimmedCount { get; private set; }

        public void Clear() => _cache.Clear();

        /// <summary>
        /// Bản đã cắt đoạn im đầu của `clip` (chính `clip` nếu không có đoạn im, không đọc được, hoặc chưa nạp xong). Không bao giờ null
        /// với clip khác null.
        /// </summary>
        public AudioClip Trimmed(AudioClip clip)
        {
            if (clip == null) return null;
            if (_cache.TryGetValue(clip, out AudioClip hit))
            {
                if (hit != null) return hit; // Unity null: bản cắt đã bị huỷ (đổi cảnh / UnloadUnusedAssets) → dựng lại
                _cache.Remove(clip);
            }
            if (clip.loadState != AudioDataLoadState.Loaded) return clip; // chưa nạp: không nhớ, lần sau thử lại

            int lead = SampleLoudness.Shared.LeadSamples(clip);
            int ch = clip.channels;
            if (lead <= 0 || ch <= 0 || lead >= clip.samples - 1)
            {
                _cache[clip] = clip;
                return clip;
            }

            var all = new float[clip.samples * ch];
            if (!clip.GetData(all, 0))
            {
                _cache[clip] = clip;
                return clip;
            }

            int frames = clip.samples - lead;
            var cut = new float[frames * ch];
            System.Array.Copy(all, lead * ch, cut, 0, cut.Length);
            AudioClip trimmed = AudioClip.Create(clip.name, frames, ch, clip.frequency, false);
            if (!trimmed.SetData(cut, 0))
            {
                if (Application.isPlaying) Object.Destroy(trimmed); else Object.DestroyImmediate(trimmed);
                _cache[clip] = clip;
                return clip;
            }
            _cache[clip] = trimmed;
            TrimmedCount++;
            return trimmed;
        }

        /// <summary>Dựng sẵn bản cắt của `clip` (gọi lúc khởi tạo để lần phát đầu tiên không tốn GetData / cấp phát).</summary>
        public void Prewarm(AudioClip clip)
        {
            if (clip == null) return;
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            Trimmed(clip);
        }

        /// <summary>
        /// Số khung tới mẫu đầu tiên có tiếng của `clip` (|x| ≥ SilenceThreshold ở bất kỳ kênh nào); −1 nếu không đọc được hoặc im hoàn
        /// toàn trong 0,5 s đầu. Cho test và bàn đo ("onset ≤ 1 ms").
        /// </summary>
        public static int OnsetFrames(AudioClip clip)
        {
            if (clip == null || clip.samples <= 1 || clip.channels <= 0) return -1;
            if (clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData()) return -1;
            int ch = clip.channels;
            int frames = Mathf.Min(clip.samples, Mathf.CeilToInt(clip.frequency * 0.5f));
            var data = new float[frames * ch];
            if (!clip.GetData(data, 0)) return -1;
            for (int f = 0; f < frames; f++)
            {
                for (int c = 0; c < ch; c++)
                {
                    if (Mathf.Abs(data[f * ch + c]) >= SampleLoudness.SilenceThreshold) return f;
                }
            }
            return -1;
        }
    }
}
