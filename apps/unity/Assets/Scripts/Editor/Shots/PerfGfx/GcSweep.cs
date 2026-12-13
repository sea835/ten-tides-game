using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Colyseus;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.TerrainView;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Scripting;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots.PerfGfx
{
    /// <summary>
    /// Quét cấp phát GC theo từng hàm Update/LateUpdate của mọi MonoBehaviour trong cảnh trận (P2_Battle), Edit mode, không vào Play:
    /// mở cảnh, nạp Frontier, dựng phòng giả (Room&lt;IslandState&gt; với 31 lính, cờ, kill feed, vòng bo) gắn vào NetClient (không kết nối
    /// mạng: serverUrl trỏ cổng 9), gọi Awake/OnEnable/Start rồi lặp N khung gọi Update/LateUpdate của từng component qua delegate,
    /// đếm cấp phát bằng Recorder "GC.Alloc" lọc luồng hiện tại (cách của Is.Not.AllocatingGCMemory; GC.GetAllocatedBytesForCurrentThread
    /// luôn trả 0 trên Mono của Unity — lần quét đầu ra 0 B cho mọi hàm) và byte xấp xỉ bằng Profiler.GetMonoUsedSizeLong.
    /// Ghi bảng lần cấp phát/khung theo Type.Method và ms tối đa
    /// ở 10 khung đầu (dấu hiệu khựng lúc vào trận). Chạy:
    /// <c>PERFGFX_DIR=&lt;thư mục&gt; PERFGFX_TAG=before unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.PerfGfx.GcSweep.Run</c>.
    /// Giới hạn: không có vòng UI Toolkit/render của Player loop, không giải mã patch Colyseus, Time.deltaTime của Edit mode.
    /// </summary>
    public static class GcSweep
    {
        private const int WarmFrames = 30;
        private const int MeasureFrames = 120;
        private const int Players = 31;

        private sealed class Stat
        {
            public string Key;
            public long Bytes;
            public long Allocs;
            public long Calls;
            public double MaxEarlyMs;
            public double TotalMs;
            public int Exceptions;
            public string FirstError;
        }

        private sealed class Entry
        {
            public MonoBehaviour Mb;
            public Action Update;
            public Action LateUpdate;
            public string Name;
        }

        private static readonly string[] SkipStartTypes =
        {
            "NetClient", "BattleConnection", "Bench", "BuildSmoke", "SmokeScene", "SmokeProbe", "MatchFlow",
        };

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("PERFGFX_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/PerfGfxShots"));
            string tag = Environment.GetEnvironmentVariable("PERFGFX_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "gc";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            LoadedMap map = null;
            try
            {
                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                var net = Object.FindFirstObjectByType<NetClient>();
                if (net == null) throw new InvalidOperationException("Cảnh thiếu NetClient");
                SetField(net, "serverUrl", "ws://127.0.0.1:9");
                SetField(net, "connectOnStart", false);

                map = LoadMap("frontier");
                Vector3 basePos = BasePos(map);
                FakeRoom(net, map, basePos);
                // Hệ dịch UI tự sinh lúc chạy (RuntimeInitializeOnLoadMethod), không nằm trong cảnh: gắn tay để đo LateUpdate của nó.
                Type locRt = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("TenTides.Localization.LocalizationRuntime")).FirstOrDefault(t => t != null);
                if (locRt != null && Object.FindFirstObjectByType(locRt) == null) new GameObject("LocalizationRuntime").AddComponent(locRt);

                Camera cam = Camera.main;
                RenderTexture rt = null;
                if (cam != null)
                {
                    foreach (Behaviour b in cam.GetComponents<Behaviour>())
                    {
                        if (b != null && b.GetType().FullName.Contains("Cinemachine")) b.enabled = false;
                    }
                    rt = new RenderTexture(1280, 720, 24);
                    cam.targetTexture = rt;
                    cam.transform.SetPositionAndRotation(basePos + Vector3.up * 1.7f, Quaternion.Euler(0f, 90f, 0f));
                }

                var stats = new Dictionary<string, Stat>();
                var entries = new List<Entry>();
                var known = new HashSet<MonoBehaviour>();
                Rescan(entries, known, stats);

                var sw = new Stopwatch();
                var frameMs = new List<double>();
                long frameBytesMeasured = 0;
                for (int frame = 0; frame < WarmFrames + MeasureFrames; frame++)
                {
                    if (frame == 2 || frame == 10 || frame == 25) Rescan(entries, known, stats);
                    bool measure = frame >= WarmFrames;
                    bool early = frame < 10;
                    var frameSw = Stopwatch.StartNew();
                    foreach (Entry e in entries) Call(e, e.Update, ".Update", stats, sw, measure, early);
                    foreach (Entry e in entries) Call(e, e.LateUpdate, ".LateUpdate", stats, sw, measure, early);
                    SyntheticNet(net, stats, sw, measure, early, frame);
                    if (cam != null)
                    {
                        Stat s = Get(stats, "Camera.Render (URP)");
                        Begin();
                        sw.Restart();
                        cam.Render();
                        sw.Stop();
                        int n = End(out long bytes);
                        Record(s, n, bytes, sw.Elapsed.TotalMilliseconds, measure, early);
                    }
                    frameSw.Stop();
                    frameMs.Add(frameSw.Elapsed.TotalMilliseconds);
                }

                frameBytesMeasured = stats.Values.Sum(x => x.Bytes);
                long frameAllocs = stats.Values.Sum(x => x.Allocs);
                if (cam != null) cam.targetTexture = null;
                if (rt != null) Object.DestroyImmediate(rt);

                log.AppendLine($"[GcSweep] {tag}: {entries.Count} hàm-chủ, {MeasureFrames} khung đo sau {WarmFrames} khung làm nóng, {Players} lính giả, map frontier");
                log.AppendLine($"Tổng/khung (gồm cả Camera.Render): {frameAllocs / (double)MeasureFrames:F1} lần cấp phát, ≈ {frameBytesMeasured / (double)MeasureFrames:F0} B (heap Mono, xấp xỉ)");
                log.AppendLine("Khung 0–9 (ms, Edit mode): " + string.Join(" ", frameMs.Take(10).Select(x => x.ToString("F1"))));
                log.AppendLine();
                log.AppendLine("| # | Hàm | lần cấp phát/khung | ≈B/khung | ms TB | ms max 10 khung đầu | lỗi |");
                log.AppendLine("|---|---|---|---|---|---|---|");
                int rank = 0;
                foreach (Stat s in stats.Values.OrderByDescending(x => x.Allocs).ThenByDescending(x => x.Bytes))
                {
                    if (rank >= 40 && s.Allocs == 0) break;
                    rank++;
                    log.AppendLine($"| {rank} | {s.Key} | {s.Allocs / (double)MeasureFrames:F1} | {s.Bytes / (double)MeasureFrames:F0} | {s.TotalMs / MeasureFrames:F3} | {s.MaxEarlyMs:F1} | {s.Exceptions} |");
                }
                log.AppendLine();
                log.AppendLine("Chậm nhất 10 khung đầu:");
                foreach (Stat s in stats.Values.OrderByDescending(x => x.MaxEarlyMs).Take(15))
                {
                    log.AppendLine($"  {s.Key}: {s.MaxEarlyMs:F1} ms");
                }
                log.AppendLine();
                log.AppendLine("Lỗi khi gọi (Edit mode thiếu phụ thuộc):");
                foreach (Stat s in stats.Values.Where(x => x.Exceptions > 0))
                {
                    log.AppendLine($"  {s.Key} ×{s.Exceptions}: {s.FirstError}");
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI: " + e);
                code = 1;
            }
            finally
            {
                map?.Dispose();
            }
            File.WriteAllText(Path.Combine(dir, tag + "_gcsweep.txt"), log.ToString());
            Debug.Log("[GcSweep]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        private static Action<IslandState, bool> _patch;
        private static long _flushSeq;

        /// <summary>
        /// Phần đường mạng mà Edit mode không tự chạy (wave M perf-gc2): mỗi khung một "gói patch" (NetClient.HandleStateChange cùng mọi
        /// người nghe OnStateUpdated: RemotePlayers, VehicleWorld, HUD...) và một lần gửi `move` (NetClient.FlushMoveNow). Số liệu theo LẦN GỌI:
        /// ở build thật patch tới ~20 Hz và `move` 15 Hz, nên chia cho tỉ lệ khung hình để ra B/khung.
        /// </summary>
        private static void SyntheticNet(NetClient net, Dictionary<string, Stat> stats, Stopwatch sw, bool measure, bool early, int frame)
        {
            if (_patch == null)
            {
                MethodInfo mi = typeof(NetClient).GetMethod("HandleStateChange", BindingFlags.Instance | BindingFlags.NonPublic);
                _patch = (Action<IslandState, bool>)Delegate.CreateDelegate(typeof(Action<IslandState, bool>), net, mi);
            }

            IslandState state = net.Room?.State;
            if (state == null) return;
            Stat sp = Get(stats, "[mỗi lần] NetClient.HandleStateChange (gói patch)");
            Begin();
            sw.Restart();
            _patch(state, false);
            sw.Stop();
            Record(sp, End(out long b1), b1, sw.Elapsed.TotalMilliseconds, measure, early);

            Stat sf = Get(stats, "[mỗi lần] NetClient.FlushMoveNow (gửi move)");
            _flushSeq++;
            var m = new MoveSample { x = 1.0 + _flushSeq * 0.05, y = 2.0, z = 3.0 + _flushSeq * 0.02, rotY = 0.5, moving = true, gait = 1 };
            Begin();
            sw.Restart();
            net.FlushMoveNow(in m);
            sw.Stop();
            Record(sf, End(out long b2), b2, sw.Elapsed.TotalMilliseconds, measure, early);
        }

        private static Recorder _rec;
        private static long _monoBefore;

        /// <summary>Bắt đầu đếm cấp phát của luồng chính (cùng cách Is.Not.AllocatingGCMemory của Unity Test Framework).</summary>
        public static void Begin()
        {
            if (_rec == null) _rec = Recorder.Get("GC.Alloc");
            _rec.enabled = false;
            _rec.FilterToCurrentThread();
            _monoBefore = Profiler.GetMonoUsedSizeLong();
            _rec.enabled = true;
        }

        /// <summary>Số lần cấp phát và số byte heap Mono tăng (byte là xấp xỉ: heap Mono tăng theo khối, lần nào GC chạy thì bỏ số âm; Editor không cho tắt GC).</summary>
        public static int End(out long bytes)
        {
            _rec.enabled = false;
            _rec.CollectFromAllThreads();
            bytes = Math.Max(0, Profiler.GetMonoUsedSizeLong() - _monoBefore);
            return _rec.sampleBlockCount;
        }

        /// <summary>
        /// Kiểm nhanh vài hàm đã sửa GC (chạy: unity_exec … GcSweep.Micro): số lần cấp phát của lần gọi thứ hai trở đi.
        /// </summary>
        public static void Micro()
        {
            var log = new StringBuilder();
            var go = new GameObject("CommsWorldMicro");
            try
            {
                var w = go.AddComponent<TenTides.CommsView.CommsWorld>();
                var s = new IslandState { phase = "battle" };
                s.players.Add("p0", new PlayerState { alive = true });
                var dest = new List<TenTides.CommsView.PingMarkerHudItem>();
                w.StepMarkers(s, "p0", null, 1920f, 1080f, Vector3.zero, 1000.0, dest);
                Action step = () => w.StepMarkers(s, "p0", null, 1920f, 1080f, Vector3.zero, 1016.0, dest);
                log.AppendLine("StepMarkers lần 1 của delegate: " + Count(step));
                log.AppendLine("StepMarkers lần 2 của delegate: " + Count(step));
                log.AppendLine("StepMarkers lần 3 của delegate: " + Count(step));
                log.AppendLine("Board.Update(null fn): " + Count(() => w.Board.Update(1016.0, null)));
                log.AppendLine("empty: " + Count(() => { }));
                var rp = new List<TenTides.Core.Comms.ReplayPlayer>();
                TenTides.CommsView.CommsUtils.BuildReplayPlayers(s, rp);
                log.AppendLine("BuildReplayPlayers: " + Count(() => TenTides.CommsView.CommsUtils.BuildReplayPlayers(s, rp)));
            }
            catch (Exception e)
            {
                log.AppendLine("LỖI " + e);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            Debug.Log("[GcMicro]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        private static int Count(Action a)
        {
            Begin();
            a();
            return End(out _);
        }

        private static void Call(Entry e, Action a, string suffix, Dictionary<string, Stat> stats, Stopwatch sw, bool measure, bool early)
        {
            if (a == null || e.Mb == null || !e.Mb.isActiveAndEnabled) return;
            Stat s = Get(stats, e.Name + suffix);
            Begin();
            sw.Restart();
            try
            {
                a();
            }
            catch (Exception ex)
            {
                s.Exceptions++;
                if (s.FirstError == null) s.FirstError = ex.GetType().Name + ": " + Trim(ex.Message);
                // Lỗi lặp lại mỗi khung làm sai bảng (chuỗi ngoại lệ): bỏ hàm này.
                if (s.Exceptions >= 3)
                {
                    if (suffix == ".Update") e.Update = null; else e.LateUpdate = null;
                }
                sw.Stop();
                End(out _);
                return;
            }
            sw.Stop();
            int count = End(out long bytes);
            Record(s, count, bytes, sw.Elapsed.TotalMilliseconds, measure, early);
        }

        private static string Trim(string m) => m == null ? "" : (m.Length > 140 ? m.Substring(0, 140) : m).Replace('\n', ' ');

        private static void Record(Stat s, int count, long bytes, double ms, bool measure, bool early)
        {
            if (early) s.MaxEarlyMs = Math.Max(s.MaxEarlyMs, ms);
            if (!measure) return;
            s.Allocs += count;
            s.Bytes += bytes;
            s.Calls++;
            s.TotalMs += ms;
        }

        private static Stat Get(Dictionary<string, Stat> stats, string key)
        {
            if (!stats.TryGetValue(key, out Stat s))
            {
                s = new Stat { Key = key };
                stats[key] = s;
            }
            return s;
        }

        /// <summary>Tìm MonoBehaviour mới (kể cả do hệ khác sinh ra), gọi Awake/OnEnable/Start một lần rồi thêm vào danh sách khung.</summary>
        private static void Rescan(List<Entry> entries, HashSet<MonoBehaviour> known, Dictionary<string, Stat> stats)
        {
            MonoBehaviour[] all = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var fresh = all.Where(m => m != null && known.Add(m)).ToList();
            foreach (string stage in new[] { "Awake", "OnEnable", "Start" })
            {
                foreach (MonoBehaviour mb in fresh)
                {
                    if (mb == null || !mb.isActiveAndEnabled) continue;
                    string tn = mb.GetType().Name;
                    string ns = mb.GetType().Namespace ?? "";
                    if (ns.StartsWith("UnityEngine") || ns.StartsWith("Unity.") || ns.StartsWith("Cinemachine")) continue;
                    if (stage == "Start" && Array.IndexOf(SkipStartTypes, tn) >= 0) continue;
                    if (ns.Contains("Voice") || ns.Contains("Lobby")) continue;
                    MethodInfo mi = Find(mb.GetType(), stage);
                    if (mi == null || mi.ReturnType != typeof(void) || mi.GetCustomAttribute<AsyncStateMachineAttribute>() != null) continue;
                    Stat s = Get(stats, mb.GetType().FullName + "." + stage);
                    var sw = Stopwatch.StartNew();
                    try { mi.Invoke(mb, null); }
                    catch (Exception ex)
                    {
                        s.Exceptions++;
                        if (s.FirstError == null) s.FirstError = (ex.InnerException ?? ex).GetType().Name + ": " + Trim((ex.InnerException ?? ex).Message);
                    }
                    sw.Stop();
                    s.MaxEarlyMs = Math.Max(s.MaxEarlyMs, sw.Elapsed.TotalMilliseconds);
                }
            }
            foreach (MonoBehaviour mb in fresh)
            {
                if (mb == null) continue;
                string ns = mb.GetType().Namespace ?? "";
                if (ns.StartsWith("UnityEngine") || ns.StartsWith("Unity.") || ns.Contains("Voice") || ns.Contains("Lobby")) continue;
                var e = new Entry { Mb = mb, Name = mb.GetType().FullName };
                e.Update = Bind(mb, "Update");
                e.LateUpdate = Bind(mb, "LateUpdate");
                if (e.Update != null || e.LateUpdate != null) entries.Add(e);
            }
        }

        private static Action Bind(MonoBehaviour mb, string name)
        {
            MethodInfo mi = Find(mb.GetType(), name);
            if (mi == null || mi.ReturnType != typeof(void) || mi.GetParameters().Length != 0) return null;
            return (Action)Delegate.CreateDelegate(typeof(Action), mb, mi);
        }

        private static MethodInfo Find(Type t, string name)
        {
            for (; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                MethodInfo mi = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
                if (mi != null) return mi;
            }
            return null;
        }

        public static LoadedMap LoadMap(string mapId)
        {
            var loader = Object.FindFirstObjectByType<RoomMapLoader>();
            var options = (MapVisualOptions)typeof(RoomMapLoader)
                .GetMethod("BuildVisualOptions", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(loader, null);
            LoadedMap map = MapLoader.Load(mapId, 1, options);
            typeof(RoomMapLoader).GetField("_currentMap", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(loader, map);
            SetField(loader, "_loadedMapId", mapId);
            SetField(loader, "_loadedSeed", 1u);
            foreach (TerrainTexturer t in Object.FindObjectsByType<TerrainTexturer>(FindObjectsSortMode.None)) t.Apply(map);
            var grass = Object.FindFirstObjectByType<GrassField>();
            if (grass != null) grass.BuildNow(map);
            var atmo = Object.FindFirstObjectByType<AtmosphereController>();
            if (atmo != null) atmo.BindMap(map);
            return map;
        }

        public static Vector3 BasePos(LoadedMap map)
        {
            BasePlacement b = map.Placements != null && map.Placements.bases != null ? map.Placements.bases.blue : null;
            var p = b != null ? new Vector3(-b.x, 0f, b.z) : Vector3.zero;
            if (map.Terrain != null) p.y = map.Terrain.SampleHeight(p) + map.Terrain.transform.position.y;
            return p;
        }

        /// <summary>Phòng giả: state chiến trường 31 lính (mình là p0, phe xanh), 5 cờ, 6 dòng kill feed, vòng bo, đang đánh.</summary>
        private static void FakeRoom(NetClient net, LoadedMap map, Vector3 basePos)
        {
            var room = new Room<IslandState>("battle");
            var ser = new Colyseus.SchemaSerializer<IslandState>();
            var s = new IslandState
            {
                mode = "battle",
                battleMode = "war",
                phase = "battle",
                clock = 0.79,
                weather = "sunny",
                timeLeft = 600,
                ticketsBlue = 298,
                ticketsRed = 300,
                aliveCount = Players,
                zone = new ZoneState { x = 0, z = 0, r = 400, nx = 0, nz = 0, nr = 300, timeLeft = 60 },
                settings = new RoomSettingsState(),
            };
            var rng = new System.Random(7);
            for (int i = 0; i < Players; i++)
            {
                string id = "p" + i;
                bool blue = i % 2 == 0;
                // Toạ độ web: x web = −x Unity. Lính rải trong 60 m quanh căn cứ xanh.
                double wx = -basePos.x + (rng.NextDouble() - 0.5) * 120.0;
                double wz = basePos.z + (rng.NextDouble() - 0.5) * 120.0;
                float uy = map.Terrain != null ? map.Terrain.SampleHeight(new Vector3((float)-wx, 0f, (float)wz)) + map.Terrain.transform.position.y : basePos.y;
                var kit = new KitState { primary1 = "m416", pistol = "p92", active = "primary1", mag1 = 30, magP = 15, money = 4000, frag = 1, bandage = 2, armor = 2, armorHp = 100, helmet = 2, helmetHp = 100 };
                kit.ammo.Add("556", (ushort)120);
                var p = new PlayerState
                {
                    name = "Lính " + i,
                    sessionId = id,
                    x = wx,
                    y = uy,
                    z = wz,
                    rotY = rng.NextDouble() * 6.28,
                    moving = i % 3 != 0,
                    hp = 100,
                    maxHp = 100,
                    alive = true,
                    team = blue ? "blue" : "red",
                    bot = i != 0,
                    kit = kit,
                    gait = (byte)(i % 3),
                    badge = new BadgeState { rank = (byte)(i % 10) },
                    gear = new GearState { cls = i % 4 == 0 ? "medic" : "assault" },
                };
                s.players.Add(id, p);
            }
            string[] names = { "A", "B", "C", "D", "E" };
            FlagPlacement[] flags = map.Placements != null ? map.Placements.flags : null;
            for (int i = 0; i < 5; i++)
            {
                FlagPlacement fp = flags != null && i < flags.Length ? flags[i] : null;
                s.flags.Add(names[i], new FlagState { name = names[i], x = fp != null ? fp.x : i * 50, z = fp != null ? fp.z : 0, y = fp != null ? fp.y : 0, r = 15, owner = i < 2 ? "blue" : "red", progress = 0.5 });
            }
            for (int i = 0; i < 6; i++)
            {
                s.feed.items.Add(new KillState { killer = "p" + (i + 1), victim = "p" + (i + 2), weapon = "m416", headshot = i % 2 == 0, n = (uint)(i + 1) });
            }
            string[] kinds = { "tank", "tank", "jeep", "rhib", "mortar", "hmg_nest" };
            for (int i = 0; i < kinds.Length; i++)
            {
                double vx = -basePos.x + 8.0 + i * 6.0;
                double vz = basePos.z + 12.0;
                float vy = map.Terrain != null ? map.Terrain.SampleHeight(new Vector3((float)-vx, 0f, (float)vz)) + map.Terrain.transform.position.y : basePos.y;
                s.vehicles.Add("v" + i, new VehicleState { kind = kinds[i], x = vx, y = vy, z = vz, rotY = i * 0.7, turret = i * 0.3, hp = 400, team = i % 2 == 0 ? "blue" : "red", moving = i < 3 });
            }
            ser.Decoder.State = s;
            typeof(Room<IslandState>).GetField("Serializer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(room, ser);
            // Kết nối "mở" giả: IsConnected = true, gói gửi đi rơi vào hố (để NetClient.Update/FlushMove chạy đường gửi thật).
            room.Connection = new Connection("ws://127.0.0.1:9", null) { IsOpen = true, Transmit = _ => System.Threading.Tasks.Task.CompletedTask };
            SetField(net, "_room", room);
            PropertyInfo pid = typeof(NetClient).GetProperty("MyPlayerId");
            pid.SetValue(net, "p0");
        }

        private static void SetField(object o, string name, object value)
        {
            for (Type t = o.GetType(); t != null; t = t.BaseType)
            {
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (f != null) { f.SetValue(o, value); return; }
            }
            Debug.LogWarning("[GcSweep] không có trường " + name + " trên " + o.GetType().Name);
        }
    }
}
