using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Lightweight zero-allocation Interaural Time Difference (ITD) stereo delay filter.
    /// Delays the contralateral ear by up to ~0.66 ms for directional headphone localization.
    /// Disabled when a voice is idle or non-positional so Unity skips OnAudioFilterRead completely.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class AudioItdFilter : MonoBehaviour
    {
        private const int RingSize = 128;
        private const int RingMask = RingSize - 1;
        private const float MaxDelaySeconds = 0.0012f;

        private readonly float[] _leftRing = new float[RingSize];
        private readonly float[] _rightRing = new float[RingSize];

        private int _writeIndex;
        private int _sampleRate = 48000;
        private float _currentDelaySamples;
        private volatile float _targetItdSeconds;

        public float TargetItdSeconds => _targetItdSeconds;

        private void Awake()
        {
            _sampleRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        }

        public void SetItdSeconds(float itdSeconds)
        {
            _targetItdSeconds = Mathf.Clamp(itdSeconds, -MaxDelaySeconds, MaxDelaySeconds);
        }

        public void ResetFilter()
        {
            _targetItdSeconds = 0f;
            _currentDelaySamples = 0f;
            _writeIndex = 0;
            System.Array.Clear(_leftRing, 0, RingSize);
            System.Array.Clear(_rightRing, 0, RingSize);
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (channels != 2 || data == null || data.Length < 2)
            {
                return;
            }

            float targetSamples = _targetItdSeconds * _sampleRate;
            float delay = _currentDelaySamples;
            float step = (targetSamples - delay) * 0.25f;

            for (int i = 0; i < data.Length; i += 2)
            {
                float inL = data[i];
                float inR = data[i + 1];

                _leftRing[_writeIndex] = inL;
                _rightRing[_writeIndex] = inR;

                delay += (targetSamples - delay) * 0.02f;
                if (Mathf.Abs(targetSamples - delay) < 0.01f)
                {
                    delay = targetSamples;
                }

                // Positive ITD: source on the right -> right ear leads, left ear is delayed.
                if (delay > 0.01f)
                {
                    data[i] = ReadInterpolated(_leftRing, delay);
                    data[i + 1] = inR;
                }
                else if (delay < -0.01f)
                {
                    data[i] = inL;
                    data[i + 1] = ReadInterpolated(_rightRing, -delay);
                }

                _writeIndex = (_writeIndex + 1) & RingMask;
            }

            _currentDelaySamples = delay + step * 0f;
        }

        private float ReadInterpolated(float[] ring, float delaySamples)
        {
            float clamped = Mathf.Clamp(delaySamples, 0f, RingSize - 2);
            int d0 = (int)clamped;
            float frac = clamped - d0;
            int idx0 = (_writeIndex - d0) & RingMask;
            int idx1 = (_writeIndex - d0 - 1) & RingMask;
            return ring[idx0] + (ring[idx1] - ring[idx0]) * frac;
        }
    }
}
