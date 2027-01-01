using System.Text;
using UnityEngine;

namespace TenTides.Audio.Lab
{
    /// <summary>
    /// Công cụ nghe thử âm thanh (cảnh Assets/Scenes/AudioLab.unity, không nằm trong build): phát từng nhóm mẫu ở
    /// 10/50/150/400 m, 8 hướng, 3 môi trường (Outdoor/Indoor/Tunnel), kèm meter từng bus và số voice đang phát.
    /// Điều khiển bằng bàn phím qua OnGUI (không phụ thuộc Input System), phím ghi sẵn trên overlay.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class AudioLabController : MonoBehaviour
    {
        private enum Sweep
        {
            None,
            Directions,
            Distances
        }

        private const float SweepStepSeconds = 0.9f;
        private const float MeterRefreshSeconds = 0.1f;

        [SerializeField] private AudioEngine audioEngine;

        private readonly AudioLabMeters _meters = new AudioLabMeters();
        private readonly StringBuilder _sb = new StringBuilder(256);
        private int[] _variants;
        private LabEvent _event = LabEvent.SelfGun;
        private int _distIdx = 1;
        private int _dir;
        private AcousticEnvironment _env = AcousticEnvironment.Outdoor;
        private bool _ads;
        private Sweep _sweep;
        private float _sweepTimer;
        private string _lastPlayed = "(chưa phát)";
        private float _lastPlayedAt = -100f;
        private AudioSource[] _sources = new AudioSource[0];
        private float _nextMeterTime;
        private float _meterDt;
        private GUIStyle _label;
        private GUIStyle _title;

        public LabEvent CurrentEvent => _event;
        public float CurrentDistance => AudioLabCatalog.Distances[_distIdx];
        public int CurrentDirection => _dir;
        public AcousticEnvironment CurrentEnvironment => _env;

        private void Awake()
        {
            _variants = new int[AudioLabCatalog.EventCount];
            if (audioEngine == null)
            {
                audioEngine = FindFirstObjectByType<AudioEngine>();
            }
        }

        private void Start()
        {
            if (audioEngine == null)
            {
                return;
            }

            audioEngine.EnsureInitialized();
            ApplyEnvironment();
        }

        private void Update()
        {
            if (audioEngine == null)
            {
                return;
            }

            Transform t = transform;
            audioEngine.SetListener(t.position, t.forward, t.right, t.up);
            AmbienceStep(); // trang Nền âm (AudioLabController.Pages.cs)
            TrialStep();

            if (_sweep != Sweep.None)
            {
                _sweepTimer -= Time.unscaledDeltaTime;
                if (_sweepTimer <= 0f)
                {
                    _sweepTimer = SweepStepSeconds;
                    if (_sweep == Sweep.Directions) _dir = AudioLabCatalog.Wrap(_dir, 1, AudioLabCatalog.DirectionCount);
                    else _distIdx = AudioLabCatalog.Wrap(_distIdx, 1, AudioLabCatalog.Distances.Length);
                    PlayCurrent();
                }
            }

            _meterDt += Time.unscaledDeltaTime;
            if (Time.unscaledTime >= _nextMeterTime)
            {
                _nextMeterTime = Time.unscaledTime + MeterRefreshSeconds;
                _sources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
                _meters.Update(_sources, _meterDt);
                _meterDt = 0f;
            }
        }

        private void ApplyEnvironment()
        {
            audioEngine.SetEnvironmentOverride(_env);
            audioEngine.SetAiming(_ads);
        }

        /// <summary>Phát sự kiện hiện chọn ở khoảng cách/hướng hiện chọn.</summary>
        public void PlayCurrent()
        {
            if (audioEngine == null)
            {
                return;
            }

            if (_page != LabPage.Main)
            {
                PlayExtra(); // trang con (AudioLabController.Pages.cs)
                return;
            }

            Transform t = transform;
            float dist = AudioLabCatalog.Distances[_distIdx];
            string[] variants = AudioLabCatalog.VariantsOf(_event);
            string variant = variants[AudioLabCatalog.Wrap(_variants[(int)_event], 0, variants.Length)];
            Vector3 pos = AudioLabCatalog.PositionFor(t.position, t.forward, _dir, dist);
            bool ok = true;

            switch (_event)
            {
                case LabEvent.SelfGun:
                    ok = audioEngine.PlayGunshot(variant, null, isLocal: true);
                    break;
                case LabEvent.OtherGun:
                    ok = audioEngine.PlayGunshot(variant, pos, isLocal: false);
                    break;
                case LabEvent.OtherGunSuppressed:
                    ok = audioEngine.PlayGunshot(variant, pos, isLocal: false, suppressed: true);
                    break;
                case LabEvent.Explosion:
                    ok = audioEngine.PlayExplosion(pos, variant);
                    break;
                case LabEvent.BulletWhiz:
                {
                    float miss = Mathf.Min(dist, AudioLabCatalog.BulletWhizMaxMiss);
                    Vector3 near = AudioLabCatalog.PositionFor(t.position, t.forward, _dir, miss);
                    ok = audioEngine.PlayBulletWhiz(near, miss, 0f, supersonic: true);
                    break;
                }
                case LabEvent.Impact:
                    ok = audioEngine.PlayImpact(pos, variant);
                    break;
                case LabEvent.Hurt:
                    ok = audioEngine.PlayHurt(pos, variant == "armor");
                    break;
                case LabEvent.HitMarker:
                    ok = audioEngine.PlayHitFeedback(variant == "body" ? HitSoundKind.Body
                        : variant == "head" ? HitSoundKind.Head
                        : variant == "kill" ? HitSoundKind.Kill
                        : HitSoundKind.KillHead);
                    break;
                case LabEvent.Radio:
                    ok = audioEngine.PlaySample("radio", null, 0.8f, Bus.Voice, null, null, VoicePriority.Vital);
                    break;
                case LabEvent.Thunder:
                    ok = audioEngine.PlayThunder(pos, dist, 1f);
                    break;
                case LabEvent.Footstep:
                    ok = audioEngine.PlaySample(variant, pos, 0.8f, Bus.Sfx, null, null, VoicePriority.Vital, 70f);
                    break;
            }

            _sb.Clear();
            _sb.Append(AudioLabCatalog.NameOf(_event)).Append(" [").Append(variant).Append("] ")
               .Append((int)dist).Append(" m, ").Append(AudioLabCatalog.DirectionName(_dir));
            if (!ok) _sb.Append("  (KHÔNG có mẫu)");
            _lastPlayed = _sb.ToString();
            _lastPlayedAt = Time.unscaledTime;
        }

        private void OnGUI()
        {
            if (audioEngine == null)
            {
                GUI.Label(new Rect(10, 10, 600, 30), "AudioLab: không tìm thấy AudioEngine trong cảnh");
                return;
            }

            Event e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                HandleKey(e.keyCode);
                e.Use();
            }

            if (_label == null)
            {
                _label = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
                _title = new GUIStyle(_label) { fontSize = 15, fontStyle = FontStyle.Bold };
            }

            float scale = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale;
            if (_trial != null)
            {
                DrawTrial(10f, 10f, 520f); // giấu radar và đồng hồ mức để không lộ đáp án
                GUI.matrix = Matrix4x4.identity;
                return;
            }

            DrawPanel(10f, 10f, 520f);
            DrawMeters(10f, 318f, 520f);
            DrawRadar(w - 250f, 10f, 240f);
            GUI.matrix = Matrix4x4.identity;
        }

        private void HandleKey(KeyCode key)
        {
            if (HandleTrialKey(key)) return; // T: bài thử đoán hướng bước chân (AudioLabController.StepTrial.cs)
            if (HandlePageKey(key)) return; // PgUp/PgDn + phím của trang con (AudioLabController.Pages.cs)
            int ev = KeyToEvent(key);
            if (ev >= 0)
            {
                _event = (LabEvent)ev;
                PlayCurrent();
                return;
            }

            switch (key)
            {
                case KeyCode.F1: _distIdx = 0; break;
                case KeyCode.F2: _distIdx = 1; break;
                case KeyCode.F3: _distIdx = 2; break;
                case KeyCode.F4: _distIdx = 3; break;
                case KeyCode.LeftArrow: _dir = AudioLabCatalog.Wrap(_dir, -1, AudioLabCatalog.DirectionCount); break;
                case KeyCode.RightArrow: _dir = AudioLabCatalog.Wrap(_dir, 1, AudioLabCatalog.DirectionCount); break;
                case KeyCode.UpArrow: _distIdx = AudioLabCatalog.Wrap(_distIdx, 1, AudioLabCatalog.Distances.Length); break;
                case KeyCode.DownArrow: _distIdx = AudioLabCatalog.Wrap(_distIdx, -1, AudioLabCatalog.Distances.Length); break;
                case KeyCode.Tab:
                    _env = (AcousticEnvironment)AudioLabCatalog.Wrap((int)_env, 1, 3);
                    ApplyEnvironment();
                    break;
                case KeyCode.B:
                    _ads = !_ads;
                    ApplyEnvironment();
                    break;
                case KeyCode.V:
                    _variants[(int)_event] = AudioLabCatalog.Wrap(_variants[(int)_event], 1, AudioLabCatalog.VariantsOf(_event).Length);
                    break;
                case KeyCode.Space:
                    PlayCurrent();
                    break;
                case KeyCode.L:
                    _sweep = _sweep == Sweep.Directions ? Sweep.None : Sweep.Directions;
                    _sweepTimer = 0f;
                    break;
                case KeyCode.K:
                    _sweep = _sweep == Sweep.Distances ? Sweep.None : Sweep.Distances;
                    _sweepTimer = 0f;
                    break;
                case KeyCode.Escape:
                    _sweep = Sweep.None;
                    StopAmbience();
                    break;
            }
        }

        private static int KeyToEvent(KeyCode key)
        {
            if (key >= KeyCode.Alpha1 && key <= KeyCode.Alpha9) return key - KeyCode.Alpha1;
            if (key == KeyCode.Alpha0) return (int)LabEvent.Thunder;
            if (key == KeyCode.P) return (int)LabEvent.Footstep;
            return -1;
        }

        private void DrawPanel(float x, float y, float w)
        {
            if (_page != LabPage.Main)
            {
                DrawExtraPanel(x, y, w);
                return;
            }

            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, w, 300f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            float ly = y + 6f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 22f), "AUDIO LAB (nghe bằng tai nghe)" + PageTitleSuffix(), _title);
            ly += 26f;

            for (int i = 0; i < AudioLabCatalog.EventCount; i++)
            {
                var ev = (LabEvent)i;
                string[] v = AudioLabCatalog.VariantsOf(ev);
                string variant = v[AudioLabCatalog.Wrap(_variants[i], 0, v.Length)];
                string sel = ev == _event ? "<color=#9be85f>> " : "  ";
                string end = ev == _event ? "</color>" : "";
                GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f),
                    sel + "[" + AudioLabCatalog.KeyLabelOf(ev) + "] " + AudioLabCatalog.NameOf(ev) + "  <i>" + variant + "</i>" + end, _label);
                ly += 17f;
            }

            ly += 4f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f),
                "Khoảng cách <b>" + (int)CurrentDistance + " m</b> (F1–F4, ↑↓)   Hướng <b>" + AudioLabCatalog.DirectionName(_dir) + "</b> (←→)", _label);
            ly += 17f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f),
                "Môi trường <b>" + _env + "</b> (Tab)   ADS <b>" + (_ads ? "bật" : "tắt") + "</b> (B)   Biến thể (V)   Lặp lại (Space)", _label);
            ly += 17f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f),
                "Thử đoán hướng (T)   Quét 8 hướng (L) " + (_sweep == Sweep.Directions ? "<color=#ffd24a>ĐANG CHẠY</color>" : "") +
                "   Quét 4 khoảng cách (K) " + (_sweep == Sweep.Distances ? "<color=#ffd24a>ĐANG CHẠY</color>" : "") + "   Dừng (Esc)", _label);
            ly += 17f;
            GUI.Label(new Rect(x + 8f, ly, w - 16f, 18f), "Vừa phát: " + _lastPlayed, _label);
        }

        private void DrawMeters(float x, float y, float w)
        {
            const float rowH = 18f;
            float h = 26f + rowH * 8f + 24f;
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 8f, y + 4f, w - 16f, 20f), "Meter (bus = ước tính từ nguồn đang phát; Master = đo thật)", _title);
            float ry = y + 28f;
            DrawBar(x + 8f, ry, w - 16f, "Master", _meters.MasterDb, _meters.MasterPeakDb);
            ry += rowH;
            foreach (Bus bus in System.Enum.GetValues(typeof(Bus)))
            {
                DrawBar(x + 8f, ry, w - 16f, AudioDefaults.GetMixerGroupName(bus), _meters.BusDb(bus), _meters.BusPeakDb(bus));
                ry += rowH;
            }

            ry += 4f;
            int oneShots = audioEngine.Voices.Count;
            var cfg = AudioSettings.GetConfiguration();
            GUI.Label(new Rect(x + 8f, ry, w - 16f, 20f),
                "Voice: tiếng lẻ " + oneShots + "/" + audioEngine.PoolSize + " · loop " + audioEngine.ActiveLoopCount + "/" + audioEngine.LoopPoolSize +
                " · Unity phát " + _meters.PlayingSources + " (ảo hoá " + _meters.VirtualSources + ") · thật tối đa " + cfg.numRealVoices +
                " · DSP " + cfg.dspBufferSize, _label);
        }

        private void DrawBar(float x, float y, float w, string name, float db, float peakDb)
        {
            GUI.Label(new Rect(x, y - 2f, 80f, 18f), name, _label);
            float bx = x + 84f;
            float bw = w - 84f - 80f;
            GUI.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            GUI.DrawTexture(new Rect(bx, y + 3f, bw, 10f), Texture2D.whiteTexture);
            float fill = AudioLabMeterMath.Fill(db);
            GUI.color = db > -3f ? new Color(1f, 0.25f, 0.2f) : db > -12f ? new Color(1f, 0.82f, 0.25f) : new Color(0.45f, 0.9f, 0.35f);
            GUI.DrawTexture(new Rect(bx, y + 3f, bw * fill, 10f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(bx + bw * AudioLabMeterMath.Fill(peakDb) - 1f, y + 3f, 2f, 10f), Texture2D.whiteTexture);
            GUI.Label(new Rect(bx + bw + 6f, y - 2f, 74f, 18f), db <= AudioLabMeterMath.FloorDb + 0.5f ? "-inf" : db.ToString("F1") + " dB", _label);
        }

        private void DrawRadar(float x, float y, float size)
        {
            GUI.color = new Color(0f, 0f, 0f, 0.78f);
            GUI.DrawTexture(new Rect(x, y, size, size + 22f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(x + 6f, y + 2f, size - 12f, 20f), "Radar (trước = lên)", _title);
            Vector2 c = new Vector2(x + size * 0.5f, y + 22f + size * 0.5f - 11f);
            float maxR = size * 0.5f - 14f;
            float pulse = Mathf.Clamp01(1f - (Time.unscaledTime - _lastPlayedAt) / 0.6f);

            for (int d = 0; d < AudioLabCatalog.DirectionCount; d++)
            {
                for (int k = 0; k < AudioLabCatalog.Distances.Length; k++)
                {
                    bool selected = d == _dir && k == _distIdx;
                    Vector2 p = RadarPoint(c, maxR, d, k);
                    float s = selected ? 9f + pulse * 6f : 4f;
                    GUI.color = selected ? new Color(0.62f, 0.91f, 0.37f) : new Color(0.55f, 0.55f, 0.55f, 0.8f);
                    GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), Texture2D.whiteTexture);
                }
            }

            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(c.x - 5f, c.y - 5f, 10f, 10f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(c.x - 1f, c.y - 16f, 2f, 10f), Texture2D.whiteTexture);
        }

        private static Vector2 RadarPoint(Vector2 center, float maxR, int dir, int distIdx)
        {
            float d = AudioLabCatalog.Distances[distIdx];
            float t = Mathf.Log(d / AudioLabCatalog.Distances[0]) / Mathf.Log(AudioLabCatalog.Distances[AudioLabCatalog.Distances.Length - 1] / AudioLabCatalog.Distances[0]);
            float r = maxR * (0.18f + 0.82f * t);
            float a = dir * 45f * Mathf.Deg2Rad;
            return new Vector2(center.x + Mathf.Sin(a) * r, center.y - Mathf.Cos(a) * r);
        }
    }
}
