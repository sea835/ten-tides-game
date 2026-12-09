// Đo ngân sách âm thanh headless (B-PERF-3) và kiểm phân loại môi trường K6 trên bản đồ thật (B-AUD-12), không vào Play mode:
//  1. Nạp bản đồ (MapLoader), dò ô K6 tại 400 điểm ngẫu nhiên → tỉ lệ Bãi trống / Đồi / Rừng / Phố / Trong nhà.
//  2. Kịch bản 40 bot bắn quanh một điểm trong phố, 900 khung 60 Hz: đo (phát + AudioEngine.Tick) ms/khung khi TẮT và BẬT lớp
//     trộn, số tia/khung, số voice bị cướp / rớt, số phản xạ, HDR giảm / bỏ.
//  3. Đo chi phí xử lý trên luồng audio của PeakLimiter và RadioDsp (µs / bộ đệm DSP thật của máy).
// Chạy: unity_exec.sh <worktree> TenTides.Audio.Mix.Editor.AudioMixBench.Run   (ghi kết quả ra env AUDIO_MIX_OUT hoặc Logs/).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TenTides.Core.Audio;
using TenTides.Map;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.Audio.Mix.Editor
{
    public static class AudioMixBench
    {
        private const int Frames = 900;
        private const float Dt = 1f / 60f;

        public static void Run()
        {
            var sb = new StringBuilder();
            string[] maps = { "stalingrad", "frontier" };
            foreach (string mapId in maps)
            {
                try
                {
                    RunMap(mapId, sb);
                }
                catch (Exception e)
                {
                    sb.Append("LỖI ").Append(mapId).Append(": ").Append(e).Append('\n');
                }
            }
            Dsp(sb);
            string dir = Environment.GetEnvironmentVariable("AUDIO_MIX_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath("Logs");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "audio-mix-bench.txt");
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[AudioMixBench]\n" + sb + "\n→ " + path);
        }

        private static void RunMap(string mapId, StringBuilder sb)
        {
            LoadedMap loaded = MapLoader.Load(mapId, 1u, null);
            try
            {
                Physics.SyncTransforms();
                UnityAcousticMap umap = UnityAcousticMap.FromScene(loaded.Terrain);
                umap.RefreshDeadTrees();
                float half = loaded.Meta != null ? loaded.Meta.half : 400f;
                sb.Append("== ").Append(mapId).Append(": nửa cạnh ").Append(half).Append(" m, khối ").Append(loaded.BoxColliderCount)
                  .Append(", cây ").Append(umap.TreeCount).Append('\n');

                // 1. Phân loại tại 400 điểm trong khung địa hình.
                Vector3 c0 = Vector3.zero, ext = new Vector3(half, 0f, half);
                if (loaded.Terrain != null && loaded.Terrain.terrainData != null)
                {
                    Vector3 size = loaded.Terrain.terrainData.size;
                    c0 = loaded.Terrain.transform.position + size * 0.5f;
                    ext = size * 0.5f;
                }
                var rng = new System.Random(1209);
                var counts = new int[5];
                Vector3 urbanSpot = Vector3.zero;
                bool haveUrban = false;
                var swProbe = new Stopwatch();
                int probes = 0;
                for (int i = 0; i < 400; i++)
                {
                    float x = c0.x + (float)(rng.NextDouble() * 2 - 1) * ext.x * 0.9f;
                    float z = c0.z + (float)(rng.NextDouble() * 2 - 1) * ext.z * 0.9f;
                    float y = (float)umap.Map.HeightAt(x, z) + 1.6f;
                    if (loaded.Meta != null && y < loaded.Meta.seaLevel) continue;
                    swProbe.Start();
                    AcousticCell cell = AcousticGrid.Probe(umap.Map, x, y, z);
                    swProbe.Stop();
                    probes++;
                    counts[(int)cell.Kind]++;
                    if (!haveUrban && cell.Kind == Acoustic.Urban)
                    {
                        urbanSpot = new Vector3(x, y, z);
                        haveUrban = true;
                    }
                }
                sb.Append("K6 tại ").Append(probes).Append(" điểm: ");
                foreach (Acoustic a in Enum.GetValues(typeof(Acoustic))) sb.Append(a).Append(' ').Append(counts[(int)a]).Append("  ");
                sb.Append("\n  1 lần dò ô (9 tia + đếm cây): ").Append((swProbe.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, probes)).ToString("0.0")).Append(" µs\n");

                Vector3 listener = haveUrban ? urbanSpot : new Vector3(c0.x, (float)umap.Map.HeightAt(c0.x, c0.z) + 1.6f, c0.z);
                sb.Append("  điểm nghe: ").Append(listener).Append(haveUrban ? " (phố)" : " (giữa bản đồ)").Append('\n');

                // 2. 40 bot: tắt rồi bật lớp trộn.
                Crowd(sb, "TẮT lớp trộn", listener, umap, mixOn: false);
                Crowd(sb, "BẬT lớp trộn", listener, umap, mixOn: true);
            }
            finally
            {
                loaded.Dispose();
            }
        }

        private static void Crowd(StringBuilder sb, string label, Vector3 listener, UnityAcousticMap umap, bool mixOn)
        {
            SampleLibrary library = Resources.Load<SampleLibrary>(AudioDefaults.SampleLibraryResourcePath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixBuilder.MixerPath);
            var go = new GameObject("BenchAudioEngine");
            try
            {
                var engine = go.AddComponent<AudioEngine>();
                double now = 1000;
                engine.Clock = () => now;
                engine.InitializeForTesting(library, mixer, new System.Random(3));
                engine.SetWorldProbe(new PhysicsAudioWorldProbe());
                engine.SetListener(listener, Vector3.forward, Vector3.right, Vector3.up);
                if (mixOn)
                {
                    AudioMixOptions o = engine.MixOptions;
                    o.Snapshots = o.EnvironmentProbe = o.Reflections = o.LoudnessWindow = true;
                    engine.SetAcousticMap(umap.Map);
                }

                var crowd = new CrowdScenario(40, 77, now);
                for (int f = 0; f < 120; f++)
                {
                    now += Dt;
                    crowd.Step(engine, listener, now);
                    engine.Tick(now, Dt);
                }

                var times = new List<double>(Frames);
                var sw = new Stopwatch();
                int maxRays = 0;
                long rays = 0;
                int gc0 = GC.CollectionCount(0);
                for (int f = 0; f < Frames; f++)
                {
                    now += Dt;
                    sw.Restart();
                    crowd.Step(engine, listener, now);
                    engine.Tick(now, Dt);
                    sw.Stop();
                    times.Add(sw.Elapsed.TotalMilliseconds);
                    maxRays = Math.Max(maxRays, engine.LastTickRaycastCount);
                    rays += engine.LastTickRaycastCount;
                }
                times.Sort();
                double avg = 0;
                foreach (double t in times) avg += t;
                avg /= times.Count;
                sb.Append("  ").Append(label).Append(": ").Append(avg.ToString("0.000")).Append(" ms/khung TB, p99 ")
                  .Append(times[(int)(times.Count * 0.99)].ToString("0.000")).Append(", max ").Append(times[times.Count - 1].ToString("0.000"))
                  .Append(" | tia TB ").Append((rays / (double)Frames).ToString("0.0")).Append(", max ").Append(maxRays).Append("/khung")
                  .Append(" | ").Append(crowd.Gunshots).Append(" phát bot, ").Append(crowd.SelfShots).Append(" phát mình, ").Append(crowd.Explosions).Append(" nổ")
                  .Append(" | voice cướp ").Append(engine.Voices.Stolen).Append(", rớt ").Append(engine.Voices.Dropped)
                  .Append(" | GC ").Append(GC.CollectionCount(0) - gc0);
                if (mixOn)
                {
                    sb.Append("\n    môi trường nghe ").Append(engine.MixEnvironment).Append(" (K6 ").Append(engine.ListenerAcoustic?.ToString() ?? "—")
                      .Append("), ô K6 đã dò ").Append(engine.AcousticCells.Probes).Append(", phản xạ ").Append(engine.MixReflectionsPlayed)
                      .Append(", HDR giảm ").Append(engine.Loudness.Ducked).Append(" / bỏ ").Append(engine.Loudness.Culled)
                      .Append(", MixTick lần cuối ").Append(engine.MixLastTickMicros.ToString("0.0")).Append(" µs");
                }
                sb.Append('\n');
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static void Dsp(StringBuilder sb)
        {
            AudioSettings.GetDSPBufferSize(out int len, out int num);
            int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            int frames = len > 0 ? len : 1024;
            sb.Append("== Luồng audio: ").Append(sr).Append(" Hz, bộ đệm DSP ").Append(len).Append(" × ").Append(num)
              .Append(" (đo với ").Append(frames).Append(" khung stereo)\n");
            var buf = new float[frames * 2];
            var r = new System.Random(5);
            for (int i = 0; i < buf.Length; i++) buf[i] = (float)(r.NextDouble() * 3 - 1.5);
            double bufferMs = frames * 1000.0 / sr;

            var lim = new PeakLimiter(sr, 2);
            var radio = new RadioDsp(sr) { HissTarget = 0.05f };
            for (int i = 0; i < 100; i++)
            {
                lim.Process((float[])buf.Clone(), 2);
                radio.Process((float[])buf.Clone(), 2);
            }
            const int n = 2000;
            var work = new float[buf.Length];
            var sw = new Stopwatch();
            for (int i = 0; i < n; i++)
            {
                Array.Copy(buf, work, buf.Length);
                sw.Start();
                lim.Process(work, 2);
                sw.Stop();
            }
            double limMs = sw.Elapsed.TotalMilliseconds / n;
            sw.Reset();
            for (int i = 0; i < n; i++)
            {
                Array.Copy(buf, work, buf.Length);
                sw.Start();
                radio.Process(work, 2);
                sw.Stop();
            }
            double radioMs = sw.Elapsed.TotalMilliseconds / n;
            sb.Append("  PeakLimiter: ").Append((limMs * 1000).ToString("0.0")).Append(" µs / bộ đệm (").Append((limMs / bufferMs * 100).ToString("0.00"))
              .Append("% thời gian thực), kẹp cứng ").Append(lim.HardClipped).Append('\n');
            sb.Append("  RadioDsp (1 nguồn): ").Append((radioMs * 1000).ToString("0.0")).Append(" µs / bộ đệm (")
              .Append((radioMs / bufferMs * 100).ToString("0.00")).Append("%)\n");
            sb.Append("  Tổng thêm trên luồng audio khi 2 nguồn bộ đàm đang phát: ")
              .Append(((limMs + 2 * radioMs) * 1000).ToString("0.0")).Append(" µs mỗi ").Append(bufferMs.ToString("0.0")).Append(" ms âm thanh\n");
        }
    }
}
