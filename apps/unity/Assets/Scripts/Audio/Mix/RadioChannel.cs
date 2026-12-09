// Kênh bộ đàm (B-AUD-15): mọi tiếng lệnh đội / bíp đánh dấu đi qua RadioFilter (lọc 300–3400 Hz, méo nhẹ, xè nền) rồi vào bus
// Voice (thay bus UI như web, để theo âm lượng giọng nói và bị bí khi choáng). Một câu lệnh: xè bật máy → nhiễu nền lúc nói →
// roger beep + xè tắt. Dùng mẫu radio_squelch_open / radio_static / radio_squelch_close / ping_* nếu có, thiếu thì tổng hợp.
// Đường tiếng cho voice chat (U8): CreateVoiceInput trả về AudioSource đã gắn RadioFilter; Key(true/false) phát xè bấm/nhả.
// TS: apps/client/src/game/sound/radio.ts dòng 30–50 (playRadio), 8–24 (playPing).
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio.Mix
{
    [DisallowMultipleComponent]
    public sealed class RadioChannel : MonoBehaviour
    {
        /// <summary>Thời gian "nói" mặc định của một câu lệnh (TS: playRadio(talk = 0.55)).</summary>
        public const float DefaultTalkSeconds = 0.55f;
        /// <summary>Độ to chung (TS: bus ui 0.5).</summary>
        public const float DefaultVolume = 0.8f;
        /// <summary>Mức nhiễu xè nền tổng hợp khi không có mẫu radio_static.</summary>
        public const float SynthHiss = 0.05f;

        private AudioEngine _engine;
        private AudioSource _fx;
        private AudioSource _bed;
        private RadioFilter _fxFilter;
        private RadioFilter _bedFilter;
        private readonly List<AudioSource> _voiceInputs = new List<AudioSource>();
        private readonly Dictionary<string, AudioClip> _synth = new Dictionary<string, AudioClip>();

        private bool _keyed;
        private double _releaseAt = double.NaN;
        private double _keyedAt;
        private float _bedLevel;
        private float _volume = DefaultVolume;

        /// <summary>Tên các tiếng đã phát gần nhất (cho test / AudioLab).</summary>
        public readonly List<string> Played = new List<string>();

        public bool IsKeyed => _keyed;
        public double ReleaseAt => _releaseAt;
        public AudioSource FxSource => _fx;
        public AudioSource BedSource => _bed;
        public RadioFilter FxFilter => _fxFilter;
        public float BedLevel => _bedLevel;

        /// <summary>Đồng hồ (giây); mặc định đồng hồ của AudioEngine.</summary>
        public System.Func<double> Clock { get; set; }

        public static RadioChannel Create(AudioEngine engine, Transform parent)
        {
            var go = new GameObject("RadioChannel");
            go.transform.SetParent(parent, false);
            var ch = go.AddComponent<RadioChannel>();
            ch.Init(engine);
            return ch;
        }

        private void Init(AudioEngine engine)
        {
            _engine = engine;
            Clock = engine != null ? engine.Clock : (System.Func<double>)(() => Time.realtimeSinceStartupAsDouble);
            _fx = MakeSource("RadioFx", out _fxFilter);
            _bed = MakeSource("RadioBed", out _bedFilter);
            _bed.loop = true;
        }

        private AudioSource MakeSource(string name, out RadioFilter filter)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.loop = false;
            src.outputAudioMixerGroup = _engine != null ? _engine.GetMixerGroup(Bus.Voice) : null;
            filter = go.AddComponent<RadioFilter>();
            return src;
        }

        /// <summary>
        /// Phát một câu lệnh bộ đàm (TS: playRadio). Đang có câu khác thì nối dài thời gian nói, không bật máy lại.
        /// Trả về false khi engine tắt tiếng.
        /// </summary>
        public bool Transmit(float talkSeconds = DefaultTalkSeconds, float volume = DefaultVolume)
        {
            if (_engine != null && _engine.IsMuted) return false;
            double now = Clock();
            _volume = Mathf.Clamp01(volume);
            if (!_keyed) Key(true, now);
            double until = now + Mathf.Max(0.1f, talkSeconds);
            if (double.IsNaN(_releaseAt) || until > _releaseAt) _releaseAt = until;
            return true;
        }

        /// <summary>Bấm (true) / nhả (false) nút bộ đàm: xè bật máy + nhiễu nền / roger beep + xè tắt.</summary>
        public void Key(bool down) => Key(down, Clock());

        private void Key(bool down, double now)
        {
            if (down == _keyed) return;
            _keyed = down;
            if (down)
            {
                _keyedAt = now;
                _releaseAt = double.NaN;
                PlayFx("radio_squelch_open", "synth_open", _volume);
                StartBed();
            }
            else
            {
                // Nhiễu nền tắt dần trong Tick, nguồn dừng khi đã lặng.
                _releaseAt = double.NaN;
                bool real = PlayFx("radio_squelch_close", null, _volume);
                // Mẫu xè tắt thật không có roger beep: thêm hai nốt tổng hợp; không có mẫu thì dùng bản tổng hợp đủ cả hai.
                PlayFx(null, real ? "synth_roger" : "synth_close", _volume);
            }
        }

        /// <summary>Bíp đánh dấu qua bộ đàm: kind = spot / enemy / danger / order / spotted (TS: playPing, playSpotted).</summary>
        public bool Ping(string kind, float volume = 0.55f)
        {
            if (_engine != null && _engine.IsMuted) return false;
            string k = string.IsNullOrEmpty(kind) ? "spot" : kind;
            string synthKind = k == "spotted" ? "enemy" : k;
            return PlayFx("ping_" + k, "synth_ping_" + synthKind, Mathf.Clamp01(volume));
        }

        /// <summary>Tạo nguồn tiếng đi qua lọc bộ đàm vào bus Voice (cho voice chat U8 đổ tiếng vào).</summary>
        public AudioSource CreateVoiceInput(string name = "RadioVoice")
        {
            AudioSource src = MakeSource(name, out _);
            _voiceInputs.Add(src);
            return src;
        }

        /// <summary>Tiến lịch (nhả nút đúng giờ, trượt độ to nhiễu nền). Gọi mỗi khung (Update tự gọi).</summary>
        public void Tick(double now, float dt)
        {
            if (_keyed && !double.IsNaN(_releaseAt) && now >= _releaseAt) Key(false, now);
            // Nhiễu nền vào sau 0,06 s (TS: t + 0.06), lên trong 0,05 s, tắt trong 0,08 s.
            float target = _keyed && now - _keyedAt >= 0.06 ? 1f : 0f;
            float k = target > _bedLevel ? EnvironmentBlend.Coeff(dt, 0.05f) : EnvironmentBlend.Coeff(dt, 0.08f);
            _bedLevel += (target - _bedLevel) * k;
            if (_bedLevel < 0.002f && target == 0f)
            {
                _bedLevel = 0f;
                if (_bed != null && _bed.isPlaying) _bed.Stop();
            }
            ApplyBedLevel();
        }

        private void Update()
        {
            Tick(Clock(), Time.unscaledDeltaTime);
        }

        private void StartBed()
        {
            AudioClip clip = _engine != null ? _engine.Bank.Pick("radio_static") : null;
            if (clip != null)
            {
                _bedFilter.Hiss = 0f;
                if (_bed.clip != clip) _bed.clip = clip;
                _bed.volume = 0f;
                _bed.time = Random.Range(0f, Mathf.Max(0f, clip.length - 0.01f));
                _bed.Play();
                Played.Add(clip.name);
            }
            else
            {
                // Không có mẫu: để RadioFilter tự sinh xè (nguồn phải đang phát thì luồng audio mới gọi bộ lọc).
                _bed.clip = GetSynth("synth_silence");
                _bed.volume = 1f;
                _bed.Play();
                Played.Add("synth_bed");
            }
        }

        private void ApplyBedLevel()
        {
            if (_bed == null) return;
            bool synth = _bed.clip != null && _bed.clip.name == "synth_silence";
            if (synth)
            {
                _bedFilter.Hiss = SynthHiss * _bedLevel * _volume;
            }
            else
            {
                // TS: nhiễu nền peak 0.12 so với xè bật máy 0.6 → khoảng 0,2 lần độ to câu lệnh.
                _bed.volume = 0.22f * _bedLevel * _volume;
            }
        }

        private bool PlayFx(string sampleGroup, string synthKey, float volume)
        {
            AudioClip clip = null;
            if (!string.IsNullOrEmpty(sampleGroup) && _engine != null) clip = _engine.Bank.Pick(sampleGroup);
            bool real = clip != null;
            if (clip == null && !string.IsNullOrEmpty(synthKey)) clip = GetSynth(synthKey);
            if (clip == null || _fx == null) return false;
            _fx.pitch = real ? Random.Range(0.97f, 1.03f) : 1f;
            _fx.PlayOneShot(clip, volume);
            Played.Add(clip.name);
            if (Played.Count > 32) Played.RemoveAt(0);
            return real;
        }

        private AudioClip GetSynth(string key)
        {
            if (_synth.TryGetValue(key, out AudioClip c) && c != null) return c;
            int sr = RadioSynth.DefaultRate;
            float[] data;
            switch (key)
            {
                case "synth_open": data = RadioSynth.SquelchOpen(sr); break;
                case "synth_close": data = RadioSynth.SquelchClose(sr); break;
                case "synth_roger": data = RadioSynth.RogerBeep(sr); break;
                case "synth_silence": data = new float[sr / 2]; break;
                default:
                    data = key.StartsWith("synth_ping_") ? RadioSynth.Ping(key.Substring("synth_ping_".Length), sr) : null;
                    break;
            }
            if (data == null) return null;
            c = AudioClip.Create(key, data.Length, 1, sr, false);
            c.SetData(data, 0);
            _synth[key] = c;
            return c;
        }

        private void OnDestroy()
        {
            foreach (AudioClip c in _synth.Values)
            {
                if (c == null) continue;
                if (Application.isPlaying) Destroy(c);
                else DestroyImmediate(c);
            }
            _synth.Clear();
        }
    }
}
