using System.Collections.Generic;
using System.Text;
using TenTides.FxGuards;
using UnityEngine;

namespace TenTides.FxDiagnostics
{
    /// <summary>
    /// Probe đo theo thời gian (FX-BLACK-FIX): gắn vào một GameObject, mỗi khung chụp <see cref="FxBudget.Snapshot"/> (mỗi
    /// <see cref="SampleEvery"/> khung để nhẹ), giữ đỉnh hạt sống / byte hạt / byte ma trận / kích thước hạt lớn nhất và đếm số lần engine
    /// báo "Ran out of Graphics Ring Buffer space" qua Application.logMessageReceived. Dùng trong trận thật bằng snippet live_ring_*.cs.
    /// </summary>
    [ExecuteAlways]
    public sealed class FxRingProbe : MonoBehaviour
    {
        public struct RingBufferWarningEvent
        {
            public float ElapsedSeconds;
            public int Frame;
        }

        private const int RingBufferWarningHistoryCapacity = 16;

        /// <summary>Chụp mỗi N khung (mặc định 15 ≈ 4 lần/giây ở 60 fps).</summary>
        public int SampleEvery = 15;

        public int Frames { get; private set; }
        public int Samples { get; private set; }
        public int RingBufferWarnings { get; private set; }
        public int PeakAlive { get; private set; }
        public long PeakParticleBytes { get; private set; }
        public int PeakVegetationInstances { get; private set; }
        public float PeakSizeMeters { get; private set; }
        public string PeakSizeSystem { get; private set; }
        public IReadOnlyList<RingBufferWarningEvent> RingBufferWarningHistory => _ringBufferWarningHistory;
        public int OversizedSeen { get; private set; }
        public int NonFiniteSeen { get; private set; }
        public int PeakHugeBounds { get; private set; }
        public float StartTime { get; private set; }
        public float Seconds => Time.realtimeSinceStartup - StartTime;
        public FxBudget.Report Last { get; private set; }
        private readonly Dictionary<string, int> _peakBySystem = new Dictionary<string, int>();
        private readonly List<RingBufferWarningEvent> _ringBufferWarningHistory = new List<RingBufferWarningEvent>(RingBufferWarningHistoryCapacity);
        private int _vertexUploadsAtStart;
        private int _colorUploadsAtStart;
        private bool _baselineSet;

        /// <summary>Số lần đẩy đỉnh vết xích kể từ khi probe bắt đầu (0 nếu đứng yên và không có xe để lại vết).</summary>
        public int TrackMarkVertexUploads => Last == null ? 0 : Last.TrackMarkVertexUploads - _vertexUploadsAtStart;
        public int TrackMarkColorUploads => Last == null ? 0 : Last.TrackMarkColorUploads - _colorUploadsAtStart;

        /// <summary>Tạo GameObject probe (không lưu vào cảnh) và bắt đầu đo. Gọi lại thì dùng lại probe cũ và đặt lại số liệu.</summary>
        public static FxRingProbe Begin(int sampleEvery = 15)
        {
            // DontSave: FindFirstObjectByType không thấy, nên tìm bằng FindObjectsOfTypeAll (orchestrator wave M: gọi lại Begin từng tạo probe thứ hai).
            FxRingProbe p = null;
            foreach (FxRingProbe q in Resources.FindObjectsOfTypeAll<FxRingProbe>())
            {
                if (q != null && q.gameObject.scene.IsValid()) { p = q; break; }
            }
            if (p == null)
            {
                var go = new GameObject("FxRingProbe") { hideFlags = HideFlags.DontSave };
                p = go.AddComponent<FxRingProbe>();
            }

            p.SampleEvery = Mathf.Max(1, sampleEvery);
            p.ResetCounters();
            return p;
        }

        public void ResetCounters()
        {
            Frames = 0;
            Samples = 0;
            RingBufferWarnings = 0;
            _ringBufferWarningHistory.Clear();
            FxRenderGuard.ResetCounters();
            PeakAlive = 0;
            PeakParticleBytes = 0;
            PeakVegetationInstances = 0;
            PeakSizeMeters = 0f;
            PeakSizeSystem = null;
            OversizedSeen = 0;
            NonFiniteSeen = 0;
            PeakHugeBounds = 0;
            _peakBySystem.Clear();
            StartTime = Time.realtimeSinceStartup;
            _baselineSet = false;
        }

        private void OnEnable() => Application.logMessageReceived += OnLog;

        private void OnDisable() => Application.logMessageReceived -= OnLog;

        private void OnLog(string condition, string stackTrace, LogType type)
        {
            if (condition == null || !condition.Contains(FxBudget.RingBufferWarning)) return;
            RingBufferWarnings++;
            if (_ringBufferWarningHistory.Count == RingBufferWarningHistoryCapacity) _ringBufferWarningHistory.RemoveAt(0);
            _ringBufferWarningHistory.Add(new RingBufferWarningEvent
            {
                ElapsedSeconds = Seconds,
                Frame = Time.frameCount,
            });
        }

        private void LateUpdate()
        {
            Frames++;
            if (Frames % SampleEvery != 0) return;
            Sample();
        }

        /// <summary>Chụp ngay một mẫu (dùng thẳng trong test/snippet).</summary>
        public void Sample()
        {
            FxBudget.Report r = FxBudget.Snapshot();
            if (!_baselineSet)
            {
                _vertexUploadsAtStart = r.TrackMarkVertexUploads;
                _colorUploadsAtStart = r.TrackMarkColorUploads;
                _baselineSet = true;
            }

            Last = r;
            Samples++;
            if (r.TotalAlive > PeakAlive) PeakAlive = r.TotalAlive;
            if (r.ParticleBytes > PeakParticleBytes) PeakParticleBytes = r.ParticleBytes;
            if (r.VegetationInstancesThisFrame > PeakVegetationInstances) PeakVegetationInstances = r.VegetationInstancesThisFrame;
            if (r.MaxSizeMeters > PeakSizeMeters)
            {
                PeakSizeMeters = r.MaxSizeMeters;
                PeakSizeSystem = r.MaxSizeSystem;
            }

            OversizedSeen += r.Oversized;
            NonFiniteSeen += r.NonFinite;
            if (r.HugeBounds > PeakHugeBounds) PeakHugeBounds = r.HugeBounds;
            foreach (KeyValuePair<string, FxBudget.SystemStat> kv in r.Systems)
            {
                _peakBySystem.TryGetValue(kv.Key, out int old);
                if (kv.Value.Alive > old) _peakBySystem[kv.Key] = kv.Value.Alive;
            }
        }

        /// <summary>Tóm tắt số liệu FX và các lần dữ liệu render bất thường bị từ chối.</summary>
        public string Summary()
        {
            var sb = new StringBuilder();
            sb.Append("giây=").Append(Seconds.ToString("F1")).Append(" khung=").Append(Frames).Append(" mẫu=").Append(Samples);
            sb.Append(" | RINGBUFFER_WARNINGS=").Append(RingBufferWarnings);
            if (_ringBufferWarningHistory.Count > 0)
            {
                sb.Append(" ringAt=[");
                for (int i = 0; i < _ringBufferWarningHistory.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    RingBufferWarningEvent warning = _ringBufferWarningHistory[i];
                    sb.Append(warning.ElapsedSeconds.ToString("F1")).Append("s#").Append(warning.Frame);
                }

                sb.Append(']');
            }
            sb.Append(" | FX_REJECTED weaponTracer=").Append(FxRenderGuard.RejectedCount(FxGuardSource.WeaponTracer));
            sb.Append(" airTracer=").Append(FxRenderGuard.RejectedCount(FxGuardSource.AirTracer));
            sb.Append(" vehicleTracer=").Append(FxRenderGuard.RejectedCount(FxGuardSource.VehicleTracer));
            sb.Append(" navalTracer=").Append(FxRenderGuard.RejectedCount(FxGuardSource.NavalTracer));
            sb.Append(" stretch=").Append(FxRenderGuard.RejectedCount(FxGuardSource.StretchParticle));
            sb.Append(" vegetation=").Append(FxRenderGuard.RejectedCount(FxGuardSource.VegetationInstance));
            if (FxRenderGuard.RejectionHistoryCount > 0)
            {
                sb.Append(" rejectedAt=[");
                for (int i = 0; i < FxRenderGuard.RejectionHistoryCount; i++)
                {
                    if (i > 0) sb.Append(',');
                    if (!FxRenderGuard.TryGetRejectionHistory(i, out FxGuardRejection rejection)) continue;
                    sb.Append(rejection.Source).Append('@').Append(rejection.RealtimeSeconds.ToString("F1")).Append("s#").Append(rejection.Frame);
                }

                sb.Append(']');
            }
            sb.Append(" | hạtSốngĐỉnh=").Append(PeakAlive).Append(" byteHạtĐỉnh≈").Append(PeakParticleBytes / 1024).Append("KB");
            sb.Append(" | câyĐỉnh=").Append(PeakVegetationInstances).Append("inst(").Append(PeakVegetationInstances * 64 / 1024).Append("KB)");
            sb.Append(" | kíchThướcLớnNhất=").Append(PeakSizeMeters.ToString("F1")).Append("m(").Append(PeakSizeSystem).Append(')');
            sb.Append(" | hạtQuáTo(>20m)=").Append(OversizedSeen).Append(" NaN/Inf=").Append(NonFiniteSeen);
            sb.Append(" | vếtXích: đẩyĐỉnh=").Append(TrackMarkVertexUploads).Append(" đẩyMàu=").Append(TrackMarkColorUploads);
            sb.Append(" | meshBiênKhổngLồ=").Append(PeakHugeBounds).Append('\n');
            var list = new List<KeyValuePair<string, int>>(_peakBySystem);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < list.Count && i < 12; i++) sb.Append("  ").Append(list[i].Key).Append(" đỉnh=").Append(list[i].Value).Append('\n');
            return sb.ToString();
        }
    }
}
