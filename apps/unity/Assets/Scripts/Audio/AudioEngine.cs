using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    /// <summary>
    /// Unity audio engine mirroring engine.ts + samples.ts + voices.ts:
    /// - AudioMixer bus routing (Master -> SFX, Ambience, Music, UI) with dB volume control
    /// - SampleBank group lookup with no-repeat selection and Freesound id filtering
    /// - Pooled AudioSources (MAX_VOICES = 32) governed by VoiceLimiter
    /// - Distance attenuation pow(1 - d / hearing, 1.7) and lowpass max(500, 17000 * exp(-d / 60))
    /// - Random pitch 0.96..1.04 and SampleLoop management
    /// </summary>
    public sealed class AudioEngine : MonoBehaviour
    {
        private sealed class PooledVoice : IVoiceSlot
        {
            public readonly AudioSource Source;
            public readonly AudioLowPassFilter LowPass;
            public readonly Action<PooledVoice> Release;

            public bool Active;
            public bool HasDelay;
            public double Start;
            public double Duration;
            public VoicePriority Prio { get; private set; }
            public double Level { get; private set; }
            public double End { get; private set; }

            public PooledVoice(AudioSource source, AudioLowPassFilter lowPass, Action<PooledVoice> release)
            {
                Source = source;
                LowPass = lowPass;
                Release = release;
            }

            public void Activate(VoicePriority prio, double level, double start, double duration, bool hasDelay)
            {
                Active = true;
                Prio = prio;
                Level = level;
                Start = start;
                Duration = Math.Max(0.001, duration);
                End = start + Duration;
                HasDelay = hasDelay;
            }

            public double Score(double now)
            {
                double frac = Math.Max(0.0, Math.Min(1.0, (End - now) / Duration));
                return Level * frac;
            }

            public void Kill()
            {
                Release?.Invoke(this);
            }

            public void ResetSource()
            {
                Active = false;
                HasDelay = false;
                if (Source != null)
                {
                    Source.Stop();
                    Source.clip = null;
                    Source.volume = 1f;
                    Source.pitch = 1f;
                    Source.panStereo = 0f;
                    Source.loop = false;
                }

                if (LowPass != null)
                {
                    LowPass.cutoffFrequency = AudioMath.UnfilteredCutoffHz;
                }
            }
        }

        private static AudioEngine _instance;

        [Header("Assets")]
        [SerializeField] private SampleLibrary sampleLibrary;
        [SerializeField] private AudioMixer audioMixer;

        [Header("Volumes (0..1)")]
        [Range(0f, 1f)] [SerializeField] private float masterVolume = AudioDefaults.DefaultMasterVolume;
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = AudioDefaults.DefaultSfxVolume;
        [Range(0f, 1f)] [SerializeField] private float ambienceVolume = AudioDefaults.DefaultAmbienceVolume;
        [Range(0f, 1f)] [SerializeField] private float musicVolume = AudioDefaults.DefaultMusicVolume;
        [Range(0f, 1f)] [SerializeField] private float uiVolume = 1f;
        [SerializeField] private bool muted;
        [SerializeField] private bool musicEnabled = true;

        private readonly List<PooledVoice> _pool = new List<PooledVoice>(VoiceLimiter.MAX_VOICES);
        private readonly List<SampleLoop> _loops = new List<SampleLoop>();
        private readonly Dictionary<Bus, AudioMixerGroup> _busGroups = new Dictionary<Bus, AudioMixerGroup>();

        private AudioSource _uiSource;
        private SampleBank _bank;
        private System.Random _rng = new System.Random();
        private bool _initialized;
        private bool _isolatedTestMode;
        private bool _hasExplicitListener;
        private Vector3 _explicitListenerPos;
        private Vector3 _explicitListenerRight = Vector3.right;
        private Transform _cachedListenerTransform;

        public static AudioEngine Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = FindAnyObjectByType<AudioEngine>();
                }

                return _instance;
            }
        }

        public SampleBank Bank
        {
            get
            {
                EnsureInitialized();
                return _bank;
            }
        }

        public VoiceLimiter Voices { get; } = new VoiceLimiter(VoiceLimiter.MAX_VOICES);
        public int PoolSize => _pool.Count;
        public int ActiveLoopCount => _loops.Count;
        public AudioMixer Mixer => audioMixer;
        public SampleLibrary Library => sampleLibrary;
        public bool IsMuted => muted;
        public bool IsMusicEnabled => musicEnabled;

        /// <summary>Clock provider in seconds (defaults to Time.realtimeSinceStartupAsDouble).</summary>
        public Func<double> Clock { get; set; } = () => Time.realtimeSinceStartupAsDouble;

        public Vector3 ListenerPosition
        {
            get
            {
                if (_hasExplicitListener)
                {
                    return _explicitListenerPos;
                }

                Transform t = ResolveListenerTransform();
                return t != null ? t.position : Vector3.zero;
            }
        }

        public Vector3 ListenerRight
        {
            get
            {
                if (_hasExplicitListener)
                {
                    return _explicitListenerRight;
                }

                Transform t = ResolveListenerTransform();
                return t != null ? t.right : Vector3.right;
            }
        }

        private void Awake()
        {
            if (_instance == null)
            {
                _instance = this;
            }

            EnsureInitialized();
        }

        private void OnEnable()
        {
            if (!_isolatedTestMode)
            {
                GameSettings.Changed += OnGameSettingsChanged;
                SyncFromGameSettings(GameSettings.Current);
            }
        }

        private void OnDisable()
        {
            GameSettings.Changed -= OnGameSettingsChanged;
        }

        private void Start()
        {
            ApplyAllVolumes();
        }

        private void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
            }

            for (int i = _loops.Count - 1; i >= 0; i--)
            {
                _loops[i].DisposeImmediate();
            }

            _loops.Clear();
            Voices.Clear();
        }

        private void Update()
        {
            double now = Clock();
            float dt = Time.unscaledDeltaTime;
            Tick(now, dt);
        }

        /// <summary>Advances active voice pruning and SampleLoop smoothing (also callable directly from EditMode tests).</summary>
        public void Tick(double now, float dt)
        {
            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active)
                {
                    continue;
                }

                bool finishedByTime = now >= v.End;
                bool finishedByPlayback = Application.isPlaying && !v.HasDelay && v.Source != null && !v.Source.isPlaying && now > v.Start + 0.05;
                if (finishedByTime || finishedByPlayback)
                {
                    ReleaseVoice(v);
                }
            }

            for (int i = _loops.Count - 1; i >= 0; i--)
            {
                if (i >= _loops.Count)
                {
                    continue;
                }

                SampleLoop loop = _loops[i];
                if (!loop.Tick(dt))
                {
                    _loops.Remove(loop);
                }
            }
        }

        public void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            if (sampleLibrary == null)
            {
                sampleLibrary = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            }

            if (audioMixer == null && sampleLibrary != null)
            {
                audioMixer = sampleLibrary.mixer;
            }

            if (audioMixer == null)
            {
                audioMixer = Resources.Load<AudioMixer>(AudioDefaults.MixerResourcePath);
            }

            _bank = new SampleBank(_rng);
            if (sampleLibrary != null)
            {
                _bank.LoadFromLibrary(sampleLibrary);
            }

            CacheMixerGroups();
            BuildVoicePool();
            if (!_isolatedTestMode)
            {
                SyncFromGameSettings(GameSettings.Current);
            }
            else
            {
                ApplyAllVolumes();
            }
        }

        public void InitializeForTesting(SampleLibrary library, AudioMixer mixer = null, System.Random rng = null)
        {
            _isolatedTestMode = true;
            GameSettings.Changed -= OnGameSettingsChanged;
            if (rng != null)
            {
                _rng = rng;
            }

            if (library != null)
            {
                sampleLibrary = library;
            }

            if (mixer != null)
            {
                audioMixer = mixer;
            }

            _initialized = false;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Source != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(_pool[i].Source.gameObject);
                    }
                    else
                    {
                        DestroyImmediate(_pool[i].Source.gameObject);
                    }
                }
            }

            _pool.Clear();
            if (_uiSource != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_uiSource.gameObject);
                }
                else
                {
                    DestroyImmediate(_uiSource.gameObject);
                }

                _uiSource = null;
            }

            Voices.Clear();
            EnsureInitialized();
        }

        public void SetListener(Vector3 position, Vector3 right)
        {
            _hasExplicitListener = true;
            _explicitListenerPos = position;
            _explicitListenerRight = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
        }

        public void ClearExplicitListener()
        {
            _hasExplicitListener = false;
        }

        public void SetMasterVolume(float volume01)
        {
            masterVolume = Mathf.Clamp01(volume01);
            ApplyMasterVolume();
        }

        public float GetMasterVolume() => masterVolume;

        /// <summary>Sets user bus volume in [0..1] (UI bus uses base multiplier 0.5 unless scaled).</summary>
        public void SetBusVolume(Bus bus, float volume01)
        {
            EnsureInitialized();
            float clamped = Mathf.Clamp01(volume01);
            switch (bus)
            {
                case Bus.Sfx:
                    sfxVolume = clamped;
                    break;
                case Bus.Ambience:
                    ambienceVolume = clamped;
                    break;
                case Bus.Music:
                    musicVolume = clamped;
                    break;
                case Bus.Ui:
                    uiVolume = clamped;
                    break;
            }

            ApplyBusVolume(bus);
        }

        public float GetBusVolume(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx: return sfxVolume;
                case Bus.Ambience: return ambienceVolume;
                case Bus.Music: return musicVolume;
                case Bus.Ui: return uiVolume;
                default: return 1f;
            }
        }

        public void SetMuted(bool isMuted)
        {
            muted = isMuted;
            ApplyMasterVolume();
        }

        public void SetMusicEnabled(bool enabled)
        {
            musicEnabled = enabled;
            ApplyBusVolume(Bus.Music);
        }

        public void SyncFromGameSettings(in GameSettingsData data)
        {
            ApplySettings(data.masterVolume, data.sfxVolume, data.ambienceVolume, data.musicVolume, data.muted, data.musicEnabled, data.uiVolume);
        }

        private void OnGameSettingsChanged(GameSettingsData data)
        {
            SyncFromGameSettings(data);
        }

        public void ApplySettings(
            float master,
            float sfx,
            float ambience,
            float music,
            bool isMuted = false,
            bool isMusicEnabled = true,
            float ui = 1f)
        {
            masterVolume = Mathf.Clamp01(master);
            sfxVolume = Mathf.Clamp01(sfx);
            ambienceVolume = Mathf.Clamp01(ambience);
            musicVolume = Mathf.Clamp01(music);
            uiVolume = Mathf.Clamp01(ui);
            muted = isMuted;
            musicEnabled = isMusicEnabled;
            ApplyAllVolumes();
        }

        public AudioMixerGroup GetMixerGroup(Bus bus)
        {
            EnsureInitialized();
            return _busGroups.TryGetValue(bus, out AudioMixerGroup group) ? group : null;
        }

        /// <summary>
        /// Plays a sample from the given group. Returns false if no matching clip exists in SampleBank;
        /// returns true when played or intentionally culled by distance / mute / VoiceLimiter (matching playSample in samples.ts).
        /// </summary>
        public bool PlaySample(
            string group,
            Vector3? position = null,
            float volume = 1f,
            Bus bus = Bus.Sfx,
            float? rate = null,
            IReadOnlyList<int> ids = null,
            VoicePriority? priority = null,
            float hearing = AudioDefaults.DefaultHearing,
            float delay = 0f)
        {
            EnsureInitialized();

            AudioClip clip = _bank.Pick(group, ids);
            if (clip == null)
            {
                return false;
            }

            if (muted)
            {
                return true;
            }

            float pitch = rate ?? AudioMath.RandomPitch(_rng);
            float gain = volume;
            float pan = 0f;
            float cutoff = AudioMath.UnfilteredCutoffHz;
            float? dist = null;

            if (position.HasValue)
            {
                Vector3 listenerPos = ListenerPosition;
                Vector3 listenerRight = ListenerRight;
                float d = AudioMath.Distance(position.Value, listenerPos);
                if (d > hearing)
                {
                    return true;
                }

                dist = d;
                gain *= AudioMath.DistanceGain(d, hearing);
                pan = AudioMath.StereoPan(position.Value, listenerPos, listenerRight);
                cutoff = AudioMath.LowpassCutoff(d);
            }

            if (bus == Bus.Ui)
            {
                if (gain < VoiceLimiter.INAUDIBLE)
                {
                    return true;
                }

                PlayUiClip(clip, gain, pitch);
                return true;
            }

            double now = Clock();
            VoicePriority prio = priority ?? VoiceLimiter.DefaultPriority(bus, dist);
            Admission admission = Voices.Admit(prio, gain, now);
            if (!admission.Ok)
            {
                return true;
            }

            PooledVoice victimVoice = admission.Victim as PooledVoice;
            PooledVoice slot = AcquireSlot(victimVoice);
            if (slot == null)
            {
                return true;
            }

            double duration = clip.length / Math.Max(0.1, Math.Abs(pitch));
            double safeDelay = Math.Max(0f, delay);
            slot.Activate(prio, gain, now + safeDelay, duration, safeDelay > 0.0);

            AudioSource src = slot.Source;
            src.clip = clip;
            src.volume = gain;
            src.pitch = pitch;
            src.panStereo = pan;
            src.loop = false;
            src.outputAudioMixerGroup = GetMixerGroup(bus);

            if (slot.LowPass != null)
            {
                slot.LowPass.cutoffFrequency = cutoff;
            }

            if (safeDelay > 0.0)
            {
                src.PlayDelayed((float)safeDelay);
            }
            else
            {
                src.Play();
            }

            Voices.Add(slot, admission.Victim);
            return true;
        }

        /// <summary>Creates a looping sample player (engines, ambience) matching sampleLoop in samples.ts.</summary>
        public SampleLoop CreateLoop(string group, Bus bus = Bus.Sfx, IReadOnlyList<int> ids = null)
        {
            EnsureInitialized();
            AudioClip clip = _bank.Pick(group, ids);
            if (clip == null)
            {
                return null;
            }

            var loop = new SampleLoop(
                this,
                clip,
                bus,
                GetMixerGroup(bus),
                (float)_rng.NextDouble(),
                l => _loops.Remove(l));
            _loops.Add(loop);
            return loop;
        }

        /// <summary>Returns the pooled AudioSources for diagnostics and tests.</summary>
        public IReadOnlyList<AudioSource> GetPoolSources()
        {
            var list = new AudioSource[_pool.Count];
            for (int i = 0; i < _pool.Count; i++)
            {
                list[i] = _pool[i].Source;
            }

            return list;
        }

        private void PlayUiClip(AudioClip clip, float gain, float pitch)
        {
            if (_uiSource == null)
            {
                return;
            }

            _uiSource.outputAudioMixerGroup = GetMixerGroup(Bus.Ui);
            _uiSource.pitch = pitch;
            _uiSource.PlayOneShot(clip, gain);
        }

        private PooledVoice AcquireSlot(PooledVoice victim)
        {
            if (victim != null)
            {
                return victim;
            }

            for (int i = 0; i < _pool.Count; i++)
            {
                if (!_pool[i].Active)
                {
                    return _pool[i];
                }
            }

            return null;
        }

        private void ReleaseVoice(PooledVoice voice)
        {
            if (voice == null || !voice.Active)
            {
                return;
            }

            Voices.Remove(voice);
            voice.ResetSource();
        }

        private void BuildVoicePool()
        {
            if (_pool.Count > 0)
            {
                return;
            }

            for (int i = 0; i < VoiceLimiter.MAX_VOICES; i++)
            {
                var go = new GameObject($"Voice_{i:00}");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.loop = false;

                var lp = go.AddComponent<AudioLowPassFilter>();
                lp.cutoffFrequency = AudioMath.UnfilteredCutoffHz;

                _pool.Add(new PooledVoice(src, lp, ReleaseVoice));
            }

            var uiGo = new GameObject("Voice_UI");
            uiGo.transform.SetParent(transform, false);
            _uiSource = uiGo.AddComponent<AudioSource>();
            _uiSource.playOnAwake = false;
            _uiSource.spatialBlend = 0f;
            _uiSource.loop = false;
            _uiSource.outputAudioMixerGroup = GetMixerGroup(Bus.Ui);
        }

        private void CacheMixerGroups()
        {
            _busGroups.Clear();
            if (audioMixer == null)
            {
                return;
            }

            foreach (Bus bus in Enum.GetValues(typeof(Bus)))
            {
                string groupName = AudioDefaults.GetMixerGroupName(bus);
                AudioMixerGroup[] matches = audioMixer.FindMatchingGroups(groupName);
                if (matches != null && matches.Length > 0)
                {
                    _busGroups[bus] = matches[0];
                }
            }
        }

        public float GetMasterDb()
        {
            float linear = muted ? 0f : AudioDefaults.BaseMaster * masterVolume;
            return AudioMath.LinearToDb(linear);
        }

        public float GetBusDb(Bus bus)
        {
            return AudioMath.LinearToDb(GetBusLinearGain(bus));
        }

        private float GetBusLinearGain(Bus bus)
        {
            switch (bus)
            {
                case Bus.Sfx:
                    return AudioDefaults.BaseSfx * sfxVolume;
                case Bus.Ambience:
                    return AudioDefaults.BaseAmbience * ambienceVolume;
                case Bus.Music:
                    return musicEnabled ? AudioDefaults.BaseMusic * musicVolume : 0f;
                case Bus.Ui:
                    return AudioDefaults.BaseUi * uiVolume;
                default:
                    return 1f;
            }
        }

        private void ApplyAllVolumes()
        {
            ApplyMasterVolume();
            ApplyBusVolume(Bus.Sfx);
            ApplyBusVolume(Bus.Ambience);
            ApplyBusVolume(Bus.Music);
            ApplyBusVolume(Bus.Ui);
        }

        private void ApplyMasterVolume()
        {
            float linear = muted ? 0f : AudioDefaults.BaseMaster * masterVolume;
            SetMixerVolume(AudioDefaults.MasterVolumeParam, linear);
        }

        private void ApplyBusVolume(Bus bus)
        {
            SetMixerVolume(AudioDefaults.GetVolumeParamName(bus), GetBusLinearGain(bus));
        }

        private void SetMixerVolume(string paramName, float linear)
        {
            if (audioMixer == null || string.IsNullOrEmpty(paramName))
            {
                return;
            }

            audioMixer.SetFloat(paramName, AudioMath.LinearToDb(linear));
        }

        private Transform ResolveListenerTransform()
        {
            if (_cachedListenerTransform != null)
            {
                return _cachedListenerTransform;
            }

            AudioListener listener = FindAnyObjectByType<AudioListener>();
            if (listener != null)
            {
                _cachedListenerTransform = listener.transform;
                return _cachedListenerTransform;
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                _cachedListenerTransform = cam.transform;
                return _cachedListenerTransform;
            }

            return null;
        }
    }
}
