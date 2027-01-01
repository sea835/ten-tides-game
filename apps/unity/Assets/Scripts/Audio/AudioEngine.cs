using System;
using System.Collections.Generic;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    /// <summary>
    /// Unity 3D audio engine:
    /// - AudioMixer bus routing (Master -> World -> [SFX, Weapons, Ambience, Voice, Reverb], Music, UI)
    /// - Smooth AudioMixerSnapshot transitions (Outdoor, Indoor, Tunnel, *_ADS, Stunned, Underwater)
    /// - SampleBank group lookup with no-repeat selection and Freesound id filtering
    /// - Pooled AudioSources (32 one-shots + 32 loops + 1 UI, zero Instantiate during match)
    /// - 3D spatialization: spatialBlend = 1, directional pinna/elevation lowpass + head-shadow gain + Woodworth ITD
    /// - Multi-wall occlusion via non-alloc Physics raycast (budget <= 16 raycasts/frame, round-robin)
    /// - Speed-of-sound delay (343 m/s), distant gunshot variants (> 150 m), and explosion echo tails
    /// </summary>
    public sealed partial class AudioEngine : MonoBehaviour
    {
        public const int DefaultLoopPoolSize = 32;
        public const int DefaultMaxRaycastsPerFrame = 16;

        private sealed partial class PooledVoice : IVoiceSlot
        {
            public readonly AudioSource Source;
            public readonly AudioLowPassFilter LowPass;
            public readonly AudioItdFilter ItdFilter;
            public readonly Action<PooledVoice> Release;

            public bool Active;
            public bool HasDelay;
            public bool IsPositional;
            public bool UseGunshotCurve;
            public bool UseDistantCutoff;
            public Vector3 WorldPosition;
            public float BaseVolume;
            public float HearingRange;
            public float RefDistance;
            public float OcclusionLoss;
            public float TargetGain;
            public float TargetPan;
            public float TargetCutoff;
            public float TargetResonanceQ;
            public float TargetItdSeconds;
            public double Start;
            public double Duration;
            public VoicePriority Prio { get; private set; }
            public double Level { get; private set; }
            public double End { get; private set; }

            public PooledVoice(
                AudioSource source,
                AudioLowPassFilter lowPass,
                AudioItdFilter itdFilter,
                Action<PooledVoice> release)
            {
                Source = source;
                LowPass = lowPass;
                ItdFilter = itdFilter;
                Release = release;
            }

            public void Activate(
                VoicePriority prio,
                double level,
                double start,
                double duration,
                bool hasDelay,
                bool isPositional,
                Vector3 worldPos,
                float baseVolume,
                float hearingRange,
                bool useGunshotCurve,
                bool useDistantCutoff,
                float refDistance)
            {
                Active = true;
                Prio = prio;
                Level = level;
                Start = start;
                Duration = Math.Max(0.001, duration);
                End = start + Duration;
                HasDelay = hasDelay;
                IsPositional = isPositional;
                WorldPosition = worldPos;
                BaseVolume = baseVolume;
                HearingRange = hearingRange;
                UseGunshotCurve = useGunshotCurve;
                UseDistantCutoff = useDistantCutoff;
                RefDistance = refDistance;
                OcclusionLoss = 0f;
                TargetGain = (float)level;
                TargetPan = 0f;
                TargetCutoff = AudioMath.UnfilteredCutoffHz;
                TargetResonanceQ = 1f;
                TargetItdSeconds = 0f;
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
                IsPositional = false;
                UseGunshotCurve = false;
                UseDistantCutoff = false;
                OcclusionLoss = 0f;
                TargetGain = 0f;
                TargetPan = 0f;
                TargetCutoff = AudioMath.UnfilteredCutoffHz;
                TargetResonanceQ = 1f;
                TargetItdSeconds = 0f;

                if (Source != null)
                {
                    Source.Stop();
                    Source.clip = null;
                    Source.volume = 1f;
                    Source.pitch = 1f;
                    Source.panStereo = 0f;
                    Source.spatialBlend = 0f;
                    Source.loop = false;
                    Source.transform.localPosition = Vector3.zero;
                    Source.gameObject.SetActive(false);
                }

                if (LowPass != null)
                {
                    LowPass.cutoffFrequency = AudioMath.UnfilteredCutoffHz;
                    LowPass.lowpassResonanceQ = 1f;
                }

                if (ItdFilter != null)
                {
                    ItdFilter.ResetFilter();
                    ItdFilter.enabled = false;
                }
            }
        }

        private sealed class PooledLoopSlot
        {
            public readonly AudioSource Source;
            public readonly AudioLowPassFilter LowPass;
            public readonly AudioItdFilter ItdFilter;
            public bool InUse;

            public PooledLoopSlot(AudioSource source, AudioLowPassFilter lowPass, AudioItdFilter itdFilter)
            {
                Source = source;
                LowPass = lowPass;
                ItdFilter = itdFilter;
            }
        }

        // AUD-OVERHAUL: bảng id mẫu cũ (xoay vòng 2–4 mẫu mỗi khẩu) đã thay bằng Guns/GunSampleTable.cs.

        private static AudioEngine _instance;

        [Header("Assets")]
        [SerializeField] private SampleLibrary sampleLibrary;
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private AudioSpatialConfig spatialConfig;

        [Header("Volumes (0..1)")]
        [Range(0f, 1f)] [SerializeField] private float masterVolume = AudioDefaults.DefaultMasterVolume;
        [Range(0f, 1f)] [SerializeField] private float sfxVolume = AudioDefaults.DefaultSfxVolume;
        [Range(0f, 1f)] [SerializeField] private float weaponsVolume = AudioDefaults.DefaultSfxVolume;
        [Range(0f, 1f)] [SerializeField] private float voiceVolume = AudioDefaults.DefaultSfxVolume;
        [Range(0f, 1f)] [SerializeField] private float ambienceVolume = AudioDefaults.DefaultAmbienceVolume;
        [Range(0f, 1f)] [SerializeField] private float musicVolume = AudioDefaults.DefaultMusicVolume;
        [Range(0f, 1f)] [SerializeField] private float uiVolume = 1f;
        [SerializeField] private bool muted;
        [SerializeField] private bool musicEnabled = true;

        private readonly List<PooledVoice> _pool = new List<PooledVoice>(OneShotVoices); // AUD-FIX: 48 (AudioEngine.Voices.cs)
        private readonly List<PooledLoopSlot> _loopPool = new List<PooledLoopSlot>(DefaultLoopPoolSize);
        private readonly List<SampleLoop> _loops = new List<SampleLoop>(DefaultLoopPoolSize);
        private readonly Dictionary<Bus, AudioMixerGroup> _busGroups = new Dictionary<Bus, AudioMixerGroup>();
        private readonly Dictionary<AudioSnapshotKind, AudioMixerSnapshot> _snapshots = new Dictionary<AudioSnapshotKind, AudioMixerSnapshot>();
        private readonly AudioMixerSnapshot[] _transitionSnapshots = new AudioMixerSnapshot[1];
        private readonly float[] _transitionWeights = { 1f };

        private AudioSource _uiSource;
        private HitSoundBank _hitBank;
        private AudioClip _proceduralTinnitusClip;
        private AnimationCurve _flatRolloffCurve;
        private SampleBank _bank;
        private System.Random _rng = new System.Random();
        private IAudioWorldProbe _worldProbe;

        private bool _initialized;
        private bool _isolatedTestMode;
        private bool _hasExplicitListener;
        private Vector3 _explicitListenerPos;
        private Vector3 _explicitListenerFwd = Vector3.forward;
        private Vector3 _explicitListenerRight = Vector3.right;
        private Vector3 _explicitListenerUp = Vector3.up;
        private Transform _cachedListenerTransform;

        private int _maxRaycastsPerFrame = DefaultMaxRaycastsPerFrame;
        private int _raycastsThisFrame;
        private int _occlusionCursor;
        private double _nextEnvProbeTime;
        private AcousticEnvironment? _envOverride;
        private AcousticEnvironment _currentEnvironment = AcousticEnvironment.Outdoor;
        private AudioSnapshotKind _currentSnapshot = AudioSnapshotKind.Outdoor;
        private bool _isAiming;
        private bool _isUnderwater;
        private double _stunUntilTime = -1e9;
        private double _lastStunRingTime = -1e9;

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

        public VoiceLimiter Voices { get; } = new VoiceLimiter(VoiceCap); // AUD-FIX: 40 trên 48 nguồn (AudioEngine.Voices.cs)
        public int PoolSize => _pool.Count;
        public int LoopPoolSize => _loopPool.Count;
        public int TotalPooledAudioSources => _pool.Count + _loopPool.Count + (_uiSource != null ? 1 : 0);
        public int ActiveLoopCount => _loops.Count;
        public AudioMixer Mixer => audioMixer;
        public SampleLibrary Library => sampleLibrary;
        public AudioSpatialConfig SpatialConfig => spatialConfig;
        public bool IsMuted => muted;
        public bool IsMusicEnabled => musicEnabled;
        public AcousticEnvironment CurrentEnvironment => _currentEnvironment;
        public AudioSnapshotKind CurrentSnapshot => _currentSnapshot;
        public bool IsAiming => _isAiming;
        public bool IsUnderwater => _isUnderwater;
        public bool IsStunned => Clock() < _stunUntilTime;
        public int LastTickRaycastCount { get; private set; }

        public int MaxRaycastsPerFrame
        {
            get => _maxRaycastsPerFrame;
            set => _maxRaycastsPerFrame = Mathf.Clamp(value, 1, 64);
        }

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

        public Vector3 ListenerForward
        {
            get
            {
                if (_hasExplicitListener)
                {
                    return _explicitListenerFwd;
                }

                Transform t = ResolveListenerTransform();
                return t != null ? t.forward : Vector3.forward;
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

        public Vector3 ListenerUp
        {
            get
            {
                if (_hasExplicitListener)
                {
                    return _explicitListenerUp;
                }

                Transform t = ResolveListenerTransform();
                return t != null ? t.up : Vector3.up;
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

            if (_proceduralTinnitusClip != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(_proceduralTinnitusClip);
                }
                else
                {
                    DestroyImmediate(_proceduralTinnitusClip);
                }

                _proceduralTinnitusClip = null;
            }
        }

        private void Update()
        {
            double now = Clock();
            float dt = Time.unscaledDeltaTime;
            Tick(now, dt);
        }

        /// <summary>
        /// Advances voice pruning, SampleLoop smoothing, budgeted occlusion raycasts,
        /// environment probing, and mixer snapshot selection (also callable directly from EditMode tests).
        /// </summary>
        public void Tick(double now, float dt)
        {
            TickGunFoley(now); // AUD-GUNS: thao tác súng theo lịch (AudioEngine.Guns.cs)
            HurtFeelTick(now); // W23: nhịp tim khi máu thấp (AudioEngine.HurtFeel.cs)
            MusicTick(now, dt); // A10: nhạc nền trận (AudioEngine.Music.cs)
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

            _raycastsThisFrame = 0;

            if (_envOverride.HasValue)
            {
                _currentEnvironment = _envOverride.Value;
            }
            else if (_worldProbe != null && now >= _nextEnvProbeTime)
            {
                const int envProbeCost = 5;
                if (_raycastsThisFrame + envProbeCost <= _maxRaycastsPerFrame)
                {
                    float roofDist = spatialConfig != null ? spatialConfig.roofProbeDistance : 14f;
                    float wallDist = spatialConfig != null ? spatialConfig.wallProbeDistance : 12f;
                    float interval = spatialConfig != null ? spatialConfig.environmentProbeInterval : 0.15f;
                    _currentEnvironment = _worldProbe.ProbeEnvironment(ListenerPosition, roofDist, wallDist);
                    _raycastsThisFrame += envProbeCost;
                    _nextEnvProbeTime = now + interval;
                }
            }

            MixTick(now, dt); // AUD-MIX (AudioEngine.Mix.cs): dò ô K6 trước khi che khuất lấy hết ngân sách tia
            SuppressionTick(now, dt); // B-GUN-7 (AudioEngine.Suppression.cs): hệ số giảm âm thế giới khi bị áp chế
            UpdateOcclusionRoundRobin();

            Vector3 listenerPos = ListenerPosition;
            Vector3 listenerFwd = ListenerForward;
            Vector3 listenerRight = ListenerRight;
            Vector3 listenerUp = ListenerUp;

            for (int i = 0; i < _pool.Count; i++)
            {
                PooledVoice v = _pool[i];
                if (!v.Active || !v.IsPositional)
                {
                    continue;
                }

                UpdateVoiceSpatial(v, listenerPos, listenerFwd, listenerRight, listenerUp, dt);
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

            SelfGunTick(now); // AUD-P0-FIX (AudioEngine.SelfGun.cs): trả nguồn kênh riêng súng mình
            OvTickVoices(now, dt); // AUD-OVERHAUL (AudioEngine.Overhaul.cs): thu hồi voice dưới −50 dBFS
            FixTickVoices(now, dt); // AUD-FIX (AudioEngine.Voices.cs): mờ dần voice bị thay trong chuỗi cùng nguồn
            UpdateMixerSnapshot(now);
            LastTickRaycastCount = _raycastsThisFrame;
        }

        public void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            if (spatialConfig == null)
            {
                spatialConfig = Resources.Load<AudioSpatialConfig>(AudioDefaults.SpatialConfigResourcePath);
            }

            if (sampleLibrary == null)
            {
                sampleLibrary = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            }

            if (audioMixer == null && spatialConfig != null)
            {
                audioMixer = spatialConfig.mixer;
            }

            if (audioMixer == null && sampleLibrary != null)
            {
                audioMixer = sampleLibrary.mixer;
            }

            if (audioMixer == null)
            {
                audioMixer = Resources.Load<AudioMixer>(AudioDefaults.MixerResourcePath);
            }

            if (spatialConfig != null)
            {
                _maxRaycastsPerFrame = Mathf.Clamp(spatialConfig.maxRaycastsPerFrame, 1, 64);
            }

            if (_flatRolloffCurve == null)
            {
                _flatRolloffCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 1f));
            }

            if (_worldProbe == null)
            {
                _worldProbe = new PhysicsAudioWorldProbe();
            }

            _bank = new SampleBank(_rng);
            if (sampleLibrary != null)
            {
                _bank.LoadFromLibrary(sampleLibrary);
            }

            CacheMixerGroups();
            CacheMixerSnapshots();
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

        public void InitializeForTesting(SampleLibrary library, AudioMixer mixer = null, System.Random rng = null, AudioSpatialConfig config = null)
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

            if (config != null)
            {
                spatialConfig = config;
            }

            _initialized = false;
            DestroyPooledObjects();
            Voices.Clear();
            _loops.Clear();
            _raycastsThisFrame = 0;
            _occlusionCursor = 0;
            _nextEnvProbeTime = 0;
            _envOverride = null;
            _currentEnvironment = AcousticEnvironment.Outdoor;
            _currentSnapshot = AudioSnapshotKind.Outdoor;
            _isAiming = false;
            _isUnderwater = false;
            _stunUntilTime = -1e9;
            LastTickRaycastCount = 0;
            EnsureInitialized();
        }

        public void SetWorldProbe(IAudioWorldProbe probe)
        {
            _worldProbe = probe;
        }

        public void SetEnvironmentOverride(AcousticEnvironment? environment)
        {
            _envOverride = environment;
            if (environment.HasValue)
            {
                _currentEnvironment = environment.Value;
                UpdateMixerSnapshot(Clock());
            }
        }

        public void SetListener(Vector3 position, Vector3 right)
        {
            Vector3 safeRight = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
            Vector3 safeFwd = Vector3.Cross(safeRight, Vector3.up);
            if (safeFwd.sqrMagnitude < 1e-6f)
            {
                safeFwd = Vector3.forward;
            }
            else
            {
                safeFwd.Normalize();
            }

            SetListener(position, safeFwd, safeRight, Vector3.up);
        }

        public void SetListener(Vector3 position, Vector3 forward, Vector3 right, Vector3 up)
        {
            _hasExplicitListener = true;
            _explicitListenerPos = position;
            _explicitListenerFwd = forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
            _explicitListenerRight = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
            _explicitListenerUp = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
        }

        public void ClearExplicitListener()
        {
            _hasExplicitListener = false;
        }

        public void SetAiming(bool aiming)
        {
            if (_isAiming == aiming)
            {
                return;
            }

            _isAiming = aiming;
            UpdateMixerSnapshot(Clock());
        }

        public void SetUnderwater(bool underwater)
        {
            if (_isUnderwater == underwater)
            {
                return;
            }

            _isUnderwater = underwater;
            UpdateMixerSnapshot(Clock());
        }

        /// <summary>
        /// Activates stunned lowpass snapshot and plays tinnitus ringing ("tinnitus" sample if present,
        /// otherwise a cached procedural ringing clip on the UI bus so it cuts through world muffling).
        /// </summary>
        public void TriggerStun(float durationSeconds = 3f, float strength = 1f)
        {
            EnsureInitialized();
            double now = Clock();
            float dur = Mathf.Clamp(durationSeconds, 0.25f, 15f);
            float str = Mathf.Clamp01(strength);
            _stunUntilTime = Math.Max(_stunUntilTime, now + dur);
            UpdateMixerSnapshot(now);

            if (muted || str <= 0.02f)
            {
                return;
            }

            if (now - _lastStunRingTime < 0.35)
            {
                return;
            }
            if (!MixAllowTinnitus()) return; // AUD-MIX: tuỳ chọn tắt ù tai (AudioEngine.Mix.cs)

            _lastStunRingTime = now;
            AudioClip clip = _bank != null ? _bank.Pick("tinnitus") : null;
            if (clip == null)
            {
                clip = GetOrCreateProceduralTinnitusClip();
            }

            if (clip != null)
            {
                PlayUiClip(clip, 0.28f * str * Mathf.Clamp01(sfxVolume), 1f);
            }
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
                    weaponsVolume = clamped;
                    voiceVolume = clamped;
                    ApplyBusVolume(Bus.Weapons);
                    ApplyBusVolume(Bus.Voice);
                    break;
                case Bus.Weapons:
                    weaponsVolume = clamped;
                    break;
                case Bus.Voice:
                    voiceVolume = clamped;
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
                case Bus.Weapons: return weaponsVolume;
                case Bus.Voice: return voiceVolume;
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
            weaponsVolume = sfxVolume;
            voiceVolume = sfxVolume;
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
            if (_busGroups.TryGetValue(bus, out AudioMixerGroup group))
            {
                return group;
            }

            if ((bus == Bus.Weapons || bus == Bus.Voice) && _busGroups.TryGetValue(Bus.Sfx, out AudioMixerGroup fallbackSfx))
            {
                return fallbackSfx;
            }

            return null;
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

            return PlayClipInternal(
                clip,
                position,
                volume,
                bus,
                rate,
                priority,
                hearing,
                delay,
                useGunshotCurve: false,
                useDistantCutoff: false,
                refDistance: 20f);
        }

        /// <summary>
        /// Plays a gunshot with speed-of-sound delay (d / 343 m/s), distant sample variant (> 150 m),
        /// directional &amp; occlusion filtering, and outdoor/distant echo tail on the Weapons bus.
        /// </summary>
        public bool PlayGunshot(
            string weaponId,
            Vector3? position,
            bool isLocal,
            bool suppressed = false,
            string weaponClass = null,
            float volume = 1f)
        {
            EnsureInitialized();
            if (TryPlayLayeredGunshot(weaponId, position, isLocal, suppressed, weaponClass, volume, out bool layered)) return layered; // AUD-GUNS: AudioEngine.Guns.cs

            string wId = weaponId ?? string.Empty;
            string cls = !string.IsNullOrEmpty(weaponClass) ? weaponClass : InferWeaponClass(wId);
            float baseRange = GunshotRangeForClass(cls);
            float hearing = suppressed ? baseRange * 0.25f : baseRange;
            if (isLocal)
            {
                position = null;
            }

            float dist3D = position.HasValue ? AudioMath.Distance3D(position.Value, ListenerPosition) : 0f;
            if (position.HasValue && dist3D >= hearing)
            {
                return true;
            }

            bool useDistant = !isLocal && !suppressed && dist3D > AudioDefaults.DistantGunshotThreshold;
            float delay = (!isLocal && position.HasValue && UseSpeedOfSoundDelay())
                ? AudioMath.SpeedOfSoundDelay(dist3D)
                : 0f;

            AudioClip clip = PickGunshotClip(wId, cls, suppressed, useDistant, out bool pickedDistantSample);
            if (clip == null)
            {
                return false;
            }

            float shotVolume = volume * (suppressed ? 0.52f : 1f);
            VoicePriority prio = isLocal
                ? VoicePriority.Self
                : (dist3D > VoiceLimiter.DISTANT_GUNFIRE ? VoicePriority.Distant : VoicePriority.Combat);

            bool played = PlayClipInternal(
                clip,
                position,
                shotVolume,
                Bus.Weapons,
                rate: null,
                priority: prio,
                hearing: hearing,
                delay: delay,
                useGunshotCurve: !isLocal,
                useDistantCutoff: !isLocal && (!pickedDistantSample || useDistant),
                refDistance: 32f);
            if (played) MixGunshotReflections(clip, position, shotVolume, delay, isLocal, suppressed, dist3D); // AUD-MIX

            // Add outdoor / distant echo tail when unsuppressed
            if (played && !suppressed && (dist3D > 45f || (isLocal && _currentEnvironment == AcousticEnvironment.Outdoor)))
            {
                AudioClip tailClip = PickDistantGunshotClip(wId, cls); // AUD-OVERHAUL: không còn lùi về explosion_far
                if (tailClip != null)
                {
                    float tailVol = shotVolume * (isLocal ? 0.24f : (pickedDistantSample ? 0.28f : 0.42f));
                    float tailDelay = delay + (isLocal ? 0.16f : 0.22f + Mathf.Min(0.25f, dist3D * 0.0008f));
                    PlayClipInternal(
                        tailClip,
                        position,
                        tailVol,
                        Bus.Weapons,
                        rate: AudioMath.RandomPitch(_rng) * 0.92f,
                        priority: VoicePriority.Distant,
                        hearing: hearing,
                        delay: tailDelay,
                        useGunshotCurve: position.HasValue,
                        useDistantCutoff: true,
                        refDistance: 40f,
                        maxCutoffOverride: 1500f);
                }
            }

            return played;
        }

        /// <summary>
        /// Plays an explosion (frag, mine, shell, flash, smoke) with speed-of-sound delay,
        /// distant variant (> 120 m), echo tail, debris, and close stun/tinnitus.
        /// </summary>
        /// <summary>AUD-OVERHAUL: mẫu nổ xa (một voice) và mẫu vọng của nổ gần.</summary>
        public const string ExplosionFarClip = "explosion_far_251401";
        public const string ExplosionEchoClip = "explosion_far_475780";
        /// <summary>Nổ gần: một mẫu (explosion_frag_609588 mỏng, nhỏ hơn 5 dB, bỏ) và hạ 2 dB để không át súng mình (bảng Mix/MixBalance.cs).</summary>
        public const string ExplosionNearClip = "explosion_frag_530163";
        public const float ExplosionNearGain = 0.8f;

        public bool PlayExplosion(Vector3 position, string kind = "frag", float volume = 1f)
        {
            EnsureInitialized();

            float dist3D = AudioMath.Distance3D(position, ListenerPosition);
            float hearing = AudioDefaults.DefaultExplosionHearing;
            if (dist3D >= hearing)
            {
                return true;
            }

            float delay = UseSpeedOfSoundDelay() ? AudioMath.SpeedOfSoundDelay(dist3D) : 0f;
            string k = string.IsNullOrEmpty(kind) ? "frag" : kind;
            DuckMusic(TenTides.Core.Audio.MusicPlan.BlastDuckSeconds(dist3D, k)); // A10: hạ nhạc khi nổ gần (AudioEngine.Music.cs)

            if (k != "flash" && k != "smoke" && TenTides.Core.Combat.WaterImpact.Submerged(position.y)) return PlayUnderwaterBlast(position, volume);

            if (string.Equals(k, "flash", StringComparison.OrdinalIgnoreCase))
            {
                AudioClip flashClip = _bank.Pick("flashbang");
                if (flashClip == null)
                {
                    return false;
                }

                bool ok = PlayClipInternal(flashClip, position, volume, Bus.Sfx, null, VoicePriority.Vital, 450f, delay, useGunshotCurve: true, useDistantCutoff: true, refDistance: 25f);
                if (dist3D < 18f)
                {
                    float str = Mathf.Clamp01(1f - dist3D / 20f);
                    TriggerStun(3.0f * str + 0.8f, str);
                }
                return ok;
            }

            if (string.Equals(k, "smoke", StringComparison.OrdinalIgnoreCase))
            {
                return PlaySample("smoke_hiss", position, volume * 0.7f, Bus.Sfx, null, null, VoicePriority.Combat, 80f, delay);
            }

            // AUD-OVERHAUL: nổ xa chỉ MỘT voice (explosion_far_251401, đã có vọng sẵn trong bản ghi); trước đây phát thêm bản vọng
            // explosion_far 4–6 s nữa nên mỗi vụ nổ xa giữ 2 voice cả 6 s ở âm lượng 0,01–0,14 (đo trong trận: 17/25 voice).
            // Nổ gần: nổ + vọng (explosion_far_475780, rền trầm) + mảnh vụn; cả ba thuộc nhóm ngân sách Explosion (≤ 4 voice).
            bool isFar = dist3D > AudioDefaults.DistantExplosionThreshold;
            AudioClip blastClip = isFar
                ? (_bank.PickNamed("explosion_far", ExplosionFarClip) ?? _bank.Pick("explosion_far"))
                : (_bank.PickNamed("explosion_frag", ExplosionNearClip) ?? _bank.Pick("explosion_frag") ?? _bank.Pick("explosion_far"));
            if (blastClip == null)
            {
                return false;
            }

            bool played;
            _ovExplosionPending = true;
            try
            {
                played = PlayClipInternal(
                    blastClip,
                    position,
                    volume * (isFar ? 1f : ExplosionNearGain),
                    Bus.Sfx,
                    rate: AudioMath.RandomPitch(_rng) * 0.97f,
                    priority: dist3D < 40f ? VoicePriority.Vital : VoicePriority.Combat,
                    hearing: hearing,
                    delay: delay,
                    useGunshotCurve: true,
                    useDistantCutoff: true,
                    refDistance: 28f);

                AudioClip echoClip = isFar ? null : (_bank.PickNamed("explosion_far", ExplosionEchoClip) ?? _bank.Pick("explosion_far"));
                if (played && echoClip != null)
                {
                    float tailDelay = delay + 0.18f + Mathf.Min(0.35f, dist3D * 0.0012f);
                    PlayClipInternal(
                        echoClip,
                        position,
                        volume * 0.48f,
                        Bus.Sfx,
                        rate: 0.86f,
                        priority: VoicePriority.Distant,
                        hearing: hearing,
                        delay: tailDelay,
                        useGunshotCurve: true,
                        useDistantCutoff: true,
                        refDistance: 40f,
                        maxCutoffOverride: 1350f);
                }

                // Close debris & ear ringing
                if (played && dist3D < 40f)
                {
                    PlaySample("explosion_debris", position, volume * 0.55f, Bus.Sfx, null, null, VoicePriority.Combat, 55f, delay + 0.15f);
                }
            }
            finally
            {
                _ovExplosionPending = false;
            }

            if (dist3D < 8f)
            {
                float str = Mathf.Clamp01(1f - dist3D / 9f);
                TriggerStun(2.8f * str + 0.6f, str);
            }

            return played;
        }

        public bool PlayBulletWhiz(Vector3 closestPoint, float missDistance, float delaySeconds, bool supersonic)
        {
            if (TryPlayLegacyWhiz(closestPoint, missDistance, delaySeconds, supersonic, out bool flyby)) return flyby; // AUD-GUNS
            if (!supersonic || missDistance > 12f)
            {
                return false;
            }

            float vol = Mathf.Clamp01(1f - missDistance / 12f) * 0.75f;
            return PlaySample("bullet_crack", closestPoint, vol, Bus.Weapons, null, null, VoicePriority.Vital, 30f, Mathf.Max(0f, delaySeconds));
        }

        public bool PlayImpact(Vector3 position, string surfaceGroup)
        {
            string group = string.IsNullOrEmpty(surfaceGroup) ? "impact_concrete" : surfaceGroup;
            _ovImpactPending = true; // AUD-OVERHAUL: nhóm ngân sách Impact
            try
            {
                return PlaySample(group, position, 0.55f, Bus.Sfx, null, null, VoicePriority.Combat, 60f, 0f);
            }
            finally
            {
                _ovImpactPending = false;
            }
        }

        /// <summary>
        /// Phát tiếng sấm trễ theo khoảng cách (tốc độ âm thanh 343 m/s) từ nhóm âm thanh one_thunder.
        /// </summary>
        public bool PlayThunder(Vector3 position, float distanceMeters, float volume = 1f)
        {
            EnsureInitialized();

            AudioClip clip = _bank.Pick("one_thunder") ?? _bank.Pick("explosion_far");
            if (clip == null)
            {
                return false;
            }

            float dist = Mathf.Max(0f, distanceMeters);
            float delay = dist / AudioMath.SpeedOfSound;
            float rate = AudioMath.RandomPitch(_rng) * (dist > 300f ? 0.90f : 0.97f);
            float maxCutoff = dist > 300f ? 1400f : AudioMath.UnfilteredCutoffHz;

            return PlayClipInternal(
                clip,
                position,
                volume,
                Bus.Sfx,
                rate: rate,
                priority: VoicePriority.Vital,
                hearing: 2000f,
                delay: delay,
                useGunshotCurve: true,
                useDistantCutoff: true,
                refDistance: 220f,
                maxCutoffOverride: maxCutoff);
        }

        /// <summary>
        /// Phát tiếng dấu trúng / xác nhận hạ (tổng hợp bằng code, bus UI, 2D như web).
        /// TS: apps/client/src/game/sound/guns.ts dòng 1142–1195
        /// </summary>
        public bool PlayHitFeedback(HitSoundKind kind)
        {
            EnsureInitialized();
            if (muted)
            {
                return true;
            }

            AudioClip clip = (_hitBank ?? (_hitBank = new HitSoundBank())).Get(kind);
            HitSoundGate.TakePending(out float hitRate, out float hitGain); // W23: chuỗi hạ cao/to dần, bắn dồn nhỏ bớt
            return PlayClipInternal(
                clip,
                null,
                hitGain,
                Bus.Ui,
                rate: hitRate,
                priority: VoicePriority.Self,
                hearing: AudioDefaults.DefaultHearing,
                delay: 0f,
                useGunshotCurve: false,
                useDistantCutoff: false,
                refDistance: 20f);
        }

        /// <summary>
        /// Mình bị trúng đạn: tiếng va chạm đục + thụp trầm (và tiếng giáp nếu giáp đỡ), phát có hướng từ gốc đòn
        /// (`sourceUnityPos` là vị trí thế giới Unity của người bắn); không biết gốc thì phát 2D.
        /// TS: apps/client/src/game/sound/guns.ts dòng 1219 (playHurt), 1231 (playArmorHit), battle/Shooter.tsx dòng 419–424
        /// </summary>
        public bool PlayHurt(Vector3? sourceUnityPos, bool armor, double amount = -1.0)
        {
            EnsureInitialized();
            if (muted)
            {
                return true;
            }

            PlayHurtFeel(amount, armor); // W23: ping sát tai + ù tai khi bị bắn đầu (AudioEngine.HurtFeel.cs)

            Vector3? pos = null;
            if (sourceUnityPos.HasValue && HurtDirection.TryGetVirtualSource(ListenerPosition, sourceUnityPos.Value, out Vector3 virt))
            {
                pos = virt;
            }

            HitSoundBank bank = _hitBank ?? (_hitBank = new HitSoundBank());
            bool ok = PlayClipInternal(
                bank.Get(HitSoundKind.Hurt),
                pos,
                1f,
                Bus.Sfx,
                rate: AudioMath.RandomPitch(_rng),
                priority: VoicePriority.Self,
                hearing: 60f,
                delay: 0f,
                useGunshotCurve: false,
                useDistantCutoff: false,
                refDistance: 2f);
            if (armor)
            {
                PlayClipInternal(
                    bank.Get(HitSoundKind.ArmorHit),
                    pos,
                    1f,
                    Bus.Sfx,
                    rate: AudioMath.RandomPitch(_rng),
                    priority: VoicePriority.Self,
                    hearing: 60f,
                    delay: 0f,
                    useGunshotCurve: false,
                    useDistantCutoff: false,
                    refDistance: 2f);
            }

            return ok;
        }

        /// <summary>Creates a looping sample player from the preallocated loop pool (zero Instantiate).</summary>
        public SampleLoop CreateLoop(string group, Bus bus = Bus.Sfx, IReadOnlyList<int> ids = null)
        {
            EnsureInitialized();
            AudioClip clip = _bank.Pick(group, ids);
            if (clip == null)
            {
                return null;
            }

            PooledLoopSlot slot = AcquireLoopSlot();
            if (slot == null)
            {
                return null;
            }

            slot.InUse = true;
            var loop = new SampleLoop(
                this,
                slot.Source,
                slot.LowPass,
                slot.ItdFilter,
                clip,
                bus,
                GetMixerGroup(bus),
                (float)_rng.NextDouble(),
                l =>
                {
                    slot.InUse = false;
                    _loops.Remove(l);
                });
            _loops.Add(loop);
            return loop;
        }

        /// <summary>Returns the pooled one-shot AudioSources for diagnostics and tests.</summary>
        public IReadOnlyList<AudioSource> GetPoolSources()
        {
            var list = new AudioSource[_pool.Count];
            for (int i = 0; i < _pool.Count; i++)
            {
                list[i] = _pool[i].Source;
            }

            return list;
        }

        internal bool ShouldApplyItd(float distance, float rightDot)
        {
            if (spatialConfig != null && !spatialConfig.enableDirectionalItd)
            {
                return false;
            }

            float maxDist = spatialConfig != null ? spatialConfig.itdMaxDistance : 55f;
            return distance > 0.25f && distance < maxDist && Mathf.Abs(rightDot) > 0.05f;
        }

        private bool UseSpeedOfSoundDelay()
        {
            return spatialConfig == null || spatialConfig.enableDistantSpeedOfSound;
        }

        private bool PlayClipInternal(
            AudioClip clip,
            Vector3? position,
            float volume,
            Bus bus,
            float? rate,
            VoicePriority? priority,
            float hearing,
            float delay,
            bool useGunshotCurve,
            bool useDistantCutoff,
            float refDistance,
            float maxCutoffOverride = AudioMath.UnfilteredCutoffHz)
        {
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
            float resQ = 1f;
            float itdSec = 0f;
            float occlusionLoss = 0f;
            float? dist = null;

            if (position.HasValue)
            {
                Vector3 listenerPos = ListenerPosition;
                Vector3 listenerFwd = ListenerForward;
                Vector3 listenerRight = ListenerRight;
                Vector3 listenerUp = ListenerUp;

                float d = useGunshotCurve
                    ? AudioMath.Distance3D(position.Value, listenerPos)
                    : AudioMath.Distance(position.Value, listenerPos);
                if (d > hearing)
                {
                    return true;
                }

                dist = d;
                float distGain = useGunshotCurve
                    ? AudioMath.GunshotDistanceGain(d, hearing, refDistance)
                    : AudioMath.DistanceGain(d, hearing);

                pan = AudioMath.StereoPan(position.Value, listenerPos, listenerRight);
                AudioMath.ComputeDirectionalDots(position.Value, listenerPos, listenerFwd, listenerRight, listenerUp, out float frontDot, out float rightDot, out float upDot);

                float dirGain = AudioMath.DirectionalGainFactor(frontDot, upDot);
                if (_worldProbe != null && d > 1.5f) occlusionLoss = OcclusionAtSpawn(listenerPos, position.Value); // AUD-FIX (AudioEngine.Occlusion.cs)

                float occGain = AudioMath.OcclusionGain(occlusionLoss);
                gain *= distGain * dirGain * occGain;
                cutoff = Mathf.Min(
                    maxCutoffOverride,
                    AudioMath.CombinedCutoffHz(d, frontDot, upDot, occlusionLoss, useDistantCutoff));
                resQ = AudioMath.DirectionalResonanceQ(upDot);
                itdSec = ShouldApplyItd(d, rightDot) ? AudioMath.ComputeItdSeconds(rightDot) : 0f;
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
            if (SelfGunTryPlay(clip, gain, pan, cutoff, pitch, delay, bus, prio, now)) return true; // AUD-P0-FIX (AudioEngine.SelfGun.cs): súng mình ở kênh riêng
            if (!MixAdmit(bus, dist, ref prio, ref volume, ref gain, now, delay)) return true; // AUD-MIX (AudioEngine.Mix.cs)
            if (!OvAdmit(clip, bus, prio, gain, now)) return true; // AUD-OVERHAUL (AudioEngine.Overhaul.cs): ngưỡng nghe + ngân sách nhóm
            Admission admission = Voices.Admit(prio, gain, now);
            if (!admission.Ok)
            {
                FixDiagRejected(prio); // AUD-FIX (AudioEngine.Diagnostics.cs)
                return true;
            }

            PooledVoice victimVoice = admission.Victim as PooledVoice;
            PooledVoice slot = FixAcquireSlot(victimVoice); // AUD-FIX: còn nguồn dự phòng thì nạn nhân mờ dần thay vì Stop()
            if (slot == null)
            {
                FixDiagRejected(prio); // AUD-FIX
                return true;
            }

            // AUD-FIX: cướp (dừng voice bị cướp) TRƯỚC khi dựng lại nguồn. Trước đây Add chạy sau Play nên Kill() của nạn nhân
            // (chính là `slot`) tắt luôn tiếng vừa phát: mọi lần cướp đều thành im lặng.
            FixDiagAdmitted(prio, victimVoice);
            Voices.Add(slot, slot == victimVoice ? admission.Victim : null);

            double duration = clip.length / Math.Max(0.1, Math.Abs(pitch));
            double safeDelay = Math.Max(0f, delay);
            slot.Activate(
                prio,
                gain,
                now + safeDelay,
                duration,
                safeDelay > 0.0,
                position.HasValue,
                position ?? Vector3.zero,
                volume,
                hearing,
                useGunshotCurve,
                useDistantCutoff,
                refDistance);
            slot.OcclusionLoss = occlusionLoss;
            slot.TargetGain = gain;
            slot.TargetPan = pan;
            slot.TargetCutoff = cutoff;
            slot.TargetResonanceQ = resQ;
            slot.TargetItdSeconds = itdSec;

            AudioSource src = slot.Source;
            src.gameObject.SetActive(true);
            if (position.HasValue)
            {
                src.transform.position = position.Value;
                src.spatialBlend = 1f;
            }
            else
            {
                src.transform.localPosition = Vector3.zero;
                src.spatialBlend = 0f;
            }

            src.clip = clip;
            src.volume = gain;
            src.pitch = pitch;
            src.panStereo = pan;
            src.loop = false;
            src.outputAudioMixerGroup = GetMixerGroup(bus);
            SuppressionMark(slot, bus); // B-GUN-7 (AudioEngine.Suppression.cs)

            if (slot.LowPass != null)
            {
                slot.LowPass.cutoffFrequency = cutoff;
                slot.LowPass.lowpassResonanceQ = resQ;
            }

            if (slot.ItdFilter != null)
            {
                bool wantItd = position.HasValue && Mathf.Abs(itdSec) > 1e-5f;
                slot.ItdFilter.enabled = wantItd;
                if (wantItd)
                {
                    slot.ItdFilter.SetItdSeconds(itdSec);
                }
            }

            GunHookBeforePlay(slot); // AUD-GUNS: lớp phụ tiếng súng (AudioEngine.Guns.cs)
            FixBeforePlay(slot, prio, now); // AUD-FIX (AudioEngine.Voices.cs): ưu tiên Unity, chuỗi cùng nguồn, bỏ đoạn im đầu
            OvBeforePlay(slot); // AUD-OVERHAUL (AudioEngine.Overhaul.cs)
            if (safeDelay > 0.0)
            {
                src.PlayDelayed((float)safeDelay);
            }
            else
            {
                src.Play();
            }

            return true;
        }

        private void UpdateOcclusionRoundRobin()
        {
            if (_worldProbe == null || _raycastsThisFrame >= _maxRaycastsPerFrame)
            {
                return;
            }

            int oneShotCount = _pool.Count;
            int loopCount = _loops.Count;
            int total = oneShotCount + loopCount;
            if (total <= 0)
            {
                return;
            }

            Vector3 listenerPos = ListenerPosition;
            int checkedCount = 0;
            while (checkedCount < total && _raycastsThisFrame < _maxRaycastsPerFrame)
            {
                int idx = (_occlusionCursor + checkedCount) % total;
                checkedCount++;

                if (idx < oneShotCount)
                {
                    PooledVoice v = _pool[idx];
                    if (v.Active && v.IsPositional)
                    {
                        OcclusionRefresh(v, listenerPos); // AUD-FIX: hết tia thì giữ giá trị cũ (AudioEngine.Occlusion.cs)
                        _raycastsThisFrame++;
                    }
                }
                else
                {
                    SampleLoop loop = _loops[idx - oneShotCount];
                    if (loop != null && loop.IsPositional)
                    {
                        if (_worldProbe.TryMeasureOcclusionLoss(listenerPos, loop.WorldPosition, out float loss)) loop.SetOcclusionLoss(loss); // AUD-FIX
                        _raycastsThisFrame++;
                    }
                }
            }

            _occlusionCursor = (_occlusionCursor + checkedCount) % total;
        }

        private void UpdateVoiceSpatial(
            PooledVoice v,
            Vector3 listenerPos,
            Vector3 listenerFwd,
            Vector3 listenerRight,
            Vector3 listenerUp,
            float dt)
        {
            float d = v.UseGunshotCurve
                ? AudioMath.Distance3D(v.WorldPosition, listenerPos)
                : AudioMath.Distance(v.WorldPosition, listenerPos);

            float distGain = v.UseGunshotCurve
                ? AudioMath.GunshotDistanceGain(d, v.HearingRange, v.RefDistance)
                : AudioMath.DistanceGain(d, v.HearingRange);

            AudioMath.ComputeDirectionalDots(v.WorldPosition, listenerPos, listenerFwd, listenerRight, listenerUp, out float frontDot, out float rightDot, out float upDot);
            float dirGain = AudioMath.DirectionalGainFactor(frontDot, upDot);
            float occLoss = OcclusionSmooth(v, dt, out float occGain); // AUD-FIX: che khuất làm mượt τ 0,1 s + trễ ngưỡng (AudioEngine.Occlusion.cs)

            v.TargetGain = v.BaseVolume * distGain * dirGain * occGain * SuppressionFactor(v); // B-GUN-7 (AudioEngine.Suppression.cs)
            v.TargetPan = AudioMath.StereoPan(v.WorldPosition, listenerPos, listenerRight);
            v.TargetCutoff = AudioMath.CombinedCutoffHz(d, frontDot, upDot, occLoss, v.UseDistantCutoff);
            v.TargetResonanceQ = AudioMath.DirectionalResonanceQ(upDot);
            if (v.Category == Mix.VoiceCategory.Footstep) FootstepShape(v, occLoss); // W29 (AudioEngine.Footsteps.cs)
            v.TargetItdSeconds = ShouldApplyItd(d, rightDot) ? AudioMath.ComputeItdSeconds(rightDot) : 0f;

            float smooth = dt > 0f ? 1f - Mathf.Exp(-dt / 0.08f) : 1f;
            AudioSource src = v.Source;
            if (src != null)
            {
                src.volume = Mathf.Lerp(src.volume, v.TargetGain, smooth);
                src.panStereo = Mathf.Lerp(src.panStereo, v.TargetPan, smooth);
            }

            if (v.LowPass != null)
            {
                v.LowPass.cutoffFrequency = Mathf.Lerp(v.LowPass.cutoffFrequency, v.TargetCutoff, smooth);
                v.LowPass.lowpassResonanceQ = Mathf.Lerp(v.LowPass.lowpassResonanceQ, v.TargetResonanceQ, smooth);
            }

            if (v.ItdFilter != null)
            {
                bool wantItd = Mathf.Abs(v.TargetItdSeconds) > 1e-5f;
                if (v.ItdFilter.enabled != wantItd)
                {
                    v.ItdFilter.enabled = wantItd;
                }

                if (wantItd)
                {
                    v.ItdFilter.SetItdSeconds(v.TargetItdSeconds);
                }
            }
        }

        private void UpdateMixerSnapshot(double now)
        {
            bool stunned = now < _stunUntilTime;
            AudioSnapshotKind want = AudioMath.SelectMixerSnapshot(_currentEnvironment, _isAiming, stunned, _isUnderwater);
            if (want == _currentSnapshot)
            {
                return;
            }

            AudioSnapshotKind prev = _currentSnapshot;
            _currentSnapshot = want;
            if (MixOwnsSnapshots()) return; // AUD-MIX: trộn nhiều snapshot có trọng số (AudioEngine.Mix.cs)

            if (audioMixer == null || !_snapshots.TryGetValue(want, out AudioMixerSnapshot snap) || snap == null)
            {
                return;
            }

            float blend = GetBlendTimeForTransition(prev, want);
            _transitionSnapshots[0] = snap;
            _transitionWeights[0] = 1f;
            if (Application.isPlaying)
            {
                audioMixer.TransitionToSnapshots(_transitionSnapshots, _transitionWeights, blend);
            }
        }

        private float GetBlendTimeForTransition(AudioSnapshotKind from, AudioSnapshotKind to)
        {
            if (to == AudioSnapshotKind.Underwater || from == AudioSnapshotKind.Underwater)
            {
                return spatialConfig != null ? spatialConfig.underwaterBlendSeconds : 0.10f;
            }

            if (to == AudioSnapshotKind.Stunned)
            {
                return spatialConfig != null ? spatialConfig.stunEnterBlendSeconds : 0.06f;
            }

            if (from == AudioSnapshotKind.Stunned)
            {
                return spatialConfig != null ? spatialConfig.stunExitBlendSeconds : 0.80f;
            }

            bool adsToggle = (to == AudioSnapshotKind.OutdoorAds || to == AudioSnapshotKind.IndoorAds || to == AudioSnapshotKind.TunnelAds)
                || (from == AudioSnapshotKind.OutdoorAds || from == AudioSnapshotKind.IndoorAds || from == AudioSnapshotKind.TunnelAds);
            if (adsToggle)
            {
                return spatialConfig != null ? spatialConfig.adsBlendSeconds : 0.10f;
            }

            return spatialConfig != null ? spatialConfig.environmentBlendSeconds : 0.30f;
        }

        private AudioClip PickGunshotClip(string weaponId, string cls, bool suppressed, bool useDistant, out bool pickedDistantSample)
        {
            // AUD-OVERHAUL (B): mỗi khẩu đúng một mẫu thân / xa / giảm thanh (Guns/GunSampleTable.cs), không xoay vòng mẫu.
            pickedDistantSample = false;
            GunSampleChoice c = SampleChoiceFor(weaponId, cls); // AudioEngine.Mounts.cs: "hmg" có mẫu riêng
            if (suppressed)
            {
                return _bank.PickNamed(GunSampleTable.SuppressedGroup, c.SuppressedClip) ?? _bank.PickIndex(GunSampleTable.SuppressedGroup, 0);
            }

            if (useDistant)
            {
                AudioClip distClip = PickDistantGunshotClip(weaponId, cls);
                if (distClip != null)
                {
                    pickedDistantSample = true;
                    return distClip;
                }
            }

            return _bank.PickNamed(c.BodyGroup, c.BodyClip) ?? _bank.PickIndex(c.BodyGroup, 0);
        }

        private AudioClip PickDistantGunshotClip(string cls) => PickDistantGunshotClip(null, cls);

        /// <summary>Mẫu súng xa của khẩu (AUD-OVERHAUL: một mẫu cố định, không bao giờ là mẫu nổ).</summary>
        private AudioClip PickDistantGunshotClip(string weaponId, string cls)
        {
            string name = string.IsNullOrEmpty(weaponId) ? GunSampleTable.FarClipFor(cls) : SampleChoiceFor(weaponId, cls).FarClip;
            return _bank.PickNamed(GunSampleTable.FarGroup, name) ?? _bank.PickIndex(GunSampleTable.FarGroup, 0);
        }

        private static string InferWeaponClass(string weaponId)
        {
            switch (weaponId)
            {
                case "p92":
                case "deagle":
                    return "pistol";
                case "vector":
                case "ump45":
                    return "smg";
                case "s686":
                case "s1897":
                    return "shotgun";
                case "m249":
                case "dp28":
                case "minigun":
                case "hmg": // đại liên gắn xe / trực thăng / ụ súng (AudioEngine.Mounts.cs)
                    return "lmg";
                case "sks":
                    return "dmr";
                case "kar98k":
                case "awm":
                    return "sniper";
                case "rpg":
                case "launcher":
                    return "launcher";
                default:
                    return "ar";
            }
        }

        private static float GunshotRangeForClass(string cls)
        {
            switch (cls)
            {
                case "pistol":
                case "smg":
                    return 320f;
                case "shotgun":
                    return 340f;
                case "lmg":
                    return 420f;
                case "dmr":
                    return 480f;
                case "sniper":
                    return 540f;
                case "launcher":
                    return 450f;
                default:
                    return 380f;
            }
        }

        private void PlayUiClip(AudioClip clip, float gain, float pitch)
        {
            if (_uiSource == null || clip == null)
            {
                return;
            }

            _uiSource.outputAudioMixerGroup = GetMixerGroup(Bus.Ui);
            _uiSource.pitch = pitch;
            _uiSource.PlayOneShot(clip, gain);
        }

        private AudioClip GetOrCreateProceduralTinnitusClip()
        {
            if (_proceduralTinnitusClip != null)
            {
                return _proceduralTinnitusClip;
            }

            const int sampleRate = 22050;
            const float duration = 3.2f;
            int count = Mathf.FloorToInt(sampleRate * duration);
            var samples = new float[count];
            float f1 = 3850f;
            float f2 = 3856f;
            float twoPi = Mathf.PI * 2f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float attack = Mathf.Clamp01(t / 0.08f);
                float decay = Mathf.Exp(-t / 1.15f);
                float fadeEnd = t > duration - 0.25f ? Mathf.Clamp01((duration - t) / 0.25f) : 1f;
                float wave = Mathf.Sin(twoPi * f1 * t) + 0.45f * Mathf.Sin(twoPi * f2 * t) + 0.08f * Mathf.Sin(twoPi * f1 * 1.5f * t);
                samples[i] = wave * 0.22f * attack * decay * fadeEnd;
            }

            _proceduralTinnitusClip = AudioClip.Create("ProceduralTinnitus", count, 1, sampleRate, false);
            _proceduralTinnitusClip.SetData(samples, 0);
            return _proceduralTinnitusClip;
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

        private PooledLoopSlot AcquireLoopSlot()
        {
            for (int i = 0; i < _loopPool.Count; i++)
            {
                if (!_loopPool[i].InUse)
                {
                    return _loopPool[i];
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
            FixOnRelease(voice); // AUD-FIX (AudioEngine.Voices.cs)
            voice.ResetSource();
        }

        private void BuildVoicePool()
        {
            if (_pool.Count > 0)
            {
                return;
            }

            for (int i = 0; i < OneShotVoices; i++) // AUD-FIX
            {
                CreatePooledVoiceObject($"Voice_{i:00}", out AudioSource src, out AudioLowPassFilter lp, out AudioItdFilter itd);
                src.gameObject.SetActive(false);
                _pool.Add(new PooledVoice(src, lp, itd, ReleaseVoice));
            }

            for (int i = 0; i < DefaultLoopPoolSize; i++)
            {
                CreatePooledVoiceObject($"Loop_{i:00}", out AudioSource src, out AudioLowPassFilter lp, out AudioItdFilter itd);
                src.loop = true;
                src.gameObject.SetActive(false);
                _loopPool.Add(new PooledLoopSlot(src, lp, itd));
            }

            SelfGunBuild(); // AUD-P0-FIX (AudioEngine.SelfGun.cs): 14 nguồn cố định cho súng mình

            var uiGo = new GameObject("Voice_UI");
            uiGo.transform.SetParent(transform, false);
            _uiSource = uiGo.AddComponent<AudioSource>();
            _uiSource.playOnAwake = false;
            _uiSource.spatialBlend = 0f;
            _uiSource.loop = false;
            _uiSource.outputAudioMixerGroup = GetMixerGroup(Bus.Ui);
        }

        private void CreatePooledVoiceObject(
            string goName,
            out AudioSource src,
            out AudioLowPassFilter lp,
            out AudioItdFilter itd)
        {
            var go = new GameObject(goName);
            go.transform.SetParent(transform, false);
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.loop = false;
            src.dopplerLevel = 0f;
            src.minDistance = 1f;
            src.maxDistance = 1000f;
            src.rolloffMode = AudioRolloffMode.Custom;
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, _flatRolloffCurve);

            lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = AudioMath.UnfilteredCutoffHz;
            lp.lowpassResonanceQ = 1f;

            itd = go.AddComponent<AudioItdFilter>();
            itd.enabled = false;
        }

        private void DestroyPooledObjects()
        {
            SelfGunDestroy(); // AUD-P0-FIX
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].Source != null)
                {
                    DestroySafe(_pool[i].Source.gameObject);
                }
            }
            _pool.Clear();

            for (int i = 0; i < _loopPool.Count; i++)
            {
                if (_loopPool[i].Source != null)
                {
                    DestroySafe(_loopPool[i].Source.gameObject);
                }
            }
            _loopPool.Clear();

            if (_uiSource != null)
            {
                DestroySafe(_uiSource.gameObject);
                _uiSource = null;
            }
        }

        private static void DestroySafe(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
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
                    AudioMixerGroup exact = null;
                    for (int i = 0; i < matches.Length; i++)
                    {
                        if (string.Equals(matches[i].name, groupName, StringComparison.Ordinal))
                        {
                            exact = matches[i];
                            break;
                        }
                    }

                    _busGroups[bus] = exact ?? matches[0];
                }
            }
        }

        private void CacheMixerSnapshots()
        {
            _snapshots.Clear();
            if (audioMixer == null && spatialConfig == null)
            {
                return;
            }

            foreach (AudioSnapshotKind kind in Enum.GetValues(typeof(AudioSnapshotKind)))
            {
                AudioMixerSnapshot snap = spatialConfig != null ? spatialConfig.FindSnapshot(kind) : null;
                if (snap == null && audioMixer != null)
                {
                    snap = audioMixer.FindSnapshot(AudioDefaults.GetSnapshotName(kind));
                }

                if (snap != null)
                {
                    _snapshots[kind] = snap;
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
                case Bus.Weapons:
                    return AudioDefaults.BaseWeapons * weaponsVolume;
                case Bus.Voice:
                    return AudioDefaults.BaseVoice * voiceVolume;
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
            ApplyBusVolume(Bus.Weapons);
            ApplyBusVolume(Bus.Voice);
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
