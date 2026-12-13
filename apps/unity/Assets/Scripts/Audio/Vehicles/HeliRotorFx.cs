using System;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// AUD-OVERHAUL (C): bộ lọc âm thanh gắn trên nguồn vòng của trực thăng: nhân luồng vào (clip DC đã qua âm lượng / định vị)
    /// với mẫu của <see cref="HeliRotorSynth"/>. Gỡ (Detach) thì tắt bộ lọc, nguồn trả về kho vòng dùng lại được.
    /// AUD-HELI: khi chưa gắn / đã gỡ mà callback vẫn chạy thì xoá luồng (không để DC 1,0 lọt ra thành tiếng "bụp"); mẫu ngoài
    /// khoảng ±2 (NaN / Inf) thay bằng 0; ghi lại đỉnh đầu ra của bộ tổng hợp cho chẩn đoán. Không cấp phát.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HeliRotorFx : MonoBehaviour
    {
        private HeliRotorSynth _synth;
        private volatile bool _active;
        private int _blocks;

        public HeliRotorSynth Synth => _synth;
        public bool Active => _active;
        /// <summary>Số khối audio đã xử lý từ lúc Attach (chẩn đoán: &gt; 0 nghĩa là Unity thật sự gọi OnAudioFilterRead).</summary>
        public int Blocks => _blocks;
        /// <summary>Đỉnh |đầu ra| của bộ tổng hợp (0–0,891) và tần số cắt lọc đang dùng (Hz).</summary>
        public float PeakOut => _synth != null ? _synth.Peak : 0f;
        public float PeakMax => _synth != null ? _synth.PeakMax : 0f;
        public float CutoffNow => _synth != null ? _synth.CutoffNow : 0f;

        public void Attach(int sampleRate)
        {
            if (_synth == null || _synth.SampleRate != Mathf.Max(8000, sampleRate)) _synth = new HeliRotorSynth(sampleRate > 0 ? sampleRate : 48000);
            _blocks = 0;
            _active = true;
            enabled = true;
        }

        public void Detach()
        {
            _active = false;
            enabled = false;
        }

        /// <summary>Thông số mỗi khung (luồng chính). `cutoffScale` (0–1): hệ số che khuất / hướng nhân vào tần số cắt.</summary>
        public void Set(float spin, float load, float distance, bool cockpit, float doppler, bool snap = false, float cutoffScale = 1f)
        {
            if (_synth == null) return;
            _synth.Set(spin, load, distance, cockpit, doppler, cutoffScale);
            if (snap) _synth.Snap();
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            HeliRotorSynth s = _synth;
            if (!_active || s == null || channels <= 0)
            {
                Array.Clear(data, 0, data.Length);
                return;
            }

            _blocks++;
            int frames = data.Length / channels;
            for (int f = 0; f < frames; f++)
            {
                float v = s.Next();
                if (!(v > -2f && v < 2f)) v = 0f;
                int b = f * channels;
                for (int c = 0; c < channels; c++) data[b + c] *= v;
            }
        }
    }
}
