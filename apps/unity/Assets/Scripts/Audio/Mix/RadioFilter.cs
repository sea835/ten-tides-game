// Lọc bộ đàm (B-AUD-15) chạy trên luồng audio: gắn cạnh AudioSource bộ đàm, xử lý mọi tiếng của nguồn đó.
using System.Diagnostics;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    /// <summary>Lọc bộ đàm cho AudioSource cùng GameObject (lọc dải, méo nhẹ, nhiễu xè khi bấm nút).</summary>
    [DisallowMultipleComponent]
    public sealed class RadioFilter : MonoBehaviour
    {
        private RadioDsp _dsp;
        public readonly DspTiming Timing = new DspTiming();

        public RadioDsp Dsp => _dsp ?? (_dsp = new RadioDsp(AudioSettings.outputSampleRate));

        /// <summary>Mức nhiễu xè nền (0 = tắt).</summary>
        public float Hiss
        {
            get => Dsp.HissTarget;
            set => Dsp.HissTarget = Mathf.Clamp01(value);
        }

        private void Awake()
        {
            _ = Dsp;
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            RadioDsp dsp = _dsp;
            if (dsp == null) return;
            long t0 = Stopwatch.GetTimestamp();
            dsp.Process(data, channels);
            Timing.Add(Stopwatch.GetTimestamp() - t0, channels > 0 ? data.Length / channels : 0);
        }
    }
}
