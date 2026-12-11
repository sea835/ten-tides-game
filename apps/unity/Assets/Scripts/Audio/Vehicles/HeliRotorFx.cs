using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// AUD-OVERHAUL (C): bộ lọc âm thanh gắn trên nguồn vòng của trực thăng: nhân luồng vào (clip DC đã qua âm lượng / định vị)
    /// với mẫu của <see cref="HeliRotorSynth"/>. Gỡ (Detach) thì cho luồng đi thẳng, nguồn trả về kho vòng dùng lại được.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeliRotorFx : MonoBehaviour
    {
        private HeliRotorSynth _synth;
        private volatile bool _active;

        public HeliRotorSynth Synth => _synth;
        public bool Active => _active;

        public void Attach(int sampleRate)
        {
            if (_synth == null || _synth.SampleRate != Mathf.Max(8000, sampleRate)) _synth = new HeliRotorSynth(sampleRate > 0 ? sampleRate : 48000);
            _active = true;
            enabled = true;
        }

        public void Detach()
        {
            _active = false;
            enabled = false;
        }

        /// <summary>Thông số mỗi khung (luồng chính).</summary>
        public void Set(float spin, float load, float distance, bool cockpit, float doppler, bool snap = false)
        {
            if (_synth == null) return;
            _synth.Set(spin, load, distance, cockpit, doppler);
            if (snap) _synth.Snap();
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            HeliRotorSynth s = _synth;
            if (!_active || s == null || channels <= 0) return;
            int frames = data.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                float v = s.Next();
                int b = f * channels;
                for (int c = 0; c < channels; c++) data[b + c] *= v;
            }
        }
    }
}
