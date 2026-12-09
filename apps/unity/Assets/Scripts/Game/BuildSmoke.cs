using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.Net;
using UnityEngine;

namespace TenTides.Game
{
    /// <summary>
    /// Tham số dòng lệnh của bài kiểm bản build (-tt-smoke ...). Không có cờ -tt-smoke thì bản chơi bình thường không bị đụng tới.
    /// </summary>
    public sealed class SmokeOptions
    {
        public bool Enabled;
        public string Mode = "war";
        public string Map = "frontier";
        public string Weather = "cloudy";
        public string Time = "day";
        public int Bots = 20;
        public bool Vehicles = true;
        /// <summary>Số giây đo sau khi bản đồ nạp xong; hết thì thoát app.</summary>
        public float MeasureSeconds = 30f;
        /// <summary>Tiền tố tệp ảnh chụp (rỗng = không chụp). Ghi ra {prefix}_{giây}s.png.</summary>
        public string ShotPrefix = "";

        private static readonly HashSet<string> Weathers = new HashSet<string> { "sunny", "cloudy", "fog", "rain", "snow", "storm" };
        private static readonly HashSet<string> Times = new HashSet<string> { "dawn", "day", "dusk", "night" };

        public static SmokeOptions Parse(string[] args)
        {
            var o = new SmokeOptions();
            if (args == null) return o;
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (a)
                {
                    case "-tt-smoke": o.Enabled = true; break;
                    case "-tt-mode": if (next != null) { o.Mode = next; i++; } break;
                    case "-tt-map": if (next != null) { o.Map = next; i++; } break;
                    case "-tt-weather": if (next != null && Weathers.Contains(next)) o.Weather = next; if (next != null) i++; break;
                    case "-tt-time": if (next != null && Times.Contains(next)) o.Time = next; if (next != null) i++; break;
                    case "-tt-bots":
                        if (next != null && int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out int b)) o.Bots = Mathf.Clamp(b, 0, 255);
                        if (next != null) i++;
                        break;
                    case "-tt-novehicles": o.Vehicles = false; break;
                    case "-tt-measure":
                        if (next != null && float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float m)) o.MeasureSeconds = Mathf.Clamp(m, 5f, 600f);
                        if (next != null) i++;
                        break;
                    case "-tt-shot": if (next != null) { o.ShotPrefix = next; i++; } break;
                }
            }
            return o;
        }
    }

    /// <summary>
    /// Kiểm tự động bản build: tạo phòng, đặt thiết lập, bắt đầu trận, hồi sinh, đo thời gian nạp bản đồ và nhịp khung hình,
    /// chụp ảnh rồi thoát. Chỉ chạy khi có -tt-smoke (xem <see cref="SmokeOptions"/>). Mọi gói gửi đi qua MessageValidator.
    /// Kết quả ghi vào Player.log với tiền tố [Smoke].
    /// </summary>
    public sealed class BuildSmoke : MonoBehaviour
    {
        private enum Step { WaitNet, WaitConnect, Settings, WaitStart, Measure, Done }

        /// <summary>Cửa sổ "vào trận": từ lúc gửi thiết lập (bản đồ nạp, 40 người xuất hiện) đến hết giây này.</summary>
        private const float EntrySeconds = 20f;

        /// <summary>Thống kê khung hình trong một cửa sổ.</summary>
        private sealed class FrameWindow
        {
            private int _frames;
            private float _sum;
            private float _max;
            private int _over100;
            private int _over33;

            public void Add(float dt)
            {
                _frames++;
                _sum += dt;
                if (dt > _max) _max = dt;
                if (dt > 0.1f) _over100++;
                if (dt > 0.033f) _over33++;
            }

            public override string ToString()
            {
                float avg = _sum > 0f ? _frames / _sum : 0f;
                return $"frames={_frames} avgFps={avg:F1} worstFrame={_max * 1000f:F0}ms framesOver33ms={_over33} framesOver100ms={_over100}";
            }
        }

        private SmokeOptions _opt;
        private NetClient _net;
        private RoomMapLoader _maps;
        private MatchFlow _flow;
        private Step _step = Step.WaitNet;
        private float _stepAt;
        private float _t0;
        private bool _respawned;
        private readonly FrameWindow _entry = new FrameWindow();
        private readonly FrameWindow _steady = new FrameWindow();
        private readonly List<string> _hitches = new List<string>(12);
        private readonly List<float> _shotTimes = new List<float>();
        private int _shotIndex;
        private readonly StringBuilder _sb = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SmokeOptions o = SmokeOptions.Parse(Environment.GetCommandLineArgs());
            if (!o.Enabled) return;
            var go = new GameObject("BuildSmoke");
            DontDestroyOnLoad(go);
            go.AddComponent<BuildSmoke>()._opt = o;
        }

        private void Start()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            _shotTimes.Add(EntrySeconds + 5f);
            _shotTimes.Add(_opt.MeasureSeconds * 0.8f);
            Log($"start mode={_opt.Mode} map={_opt.Map} weather={_opt.Weather} time={_opt.Time} bots={_opt.Bots} api={SystemInfo.graphicsDeviceType} res={Screen.width}x{Screen.height}");
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (_step == Step.WaitStart || _step == Step.Measure)
            {
                RecordFrame(dt);
            }

            switch (_step)
            {
                case Step.WaitNet:
                    // Như người chơi thật: màn chờ làm nóng (PsoWarmupOverlay) chặn sảnh đến khi xong.
                    if (GameObject.Find("PsoWarmupOverlay") != null && Time.realtimeSinceStartup < 60f) break;
                    Log("warmup xong (không còn màn chờ)");
                    _net = FindFirstObjectByType<NetClient>();
                    _maps = FindFirstObjectByType<RoomMapLoader>();
                    _flow = FindFirstObjectByType<MatchFlow>();
                    if (_net == null || _maps == null) { Fail("thiếu NetClient/RoomMapLoader trong cảnh"); return; }
                    _ = _net.Create();
                    Go(Step.WaitConnect);
                    break;

                case Step.WaitConnect:
                    if (_net.IsConnected) { Log($"connected after {Time.realtimeSinceStartup - _stepAt:F1}s"); Go(Step.Settings); }
                    else if (Time.realtimeSinceStartup - _stepAt > 30f) Fail("không kết nối được server (ws://localhost:2567?)");
                    break;

                case Step.Settings:
                    if (Time.realtimeSinceStartup - _stepAt < 1f) break;
                    _t0 = Time.realtimeSinceStartup;
                    SendSettings();
                    Go(Step.WaitStart);
                    break;

                case Step.WaitStart:
                    if (Time.realtimeSinceStartup - _stepAt < 3f) break;
                    _ = _net.Room.Send(MessageNames.Start);
                    Log("start sent");
                    Go(Step.Measure);
                    break;

                case Step.Measure:
                    TryRespawn();
                    float t = Time.realtimeSinceStartup - _t0;
                    if (_shotIndex < _shotTimes.Count && t >= _shotTimes[_shotIndex])
                    {
                        Shot(_shotTimes[_shotIndex]);
                        _shotIndex++;
                    }
                    if (t >= _opt.MeasureSeconds)
                    {
                        Report();
                        Go(Step.Done);
                        Application.Quit();
                    }
                    break;
            }
        }

        private void Go(Step s)
        {
            _step = s;
            _stepAt = Time.realtimeSinceStartup;
        }

        private void SendSettings()
        {
            var m = new BattleSettingsMessage
            {
                mode = _opt.Mode, vehicles = _opt.Vehicles, bots = _opt.Bots, map = _opt.Map,
                weather = _opt.Weather, time = _opt.Time,
            };
            string err = MessageValidator.Validate(m);
            if (err != null) { Fail("battleSettings sai: " + err); return; }
            _ = _net.Room.Send(MessageNames.BattleSettings, m.ToWire());
        }

        private void TryRespawn()
        {
            if (_respawned || _flow == null || _flow.Screen != MatchScreen.Deploy) return;
            var m = new RespawnMessage { at = "hq", role = "rifle" };
            string err = MessageValidator.Validate(m);
            if (err != null) { Fail("respawn sai: " + err); return; }
            _ = _net.Room.Send(MessageNames.Respawn, m.ToWire());
            _respawned = true;
            Log("respawn sent");
        }

        private void RecordFrame(float dt)
        {
            float t = Time.realtimeSinceStartup - _t0;
            (t < EntrySeconds ? _entry : _steady).Add(dt);
            if (dt > 0.1f && _hitches.Count < 12) _hitches.Add($"{dt * 1000f:F0}ms@{t:F1}s");
        }

        private void Shot(float at)
        {
            if (string.IsNullOrEmpty(_opt.ShotPrefix)) return;
            string path = $"{_opt.ShotPrefix}_{at:F0}s.png";
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(path);
            Log("shot " + path);
        }

        private void Report()
        {
            Log($"entry(0-{EntrySeconds:F0}s after settings): {_entry}");
            Log($"steady({EntrySeconds:F0}s-end): {_steady}");
            Log($"hitches>100ms=[{string.Join(", ", _hitches)}]");
        }

        private void Fail(string why)
        {
            Debug.LogError("[Smoke] FAIL " + why);
            _step = Step.Done;
            Application.Quit(2);
        }

        private void Log(string s)
        {
            _sb.Clear();
            _sb.Append("[Smoke] t=").Append(Time.realtimeSinceStartup.ToString("F1", CultureInfo.InvariantCulture)).Append("s ").Append(s);
            Debug.Log(_sb.ToString());
        }
    }
}
