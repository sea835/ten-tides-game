using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace TenTides.Bench
{
    /// <summary>
    /// -tt-prof: in bảng ms/khung theo ProfilerMarker, tách luồng chính (recorder chỉ gom luồng hiện tại) và các luồng khác (luồng vẽ, job).
    /// Bản Development có đủ marker (kể cả "Lớp.LateUpdate() [Invoke]"); bản release chỉ có marker Unity cho phép.
    /// Kèm kiểm kê renderer: số khe vật liệu ≈ số draw mỗi lượt vẽ.
    /// </summary>
    public sealed class ProfDump : IDisposable
    {
        private const float ProbeSeconds = 2f;
        private const float MeasureSeconds = 10f;
        public const float TotalSeconds = ProbeSeconds + MeasureSeconds;
        private const int Keep = 150;

        private sealed class Row
        {
            public string Name;
            public ProfilerRecorderHandle Handle;
            public ProfilerRecorder All, Main;
            public double AllNs, MainNs, Calls;
        }

        private readonly Action<string> _log;
        private readonly List<Row> _rows = new List<Row>();
        private float _since;
        private int _frames;
        private bool _measuring, _done;

        public ProfDump(Action<string> log)
        {
            _log = log;
            Census();
            var handles = new List<ProfilerRecorderHandle>(4096);
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (ProfilerRecorderHandle h in handles)
            {
                ProfilerRecorderDescription d = ProfilerRecorderHandle.GetDescription(h);
                if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                var row = new Row { Name = d.Name, Handle = h, All = new ProfilerRecorder(h) };
                row.All.Start();
                _rows.Add(row);
            }
            _log($"[Prof] developmentBuild={Debug.isDebugBuild} timeMarkers={_rows.Count}");
            _since = Time.realtimeSinceStartup;
        }

        public void Tick()
        {
            if (_done) return;
            _frames++;
            foreach (Row r in _rows)
            {
                if (r.All.Valid && r.All.Count > 0)
                {
                    ProfilerRecorderSample s = r.All.GetSample(0);
                    r.AllNs += s.Value;
                    r.Calls += s.Count;
                }
                if (_measuring && r.Main.Valid && r.Main.Count > 0) r.MainNs += r.Main.GetSample(0).Value;
            }
            float age = Time.realtimeSinceStartup - _since;
            if (!_measuring && age >= ProbeSeconds) StartMeasure();
            else if (_measuring && age >= MeasureSeconds) Report();
        }

        /// <summary>Chỉ giữ các marker tốn nhất rồi mới tạo recorder luồng chính, để bộ đo bớt tự tốn.</summary>
        private void StartMeasure()
        {
            _rows.Sort((a, b) => b.AllNs.CompareTo(a.AllNs));
            for (int i = _rows.Count - 1; i >= Keep; i--) { _rows[i].All.Dispose(); _rows.RemoveAt(i); }
            foreach (Row r in _rows)
            {
                r.AllNs = r.Calls = 0;
                r.Main = new ProfilerRecorder(r.Handle, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                r.Main.Start();
            }
            _measuring = true;
            _since = Time.realtimeSinceStartup;
            _frames = 0;
        }

        private void Report()
        {
            var c = CultureInfo.InvariantCulture;
            double k = 1e-6 / Math.Max(1, _frames);
            _log($"[Prof] frames={_frames} | name | main_ms | other_threads_ms | calls/frame  (ms lồng nhau: cha gồm cả con)");
            _rows.Sort((a, b) => b.MainNs.CompareTo(a.MainNs));
            foreach (Row r in _rows)
            {
                double main = r.MainNs * k, other = (r.AllNs - r.MainNs) * k;
                if (main < 0.03 && other < 0.1) continue;
                _log(string.Format(c, "[Prof] {0} | {1:F2} | {2:F2} | {3:F0}", r.Name, main, other, r.Calls / Math.Max(1, _frames)));
            }
            Dispose();
        }

        private void Census()
        {
            var rows = new Dictionary<string, int[]>();
            var names = new List<string>(16);
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                // Tên cha bỏ phần sau '_' để gom cùng loại (Vehicle_3, Player_ab_tên...).
                string parent = r.transform.parent != null ? r.transform.parent.name : "";
                int cut = parent.IndexOf('_');
                if (cut > 0) parent = parent.Substring(0, cut);
                Material m = r.sharedMaterial;
                string key = $"{PerfSplitRunner.GroupOf(r, names)} parent={parent} shader={(m != null && m.shader != null ? m.shader.name : "null")}";
                if (!rows.TryGetValue(key, out int[] v)) rows[key] = v = new int[4];
                int slots = r.sharedMaterials.Length;
                v[0]++;
                if (r.isVisible) { v[1]++; v[2] += slots; }
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) v[3] += slots;
            }
            var sorted = new List<KeyValuePair<string, int[]>>(rows);
            sorted.Sort((a, b) => (b.Value[2] + b.Value[3]).CompareTo(a.Value[2] + a.Value[3]));
            _log("[Prof] census | nhóm cha shader | renderers | visible | visible_slots | shadow_caster_slots");
            for (int i = 0; i < sorted.Count && i < 40; i++)
            {
                int[] v = sorted[i].Value;
                _log($"[Prof] census | {sorted[i].Key} | {v[0]} | {v[1]} | {v[2]} | {v[3]}");
            }
        }

        public void Dispose()
        {
            _done = true;
            foreach (Row r in _rows)
            {
                if (r.All.Valid) r.All.Dispose();
                if (r.Main.Valid) r.Main.Dispose();
            }
            _rows.Clear();
        }
    }
}
