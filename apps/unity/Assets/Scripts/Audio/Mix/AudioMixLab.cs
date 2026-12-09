// Bảng thử lớp trộn trong cảnh AudioLab (tự gắn cạnh AudioLabController khi vào Play, không sửa cảnh): F5 môi trường vang,
// F6 bộ đàm, F7 bíp đánh dấu, F8 trận đông 40 bot, F9 bật/tắt ù tai, F10 A/B limiter, F11 bật/tắt cửa sổ HDR.
// Hiện số đo: trọng số snapshot, đỉnh vào/ra limiter, số mẫu vượt 0 dBFS, thời gian xử lý luồng audio.
using System.Text;
using TenTides.Audio.Lab;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TenTides.Audio.Mix
{
    [DisallowMultipleComponent]
    public sealed class AudioMixLab : MonoBehaviour
    {
        private AudioEngine _engine;
        private int _envIdx;           // 0 = tự dò, 1..6 = MixEnv + 1
        private int _radioIdx;
        private int _pingIdx;
        private CrowdScenario _crowd;
        private double _crowdUntil;
        private string _last = "";
        private readonly StringBuilder _sb = new StringBuilder(512);
        private GUIStyle _label;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoAttach()
        {
            Attach();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene s, LoadSceneMode m) => Attach();

        private static void Attach()
        {
            AudioLabController lab = FindFirstObjectByType<AudioLabController>();
            if (lab != null && !lab.TryGetComponent(out AudioMixLab _)) lab.gameObject.AddComponent<AudioMixLab>();
        }

        private void Start()
        {
            _engine = FindFirstObjectByType<AudioEngine>();
        }

        private void Update()
        {
            if (_engine == null) return;
            if (_envIdx > 0)
            {
                // AudioLabController đặt lại môi trường cũ (Tab) mỗi lần đổi; lớp trộn ưu tiên ô ép của bảng này.
                _engine.SetMixEnvironmentOverride((MixEnv)(_envIdx - 1), AudioLabCatalog.MixEnvironmentWalls[_envIdx - 1]);
            }
            if (_crowd != null)
            {
                double now = _engine.Clock();
                _crowd.Step(_engine, transform.position, now);
                if (now >= _crowdUntil)
                {
                    _last = "Trận đông xong: " + _crowd.Gunshots + " phát bot, " + _crowd.SelfShots + " phát mình, " + _crowd.Explosions + " nổ";
                    _crowd = null;
                }
            }
        }

        private void OnGUI()
        {
            if (_engine == null) return;
            Event e = Event.current;
            if (e.type == EventType.KeyDown && HandleKey(e.keyCode)) e.Use();

            if (_label == null) _label = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
            float scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = 520f;
            float x = 540f;
            float y = 10f;
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, w, 250f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 8f, y + 4f, w - 16f, 220f), BuildText(), _label);
            GUI.matrix = Matrix4x4.identity;
        }

        private bool HandleKey(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.F5:
                    _envIdx = AudioLabCatalog.Wrap(_envIdx, 1, AudioLabCatalog.MixEnvironmentNames.Length);
                    if (_envIdx == 0) _engine.SetMixEnvironmentOverride(null);
                    _last = "Môi trường: " + AudioLabCatalog.MixEnvironmentNames[_envIdx];
                    return true;
                case KeyCode.F6:
                {
                    float talk = AudioLabCatalog.RadioTalkSeconds[_radioIdx];
                    _engine.Radio.Transmit(talk);
                    _last = "Bộ đàm: " + AudioLabCatalog.RadioVariants[_radioIdx];
                    _radioIdx = AudioLabCatalog.Wrap(_radioIdx, 1, AudioLabCatalog.RadioVariants.Length);
                    return true;
                }
                case KeyCode.F7:
                {
                    string kind = AudioLabCatalog.PingKinds[_pingIdx];
                    _engine.Radio.Ping(kind);
                    _last = "Bíp: " + kind;
                    _pingIdx = AudioLabCatalog.Wrap(_pingIdx, 1, AudioLabCatalog.PingKinds.Length);
                    return true;
                }
                case KeyCode.F8:
                {
                    double now = _engine.Clock();
                    _crowd = new CrowdScenario(AudioLabCatalog.CrowdBots, 1209, now);
                    _crowdUntil = now + AudioLabCatalog.CrowdSeconds;
                    MasterLimiterFilter lim = MasterLimiterFilter.Active;
                    if (lim != null && lim.Limiter != null) lim.Limiter.ResetStats();
                    lim?.Timing.Reset();
                    _engine.Loudness.Clear();
                    _last = "Trận đông " + AudioLabCatalog.CrowdBots + " bot, " + AudioLabCatalog.CrowdSeconds + " s";
                    return true;
                }
                case KeyCode.F9:
                    AudioMixPrefs.Tinnitus = !AudioMixPrefs.Tinnitus;
                    _last = "Ù tai: " + (AudioMixPrefs.Tinnitus ? "bật" : "tắt");
                    return true;
                case KeyCode.F10:
                {
                    MasterLimiterFilter lim = MasterLimiterFilter.Active;
                    if (lim != null) lim.Bypass = !lim.Bypass;
                    _last = "Limiter: " + (lim == null ? "chưa gắn" : lim.Bypass ? "BỎ QUA (A/B)" : "bật");
                    return true;
                }
                case KeyCode.F11:
                    _engine.MixOptions.LoudnessWindow = !_engine.MixOptions.LoudnessWindow;
                    _last = "Cửa sổ HDR: " + (_engine.MixOptions.LoudnessWindow ? "bật" : "tắt");
                    return true;
            }
            return false;
        }

        private string BuildText()
        {
            _sb.Clear();
            _sb.Append("<b>LỚP TRỘN</b>  F5 môi trường · F6 bộ đàm · F7 bíp · F8 trận đông · F9 ù tai · F10 A/B limiter · F11 HDR\n");
            _sb.Append("Môi trường: <b>").Append(AudioLabCatalog.MixEnvironmentNames[_envIdx]).Append("</b> → đang trộn <b>")
               .Append(_engine.MixEnvironment).Append("</b> (snapshot mới: ").Append(_engine.MixExtendedSnapshots).Append("/6)\n");
            _sb.Append("Trọng số: ");
            AppendWeight("Outdoor"); AppendWeight("Hilltop"); AppendWeight("Forest"); AppendWeight("Urban");
            AppendWeight("Indoor"); AppendWeight("Tunnel"); AppendWeight("Stunned"); AppendWeight("Underwater");
            _sb.Append("\nADS ").Append(_engine.MixBlend.Ads.ToString("0.00")).Append(" · phản xạ đã phát ").Append(_engine.MixReflectionsPlayed)
               .Append(" · HDR giảm ").Append(_engine.Loudness.Ducked).Append(" / bỏ ").Append(_engine.Loudness.Culled)
               .Append(" · voice cướp ").Append(_engine.Voices.Stolen).Append(" / rớt ").Append(_engine.Voices.Dropped).Append('\n');
            MasterLimiterFilter lim = MasterLimiterFilter.Active;
            if (lim != null && lim.Limiter != null)
            {
                PeakLimiter p = lim.Limiter;
                _sb.Append("Limiter ").Append(lim.Bypass ? "<color=#ffd24a>BỎ QUA</color>" : "bật").Append(": đỉnh vào ")
                   .Append(PeakLimiter.ToDb(p.PeakIn).ToString("0.0")).Append(" dBFS, ra ").Append(PeakLimiter.ToDb(p.PeakOut).ToString("0.0"))
                   .Append(" dBFS, giảm tối đa ").Append(PeakLimiter.ToDb(p.MinGain).ToString("0.0")).Append(" dB\n  mẫu vào > 0 dBFS: ")
                   .Append(p.OverInput).Append(" · kẹp cứng: ").Append(p.HardClipped).Append('\n');
                _sb.Append("Luồng audio (limiter): ").Append(lim.Timing.AvgMicros.ToString("0.0")).Append(" µs/lần, max ")
                   .Append(lim.Timing.MaxMicros.ToString("0.0")).Append(" µs, tải ").Append(lim.Timing.LoadPercent(lim.SampleRate).ToString("0.00")).Append("%\n");
            }
            else
            {
                _sb.Append("Limiter: chưa gắn (cần AudioListener)\n");
            }
            RadioFilter rf = _engine.Radio != null ? _engine.Radio.FxFilter : null;
            if (rf != null) _sb.Append("Bộ đàm: ").Append(rf.Timing.AvgMicros.ToString("0.0")).Append(" µs/lần · ");
            _sb.Append("MixTick ").Append(_engine.MixLastTickMicros.ToString("0.0")).Append(" µs · ù tai ").Append(AudioMixPrefs.Tinnitus ? "bật" : "tắt").Append('\n');
            _sb.Append("Vừa làm: ").Append(_last);
            return _sb.ToString();
        }

        private void AppendWeight(string name)
        {
            float v = _engine.MixSnapshotWeight(name);
            if (v < 0.005f) return;
            _sb.Append(name).Append(' ').Append(v.ToString("0.00")).Append("  ");
        }
    }
}
