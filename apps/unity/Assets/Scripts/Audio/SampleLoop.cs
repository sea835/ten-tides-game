using System;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    /// <summary>
    /// Looping sample controller (engines, ambience, sirens) matching sampleLoop in samples.ts.
    /// Smoothly updates gain, pitch, stereo pan, and distance-based lowpass cutoff.
    /// </summary>
    public sealed class SampleLoop
    {
        private const float GainTimeConstant = 0.08f;
        private const float PitchTimeConstant = 0.08f;
        private const float PanTimeConstant = 0.05f;
        private const float CutoffTimeConstant = 0.1f;
        private const float StopFadeOutSeconds = 0.5f;

        private readonly AudioEngine _engine;
        private readonly GameObject _host;
        private readonly AudioSource _source;
        private readonly AudioLowPassFilter _lowPass;
        private readonly Action<SampleLoop> _onDisposed;

        private float _targetGain;
        private float _targetPitch = 1f;
        private float _targetPan;
        private float _targetCutoff = AudioMath.UnfilteredCutoffHz;
        private bool _stopped;
        private float _stopElapsed;

        public Bus Bus { get; }
        public bool IsStopped => _stopped;
        public bool IsDisposed { get; private set; }
        public AudioSource Source => _source;
        public AudioLowPassFilter LowPass => _lowPass;
        public float TargetGain => _targetGain;
        public float TargetPitch => _targetPitch;
        public float TargetPan => _targetPan;
        public float TargetCutoff => _targetCutoff;

        internal SampleLoop(
            AudioEngine engine,
            AudioClip clip,
            Bus bus,
            AudioMixerGroup mixerGroup,
            float startOffsetRatio,
            Action<SampleLoop> onDisposed)
        {
            _engine = engine;
            Bus = bus;
            _onDisposed = onDisposed;

            _host = new GameObject($"SampleLoop_{clip.name}");
            _host.transform.SetParent(engine.transform, false);

            _source = _host.AddComponent<AudioSource>();
            _source.clip = clip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.volume = 0f;
            _source.pitch = 1f;
            _source.panStereo = 0f;
            _source.outputAudioMixerGroup = mixerGroup;

            _lowPass = _host.AddComponent<AudioLowPassFilter>();
            _lowPass.cutoffFrequency = AudioMath.UnfilteredCutoffHz;

            if (clip.length > 0.01f)
            {
                _source.time = Mathf.Clamp(startOffsetRatio, 0f, 0.99f) * clip.length;
            }

            _source.Play();
        }

        /// <summary>
        /// Updates loop volume, playback rate (pitch), and optional 3D world position.
        /// Passing position = null resets pan to 0 and lowpass cutoff to 20 kHz.
        /// </summary>
        public void Set(float level, float? rate = null, Vector3? at = null, float hearing = AudioDefaults.DefaultLoopHearing)
        {
            if (_stopped || IsDisposed)
            {
                return;
            }

            float g = Mathf.Max(0f, level);
            if (at.HasValue)
            {
                Vector3 listenerPos = _engine.ListenerPosition;
                Vector3 listenerRight = _engine.ListenerRight;
                float d = AudioMath.Distance(at.Value, listenerPos);
                g *= AudioMath.DistanceGain(d, hearing);
                _targetPan = AudioMath.StereoPan(at.Value, listenerPos, listenerRight);
                _targetCutoff = AudioMath.LowpassCutoff(d);
            }
            else
            {
                _targetPan = 0f;
                _targetCutoff = AudioMath.UnfilteredCutoffHz;
            }

            _targetGain = g;
            if (rate.HasValue)
            {
                _targetPitch = Mathf.Clamp(rate.Value, AudioMath.MinLoopRate, AudioMath.MaxLoopRate);
            }
        }

        /// <summary>Immediately snaps AudioSource and AudioLowPassFilter to the latest target values.</summary>
        public void Snap()
        {
            if (IsDisposed || _source == null)
            {
                return;
            }

            _source.volume = _targetGain;
            _source.pitch = _targetPitch;
            _source.panStereo = _targetPan;
            if (_lowPass != null)
            {
                _lowPass.cutoffFrequency = _targetCutoff;
            }
        }

        internal bool Tick(float dt)
        {
            if (IsDisposed || _source == null)
            {
                return false;
            }

            if (dt > 0f)
            {
                _source.volume = ExpApproach(_source.volume, _targetGain, dt, GainTimeConstant);
                _source.pitch = ExpApproach(_source.pitch, _targetPitch, dt, PitchTimeConstant);
                _source.panStereo = ExpApproach(_source.panStereo, _targetPan, dt, PanTimeConstant);
                if (_lowPass != null)
                {
                    _lowPass.cutoffFrequency = ExpApproach(_lowPass.cutoffFrequency, _targetCutoff, dt, CutoffTimeConstant);
                }
            }

            if (_stopped)
            {
                _stopElapsed += Mathf.Max(0f, dt);
                if (_stopElapsed >= StopFadeOutSeconds || _source.volume <= 0.001f)
                {
                    DisposeImmediate();
                    return false;
                }
            }

            return true;
        }

        public void Stop()
        {
            if (_stopped || IsDisposed)
            {
                return;
            }

            _stopped = true;
            _targetGain = 0f;
            _stopElapsed = 0f;
        }

        internal void DisposeImmediate()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            _stopped = true;

            if (_source != null)
            {
                _source.Stop();
            }

            if (_host != null)
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(_host);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(_host);
                }
            }

            _onDisposed?.Invoke(this);
        }

        private static float ExpApproach(float current, float target, float dt, float tau)
        {
            float alpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, tau));
            return Mathf.Lerp(current, target, alpha);
        }
    }
}
