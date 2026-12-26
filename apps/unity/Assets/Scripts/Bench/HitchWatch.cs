using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using TenTides.Map;

namespace TenTides.Bench
{
    /// <summary>
    /// Đồ nghề chẩn đoán khung khựng: chỉ chạy trong bản Development mở với -profiler-enable -profiler-log-file.
    /// (1) Đánh dấu "TT.Load.*" vào capture theo bước nạp bản đồ. (2) Cắt capture thành nhiều tệp, vì Profiler của Editor chỉ giữ
    /// tối đa 2000 khung khi nạp một tệp — để một tệp thì mất các khung đầu trận.
    /// </summary>
    public sealed class HitchWatch : MonoBehaviour
    {
        public const int ChunkFrames = 1500;
        /// <summary>Trần cứng, dưới giới hạn 2000 khung của Editor.</summary>
        public const int ChunkFramesMax = 1900;

        private RoomMapLoader _maps;
        private string _base;
        private int _chunk;
        private int _frames;
        private float _build;
        private string _lastState = "";

        public static string ChunkPath(string firstPath, int chunk)
        {
            string stem = firstPath.EndsWith(".raw") ? firstPath.Substring(0, firstPath.Length - 4) : firstPath;
            return chunk <= 0 ? stem + ".raw" : $"{stem}.{chunk:000}.raw";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (Application.isEditor || !Debug.isDebugBuild || !Profiler.enabled || string.IsNullOrEmpty(Profiler.logFile)) return;
            // Ngăn xếp gọi cho GC.Alloc tốn thêm thời gian nên chỉ bật khi xin.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-tt-gcstacks") >= 0) Profiler.enableAllocationCallstacks = true;
            var go = new GameObject("HitchWatch");
            DontDestroyOnLoad(go);
            go.AddComponent<HitchWatch>()._base = Profiler.logFile;
        }

        // LateUpdate: coroutine nạp bản đồ chạy sau Update, nên đọc ở đây mới đúng khung vừa làm việc.
        private void LateUpdate()
        {
            if (_maps == null && _frames % 30 == 0) _maps = FindFirstObjectByType<RoomMapLoader>();
            bool loading = _maps != null && _maps.IsLoading;
            if (_maps != null)
            {
                string state = loading ? $"{_maps.Phase}:{Mathf.RoundToInt(_maps.AttachProgress01 * 100f)}" : "Idle";
                if (_maps.BuildProgress01 > _build) Mark("TT.Load.MapBuilt");
                _build = _maps.BuildProgress01;
                if (loading) Mark("TT.Load." + state);
                if (state != _lastState)
                {
                    _lastState = state;
                    Debug.Log($"[Hitch] t={Time.realtimeSinceStartup:F3}s frame={Time.frameCount} load={state}");
                }
            }

            // Cắt tệp ở khung nhẹ: khung đang ghi lúc đổi tệp có thể mất.
            _frames++;
            if (_frames >= ChunkFramesMax || (_frames >= ChunkFrames && !loading && Time.unscaledDeltaTime < 0.03f)) NextChunk();
        }

        private static void Mark(string name)
        {
            using (new ProfilerMarker(name).Auto()) { }
        }

        private void NextChunk()
        {
            _frames = 0;
            Profiler.enabled = false;
            Profiler.logFile = ChunkPath(_base, ++_chunk);
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
        }
    }
}
