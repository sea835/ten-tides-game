// Phát âm thanh giao diện (UiSoundSynth) qua bus UI của AudioEngine, và gắn tiếng rê chuột / bấm nút vào một cây UI Toolkit.
// Mọi nút (Button) trong cây được gắn: rê vào nút còn bật thì "tích", bấm thì "tách"; nút có lớp USS "ui-clack" (hoặc nằm trong
// phần tử có lớp đó) thì bấm ra tiếng "cạch" chốt kim loại (chọn trang bị, lắp phụ kiện).
// TS: apps/client/src/game/sound/ui.ts dòng 91–121 (installUiSounds)
using System.Collections.Generic;
using TenTides.Audio;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.UiSound
{
    public static class UiSfx
    {
        /// <summary>Lớp USS đánh dấu nút muốn tiếng "cạch" thay cho "tách" (như data-ui="clack" của bản web).</summary>
        public const string ClackClass = "ui-clack";

        /// <summary>Lướt nhanh qua cả dãy nút thì không thành tràng tích liên tục: cách nhau tối thiểu từng này giây.</summary>
        public const float TickMinGap = 0.045f;

        private const int VoiceCount = 8;
        private const float UserVolume = 0.9f;

        private static readonly Dictionary<UiSoundKind, AudioClip> Clips = new Dictionary<UiSoundKind, AudioClip>();
        private static readonly HashSet<VisualElement> Attached = new HashSet<VisualElement>();
        private static AudioSource[] _voices;
        private static int _nextVoice;
        private static GameObject _host;
        private static float _lastTick = -1000f;
        private static VisualElement _hovered;

        /// <summary>Tắt hẳn (test, hoặc không có thiết bị âm thanh): mọi lệnh phát bị bỏ qua.</summary>
        public static bool Enabled { get; set; } = true;

        /// <summary>Đồng hồ (giây) cho giãn cách tích; test thay bằng đồng hồ giả.</summary>
        public static System.Func<float> Clock { get; set; } = () => Time.realtimeSinceStartup;

        /// <summary>Số lần gọi phát gần nhất theo loại (cho test).</summary>
        public static readonly Dictionary<UiSoundKind, int> PlayCounts = new Dictionary<UiSoundKind, int>();

        /// <summary>Xoá bộ đếm và trạng thái rê chuột (dùng giữa các test).</summary>
        public static void ResetState()
        {
            PlayCounts.Clear();
            _hovered = null;
            _lastTick = -1000f;
            Clock = () => Time.realtimeSinceStartup;
        }

        /// <summary>Phát một tiếng sau delay giây. k, volume như UiSoundSynth.Render và AudioSource.volume.</summary>
        public static void Play(UiSoundKind kind, float delay = 0f, float k = 0f, float volume = 1f)
        {
            PlayCounts.TryGetValue(kind, out int n);
            PlayCounts[kind] = n + 1;
            if (!Enabled) return;

            // Pulse phụ thuộc k nên dựng riêng mỗi lần, các tiếng còn lại dùng lại clip đã dựng.
            AudioClip clip = kind == UiSoundKind.Pulse ? MakeClip(kind, UiSoundSynth.Render(kind, k)) : GetClip(kind);
            PlayClip(clip, delay, volume);
            if (kind == UiSoundKind.Pulse) DestroyAfter(clip, delay + clip.length + 0.2f);
        }

        /// <summary>Nhịp bass dồn dập lúc mở hòm gacha, dài seconds giây; best 0–3 là độ hiếm cao nhất. Trả về độ dài clip (giây).</summary>
        public static float PlayGachaBuildUp(float seconds, int best, float volume = 1f)
        {
            float[] data = UiSoundSynth.RenderBuildUp(seconds, best);
            AudioClip clip = MakeClip(UiSoundKind.Pulse, data);
            PlayCounts.TryGetValue(UiSoundKind.Pulse, out int n);
            PlayCounts[UiSoundKind.Pulse] = n + 1;
            if (Enabled) PlayClip(clip, 0f, volume);
            float len = clip.length;
            DestroyAfter(clip, len + 0.2f);
            return len;
        }

        /// <summary>
        /// Gắn tiếng rê chuột và bấm nút cho cả cây dưới root. Gọi nhiều lần với cùng root cũng chỉ gắn một lần.
        /// </summary>
        public static void Attach(VisualElement root)
        {
            if (root == null || !Attached.Add(root)) return;
            root.RegisterCallback<PointerOverEvent>(OnPointerOver, TrickleDown.TrickleDown);
            root.RegisterCallback<ClickEvent>(OnClick, TrickleDown.TrickleDown);
        }

        /// <summary>Gỡ (dùng khi cây UI bị huỷ hoặc trong test).</summary>
        public static void Detach(VisualElement root)
        {
            if (root == null || !Attached.Remove(root)) return;
            root.UnregisterCallback<PointerOverEvent>(OnPointerOver, TrickleDown.TrickleDown);
            root.UnregisterCallback<ClickEvent>(OnClick, TrickleDown.TrickleDown);
        }

        // ------------------------------------------------------------------ sự kiện UI

        private static void OnPointerOver(PointerOverEvent e)
        {
            // Chỉ chuột (cảm ứng không có "rê").
            NotifyHover(e.target as VisualElement, e.pointerType == UnityEngine.UIElements.PointerType.mouse);
        }

        private static void OnClick(ClickEvent e)
        {
            NotifyClick(e.target as VisualElement);
        }

        /// <summary>Con trỏ vừa vào phần tử target: vào một nút còn bật (khác nút trước) thì phát "tích", có giãn cách tối thiểu.</summary>
        public static void NotifyHover(VisualElement target, bool isMouse)
        {
            if (!isMouse) return;
            Button b = FindButton(target);
            if (b == _hovered) return;
            _hovered = b;
            if (b == null || !b.enabledInHierarchy) return;
            float now = Clock();
            if (now - _lastTick < TickMinGap) return;
            _lastTick = now;
            Play(UiSoundKind.Tick);
        }

        /// <summary>Vừa bấm phần tử target: là nút còn bật thì phát "tách", hoặc "cạch" nếu có lớp ui-clack.</summary>
        public static void NotifyClick(VisualElement target)
        {
            Button b = FindButton(target);
            if (b == null || !b.enabledInHierarchy) return;
            Play(HasClass(b, ClackClass) ? UiSoundKind.Clack : UiSoundKind.Click);
        }

        private static Button FindButton(VisualElement e)
        {
            for (VisualElement p = e; p != null; p = p.parent)
            {
                if (p is Button b) return b;
            }

            return null;
        }

        private static bool HasClass(VisualElement e, string cls)
        {
            for (VisualElement p = e; p != null; p = p.parent)
            {
                if (p.ClassListContains(cls)) return true;
            }

            return false;
        }

        // ------------------------------------------------------------------ phát

        private static AudioClip GetClip(UiSoundKind kind)
        {
            if (Clips.TryGetValue(kind, out AudioClip clip) && clip != null) return clip;
            clip = MakeClip(kind, UiSoundSynth.Render(kind));
            Clips[kind] = clip;
            return clip;
        }

        private static AudioClip MakeClip(UiSoundKind kind, float[] data)
        {
            AudioClip clip = AudioClip.Create("ui_" + kind, data.Length, 1, UiSoundSynth.SampleRate, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            return clip;
        }

        private static void PlayClip(AudioClip clip, float delay, float volume)
        {
            EnsureVoices();
            if (_voices == null) return;
            AudioSource src = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            src.outputAudioMixerGroup = UiMixerGroup();
            src.clip = clip;
            src.volume = Mathf.Clamp01(volume * UserVolume);
            src.pitch = 1f;
            if (delay > 0.001f) src.PlayDelayed(delay);
            else src.Play();
        }

        private static UnityEngine.Audio.AudioMixerGroup UiMixerGroup()
        {
            // Bus UI của AudioEngine để âm lượng giao diện và nút tắt tiếng trong Cài đặt có tác dụng; chưa có engine thì phát thẳng.
            AudioEngine engine = AudioEngine.Instance;
            return engine != null ? engine.GetMixerGroup(Bus.Ui) : null;
        }

        private static void EnsureVoices()
        {
            if (_voices != null && _host != null) return;
            _host = new GameObject("UiSfx") { hideFlags = HideFlags.HideAndDontSave };
            if (Application.isPlaying) Object.DontDestroyOnLoad(_host);
            _voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                AudioSource s = _host.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.loop = false;
                _voices[i] = s;
            }
        }

        private static void DestroyAfter(AudioClip clip, float seconds)
        {
            // Clip dựng riêng cho từng lần (nhịp dồn) giải phóng sau khi phát xong; dùng đồng hồ của khung vẽ nên chạy ở play mode.
            if (!Application.isPlaying) return;
            if (_host == null) EnsureVoices();
            _host.AddComponent<ClipReaper>().Init(clip, seconds);
        }

        private sealed class ClipReaper : MonoBehaviour
        {
            private AudioClip _clip;
            private float _until;

            public void Init(AudioClip clip, float seconds)
            {
                _clip = clip;
                _until = Time.realtimeSinceStartup + seconds;
            }

            private void Update()
            {
                if (Time.realtimeSinceStartup < _until) return;
                if (_clip != null) Destroy(_clip);
                Destroy(this);
            }
        }
    }
}
