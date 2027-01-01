using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace TenTides.Audio.Ambience
{
    /// <summary>Các lớp nền chạy liên tục.</summary>
    public enum AmbienceLayer
    {
        Wind = 0,
        Rain = 1,
        Ocean = 2,
        Surf = 3,
        DayBed = 4,
        Night = 5,
        Fire = 6,
        DistantFire = 7,
        RoomTone = 8
    }

    /// <summary>
    /// Phát nền âm bản đồ (B-AUD-10, A12): mỗi lớp một AudioSource lặp riêng (có lọc thấp để làm mưa trên mái, gió lọt
    /// vào nhà) đi qua nhóm mixer Ambience của AudioEngine; tiếng lẻ (chim, hải âu) qua một bể nguồn 3D nhỏ; giọt nước và
    /// chiến trường xa qua AudioEngine.PlaySample (định vị 3D, che khuất, lọc xa, VoiceLimiter mức Distant).
    /// Mẫu lấy theo tiền tố tên tệp trong SampleLibrary (tự đồng bộ mọi clip dưới Assets/Audio/Sfx, kể cả Sfx/ambience)
    /// nên không cần sửa sample_index.json. Không tự chạy Update: AudioDirector (World) hoặc test gọi Tick.
    /// </summary>
    public sealed class AmbienceController : MonoBehaviour
    {
        public const int LayerCount = 9;
        public const int OneShotPoolSize = 6;
        /// <summary>Dưới mức này thì dừng nguồn (đỡ tốn giải mã streaming).</summary>
        public const float SilentLevel = 0.0005f;
        public const float StopAfterSilentSeconds = 2f;

        /// <summary>Tiền tố tệp mẫu của từng lớp (theo thứ tự AmbienceLayer).</summary>
        public static readonly string[] LayerPrefixes =
        {
            "amb_wind_", "amb_rain_", "amb_ocean_", "amb_surf_", "amb_jungle_", "amb_night_", "amb_fire_", "amb_fire_", "amb_roomtone_"
        };

        public const string BirdPrefix = "one_bird_";
        public const string GullPrefix = "one_gull_";
        public const string DripGroup = "one_drip";
        public const string DistantGunGroup = "gun_distant";
        public const string DistantBoomGroup = "explosion_far";
        public const float BattleHearing = 3000f;

        private sealed class Bed
        {
            public AmbienceLayer Layer;
            public AudioSource Source;
            public AudioLowPassFilter LowPass;
            public AudioClip[] Clips;
            public float Target;
            public float TargetCutoff = AmbienceMix.Open;
            public float SilentFor;
            public int LastClip = -1;
            /// <summary>Hằng thời gian làm mượt (giây), như setTargetAtTime của web.</summary>
            public float Tau = 0.4f;
            /// <summary>Lọc thấp cố định thêm (tiếng phòng mượn gió khi chưa có mẫu riêng).</summary>
            public float MaxCutoff = AmbienceMix.Open;
        }

        private readonly Bed[] _beds = new Bed[LayerCount];
        private readonly AudioSource[] _oneShots = new AudioSource[OneShotPoolSize];
        private readonly List<AmbienceEvent> _events = new List<AmbienceEvent>(32);
        private AudioClip[] _birdClips = Array.Empty<AudioClip>();
        private AudioClip[] _gullClips = Array.Empty<AudioClip>();
        private AudioEngine _engine;
        private AmbienceScheduler _scheduler;
        private System.Random _rng;
        private int _nextOneShot;
        private bool _initialized;

        public AmbienceProfile Profile { get; private set; } = AmbienceProfiles.For("frontier");
        public AmbienceLevels LastLevels { get; private set; }
        public AmbienceInputs LastInputs { get; private set; }
        public AmbienceScheduler Scheduler => _scheduler;
        /// <summary>Số tiếng lẻ đã phát (theo loại) từ lúc khởi tạo, để test/AudioLab.</summary>
        public int[] EventCounts { get; } = new int[6];
        /// <summary>Vị trí đám cháy gần nhất (Unity) cho lớp Fire; null = không có.</summary>
        public Vector3? FirePosition { get; set; }

        public bool IsInitialized => _initialized;

        /// <summary>Dựng nguồn và nạp mẫu. `library` null thì lấy SampleLibrary trong Resources.</summary>
        public void Initialize(AudioEngine engine, SampleLibrary library = null, int seed = 0)
        {
            _engine = engine;
            if (library == null) library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            Dictionary<string, AudioClip> lookup = library != null ? library.BuildLookup() : new Dictionary<string, AudioClip>();
            _rng = new System.Random(seed != 0 ? seed : Environment.TickCount);
            _scheduler = new AmbienceScheduler(seed != 0 ? seed * 31 + 7 : _rng.Next());
            AudioMixerGroup group = engine != null ? engine.GetMixerGroup(Bus.Ambience) : null;

            for (int i = 0; i < LayerCount; i++)
            {
                if (_beds[i] == null)
                {
                    var go = new GameObject("Amb_" + (AmbienceLayer)i);
                    go.transform.SetParent(transform, false);
                    var src = go.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.loop = true;
                    src.spatialBlend = 0f;
                    src.volume = 0f;
                    src.dopplerLevel = 0f;
                    src.priority = 200;
                    var lp = go.AddComponent<AudioLowPassFilter>();
                    lp.cutoffFrequency = AmbienceMix.Open;
                    _beds[i] = new Bed { Layer = (AmbienceLayer)i, Source = src, LowPass = lp };
                }

                Bed bed = _beds[i];
                bed.Source.outputAudioMixerGroup = group;
                bed.Clips = Collect(lookup, LayerPrefixes[i]);
                bed.Tau = bed.Layer == AmbienceLayer.Night || bed.Layer == AmbienceLayer.DayBed ? 1f : bed.Layer == AmbienceLayer.Surf ? 0.25f : 0.4f;
                bed.MaxCutoff = AmbienceMix.Open;
            }

            // Chưa có mẫu tiếng phòng thì mượn gió, lọc thật thấp (ù nhẹ).
            Bed room = _beds[(int)AmbienceLayer.RoomTone];
            if (room.Clips.Length == 0)
            {
                room.Clips = _beds[(int)AmbienceLayer.Wind].Clips;
                room.MaxCutoff = 260f;
            }

            Bed fire = _beds[(int)AmbienceLayer.Fire];
            fire.Source.rolloffMode = AudioRolloffMode.Linear;
            fire.Source.minDistance = 3f;
            fire.Source.maxDistance = 45f;

            for (int i = 0; i < OneShotPoolSize; i++)
            {
                if (_oneShots[i] == null)
                {
                    var go = new GameObject("Amb_OneShot" + i);
                    go.transform.SetParent(transform, false);
                    var src = go.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.loop = false;
                    src.spatialBlend = 1f;
                    src.rolloffMode = AudioRolloffMode.Linear;
                    src.minDistance = 6f;
                    src.maxDistance = 140f;
                    src.dopplerLevel = 0f;
                    src.priority = 220;
                    _oneShots[i] = src;
                }

                _oneShots[i].outputAudioMixerGroup = group;
            }

            _birdClips = Collect(lookup, BirdPrefix);
            _gullClips = Collect(lookup, GullPrefix);
            _initialized = true;
        }

        /// <summary>Số mẫu tìm được cho lớp (0 = lớp câm).</summary>
        public int ClipCount(AmbienceLayer layer) => _beds[(int)layer]?.Clips?.Length ?? 0;
        public int BirdClipCount => _birdClips.Length;
        public int GullClipCount => _gullClips.Length;
        public AudioSource SourceOf(AmbienceLayer layer) => _beds[(int)layer]?.Source;
        public AudioLowPassFilter LowPassOf(AmbienceLayer layer) => _beds[(int)layer]?.LowPass;
        public float TargetOf(AmbienceLayer layer) => _beds[(int)layer]?.Target ?? 0f;

        public void SetProfile(AmbienceProfile profile)
        {
            Profile = profile ?? AmbienceProfiles.For(null);
        }

        /// <summary>Bước nền âm: tính mức, làm mượt nguồn, hẹn và phát tiếng lẻ quanh `listener`.</summary>
        public void Tick(float dt, in AmbienceInputs inputs, Vector3 listener)
        {
            if (!_initialized)
            {
                return;
            }

            AmbienceLevels lv = AmbienceMix.Compute(Profile, inputs);
            LastLevels = lv;
            LastInputs = inputs;
            SetBed(AmbienceLayer.Wind, lv.Wind, lv.WindCutoff);
            SetBed(AmbienceLayer.Rain, lv.Rain, lv.RainCutoff);
            SetBed(AmbienceLayer.Ocean, lv.Ocean, lv.OceanCutoff);
            SetBed(AmbienceLayer.Surf, lv.Surf, lv.OceanCutoff);
            SetBed(AmbienceLayer.DayBed, lv.DayBed, AmbienceMix.Open);
            SetBed(AmbienceLayer.Night, lv.Night, AmbienceMix.Open);
            SetBed(AmbienceLayer.Fire, FirePosition.HasValue ? lv.Fire : 0f, AmbienceMix.Open);
            SetBed(AmbienceLayer.DistantFire, lv.DistantFire, 1800f);
            SetBed(AmbienceLayer.RoomTone, lv.RoomTone, AmbienceMix.Open);

            Bed fire = _beds[(int)AmbienceLayer.Fire];
            if (FirePosition.HasValue)
            {
                fire.Source.spatialBlend = 1f;
                fire.Source.transform.position = FirePosition.Value;
            }

            float duck = _engine != null ? _engine.StepAmbienceGain : 1f;
            for (int i = 0; i < LayerCount; i++)
            {
                StepBed(_beds[i], dt, duck);
            }
            _duck = duck;

            _events.Clear();
            _scheduler.Step(dt, lv, Profile, _events);
            for (int i = 0; i < _events.Count; i++)
            {
                Dispatch(_events[i], listener);
            }
        }

        private void SetBed(AmbienceLayer layer, float level, float cutoff)
        {
            Bed b = _beds[(int)layer];
            b.Target = Mathf.Max(0f, level);
            b.TargetCutoff = Mathf.Min(cutoff, b.MaxCutoff);
        }

        private float _duck = 1f; // hệ số đã nhân vào src.volume ở khung trước

        private void StepBed(Bed b, float dt, float duck)
        {
            AudioSource src = b.Source;
            if (src == null)
            {
                return;
            }

            bool want = b.Target > SilentLevel && b.Clips != null && b.Clips.Length > 0;
            if (want && src.clip == null)
            {
                StartBed(b);
            }

            float alpha = dt > 0f ? 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, b.Tau)) : 1f;
            src.volume = Mathf.Lerp(src.volume / _duck, want ? b.Target : 0f, alpha) * duck;
            if (b.LowPass != null)
            {
                b.LowPass.cutoffFrequency = Mathf.Lerp(b.LowPass.cutoffFrequency, b.TargetCutoff, alpha);
            }

            if (!want && src.clip != null)
            {
                b.SilentFor += dt;
                if (src.volume < SilentLevel && b.SilentFor > StopAfterSilentSeconds)
                {
                    src.Stop();
                    src.clip = null;
                    src.volume = 0f;
                }
            }
            else
            {
                b.SilentFor = 0f;
            }
        }

        private void StartBed(Bed b)
        {
            int n = b.Clips.Length;
            int pick = n == 1 ? 0 : _rng.Next(n);
            if (n > 1 && pick == b.LastClip) pick = (pick + 1) % n;
            b.LastClip = pick;
            AudioClip clip = b.Clips[pick];
            AudioSource src = b.Source;
            src.clip = clip;
            src.volume = 0f;
            src.pitch = 1f;
            if (b.LowPass != null) b.LowPass.cutoffFrequency = b.TargetCutoff;
            if (Application.isPlaying)
            {
                src.Play();
                // Bắt đầu ở chỗ ngẫu nhiên để hai trận không nghe y hệt (web: src.start(0, random * 4)).
                if (clip != null && clip.length > 1f)
                {
                    src.time = (float)_rng.NextDouble() * (clip.length - 0.5f);
                }
            }
        }

        private void Dispatch(in AmbienceEvent e, Vector3 listener)
        {
            Vector3 at = listener + e.Offset;
            bool ok = false;
            switch (e.Kind)
            {
                case AmbienceEventKind.Bird:
                    ok = PlayOneShot(_birdClips, at, e.Volume, e.Rate);
                    break;
                case AmbienceEventKind.Gull:
                    ok = PlayOneShot(_gullClips, at, e.Volume, e.Rate);
                    break;
                case AmbienceEventKind.Drip:
                    ok = _engine != null && _engine.PlaySample(DripGroup, at, e.Volume, Bus.Ambience, e.Rate, null, VoicePriority.Distant, 14f);
                    break;
                case AmbienceEventKind.DistantArtillery:
                case AmbienceEventKind.DistantMachineGun:
                case AmbienceEventKind.DistantRifle:
                    if (_engine != null)
                    {
                        string group = e.Kind == AmbienceEventKind.DistantArtillery ? DistantBoomGroup : DistantGunGroup;
                        // Bù suy giảm khoảng cách của engine để `Volume` là mức ở tai (engine vẫn lọc xa, lệch hướng, che khuất).
                        float d = AudioMath.Distance(at, listener);
                        float g = Mathf.Max(0.05f, AudioMath.DistanceGain(d, BattleHearing));
                        ok = _engine.PlaySample(group, at, Mathf.Min(1f, e.Volume / g), Bus.Ambience, e.Rate, null, VoicePriority.Distant, BattleHearing, e.Delay);
                    }
                    break;
            }

            if (ok)
            {
                EventCounts[(int)e.Kind]++;
            }
        }

        private bool PlayOneShot(AudioClip[] clips, Vector3 at, float volume, float rate)
        {
            if (clips == null || clips.Length == 0)
            {
                return false;
            }

            AudioSource src = _oneShots[_nextOneShot];
            _nextOneShot = (_nextOneShot + 1) % OneShotPoolSize;
            src.transform.position = at;
            src.clip = clips[_rng.Next(clips.Length)];
            src.pitch = rate;
            src.volume = Mathf.Clamp01(volume);
            if (Application.isPlaying)
            {
                src.Play();
            }

            return true;
        }

        private static AudioClip[] Collect(Dictionary<string, AudioClip> lookup, string prefix)
        {
            var list = new List<AudioClip>();
            var names = new List<string>();
            foreach (KeyValuePair<string, AudioClip> kv in lookup)
            {
                if (kv.Value != null && kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    names.Add(kv.Key);
                }
            }

            names.Sort(StringComparer.Ordinal);
            for (int i = 0; i < names.Count; i++) list.Add(lookup[names[i]]);
            return list.ToArray();
        }
    }
}
