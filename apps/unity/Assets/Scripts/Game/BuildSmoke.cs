using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using TenTides.Bench;
using TenTides.Core.Combat;
using TenTides.Core.Water;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Map;
using TenTides.Net;
using TenTides.Settings;
using TenTides.Weapons;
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
        public int SmokeWall;
        /// <summary>Khoá fps như người chơi (mặc định game 60); 0 = không khoá.</summary>
        public int FpsCap;
        /// <summary>Tiền tố tệp ảnh chụp (rỗng = không chụp). Ghi ra {prefix}_{giây}s.png.</summary>
        public string ShotPrefix = "";
        /// <summary>low | medium | high (rỗng = giữ mức đã lưu). Áp qua GameSettings như màn cài đặt.</summary>
        public string Quality = "";
        /// <summary>Độ phân giải cửa sổ (0 = giữ). Áp dạng cửa sổ để không phụ thuộc màn hình.</summary>
        public int ResW;
        public int ResH;
        /// <summary>Id súng ép lên góc nhìn thứ nhất, chỉ đổi hình (rỗng = khẩu trong kit).</summary>
        public string Gun = "";
        /// <summary>Tư thế khi có -tt-gun: hip | ads | reload.</summary>
        public string GunPose = "hip";
        /// <summary>Địa chỉ server Colyseus (vd. ws://localhost:2677). Rỗng = mặc định trong cảnh (ws://localhost:2567).</summary>
        public string Server = "";
        /// <summary>Camera cố định sau khi map nạp: hill | shore | river | auto (rỗng = camera người chơi).</summary>
        public string View = "";
        /// <summary>Danh sách hệ tắt lần lượt để đo A/B (xem SmokeToggles.Known). Cửa sổ đầu là "base".</summary>
        public string[] Ab = new string[0];
        public float AbSeconds = 8f;
        /// <summary>Số xác xe cháy đặt trước camera (tải nặng giả).</summary>
        public int Stress;
        /// <summary>Chụp màn chọn chỗ hồi sinh ("..._deploy.png") rồi mới vào trận.</summary>
        public bool ShotDeploy;
        /// <summary>Hàng lính hai phe trước camera -tt-view: "khoảng cách[:trang phục],..." (vd "5,60,100" hoặc "8:snow").</summary>
        public string Soldiers = "";
        /// <summary>Vết thương cho lính mẫu -tt-soldiers: "vùng,bên,tuổi[;...]" (SoldierWoundSystem.ApplyPreview).</summary>
        public string Wound = "";
        /// <summary>Bit wounds cho lính mẫu; thêm 65536 = đang bị kéo, 131072 = đang kéo.</summary>
        public int Wounds;
        /// <summary>Quét vật liệu hồng và đếm điểm ảnh magenta của ảnh chụp.</summary>
        public bool Pink;
        /// <summary>blast | shell | bullets | walk: tự kích hiệu ứng nước ở điểm nhìn rồi chụp lúc 0,15 / 0,5 / 1,2 / 3 s.</summary>
        public string WaterFx = "";
        /// <summary>Ẩn giao diện (UI Toolkit) để ảnh chụp chỉ còn cảnh.</summary>
        public bool HideUi;
        /// <summary>Thử nghiệm địa hình (chẩn đoán bản build): noinst | lit | none.</summary>
        public string TerrainTest = "";
        /// <summary>Tách chi phí GPU/draw/tris theo nhóm (xem Bench/PerfSplit.cs). Tự kéo dài phiên đo và thoát khi xong.</summary>
        public bool PerfSplit;
        public float PerfSplitSeconds = 3f;
        /// <summary>Bảng thời gian theo ProfilerMarker (luồng chính / luồng khác) + kiểm kê renderer (xem Bench/ProfDump.cs).</summary>
        public bool Prof;
        /// <summary>Trạng thái HUD giả để chụp: idle | hurt | lostlegs | tourniquet | tab.</summary>
        public string HudState = "";
        /// <summary>Mức phóng bản đồ nhỏ 0..2 (−1 = theo cài đặt); hậu tố n = hướng bắc cố định.</summary>
        public int MinimapZoom = -1;
        public bool MinimapNorthUp;
        /// <summary>Ngôn ngữ giao diện: vi | en (rỗng = theo cài đặt).</summary>
        public string Lang = "";

        private static readonly HashSet<string> Weathers = new HashSet<string> { "sunny", "cloudy", "fog", "rain", "snow", "storm" };
        private static readonly HashSet<string> Times = new HashSet<string> { "dawn", "day", "dusk", "night" };
        private static readonly HashSet<string> GunPoses = new HashSet<string> { "hip", "ads", "reload" };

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
                    case "-tt-fpscap":
                        if (next != null && int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cap)) o.FpsCap = Mathf.Clamp(cap, 0, 1000);
                        if (next != null) i++;
                        break;
                    case "-tt-measure":
                        if (next != null && float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float m)) o.MeasureSeconds = Mathf.Clamp(m, 5f, 600f);
                        if (next != null) i++;
                        break;
                    case "-tt-shot": if (next != null) { o.ShotPrefix = next; i++; } break;
                    case "-tt-quality": if (next != null) { o.Quality = next.ToLowerInvariant(); i++; } break;
                    case "-tt-res":
                        if (next != null)
                        {
                            string[] wh = next.Split('x');
                            if (wh.Length == 2 && int.TryParse(wh[0], out int rw) && int.TryParse(wh[1], out int rh)) { o.ResW = rw; o.ResH = rh; }
                            i++;
                        }
                        break;
                    case "-tt-gun": if (next != null) { o.Gun = next.ToLowerInvariant(); i++; } break;
                    case "-tt-gunpose": if (next != null && GunPoses.Contains(next.Split(':')[0])) o.GunPose = next; if (next != null) i++; break;
                    case "-tt-server": if (next != null) { o.Server = next; i++; } break;
                    case "-tt-view": if (next != null) { o.View = next.ToLowerInvariant(); i++; } break;
                    case "-tt-ab":
                        if (next != null) { o.Ab = next.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); i++; }
                        break;
                    case "-tt-ab-seconds":
                        if (next != null && float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float ab)) o.AbSeconds = Mathf.Clamp(ab, 4f, 60f);
                        if (next != null) i++;
                        break;
                    case "-tt-stress":
                        if (next != null && int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out int st)) o.Stress = Mathf.Clamp(st, 0, 40);
                        if (next != null) i++;
                        break;
                    case "-tt-smokewall": if (next != null) { int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out o.SmokeWall); i++; } break;
                    case "-tt-wound": if (next != null) { o.Wound = next.ToLowerInvariant(); i++; } break;
                    case "-tt-soldiers": if (next != null) { o.Soldiers = next.ToLowerInvariant(); i++; } break;
                    case "-tt-wounds": if (next != null) { int.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out o.Wounds); i++; } break;
                    case "-tt-shot-deploy": o.ShotDeploy = true; break;
                    case "-tt-pink": o.Pink = true; break;
                    case "-tt-waterfx": if (next != null) { o.WaterFx = next.ToLowerInvariant(); i++; } break;
                    case "-tt-hideui": o.HideUi = true; break;
                    case "-tt-terrain": if (next != null) { o.TerrainTest = next; i++; } break;
                    case "-tt-prof": o.Prof = true; break;
                    case "-tt-hudstate": if (next != null) { o.HudState = next.ToLowerInvariant(); i++; } break;
                    case "-tt-minimap":
                        if (next != null && next.Length > 0 && next[0] >= '0' && next[0] <= '2')
                        {
                            o.MinimapZoom = next[0] - '0';
                            o.MinimapNorthUp = next.EndsWith("n", StringComparison.OrdinalIgnoreCase);
                        }
                        if (next != null) i++;
                        break;
                    case "-tt-lang": if (next != null) { o.Lang = next.ToLowerInvariant(); i++; } break;
                    case "-tt-perfsplit": o.PerfSplit = true; break;
                    case "-tt-perfsplit-seconds":
                        if (next != null && float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float ps)) o.PerfSplitSeconds = Mathf.Clamp(ps, 1f, 30f);
                        if (next != null) i++;
                        break;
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
        private SmokeWall _wall;

        private enum Step { WaitNet, WaitConnect, Settings, WaitStart, Measure, Done }

        /// <summary>Cửa sổ "vào trận": từ lúc gửi thiết lập (bản đồ nạp, 40 người xuất hiện) đến hết giây này.</summary>
        private const float EntrySeconds = 20f;

        private SmokeOptions _opt;
        private NetClient _net;
        private RoomMapLoader _maps;
        private MatchFlow _flow;
        private Step _step = Step.WaitNet;
        private float _stepAt;
        private float _t0;
        private bool _respawned;
        private float _deployAt;
        private bool _deployShot;
        private bool _killSent;
        /// <summary>Cửa sổ A/B bắt đầu muộn hơn cửa sổ vào trận 8 s để bot đã vào chỗ và hạt/decal đã ổn định.</summary>
        private const float AbStart = EntrySeconds + 8f;

        private SmokeRecorders _rec;
        private SmokeWindow _entry;
        private SmokeWindow _steady;
        private SmokeWindow _abWin;
        private PerfSplitRunner _split;
        private ProfDump _prof;
        private string _abLabel = "";
        private int _abIndex = -1;
        private float _endAt;
        private bool _viewDone;
        private bool _terrainLogged;
        private bool _stressDone;
        private bool _soldiersDone;
        private bool _pinkDone;
        private bool _gunDone;
        private float _nextHideUi;
        private Vector3 _viewPos;
        private Vector3 _viewLook;
        private bool _viewSet;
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
            Application.targetFrameRate = _opt.FpsCap > 0 ? _opt.FpsCap : -1;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            _rec = new SmokeRecorders();
            _entry = new SmokeWindow(_rec.AudioNames);
            _steady = new SmokeWindow(_rec.AudioNames);
            _endAt = _opt.MeasureSeconds;
            if (_opt.Ab.Length > 0) _endAt = Mathf.Max(_endAt, AbStart + _opt.AbSeconds * (2 * _opt.Ab.Length + 1) + 1f);
            if (_opt.PerfSplit) _endAt = Mathf.Max(_endAt, AbStart + (2 * PerfSplitMath.Groups.Length + 1) * (1f + _opt.PerfSplitSeconds) + 30f);
            if (_opt.Prof) _endAt = Mathf.Max(_endAt, AbStart + ProfDump.TotalSeconds + 2f);
            if (_opt.WaterFx.Length > 0)
            {
                _endAt = Mathf.Max(_endAt, WaterFxAt + 5f); // ảnh được xếp lịch lúc kích (TickWaterFx)
            }
            else
            {
                _shotTimes.Add(EntrySeconds + (_opt.Pink || _opt.HideUi ? 6f : 5f));
                if (_opt.Ab.Length == 0) _shotTimes.Add(_endAt * 0.8f);
            }
            Log($"start mode={_opt.Mode} map={_opt.Map} weather={_opt.Weather} time={_opt.Time} bots={_opt.Bots} api={SystemInfo.graphicsDeviceType} res={Screen.width}x{Screen.height} " +
                $"gpu='{SystemInfo.graphicsDeviceName}' cpu='{SystemInfo.processorType}' quality={_opt.Quality} view={_opt.View} ab=[{string.Join(",", _opt.Ab)}] stress={_opt.Stress}");
            Log(_rec.Describe());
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
                    ApplyDisplayAndServer();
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
                    TryShowGun();
                    float t = Time.realtimeSinceStartup - _t0;
                    TickExtras(t);
                    TickWaterFx(t);
                    if (_shotIndex < _shotTimes.Count && t >= _shotTimes[_shotIndex])
                    {
                        Shot(_shotTimes[_shotIndex]);
                        _shotIndex++;
                    }
                    if (t >= _endAt || (_split != null && _split.Done))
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
            if (_respawned || _flow == null) return;
            if (_opt.ShotDeploy && !_killSent && _flow.Screen == MatchScreen.Playing && Time.realtimeSinceStartup - _t0 > 8f)
            {
                _killSent = true; // màn chọn chỗ chỉ hiện sau khi chết; server chỉ nhận khi BATTLE_DEV=1
                _ = _net.Room.Send("devKill", new System.Collections.Generic.Dictionary<string, object>());
            }
            if (_flow.Screen != MatchScreen.Deploy) return;
            if (_opt.ShotDeploy)
            {
                float now = Time.realtimeSinceStartup;
                if (_deployAt == 0f) _deployAt = now;
                if (!_deployShot && now - _deployAt > 3f)
                {
                    _deployShot = true;
                    ScreenCapture.CaptureScreenshot(_opt.ShotPrefix + "_deploy.png");
                }
                if (now - _deployAt < 4f) return;
            }
            var m = new RespawnMessage { at = "hq", role = "rifle" };
            string err = MessageValidator.Validate(m);
            if (err != null) { Fail("respawn sai: " + err); return; }
            _ = _net.Room.Send(MessageNames.Respawn, m.ToWire());
            _respawned = true;
            Log("respawn sent");
        }

        private void TryShowGun()
        {
            if (_gunDone || _opt.Gun.Length == 0) return;
            var weapon = FindFirstObjectByType<WeaponController>();
            var view = FindFirstObjectByType<WeaponViewModel>();
            if (weapon == null || weapon.Tables == null || view == null) return;
            _gunDone = true;
            if (!weapon.Tables.Catalog.Weapons.TryGetValue(_opt.Gun, out WeaponDef def)) { Log($"gun: id lạ '{_opt.Gun}', bỏ qua"); return; }
            view.SetShowcase(def, _opt.GunPose);
            Log($"gun: hiện {_opt.Gun} tư thế {_opt.GunPose} (chỉ đổi hình)");
        }

        private void RecordFrame(float dt)
        {
            float t = Time.realtimeSinceStartup - _t0;
            SmokeSample sample = _rec.Sample();
            if (t < EntrySeconds)
            {
                _entry.Add(dt, sample);
            }
            else
            {
                _steady.Add(dt, sample);
                _split?.Add(dt, sample);
                // Cửa sổ A/B bỏ 1,5 s đầu (FindObjects, đổi trạng thái hệ gây một nhịp giật không thuộc chi phí cần đo).
                if (_abWin != null && t >= AbStart + _abIndex * _opt.AbSeconds + 1.5f) _abWin.Add(dt, sample);
            }
            if (dt > 0.1f && _hitches.Count < 12) _hitches.Add($"{dt * 1000f:F0}ms@{t:F1}s");
        }

        /// <summary>Server, chất lượng, độ phân giải: áp trước khi tạo phòng. Giữ đúng cách người chơi đổi (GameSettings), không ghi PlayerPrefs.</summary>
        private void ApplyDisplayAndServer()
        {
            if (!string.IsNullOrEmpty(_opt.Server))
            {
                System.Reflection.FieldInfo f = typeof(NetClient).GetField("serverUrl", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (f != null) f.SetValue(_net, _opt.Server);
                else Log("không đặt được serverUrl (NetClient.serverUrl không còn)");
                Environment.SetEnvironmentVariable("TENTIDES_SERVER_URL", _opt.Server);
            }

            GameSettingsData d = GameSettings.Current;
            switch (_opt.Quality)
            {
                case "low": d.quality = GraphicsQuality.Low; break;
                case "medium": d.quality = GraphicsQuality.Medium; break;
                case "high": d.quality = GraphicsQuality.High; break;
            }
            d.vsync = false;
            if (_opt.MinimapZoom >= 0)
            {
                d.minimapZoom = _opt.MinimapZoom;
                d.minimapNorthUp = _opt.MinimapNorthUp;
            }
            TenTides.UI.HudPreview.State = _opt.HudState;
            if (_opt.Lang.Length > 0) TenTides.Localization.Loc.SetLanguage(_opt.Lang, persist: false);
            d.fpsCap = _opt.FpsCap;
            if (_opt.ResW > 0 && _opt.ResH > 0)
            {
                d.resolutionWidth = _opt.ResW;
                d.resolutionHeight = _opt.ResH;
                d.fullscreenMode = FullScreenMode.Windowed;
            }
            GameSettings.Set(d, save: false, applyToEngine: true);
            Application.targetFrameRate = _opt.FpsCap > 0 ? _opt.FpsCap : -1;
            QualitySettings.vSyncCount = 0;
            Log($"display: fpscap={_opt.FpsCap} quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} requested={_opt.ResW}x{_opt.ResH} screen={Screen.width}x{Screen.height} mode={Screen.fullScreenMode}");
        }

        private const float WaterFxAt = EntrySeconds + 2f;
        private float _waterStart = -1f;
        private float _waterNext;
        private Vector3 _waterPoint;

        /// <summary>Điểm trên mặt nước cách camera <paramref name="metres"/> m theo phương ngang; còn là bờ thì dò tiếp ra xa.</summary>
        private static Vector3 WaterAhead(Transform cam, float metres, float sea, LoadedMap map)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            Vector3 p = cam.position;
            for (float d = metres; d <= metres + 60f; d += 2f)
            {
                p = cam.position + fwd * d;
                p.y = sea;
                if (map.Terrain.SampleHeight(p) + map.Terrain.GetPosition().y < sea - 0.5f) break;
            }
            return p;
        }

        private void TickWaterFx(float t)
        {
            if (_opt.WaterFx.Length == 0 || t < WaterFxAt || _maps.CurrentMap == null) return;
            var pool = FindFirstObjectByType<WeaponFxPool>();
            Camera cam = Camera.main;
            if (pool == null || cam == null) return;
            bool first = _waterStart < 0f;
            if (first)
            {
                _waterStart = t;
                LoadedMap map = _maps.CurrentMap;
                float sea = WaterEvents.HasWater ? WaterEvents.SurfaceY : map.Meta.seaLevel;
                _waterPoint = WaterAhead(cam.transform, _opt.WaterFx == "bullets" ? 8f : _opt.WaterFx == "walk" ? 6f : 12f, sea, map);
                _shotTimes.Add(t + 0.15f);
                _shotTimes.Add(t + 0.5f);
                _shotTimes.Add(t + 1.2f);
                _shotTimes.Add(t + 3f);
                float bed = map.Terrain.SampleHeight(_waterPoint) + map.Terrain.GetPosition().y;
                Log($"waterfx {_opt.WaterFx} at={_waterPoint} hasWater={WaterEvents.HasWater} depth={sea - bed:F1}");
                Vector3 p = _waterPoint;
                Vector3 toward = Vector3.ProjectOnPlane(p - cam.transform.position, Vector3.up).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, toward);
                switch (_opt.WaterFx)
                {
                    case "blast": WaterImpact.TryBlast(p.x, p.y - 1f, p.z, WaterImpact.BlastRadius("frag")); break;
                    case "land": // nổ trên cạn, 20 m trước camera
                        Vector3 at = cam.transform.position + cam.transform.forward * 20f;
                        at.y = map.Terrain.SampleHeight(at) + map.Terrain.GetPosition().y;
                        TenTides.WreckSmoke.CombatFx.Instance.Explode(TenTides.WreckSmoke.ExplosionKind.Shell, at);
                        break;
                    case "shell": WaterImpact.TryBlast(p.x, p.y - 1.5f, p.z, WaterImpact.BlastRadius("shell")); break;
                    case "bullets":
                        for (int i = 0; i < 9; i++)
                        {
                            pool.SpawnWaterBullet(p + side * ((i - 4) * 0.8f), toward + Vector3.down * 0.4f,
                                WaterImpact.BulletColumn(i < 3 ? "pistol" : i < 6 ? "ar" : "sniper"));
                        }
                        break;
                }
            }
            // Đo GPU: mỗi 0,3 s một vụ nổ quanh điểm ngắm, luôn có khoảng 10 cột nước cùng lúc.
            if (_opt.WaterFx == "stress" && t >= _waterNext)
            {
                _waterNext = t + 0.3f;
                Vector2 o = UnityEngine.Random.insideUnitCircle * 6f;
                WaterImpact.TryBlast(_waterPoint.x + o.x, _waterPoint.y - 1f, _waterPoint.z + o.y, WaterImpact.BlastRadius("frag"));
            }
            if (_opt.WaterFx == "walk" && t >= _waterNext && t < _waterStart + 3f)
            {
                _waterNext = t + 0.25f;
                Vector3 p = _waterPoint + cam.transform.right * ((t - _waterStart) * 1.5f - 2f);
                WaterEvents.Raise(new WaterHit(p.x, p.y, p.z, 0.5f, first ? 0.6f : 0.12f, first ? WaterHitKind.Body : WaterHitKind.Wake));
            }
        }

        /// <summary>Bit mất chi thành chuỗi xem trước của lớp vết thương (bên -1 = trái).</summary>
        private static string LostSpec(int bits)
        {
            var parts = new System.Collections.Generic.List<string>();
            if ((bits & TenTides.Core.Combat.WoundState.Bits.LostArmL) != 0) parts.Add("lostarm,-1");
            if ((bits & TenTides.Core.Combat.WoundState.Bits.LostArmR) != 0) parts.Add("lostarm,1");
            if ((bits & TenTides.Core.Combat.WoundState.Bits.LostLegL) != 0) parts.Add("lostleg,-1");
            if ((bits & TenTides.Core.Combat.WoundState.Bits.LostLegR) != 0) parts.Add("lostleg,1");
            return string.Join(";", parts);
        }

        /// <summary>Mỗi hàng 4 lính Xanh bên trái, 4 lính Đỏ bên phải, quay chéo về camera; tên khác nhau nên ra đủ biến thể.</summary>
        private void SpawnSoldiers()
        {
            RemotePlayers players = FindFirstObjectByType<RemotePlayers>();
            Terrain ground = _maps.CurrentMap.Terrain;
            Vector3 fwd = Vector3.ProjectOnPlane(_viewLook - _viewPos, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            foreach (string row in _opt.Soldiers.Split(','))
            {
                string[] part = row.Split(':');
                if (players == null || !float.TryParse(part[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float dist)) continue;
                for (int i = 0; i < 8; i++)
                {
                    bool red = i >= 4;
                    Vector3 at = _viewPos + fwd * dist + right * ((i - 3.5f) * 1.1f);
                    at.y = ground.SampleHeight(at) + ground.GetPosition().y;
                    GameObject soldier = players.SpawnPreview($"Smoke_{row}_{i}", at, Quaternion.LookRotation(-fwd) * Quaternion.Euler(0f, i % 2 == 0 ? 30f : -30f, 0f),
                        red ? "red" : "blue", part.Length > 1 ? part[1] : "",
                        // mất tay thì chỉ còn súng lục
                        !TenTides.Core.Combat.WoundState.CanTwoHand(_opt.Wounds) || (_opt.Wounds & 0x20000) != 0 || ((_opt.Wounds & 0x10000) != 0 && i % 2 == 1) ? "p92" : i % 4 == 3 ? "m249" : "m416", _opt.Wounds);
                    if (!string.IsNullOrEmpty(_opt.Wound)) TenTides.Core.Combat.GoreBus.RaisePreview(soldier, _opt.Wound);
                    // Bit mất chi của -tt-wounds cũng ẩn chi như lính thật.
                    string lost = LostSpec(_opt.Wounds);
                    if (lost.Length > 0) TenTides.Core.Combat.GoreBus.RaisePreview(soldier, lost);
                }
            }
            Log($"soldiers: {_opt.Soldiers}");
        }

        /// <summary>Camera cố định, xác xe cháy, ẩn UI, cửa sổ A/B và quét vật liệu hồng. Chỉ bật khi có cờ tương ứng.</summary>
        private void TickExtras(float t)
        {
            if (SmokeStress.Count > 0) SmokeStress.Tick(Time.timeAsDouble);
            if (_opt.SmokeWall > 0 && _viewSet)
            {
                _wall ??= new SmokeWall(_opt.SmokeWall, _viewPos, _viewLook, _maps.CurrentMap.Terrain);
                string census = _wall.Tick(t);
                if (census != null) Log(census);
            }

            if (!_terrainLogged && _maps.CurrentMap != null && t >= 10f)
            {
                _terrainLogged = true;
                LogTerrain(_maps.CurrentMap);
                ApplyTerrainTest(_maps.CurrentMap.Terrain);
            }

            if (!_viewDone && !string.IsNullOrEmpty(_opt.View) && t >= 8f && _maps.CurrentMap != null)
            {
                _viewDone = true;
                Camera cam = Camera.main;
                string why = "không có camera";
                Vector3 pos = Vector3.zero;
                Vector3 look = Vector3.zero;
                if (cam != null && SmokeViews.TryPick(_opt.View, _maps.CurrentMap, out pos, out look, out why))
                {
                    SmokeCameraRig.Install(cam, pos, look);
                    _viewSet = true;
                    _viewPos = pos;
                    _viewLook = look;
                    Log($"view {_opt.View} map={_maps.CurrentMap.MapId} pos={pos} look={look}");
                }
                else
                {
                    Log($"view {_opt.View}: không đặt được ({why})");
                }
            }

            if (!_stressDone && _opt.Stress > 0 && t >= EntrySeconds - 2f && _maps.CurrentMap != null)
            {
                _stressDone = true;
                Camera cam = Camera.main;
                Vector3 center = _viewSet ? _viewPos : (cam != null ? cam.transform.position : Vector3.zero);
                Vector3 fwd = _viewSet ? _viewLook - _viewPos : (cam != null ? cam.transform.forward : Vector3.forward);
                SmokeStress.SpawnWrecks(_opt.Stress, center, fwd, _maps.CurrentMap.Terrain);
                Log($"stress: {SmokeStress.Count} xác xe cháy quanh {center}");
            }

            if (!_soldiersDone && _viewSet && !string.IsNullOrEmpty(_opt.Soldiers))
            {
                _soldiersDone = true;
                SpawnSoldiers();
            }

            if (_opt.HideUi && Time.realtimeSinceStartup >= _nextHideUi)
            {
                _nextHideUi = Time.realtimeSinceStartup + 0.5f;
                SmokeToggles.Set("ui", true);
            }

            if (_opt.Pink && !_pinkDone && t >= EntrySeconds + 3f)
            {
                _pinkDone = true;
                var samples = new List<string>();
                int bad = SmokePink.Scan(samples, out int total, out int nullMat);
                Log($"pink: renderers={total} badMaterials={bad} nullMaterialSlots={nullMat} map={_maps.CurrentMap?.MapId}");
                foreach (string smp in samples) Log("pink-sample: " + smp);
            }

            if (_opt.PerfSplit && _split == null && t >= AbStart && _maps.CurrentMap != null) _split = new PerfSplitRunner(_opt.PerfSplitSeconds, _maps.CurrentMap, Log);
            _split?.Tick();

            if (_opt.Prof && _prof == null && t >= AbStart) _prof = new ProfDump(Log);
            _prof?.Tick();

            if (_opt.Ab.Length > 0 && t >= AbStart)
            {
                if (_abIndex < 0) Log("census: " + SmokeToggles.Census());
                int idx = Mathf.Min((int)((t - AbStart) / _opt.AbSeconds), 2 * _opt.Ab.Length + 1);
                if (idx != _abIndex) SwitchAb(idx);
            }
        }

        /// <summary>Chẩn đoán: địa hình có được vẽ trong bản build không (trạng thái Terrain, shader, độ cao, lớp).</summary>
        private void LogTerrain(LoadedMap map)
        {
            Terrain tr = map.Terrain;
            if (tr == null) { Log("terrain: null"); return; }
            Material mt = tr.materialTemplate;
            Camera cam = Camera.main;
            Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
            Log($"terrain: enabled={tr.enabled} active={tr.gameObject.activeInHierarchy} layer={tr.gameObject.layer} pos={tr.GetPosition()} size={tr.terrainData.size} " +
                $"drawHeightmap={tr.drawHeightmap} instanced={tr.drawInstanced} mat={(mt != null ? mt.shader.name : "null")} supported={(mt != null && mt.shader.isSupported)} " +
                $"layers={tr.terrainData.terrainLayers.Length} camPos={cp} groundAtCam={tr.SampleHeight(cp) + tr.GetPosition().y:F1} cullMask={(cam != null ? cam.cullingMask : 0)} " +
                $"keywords=[{(mt != null ? string.Join(",", mt.shaderKeywords) : "")}] passes={(mt != null ? mt.passCount : 0)} sea={map.Meta.seaLevel} water={(map.WaterObject != null ? map.WaterObject.transform.position.y.ToString("F1") : "none")}");
        }

        private void ApplyTerrainTest(Terrain tr)
        {
            if (tr == null || string.IsNullOrEmpty(_opt.TerrainTest)) return;
            switch (_opt.TerrainTest)
            {
                case "noinst": tr.drawInstanced = false; break;
                case "lit": tr.materialTemplate = new Material(ShaderLibrary.Find("Universal Render Pipeline/Terrain/Lit")); break;
                case "none": tr.materialTemplate = null; break;
            }
            Log("terrain-test " + _opt.TerrainTest);
        }

        /// <summary>Cửa sổ A/B xen kẽ: chẵn = nền (base), lẻ = tắt hệ thứ (idx-1)/2. Xen kẽ để trôi tải theo thời gian không dồn vào một hệ.</summary>
        private string AbName(int idx)
        {
            return idx >= 1 && idx <= 2 * _opt.Ab.Length && (idx & 1) == 1 ? _opt.Ab[(idx - 1) / 2] : null;
        }

        private void SwitchAb(int idx)
        {
            CloseAb();
            string prev = AbName(_abIndex);
            if (prev != null) SmokeToggles.Set(prev, false);
            _abIndex = idx;
            string name = AbName(idx);
            if (name != null)
            {
                if (!SmokeToggles.Set(name, true)) Log("ab: công tắc lạ " + name);
                _abLabel = "off:" + name;
            }
            else
            {
                _abLabel = idx <= 2 * _opt.Ab.Length ? "base" : "";
            }
            _abWin = idx <= 2 * _opt.Ab.Length ? new SmokeWindow(_rec.AudioNames) : null;
        }

        private void CloseAb()
        {
            if (_abWin != null && _abWin.Frames > 0) Log($"ab[{_abLabel}] {_abWin}");
            _abWin = null;
        }

        private void Shot(float at)
        {
            if (string.IsNullOrEmpty(_opt.ShotPrefix)) return;
            string path = _opt.WaterFx.Length > 0
                ? $"{_opt.ShotPrefix}_{(at - _waterStart).ToString("F2", CultureInfo.InvariantCulture)}s.png"
                : $"{_opt.ShotPrefix}_{at:F0}s.png";
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            StartCoroutine(ShotAtEndOfFrame(path));
        }

        private System.Collections.IEnumerator ShotAtEndOfFrame(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) { Log("shot lỗi " + path); yield break; }
            float magenta = _opt.Pink ? SmokePink.MagentaFraction(tex) : -1f;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Log($"shot {path} size={tex.width}x{tex.height}" + (magenta >= 0f ? $" magentaFraction={magenta:P3}" : ""));
            Destroy(tex);
        }

        private void Report()
        {
            if (_split != null && !_split.Done) _split.Report();
            CloseAb();
            _prof?.Dispose();
            if (AbName(_abIndex) != null) SmokeToggles.Set(AbName(_abIndex), false);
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
