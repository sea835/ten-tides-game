using System;
using UnityEngine;

namespace TenTides.Voice
{
    /// <summary>
    /// Thu micro bằng Microphone của Unity thành các khối 10 ms (mono) để dò tiếng nói và đẩy lên WebRTC.
    /// Chỉ mở micro khi được gọi <see cref="Start"/> (lần đầu bấm nói hoặc mở micro luôn), như bản web chỉ xin quyền lúc đó.
    /// </summary>
    // TS: apps/client/src/game/voice/voiceChat.ts dòng 191–226 (ensureMic)
    public sealed class UnityMicCapture
    {
        /// <summary>Mẫu mỗi khối đẩy đi: 10 ms ở 48 kHz.</summary>
        public const int ChunkSamples = 480;
        public const int TargetRate = 48000;
        /// <summary>Chờ tối đa chừng này giây để micro bắt đầu chạy (hệ điều hành đang hỏi quyền) rồi mới báo lỗi.</summary>
        public const double StartTimeoutSeconds = 6.0;

        private AudioClip _clip;
        private string _device;
        private int _lastPos;
        private double _startedAt;
        private readonly float[] _chunk = new float[ChunkSamples];

        public bool Started => _clip != null;
        /// <summary>Micro đã thật sự thu được mẫu (qua bước hỏi quyền).</summary>
        public bool Running { get; private set; }
        public bool Failed { get; private set; }
        public int SampleRate { get; private set; } = TargetRate;
        public string Device => _device;
        /// <summary>RMS khối gần nhất (để vẽ thanh mức micro).</summary>
        public float LastLevel { get; private set; }

        public static string[] Devices()
        {
            try { return Microphone.devices ?? Array.Empty<string>(); }
            catch (Exception) { return Array.Empty<string>(); }
        }

        /// <summary>Mở micro. <paramref name="device"/> rỗng = mặc định. Trả false nếu không có micro.</summary>
        public bool Start(string device, double nowSeconds)
        {
            Stop();
            Failed = false;
            string[] devs = Devices();
            if (devs.Length == 0)
            {
                Failed = true;
                return false;
            }
            string use = string.IsNullOrEmpty(device) || Array.IndexOf(devs, device) < 0 ? null : device;
            int min, max;
            Microphone.GetDeviceCaps(use, out min, out max);
            int rate = TargetRate;
            if (max > 0) rate = Mathf.Clamp(TargetRate, Mathf.Max(min, 8000), max);
            SampleRate = rate;
            _clip = Microphone.Start(use, true, 1, rate);
            if (_clip == null)
            {
                Failed = true;
                return false;
            }
            _device = use;
            _lastPos = 0;
            _startedAt = nowSeconds;
            Running = false;
            return true;
        }

        public void Stop()
        {
            if (_clip != null)
            {
                try { Microphone.End(_device); }
                catch (Exception) { /* thiết bị đã rút */ }
                UnityEngine.Object.Destroy(_clip);
            }
            _clip = null;
            Running = false;
            LastLevel = 0f;
        }

        /// <summary>
        /// Đọc các khối mẫu mới. Gọi <paramref name="sink"/>(mẫu, số mẫu, tần số, RMS) cho mỗi khối 10 ms.
        /// Mảng mẫu dùng lại giữa các lần gọi, không giữ tham chiếu.
        /// </summary>
        public void Poll(double nowSeconds, Action<float[], int, int, float> sink)
        {
            if (_clip == null) return;
            int pos = Microphone.GetPosition(_device);
            if (pos <= 0 && !Running)
            {
                if (nowSeconds - _startedAt > StartTimeoutSeconds) Failed = true;
                return;
            }
            Running = true;
            int total = _clip.samples;
            if (pos < 0 || pos >= total) return;
            int avail = pos - _lastPos;
            if (avail < 0) avail += total;
            // Tụt quá xa (khung hình khựng > ~1 s): bỏ mẫu cũ, bám lại đầu ghi.
            if (avail > total - 2 * ChunkSamples)
            {
                _lastPos = pos;
                return;
            }
            while (avail >= ChunkSamples)
            {
                _clip.GetData(_chunk, _lastPos);
                _lastPos = (_lastPos + ChunkSamples) % total;
                avail -= ChunkSamples;
                float rms = Rms(_chunk, ChunkSamples);
                LastLevel = rms;
                sink?.Invoke(_chunk, ChunkSamples, SampleRate, rms);
            }
        }

        public static float Rms(float[] data, int count)
        {
            if (count <= 0) return 0f;
            double sum = 0;
            for (int i = 0; i < count; i++) sum += data[i] * data[i];
            return (float)Math.Sqrt(sum / count);
        }
    }
}
