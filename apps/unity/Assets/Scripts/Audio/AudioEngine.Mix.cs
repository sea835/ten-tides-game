// Lớp trộn của AudioEngine (AUD-MIX: B-AUD-12, B-AUD-13, B-AUD-15, B-PERF-3):
//  - vang theo 6 môi trường (Outdoor/Hilltop/Forest/Urban/Indoor/Tunnel) bằng trộn nhiều snapshot có trọng số, chuyển mượt;
//  - phản xạ theo môi trường chỗ bắn (dội vách phố, "ùng" trong nhà) từ ô âm học K6;
//  - cửa sổ độ to kiểu HDR + nâng ưu tiên tiếng gần; chặn đỉnh cuối −1 dBFS trên AudioListener; tuỳ chọn tắt ù tai;
//  - kênh bộ đàm (RadioChannel) trên bus Voice.
// Gắn vào AudioEngine.cs bằng 5 dòng gọi: MixTick (Tick), MixOwnsSnapshots (UpdateMixerSnapshot), MixAdmit (PlayClipInternal),
// MixGunshotReflections (PlayGunshot), MixAllowTinnitus (TriggerStun).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using TenTides.Audio.Mix;
using TenTides.Core.Audio;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        /// <summary>Phản xạ chỉ thêm cho súng người khác trong tầm này (xa hơn đã dùng mẫu súng xa có sẵn vọng).</summary>
        public const float MixReflectionMaxDistance = 150f;
        /// <summary>Số voice phản xạ tối đa cùng lúc (giữ chỗ cho tiếng chính trong 32 voice).</summary>
        public const int MixMaxReflectionVoices = 8;

        private static readonly double MixTickToMicros = 1_000_000.0 / Stopwatch.Frequency;

        private AudioMixOptions _mixOptions;
        private bool _mixOptionsIsolated;
        private readonly EnvironmentBlend _mixBlend = new EnvironmentBlend();
        private readonly LoudnessWindow _mixLoudness = new LoudnessWindow();
        private readonly AcousticCellCache _mixCells = new AcousticCellCache();
        private readonly List<ReflectionLayer> _mixLayers = new List<ReflectionLayer>(8);
        private readonly double[] _mixReflectionEnds = new double[MixMaxReflectionVoices];

        private readonly AudioMixerSnapshot[] _mixSlotSnap = new AudioMixerSnapshot[EnvironmentBlend.SlotCount];
        private AudioMixerSnapshot[] _mixUnique = Array.Empty<AudioMixerSnapshot>();
        private float[] _mixUniqueWeights = Array.Empty<float>();
        private readonly int[] _mixSlotToUnique = new int[EnvironmentBlend.SlotCount];
        private AudioMixer _mixResolvedFor;
        private bool _mixSnapsReady;
        private int _mixExtendedFound;

        private UnityAcousticMap _mixMap;
        private bool _mixMapExplicit;
        private Terrain _mixTerrain;
        private double _mixMapCheckAt;
        private double _mixTreeRefreshAt;
        private double _mixListenerCheckAt;

        // Chỗ bắn chưa có ô K6 (hết tia trong khung đó): dò bù ở MixTick khung sau, trước phần che khuất.
        private readonly Vector3[] _mixPendingProbe = new Vector3[4];
        private int _mixPendingCount;

        private MixEnv? _mixEnvOverride;
        private double[] _mixOverrideWalls;
        private MixEnv _mixEnv = MixEnv.Open;
        private Acoustic? _mixListenerK6;
        private RadioChannel _radio;

        /// <summary>Bật/tắt từng phần của lớp trộn (InitializeForTesting: tắt hết, test tự bật).</summary>
        public AudioMixOptions MixOptions
        {
            get
            {
                if (_mixOptions == null || _mixOptionsIsolated != _isolatedTestMode)
                {
                    _mixOptions = _isolatedTestMode ? AudioMixOptions.AllOff() : AudioMixOptions.Defaults();
                    _mixOptionsIsolated = _isolatedTestMode;
                }
                return _mixOptions;
            }
        }

        public EnvironmentBlend MixBlend => _mixBlend;
        public LoudnessWindow Loudness => _mixLoudness;
        public AcousticCellCache AcousticCells => _mixCells;
        /// <summary>Môi trường vang hiện tại của người nghe (đích trộn snapshot).</summary>
        public MixEnv MixEnvironment => _mixEnv;
        /// <summary>Loại ô K6 tại người nghe (null: chưa có bản đồ / chưa dò).</summary>
        public Acoustic? ListenerAcoustic => _mixListenerK6;
        /// <summary>Số snapshot Hilltop/Forest/Urban (+ADS) tìm thấy trong mixer (đủ = 6).</summary>
        public int MixExtendedSnapshots => _mixExtendedFound;
        public int MixSnapshotTransitions { get; private set; }
        public int MixReflectionsPlayed { get; private set; }
        public double MixLastTickMicros { get; private set; }

        /// <summary>
        /// Ép môi trường vang (AudioLab, test); null: tự dò. `walls`: khoảng cách vách 8 hướng dùng cho tiếng dội khi chưa có ô K6
        /// (AudioLab không có bản đồ).
        /// </summary>
        public void SetMixEnvironmentOverride(MixEnv? env, double[] walls = null)
        {
            _mixEnvOverride = env;
            _mixOverrideWalls = env.HasValue ? walls : null;
            if (env.HasValue) _mixEnv = env.Value;
        }

        /// <summary>Gắn bản đồ âm học (test hoặc hệ khác); null: tự dựng từ cảnh Unity khi đang chơi.</summary>
        public void SetAcousticMap(AcousticMap map)
        {
            _mixMapExplicit = map != null;
            _mixMap = null;
            _mixCells.SetMap(map);
        }

        /// <summary>Kênh bộ đàm (tạo khi cần, con của AudioEngine).</summary>
        public RadioChannel Radio
        {
            get
            {
                if (_radio == null)
                {
                    EnsureInitialized();
                    _radio = GetComponentInChildren<RadioChannel>(true);
                    if (_radio == null) _radio = RadioChannel.Create(this, transform);
                }
                return _radio;
            }
        }

        // ------------------------------------------------------------------ hook từ AudioEngine.cs

        /// <summary>Hook cuối Tick: dò ô K6, trộn snapshot, gắn limiter vào listener.</summary>
        private void MixTick(double now, float dt)
        {
            long t0 = Stopwatch.GetTimestamp();
            AudioMixOptions o = MixOptions;

            if (o.EnvironmentProbe) MixUpdateMap(now);
            _mixEnv = MixResolveEnvironment(now, o);
            if (o.EnvironmentProbe && _mixPendingCount > 0 && _mixCells.Map != null) MixProbePending(now);

            if (o.Snapshots && MixResolveSnapshots())
            {
                if (spatialConfig != null)
                {
                    _mixBlend.EnvironmentSeconds = spatialConfig.environmentBlendSeconds;
                    _mixBlend.AdsSeconds = spatialConfig.adsBlendSeconds;
                    _mixBlend.StunEnterSeconds = spatialConfig.stunEnterBlendSeconds;
                    _mixBlend.StunExitSeconds = spatialConfig.stunExitBlendSeconds;
                    _mixBlend.UnderwaterSeconds = spatialConfig.underwaterBlendSeconds;
                }
                bool stunned = now < _stunUntilTime;
                if (_mixBlend.Step(_mixEnv, _isAiming, stunned, _isUnderwater, dt)) MixSendWeights();
            }

            if (o.Limiter && Application.isPlaying && now >= _mixListenerCheckAt)
            {
                _mixListenerCheckAt = now + 1.0;
                MixAttachLimiters();
            }

            MixLastTickMicros = (Stopwatch.GetTimestamp() - t0) * MixTickToMicros;
        }

        /// <summary>Hook UpdateMixerSnapshot: lớp trộn tự gửi snapshot có trọng số thì bỏ chuyển snapshot đơn cũ.</summary>
        private bool MixOwnsSnapshots()
        {
            return MixOptions.Snapshots && MixResolveSnapshots();
        }

        /// <summary>
        /// Hook PlayClipInternal trước VoiceLimiter.Admit: nâng ưu tiên tiếng gần, giảm / bỏ tiếng quá nhỏ so với đỉnh 300 ms.
        /// Trả về false: bỏ tiếng (coi như đã phát, như các trường hợp lọc khác).
        /// </summary>
        private bool MixAdmit(Bus bus, float? dist, ref VoicePriority prio, ref float volume, ref float gain, double now, float delay)
        {
            AudioMixOptions o = MixOptions;
            if (!o.LoudnessWindow) return true;
            prio = MixPriority.Resolve(bus, prio, dist);
            double at = now + Math.Max(0f, delay);
            int source = _fixSourcePending; // AUD-FIX: khoá nguồn (AudioEngine.Voices.cs) để tiếng cùng nguồn không tự đè nhau
            float mul = _mixLoudness.Evaluate(prio, gain, at, source, out bool cull);
            if (cull)
            {
                FixDiagCulled(prio); // AUD-FIX (AudioEngine.Diagnostics.cs)
                return false;
            }
            if (mul < 1f)
            {
                gain *= mul;
                volume *= mul;
            }
            _mixLoudness.Register(gain, at, source);
            return true;
        }

        /// <summary>Hook PlayGunshot: thêm phản xạ theo môi trường chỗ bắn (guns.ts 6b–6c).</summary>
        private void MixGunshotReflections(AudioClip clip, Vector3? position, float shotVolume, float delay, bool isLocal, bool suppressed, float dist3D)
        {
            AudioMixOptions o = MixOptions;
            if (!o.Reflections || clip == null || muted) return;
            if (!isLocal && (!position.HasValue || dist3D > MixReflectionMaxDistance)) return;

            double now = Clock();
            Vector3 listener = ListenerPosition;
            Vector3 at = isLocal || !position.HasValue ? listener : position.Value;

            AcousticCell cell = null;
            if (o.EnvironmentProbe && _mixCells.Map != null)
            {
                int budget = Math.Max(0, _maxRaycastsPerFrame - _raycastsThisFrame);
                int before = budget;
                cell = _mixCells.TryGet(at.x, at.y, at.z, now, ref budget);
                _raycastsThisFrame += before - budget;
                if (cell == null && _mixPendingCount < _mixPendingProbe.Length) _mixPendingProbe[_mixPendingCount++] = at;
            }

            Acoustic kind;
            IReadOnlyList<double> walls = null;
            if (cell != null)
            {
                kind = cell.Kind;
                walls = cell.Walls;
            }
            else if (_mixEnvOverride.HasValue)
            {
                kind = MixEnvToAcoustic(_mixEnvOverride.Value);
                walls = _mixOverrideWalls;
            }
            else if (isLocal) kind = MixEnvToAcoustic(_mixEnv);
            else return;
            // Dò cũ thấy trong nhà / hầm tại chỗ đứng thì tiếng súng mình "ùng" dù ô K6 nói phố.
            if (isLocal && (_mixEnv == MixEnv.Indoor || _mixEnv == MixEnv.Tunnel)) kind = Acoustic.Indoor;

            Vector3 right = ListenerRight;
            Vector3 fwd = ListenerForward;
            double yaw = ReflectionPlanner.YawFromRight(right.x, right.z);
            int n = ReflectionPlanner.Plan(kind, walls, yaw, isLocal, dist3D, suppressed, _mixLayers);
            int boomSide = 0;
            float hearing = GunshotRangeForClass("ar") * 1.2f;
            for (int i = 0; i < n; i++)
            {
                ReflectionLayer layer = _mixLayers[i];
                float rate = AudioMath.RandomPitch(_rng) * layer.RateMul;
                double end = now + delay + layer.Delay + clip.length / Math.Max(0.1f, rate);
                int reserved = MixReserveReflection(now, end);
                if (reserved < 0) break;

                Vector3 pos;
                if (isLocal)
                {
                    // Nguồn ảo sát tai (1,2 m, không tốn tia che khuất) lệch theo hướng vách; "ùng" trong phòng toả hai bên.
                    float pan = layer.Boom ? ((boomSide++ & 1) == 0 ? -0.45f : 0.45f) : layer.Pan;
                    Vector3 dir = right * pan + fwd * Mathf.Sqrt(Mathf.Max(0f, 1f - pan * pan));
                    pos = listener + dir.normalized * 1.2f;
                }
                else
                {
                    pos = position.Value;
                }

                // AUD-FIX: chuỗi cùng nguồn (giữ phản xạ của 1 phát gần nhất, phát cũ mờ dần) và trả chỗ giữ khi voice hết;
                // phản xạ của súng mình là Vital để súng địch không cướp mất giữa loạt (lúc có lúc không).
                FixPrepareLayer(isLocal ? ChainLocalReflection : FixRemoteChain(at, 4), ChainCapReflection, isLocal ? 1 : FixRemoteSource(at), reserved);
                bool ok;
                try
                {
                    ok = PlayClipInternal(
                    clip,
                    pos,
                    shotVolume * layer.Gain,
                    Bus.Weapons,
                    rate: rate,
                    priority: isLocal ? VoicePriority.Vital : VoicePriority.Distant,
                    hearing: isLocal ? 60f : hearing,
                    delay: delay + layer.Delay,
                    useGunshotCurve: !isLocal,
                    useDistantCutoff: !isLocal,
                    refDistance: isLocal ? 20f : 32f,
                    maxCutoffOverride: layer.CutoffHz);
                }
                finally
                {
                    if (!FixFinishLayer()) _mixReflectionEnds[reserved] = 0; // không phát được: trả chỗ giữ ngay
                }
                if (ok) MixReflectionsPlayed++;
            }
        }

        /// <summary>Hook TriggerStun: người chơi tắt ù tai thì không phát tiếng rít (vẫn bí tiếng).</summary>
        private bool MixAllowTinnitus()
        {
            return !MixOptions.TinnitusPref || AudioMixPrefs.Tinnitus;
        }

        /// <summary>TriggerStun có phát tiếng ù tai không (theo tuỳ chọn người chơi).</summary>
        public bool TinnitusAllowed => MixAllowTinnitus();

        // ------------------------------------------------------------------ nội bộ

        private MixEnv MixResolveEnvironment(double now, AudioMixOptions o)
        {
            _mixListenerK6 = null;
            if (_mixEnvOverride.HasValue) return _mixEnvOverride.Value;
            if (_envOverride.HasValue) return MixEnvRules.FromLegacy(_envOverride.Value);
            if (o.EnvironmentProbe && _mixCells.Map != null)
            {
                Vector3 l = ListenerPosition;
                int budget = Math.Max(0, _maxRaycastsPerFrame - _raycastsThisFrame);
                int before = budget;
                AcousticCell cell = _mixCells.TryGet(l.x, l.y, l.z, now, ref budget);
                _raycastsThisFrame += before - budget;
                if (cell != null) _mixListenerK6 = cell.Kind;
            }
            return MixEnvRules.Resolve(_currentEnvironment, _mixListenerK6);
        }

        private void MixProbePending(double now)
        {
            int budget = Math.Max(0, _maxRaycastsPerFrame - _raycastsThisFrame);
            if (budget < AcousticCellCache.ProbeRaycasts) return;
            Vector3 p = _mixPendingProbe[--_mixPendingCount];
            int before = budget;
            _mixCells.TryGet(p.x, p.y, p.z, now, ref budget);
            _raycastsThisFrame += before - budget;
        }

        private void MixUpdateMap(double now)
        {
            if (_mixMapExplicit || !Application.isPlaying) return;
            if (now >= _mixMapCheckAt)
            {
                _mixMapCheckAt = now + 2.0;
                Terrain t = Terrain.activeTerrain;
                if (t != _mixTerrain)
                {
                    _mixTerrain = t;
                    _mixMap = t != null ? UnityAcousticMap.FromScene(t) : null;
                    _mixCells.SetMap(_mixMap != null ? _mixMap.Map : null);
                    _mixTreeRefreshAt = now;
                }
            }
            if (_mixMap != null && now >= _mixTreeRefreshAt)
            {
                _mixTreeRefreshAt = now + AcousticGrid.Ttl;
                _mixMap.RefreshDeadTrees();
            }
        }

        private bool MixResolveSnapshots()
        {
            if (audioMixer == null) return false;
            if (ReferenceEquals(_mixResolvedFor, audioMixer)) return _mixSnapsReady;
            _mixResolvedFor = audioMixer;
            _mixExtendedFound = 0;

            var unique = new List<AudioMixerSnapshot>(EnvironmentBlend.SlotCount);
            int env = MixSnapshotNames.EnvCount;
            for (int slot = 0; slot < EnvironmentBlend.SlotCount; slot++)
            {
                string name;
                MixEnv e = (MixEnv)(slot % env);
                if (slot == EnvironmentBlend.StunnedSlot) name = MixSnapshotNames.Stunned;
                else if (slot == EnvironmentBlend.UnderwaterSlot) name = MixSnapshotNames.Underwater;
                else name = slot < env ? MixSnapshotNames.Normal[(int)e] : MixSnapshotNames.Ads[(int)e];

                AudioMixerSnapshot s = audioMixer.FindSnapshot(name);
                if (s != null && s.name != name) s = null; // FindSnapshot có thể trả snapshot mặc định khi không thấy
                bool extended = slot < env * 2 && MixSnapshotNames.IsExtended(e);
                if (s != null && extended) _mixExtendedFound++;
                if (s == null && extended)
                {
                    MixEnv fb = MixSnapshotNames.Fallback(e);
                    string fbName = slot < env ? MixSnapshotNames.Normal[(int)fb] : MixSnapshotNames.Ads[(int)fb];
                    s = audioMixer.FindSnapshot(fbName);
                    if (s != null && s.name != fbName) s = null;
                }
                if (s == null)
                {
                    _mixSnapsReady = false;
                    return false;
                }
                int idx = unique.IndexOf(s);
                if (idx < 0)
                {
                    idx = unique.Count;
                    unique.Add(s);
                }
                _mixSlotSnap[slot] = s;
                _mixSlotToUnique[slot] = idx;
            }
            _mixUnique = unique.ToArray();
            _mixUniqueWeights = new float[_mixUnique.Length];
            _mixSnapsReady = true;
            return true;
        }

        private void MixSendWeights()
        {
            float[] w = _mixBlend.Weights;
            Array.Clear(_mixUniqueWeights, 0, _mixUniqueWeights.Length);
            for (int slot = 0; slot < EnvironmentBlend.SlotCount; slot++) _mixUniqueWeights[_mixSlotToUnique[slot]] += w[slot];
            MixSnapshotTransitions++;
            if (Application.isPlaying)
            {
                // Trọng số đã trượt mượt ở EnvironmentBlend: mixer chỉ cần nội suy trong một khoảng rất ngắn.
                audioMixer.TransitionToSnapshots(_mixUnique, _mixUniqueWeights, 0.03f);
            }
        }

        /// <summary>Trọng số đã gửi cho từng snapshot (gộp các snapshot dự phòng trùng nhau), cho test / AudioLab.</summary>
        public float MixSnapshotWeight(string snapshotName)
        {
            float sum = 0f;
            for (int i = 0; i < _mixUnique.Length; i++)
            {
                if (_mixUnique[i] != null && _mixUnique[i].name == snapshotName) sum += _mixUniqueWeights[i];
            }
            return sum;
        }

        /// <summary>Giữ một chỗ voice phản xạ tới `end`; trả chỉ số chỗ, −1 khi đã đủ MixMaxReflectionVoices.</summary>
        private int MixReserveReflection(double now, double end)
        {
            int free = -1;
            for (int i = 0; i < _mixReflectionEnds.Length; i++)
            {
                if (_mixReflectionEnds[i] <= now)
                {
                    free = i;
                    break;
                }
            }
            if (free < 0) return -1;
            _mixReflectionEnds[free] = end;
            return free;
        }

        /// <summary>AUD-FIX: voice phản xạ dừng sớm (bị thay trong chuỗi, bị cướp) thì trả chỗ giữ cho phát sau.</summary>
        private void MixReleaseReflection(int index, double reservedEnd)
        {
            // Chỉ trả khi chỗ vẫn là của voice này (chưa bị phản xạ khác giữ lại sau khi hết hạn).
            if (index >= 0 && index < _mixReflectionEnds.Length && _mixReflectionEnds[index] == reservedEnd) _mixReflectionEnds[index] = 0;
        }

        private double MixReflectionEnd(int index) => index >= 0 && index < _mixReflectionEnds.Length ? _mixReflectionEnds[index] : 0;

        private void MixAttachLimiters()
        {
            AudioListener[] listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            for (int i = 0; i < listeners.Length; i++)
            {
                GameObject go = listeners[i].gameObject;
                if (!go.TryGetComponent(out MasterLimiterFilter _)) go.AddComponent<MasterLimiterFilter>();
            }
        }

        private static Acoustic MixEnvToAcoustic(MixEnv e)
        {
            switch (e)
            {
                case MixEnv.Hilltop: return Acoustic.Hilltop;
                case MixEnv.Forest: return Acoustic.Forest;
                case MixEnv.Urban: return Acoustic.Urban;
                case MixEnv.Indoor:
                case MixEnv.Tunnel:
                    return Acoustic.Indoor;
                default: return Acoustic.Open;
            }
        }
    }
}
