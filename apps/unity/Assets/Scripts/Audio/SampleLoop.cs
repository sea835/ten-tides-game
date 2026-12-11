using System;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    /// <summary>
    /// Looping sample controller (engines, ambience, sirens) backed by a pooled AudioSource slot.
    /// Zero Instantiate/Destroy during match; smoothly tracks gain, pitch, directional cues, and wall occlusion.
    /// </summary>
    public sealed class SampleLoop
    {
        private const float GainTimeConstant = 0.08f;
        private const float PitchTimeConstant = 0.08f;
        private const float PanTimeConstant = 0.05f;
        private const float CutoffTimeConstant = 0.1f;
        private const float StopFadeOutSeconds = 0.5f;

        private readonly AudioEngine _engine;
        private readonly AudioSource _source;
        private readonly AudioLowPassFilter _lowPass;
        private readonly AudioItdFilter _itdFilter;
        private readonly Action<SampleLoop> _onDisposed;

        private float _baseLevel;
        private float _hearing = AudioDefaults.DefaultLoopHearing;
        private bool _hasPosition;
        private Vector3 _worldPos;

        private float _targetGain;
        /// <summary>Gain hiện tại CHƯA nhân hệ số áp chế (B-GUN-7); âm lượng thực = _gain · hệ số duck. Fade-out và điều kiện dừng đọc trên đây.</summary>
        private float _gain;
        private float _targetPitch = 1f;
        private float _targetPan;
        private float _targetCutoff = AudioMath.UnfilteredCutoffHz;
        private float _targetResonanceQ = 1f;
        private float _targetItdSeconds;
        private float _occlusionLoss;
        private bool _stopped;
        private float _stopElapsed;

        public Bus Bus { get; }
        public bool IsStopped => _stopped;
        public bool IsDisposed { get; private set; }
        public bool IsPositional => _hasPosition && !_stopped && !IsDisposed;
        public Vector3 WorldPosition => _worldPos;
        /// <summary>Độ mất che khuất hiện tại (số thực, đơn vị tường).</summary>
        public float OcclusionLoss => _occlusionLoss;
        /// <summary>Độ mất làm tròn thành số tường nguyên (cho test và chẩn đoán).</summary>
        public int OcclusionWalls => OcclusionMath.ToWallCount(_occlusionLoss);
        public AudioSource Source => _source;
        public AudioLowPassFilter LowPass => _lowPass;
        public float TargetGain => _targetGain;
        /// <summary>Gain hiện tại chưa nhân hệ số áp chế (dùng cho test và chẩn đoán).</summary>
        public float CurrentGain => _gain;
        public float TargetPitch => _targetPitch;
        public float TargetPan => _targetPan;
        public float TargetCutoff => _targetCutoff;

        internal SampleLoop(
            AudioEngine engine,
            AudioSource source,
            AudioLowPassFilter lowPass,
            AudioItdFilter itdFilter,
            AudioClip clip,
            Bus bus,
            AudioMixerGroup mixerGroup,
            float startOffsetRatio,
            Action<SampleLoop> onDisposed)
        {
            _engine = engine;
            _source = source;
            _lowPass = lowPass;
            _itdFilter = itdFilter;
            Bus = bus;
            _onDisposed = onDisposed;

            _gain = 0f;
            _source.gameObject.SetActive(true);
            _source.transform.localPosition = Vector3.zero;
            _source.clip = clip;
            _source.loop = true;
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.volume = 0f;
            _source.pitch = 1f;
            _source.panStereo = 0f;
            _source.outputAudioMixerGroup = mixerGroup;

            if (_lowPass != null)
            {
                _lowPass.cutoffFrequency = AudioMath.UnfilteredCutoffHz;
                _lowPass.lowpassResonanceQ = 1f;
            }

            if (_itdFilter != null)
            {
                _itdFilter.ResetFilter();
                _itdFilter.enabled = false;
            }

            if (clip != null && clip.length > 0.01f)
            {
                _source.time = Mathf.Clamp(startOffsetRatio, 0f, 0.99f) * clip.length;
            }

            _source.Play();
        }

        /// <summary>
        /// Updates loop volume, playback rate (pitch), and optional 3D world position.
        /// Passing position = null resets pan to 0, spatialBlend to 0, and lowpass cutoff to 20 kHz.
        /// </summary>
        public void Set(float level, float? rate = null, Vector3? at = null, float hearing = AudioDefaults.DefaultLoopHearing)
        {
            if (_stopped || IsDisposed)
            {
                return;
            }

            _baseLevel = Mathf.Max(0f, level);
            _hearing = hearing;
            _hasPosition = at.HasValue;
            if (at.HasValue)
            {
                _worldPos = at.Value;
                if (_source != null)
                {
                    _source.transform.position = _worldPos;
                    _source.spatialBlend = 1f;
                }
            }
            else
            {
                _worldPos = Vector3.zero;
                _occlusionLoss = 0f;
                if (_source != null)
                {
                    _source.transform.localPosition = Vector3.zero;
                    _source.spatialBlend = 0f;
                }
            }

            RecomputeSpatialTargets();

            if (rate.HasValue)
            {
                _targetPitch = Mathf.Clamp(rate.Value, AudioMath.MinLoopRate, AudioMath.MaxLoopRate);
            }
        }

        internal void SetOcclusionLoss(float loss)
        {
            if (Mathf.Abs(_occlusionLoss - loss) < 0.01f)
            {
                return;
            }

            _occlusionLoss = loss;
            RecomputeSpatialTargets();
        }

        internal void RecomputeSpatialTargets()
        {
            if (!_hasPosition)
            {
                _targetGain = _baseLevel;
                _targetPan = 0f;
                _targetCutoff = AudioMath.UnfilteredCutoffHz;
                _targetResonanceQ = 1f;
                _targetItdSeconds = 0f;
                return;
            }

            Vector3 listenerPos = _engine.ListenerPosition;
            Vector3 listenerFwd = _engine.ListenerForward;
            Vector3 listenerRight = _engine.ListenerRight;
            Vector3 listenerUp = _engine.ListenerUp;

            float d = AudioMath.Distance(_worldPos, listenerPos);
            float distGain = AudioMath.DistanceGain(d, _hearing);
            _targetPan = AudioMath.StereoPan(_worldPos, listenerPos, listenerRight);

            float frontDot = 0f;
            float rightDot = 0f;
            float upDot = 0f;
            AudioMath.ComputeDirectionalDots(_worldPos, listenerPos, listenerFwd, listenerRight, listenerUp, out frontDot, out rightDot, out upDot);

            float dirGain = AudioMath.DirectionalGainFactor(frontDot, upDot);
            float occGain = AudioMath.OcclusionGain(_occlusionLoss);

            _targetGain = _baseLevel * distGain * dirGain * occGain;
            _targetCutoff = AudioMath.CombinedCutoffHz(d, frontDot, upDot, _occlusionLoss);
            _targetResonanceQ = AudioMath.DirectionalResonanceQ(upDot);
            _targetItdSeconds = _engine.ShouldApplyItd(d, rightDot) ? AudioMath.ComputeItdSeconds(rightDot) : 0f;
        }

        /// <summary>Immediately snaps AudioSource, AudioLowPassFilter, and ITD filter to the latest target values.</summary>
        public void Snap()
        {
            if (IsDisposed || _source == null)
            {
                return;
            }

            _gain = _targetGain;
            _source.volume = _gain * SuppressionFactorFor(_engine, Bus);
            _source.pitch = _targetPitch;
            _source.panStereo = _targetPan;
            if (_lowPass != null)
            {
                _lowPass.cutoffFrequency = _targetCutoff;
                _lowPass.lowpassResonanceQ = _targetResonanceQ;
            }

            ApplyItd();
        }

        internal bool Tick(float dt)
        {
            if (IsDisposed || _source == null)
            {
                return false;
            }

            if (_hasPosition && !_stopped)
            {
                RecomputeSpatialTargets();
            }

            if (dt > 0f)
            {
                // B-GUN-7: gain tự làm mượt như cũ, âm lượng thực nhân thêm hệ số áp chế của bus (TS: engine.ts dòng 99–110, 198–230).
                _gain = ExpApproach(_gain, _targetGain, dt, GainTimeConstant);
                _source.volume = _gain * SuppressionFactorFor(_engine, Bus);
                _source.pitch = ExpApproach(_source.pitch, _targetPitch, dt, PitchTimeConstant);
                _source.panStereo = ExpApproach(_source.panStereo, _targetPan, dt, PanTimeConstant);
                if (_lowPass != null)
                {
                    _lowPass.cutoffFrequency = ExpApproach(_lowPass.cutoffFrequency, _targetCutoff, dt, CutoffTimeConstant);
                    _lowPass.lowpassResonanceQ = ExpApproach(_lowPass.lowpassResonanceQ, _targetResonanceQ, dt, CutoffTimeConstant);
                }

                ApplyItd();
            }

            if (_stopped)
            {
                _stopElapsed += Mathf.Max(0f, dt);
                if (_stopElapsed >= StopFadeOutSeconds || _gain <= 0.001f)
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
            _hasPosition = false;

            if (_source != null)
            {
                _source.Stop();
                _source.clip = null;
                _gain = 0f;
                _source.volume = 0f;
                _source.pitch = 1f;
                _source.panStereo = 0f;
                _source.spatialBlend = 0f;
                _source.transform.localPosition = Vector3.zero;
                _source.gameObject.SetActive(false);
            }

            if (_lowPass != null)
            {
                _lowPass.cutoffFrequency = AudioMath.UnfilteredCutoffHz;
                _lowPass.lowpassResonanceQ = 1f;
            }

            if (_itdFilter != null)
            {
                _itdFilter.ResetFilter();
                _itdFilter.enabled = false;
            }

            _onDisposed?.Invoke(this);
        }

        private void ApplyItd()
        {
            if (_itdFilter == null)
            {
                return;
            }

            bool wantItd = _hasPosition && Mathf.Abs(_targetItdSeconds) > 1e-5f;
            if (_itdFilter.enabled != wantItd)
            {
                _itdFilter.enabled = wantItd;
            }

            if (wantItd)
            {
                _itdFilter.SetItdSeconds(_targetItdSeconds);
            }
        }

        /// <summary>
        /// Hệ số áp chế áp lên loop trên <paramref name="bus"/>: <see cref="AudioEngine.SuppressionGain"/> nếu bus chịu giảm
        /// (<see cref="SuppressionDuck.IsDuckedBus"/>), ngược lại 1. Engine null (đã huỷ) thì 1. Không cấp phát.
        /// </summary>
        public static float SuppressionFactorFor(AudioEngine engine, Bus bus)
        {
            return engine != null && SuppressionDuck.IsDuckedBus(bus) ? engine.SuppressionGain : 1f;
        }

        private static float ExpApproach(float current, float target, float dt, float tau)
        {
            float alpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.001f, tau));
            return Mathf.Lerp(current, target, alpha);
        }
    }
}
