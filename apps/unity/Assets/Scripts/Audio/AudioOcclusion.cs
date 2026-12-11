using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio
{
    /// <summary>
    /// Abstraction for world geometry occlusion &amp; environment probing (allows mocking in EditMode tests
    /// as well as real Physics.RaycastNonAlloc in gameplay).
    /// </summary>
    public interface IAudioWorldProbe
    {
        int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos);

        /// <summary>
        /// Độ mất che khuất số thực (đơn vị tường) giữa tai và nguồn. Mặc định là số tường nguyên; BudgetedOcclusionProbe trả
        /// <see cref="OcclusionSample.Loss"/> theo vật liệu và độ dày.
        /// </summary>
        float MeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos) => CountWallBlockers(listenerPos, sourcePos);

        /// <summary>
        /// AUD-FIX: như MeasureOcclusionLoss nhưng báo được hay không. false = hết ngân sách tia và chưa từng đo chỗ này: bên gọi
        /// phải GIỮ giá trị cũ (trước đây 0 = "hở" làm tiếng sau tường bật to/sáng rồi mới bí lại). Mặc định luôn đo được.
        /// </summary>
        bool TryMeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos, out float loss)
        {
            loss = MeasureOcclusionLoss(listenerPos, sourcePos);
            return true;
        }
        AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance);
    }

    /// <summary>
    /// Zero-allocation Unity Physics implementation matching UnityShotWorld.IsShotBlocker:
    /// blocks on TerrainCollider (layer 0) and World layer (boxes, buildings, tree trunks).
    /// </summary>
    public sealed class PhysicsAudioWorldProbe : IAudioWorldProbe
    {
        private const int HitBufferSize = 16;
        private const float EndpointPaddingMeters = 0.20f;

        private static readonly Vector3[] CardinalDirs =
        {
            Vector3.forward,
            Vector3.back,
            Vector3.right,
            Vector3.left
        };

        private readonly RaycastHit[] _hits = new RaycastHit[HitBufferSize];
        private readonly int _worldLayer;
        private readonly int _worldMask;
        private Transform _ignoredRoot;

        public int WorldMask => _worldMask;
        public int WorldLayer => _worldLayer;

        public PhysicsAudioWorldProbe(Transform ignoredRoot = null)
        {
            _ignoredRoot = ignoredRoot;
            _worldLayer = LayerMask.NameToLayer("World");
            _worldMask = (1 << 0) | (_worldLayer >= 0 ? (1 << _worldLayer) : 0);
        }

        public void SetIgnoredRoot(Transform ignoredRoot)
        {
            _ignoredRoot = ignoredRoot;
        }

        public bool IsWorldBlocker(Collider col)
        {
            if (col == null)
            {
                return false;
            }

            if (_ignoredRoot != null)
            {
                Transform t = col.transform;
                if (t == _ignoredRoot || t.IsChildOf(_ignoredRoot))
                {
                    return false;
                }
            }

            return col is TerrainCollider || (_worldLayer >= 0 && col.gameObject.layer == _worldLayer);
        }

        public int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos)
        {
            float dx = sourcePos.x - listenerPos.x;
            float dy = sourcePos.y - listenerPos.y;
            float dz = sourcePos.z - listenerPos.z;
            float dist = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dist <= EndpointPaddingMeters * 2f)
            {
                return 0;
            }

            Vector3 dir = new Vector3(dx / dist, dy / dist, dz / dist);
            int count = Physics.RaycastNonAlloc(listenerPos, dir, _hits, dist, _worldMask, QueryTriggerInteraction.Ignore);
            if (count <= 0)
            {
                return 0;
            }

            int walls = 0;
            float maxDist = dist - EndpointPaddingMeters;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance < EndpointPaddingMeters || hit.distance > maxDist)
                {
                    continue;
                }

                if (!IsWorldBlocker(hit.collider))
                {
                    continue;
                }

                walls += hit.collider is TerrainCollider ? 2 : 1;
                if (walls >= AudioMath.MaxOcclusionWalls)
                {
                    return AudioMath.MaxOcclusionWalls;
                }
            }

            return walls;
        }

        public AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance)
        {
            bool hasRoof = TryFindClosestBlocker(listenerPos, Vector3.up, roofProbeDistance, out float roofDist);
            if (!hasRoof)
            {
                return AcousticEnvironment.Outdoor;
            }

            int wallHits = 0;
            float wallSum = 0f;
            bool hitFwd = TryFindClosestBlocker(listenerPos, CardinalDirs[0], wallProbeDistance, out float dFwd);
            bool hitBack = TryFindClosestBlocker(listenerPos, CardinalDirs[1], wallProbeDistance, out float dBack);
            bool hitRight = TryFindClosestBlocker(listenerPos, CardinalDirs[2], wallProbeDistance, out float dRight);
            bool hitLeft = TryFindClosestBlocker(listenerPos, CardinalDirs[3], wallProbeDistance, out float dLeft);

            if (hitFwd) { wallHits++; wallSum += dFwd; }
            if (hitBack) { wallHits++; wallSum += dBack; }
            if (hitRight) { wallHits++; wallSum += dRight; }
            if (hitLeft) { wallHits++; wallSum += dLeft; }

            bool hasOpposite = (hitFwd && hitBack) || (hitRight && hitLeft);
            float avgWall = wallHits > 0 ? wallSum / wallHits : float.PositiveInfinity;

            return AudioMath.ClassifyListenerEnvironment(hasRoof, roofDist, wallHits, hasOpposite, avgWall);
        }

        private bool TryFindClosestBlocker(Vector3 origin, Vector3 dir, float maxDistance, out float closestDist)
        {
            closestDist = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(origin, dir, _hits, maxDistance, _worldMask, QueryTriggerInteraction.Ignore);
            if (count <= 0)
            {
                return false;
            }

            bool found = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance < 0.1f || !IsWorldBlocker(hit.collider))
                {
                    continue;
                }

                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    found = true;
                }
            }

            return found;
        }
    }
    /// <summary>
    /// Toán che khuất theo vật liệu (B-AUD-11): mỗi vật cản trên đường nguồn → tai góp một "độ mất" tính bằng đơn vị tường
    /// (1 ≈ một bức tường gạch/bê tông thường). Gỗ, tôn mỏng, hàng rào nhẹ hơn bê tông; khối dày thêm theo mét; vật cản thấp
    /// (bao cát) âm vòng qua đỉnh nên nhẹ đi; có đường lệch 1,5 m thông thì coi như âm đi vòng (nhiễu xạ) với phạt nhỏ.
    /// Thuần số để test EditMode. Hệ số chọn theo cảm giác, cùng thứ bậc với độ xuyên đạn ở Core/Combat/Ballistics.cs
    /// (gỗ &lt; vữa &lt; mái &lt; gạch &lt; bê tông).
    /// </summary>
    public static class OcclusionMath
    {
        /// <summary>Khoảng lệch ngang của hai tia phụ (m), theo NEXT-PLAN B-AUD-11.</summary>
        public const float DiffractionOffset = 1.5f;
        /// <summary>Phạt thêm khi âm phải đi vòng qua mép vật cản (đơn vị tường).</summary>
        public const float DiffractionPenalty = 0.3f;
        /// <summary>Vật cản cao hơn đường âm dưới mức này (m) thì âm vòng qua đỉnh, độ mất giảm theo tỉ lệ.</summary>
        public const float OverTopHeight = 1.0f;
        /// <summary>Độ mất tối đa của một vật cản (đơn vị tường).</summary>
        public const float MaxLossPerBlocker = 2.0f;
        /// <summary>Đồi/địa hình chắn giữa: như bản cũ (PhysicsAudioWorldProbe đếm 2).</summary>
        public const float TerrainLoss = 2.0f;
        /// <summary>Dưới ngưỡng này coi như không bị che (0 tường).</summary>
        public const float AudibleThreshold = 0.4f;

        /// <summary>Độ mất cố định và theo mét (sau 0,2 m đầu) của vật liệu hộp bản đồ (BoxMat trong placements.json).</summary>
        public static void MaterialCoefficients(string mat, out float fixedLoss, out float perMetre)
        {
            switch (mat)
            {
                case "concrete": fixedLoss = 0.85f; perMetre = 0.5f; return;
                case "stone": fixedLoss = 0.9f; perMetre = 0.5f; return;
                case "brick": fixedLoss = 0.8f; perMetre = 0.4f; return;
                case "road": fixedLoss = 0.9f; perMetre = 0.4f; return;
                case "sandbag": fixedLoss = 0.8f; perMetre = 0.3f; return;
                case "hull": fixedLoss = 0.8f; perMetre = 0.2f; return;
                case "plaster": fixedLoss = 0.6f; perMetre = 0.3f; return;
                case "container": fixedLoss = 0.55f; perMetre = 0.05f; return;
                case "metal":
                case "rust": fixedLoss = 0.5f; perMetre = 0.1f; return;
                case "wood": fixedLoss = 0.45f; perMetre = 0.2f; return;
                case "roof": fixedLoss = 0.45f; perMetre = 0.2f; return;
                case "fence": fixedLoss = 0.12f; perMetre = 0f; return;
                case "sign": fixedLoss = 0.08f; perMetre = 0f; return;
                case "tree": fixedLoss = 0.15f; perMetre = 0f; return;
                default: fixedLoss = 0.85f; perMetre = 0.4f; return;
            }
        }

        /// <summary>Độ mất của một vật cản dày `thickness` mét, cao hơn đường âm `clearance` mét (∞ nếu không biết).</summary>
        public static float BlockerLoss(string mat, float thickness, float clearance)
        {
            MaterialCoefficients(mat, out float fixedLoss, out float perMetre);
            float loss = fixedLoss + perMetre * Mathf.Max(0f, thickness - 0.2f);
            if (clearance < OverTopHeight)
            {
                loss *= Mathf.Max(0.25f, clearance / OverTopHeight);
            }

            return Mathf.Min(loss, MaxLossPerBlocker);
        }

        /// <summary>Gộp đường thẳng và hai đường lệch: lấy đường ít mất nhất, đường lệch chịu phạt nhiễu xạ.</summary>
        public static float Combine(float direct, float left, float right)
        {
            float side = Mathf.Min(left, right) + DiffractionPenalty;
            return Mathf.Min(direct, side);
        }

        /// <summary>
        /// Đổi độ mất (số thực) sang số tường nguyên mà AudioEngine/AudioMath đang dùng (OcclusionGain, CombinedCutoffHz).
        /// Gỗ một lớp vẫn là 1 tường; đi vòng qua mép (0,3) là 0.
        /// </summary>
        public static int ToWallCount(float loss)
        {
            if (!(loss >= AudibleThreshold))
            {
                return 0;
            }

            int walls = Mathf.Max(1, Mathf.FloorToInt(loss + 0.35f));
            return walls > AudioMath.MaxOcclusionWalls ? AudioMath.MaxOcclusionWalls : walls;
        }
    }

    /// <summary>Kết quả đo che khuất một đường nguồn → tai.</summary>
    public struct OcclusionSample
    {
        /// <summary>Độ mất (đơn vị tường, số thực).</summary>
        public float Loss;
        /// <summary>Độ mất của tia thẳng (trước khi xét đi vòng).</summary>
        public float DirectLoss;
        /// <summary>Số tia cảnh (Physics.RaycastNonAlloc) đã dùng.</summary>
        public int Rays;
        /// <summary>Đường lệch thắng đường thẳng (âm đi vòng qua mép/cửa).</summary>
        public bool Diffracted;
        public int Walls => OcclusionMath.ToWallCount(Loss);
    }

    /// <summary>
    /// Bản nâng cấp của PhysicsAudioWorldProbe cho trận thật (B-AUD-11):
    /// - mỗi vật cản tính theo vật liệu (MaterialOf: hộp bản đồ → "wood", "concrete"…; thân cây coi là "tree") và độ dày
    ///   (đo bằng Collider.Raycast ngược từ phía bên kia, chỉ thử một collider, không phải tia cảnh);
    /// - tường đã vỡ: DestructionWorld tắt BoxCollider nên tia đi qua (lỗ thủng, cửa mở tự nhiên đúng);
    /// - 3 tia: thẳng + 2 đường song song lệch ±1,5 m để ước lượng âm đi vòng góc/cửa;
    /// - ngân sách cứng ≤ MaxRaysPerFrame tia cảnh mỗi khung cho cả che khuất lẫn dò môi trường (ProbeEnvironment 5 tia,
    ///   lưới môi trường của nền âm qua TryConsume); giữ ReserveForNewSources tia cho nguồn mới (tiếng súng vừa nổ);
    /// - nhớ kết quả theo ô 0,5 m của nguồn trong CacheSeconds giây khi nguồn và tai gần như đứng yên.
    /// Hết ngân sách thì trả kết quả cũ (hoặc 0 nếu chưa có).
    /// </summary>
    public sealed class BudgetedOcclusionProbe : IAudioWorldProbe
    {
        public const int DefaultMaxRaysPerFrame = 16;
        public const int ReserveForNewSources = 4;
        public const int EnvironmentProbeRays = 5;
        public const float CacheSeconds = 0.25f;
        public const float CacheCell = 0.5f;
        public const float CacheMoveTolerance = 0.75f;
        public const int MaxCacheEntries = 256;

        private const int HitBufferSize = 16;
        private const float EndpointPaddingMeters = 0.20f;
        private const float ThicknessProbeMax = 20f;

        private struct Entry
        {
            public Vector3 Source;
            public Vector3 Listener;
            public double At;
            public OcclusionSample Sample;
        }

        private readonly PhysicsAudioWorldProbe _physics;
        private readonly RaycastHit[] _hits = new RaycastHit[HitBufferSize];
        private readonly Dictionary<long, Entry> _cache = new Dictionary<long, Entry>(MaxCacheEntries);
        private readonly List<long> _pruneScratch = new List<long>(MaxCacheEntries);
        private readonly Func<int> _frame;
        private readonly Func<double> _clock;
        private int _currentFrame = int.MinValue;
        private AcousticEnvironment _lastEnvironment = AcousticEnvironment.Outdoor;

        /// <summary>Tra vật liệu của collider (null: không biết → như bê tông). Gắn lúc nạp bản đồ.</summary>
        public Func<Collider, string> MaterialOf { get; set; }

        public int MaxRaysPerFrame { get; set; } = DefaultMaxRaysPerFrame;
        /// <summary>Số tia cảnh đã dùng trong khung hiện tại.</summary>
        public int RaysThisFrame { get; private set; }
        /// <summary>Tia nhiều nhất từng dùng trong một khung (để đo/test).</summary>
        public int PeakRaysPerFrame { get; private set; }
        public int CacheHits { get; private set; }
        public int CacheCount => _cache.Count;
        public PhysicsAudioWorldProbe Physics => _physics;

        public int RemainingRays
        {
            get
            {
                SyncFrame();
                return Mathf.Max(0, MaxRaysPerFrame - RaysThisFrame);
            }
        }

        /// <param name="frame">Số khung hiện tại (mặc định Time.frameCount; test tự cấp).</param>
        /// <param name="clock">Đồng hồ giây (mặc định Time.realtimeSinceStartupAsDouble).</param>
        public BudgetedOcclusionProbe(PhysicsAudioWorldProbe physics = null, Func<int> frame = null, Func<double> clock = null)
        {
            _physics = physics ?? new PhysicsAudioWorldProbe();
            _frame = frame ?? (() => Time.frameCount);
            _clock = clock ?? (() => Time.realtimeSinceStartupAsDouble);
        }

        /// <summary>Xin `rays` tia cảnh trong khung này (cho người dùng khác: lưới môi trường của nền âm).</summary>
        public bool TryConsume(int rays)
        {
            SyncFrame();
            if (rays <= 0) return true;
            if (RaysThisFrame + rays > MaxRaysPerFrame) return false;
            Spend(rays);
            return true;
        }

        /// <summary>Xoá bộ nhớ (đổi bản đồ, tường vỡ hàng loạt).</summary>
        public void ClearCache()
        {
            _cache.Clear();
        }

        public int CountWallBlockers(Vector3 listenerPos, Vector3 sourcePos)
        {
            return Sample(listenerPos, sourcePos).Walls;
        }

        /// <summary>Độ mất số thực (không làm tròn thành số tường) cho AudioEngine.</summary>
        public float MeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos)
        {
            return Sample(listenerPos, sourcePos).Loss;
        }

        /// <summary>AUD-FIX: false khi hết tia và chưa có kết quả nào cho ô nguồn (không đoán "hở").</summary>
        public bool TryMeasureOcclusionLoss(Vector3 listenerPos, Vector3 sourcePos, out float loss)
        {
            OcclusionSample s = Sample(listenerPos, sourcePos, out bool measured);
            loss = s.Loss;
            return measured;
        }

        /// <summary>Đo (hoặc lấy từ bộ nhớ) che khuất giữa tai và nguồn, tôn trọng ngân sách tia.</summary>
        public OcclusionSample Sample(Vector3 listenerPos, Vector3 sourcePos) => Sample(listenerPos, sourcePos, out _);

        /// <summary>Như Sample; `measured` = false khi hết tia và chưa từng đo ô này (kết quả trả về là mặc định 0).</summary>
        public OcclusionSample Sample(Vector3 listenerPos, Vector3 sourcePos, out bool measured)
        {
            measured = true;
            SyncFrame();
            double now = _clock();
            long key = CellKey(sourcePos);
            bool known = _cache.TryGetValue(key, out Entry e);
            if (known
                && now - e.At < CacheSeconds
                && (e.Source - sourcePos).sqrMagnitude < CacheMoveTolerance * CacheMoveTolerance
                && (e.Listener - listenerPos).sqrMagnitude < CacheMoveTolerance * CacheMoveTolerance)
            {
                CacheHits++;
                return e.Sample;
            }

            int allowed = known ? MaxRaysPerFrame - ReserveForNewSources : MaxRaysPerFrame;
            int left = allowed - RaysThisFrame;
            if (left < 1)
            {
                measured = known;
                return known ? e.Sample : default;
            }

            OcclusionSample s = Measure(listenerPos, sourcePos, left);
            if (_cache.Count >= MaxCacheEntries && !known)
            {
                Prune(now);
            }

            _cache[key] = new Entry { Source = sourcePos, Listener = listenerPos, At = now, Sample = s };
            return s;
        }

        public AcousticEnvironment ProbeEnvironment(Vector3 listenerPos, float roofProbeDistance, float wallProbeDistance)
        {
            if (!TryConsume(EnvironmentProbeRays))
            {
                return _lastEnvironment;
            }

            _lastEnvironment = _physics.ProbeEnvironment(listenerPos, roofProbeDistance, wallProbeDistance);
            return _lastEnvironment;
        }

        /// <summary>Đo ngay với tối đa `maxRays` tia (1 = chỉ tia thẳng, ≥ 3 = có hai tia lệch). Trừ vào ngân sách khung.</summary>
        public OcclusionSample Measure(Vector3 listenerPos, Vector3 sourcePos, int maxRays = 3)
        {
            SyncFrame();
            var s = new OcclusionSample();
            if (maxRays < 1)
            {
                return s;
            }

            float direct = CastLoss(listenerPos, sourcePos);
            Spend(1);
            s.Rays = 1;
            s.DirectLoss = direct;
            s.Loss = direct;
            if (direct < OcclusionMath.AudibleThreshold || maxRays < 3)
            {
                return s;
            }

            Vector3 d = sourcePos - listenerPos;
            Vector3 perp = Vector3.Cross(d, Vector3.up);
            if (perp.sqrMagnitude < 1e-6f)
            {
                perp = Vector3.right;
            }

            perp = perp.normalized * OcclusionMath.DiffractionOffset;
            float left = SideLoss(listenerPos + perp, sourcePos + perp, direct);
            float right = SideLoss(listenerPos - perp, sourcePos - perp, direct);
            Spend(2);
            s.Rays = 3;
            s.Loss = OcclusionMath.Combine(direct, left, right);
            s.Diffracted = s.Loss < direct;
            return s;
        }

        /// <summary>Tia lệch: điểm đầu/cuối nằm trong khối thì tia không thấy khối đó → coi như không đi vòng được.</summary>
        private float SideLoss(Vector3 a, Vector3 b, float direct)
        {
            int mask = _physics.WorldMask;
            if (UnityEngine.Physics.CheckSphere(a, 0.05f, mask, QueryTriggerInteraction.Ignore)
                || UnityEngine.Physics.CheckSphere(b, 0.05f, mask, QueryTriggerInteraction.Ignore))
            {
                return direct;
            }

            return CastLoss(a, b);
        }

        private float CastLoss(Vector3 a, Vector3 b)
        {
            Vector3 delta = b - a;
            float dist = delta.magnitude;
            if (dist <= EndpointPaddingMeters * 2f)
            {
                return 0f;
            }

            Vector3 dir = delta / dist;
            int count = UnityEngine.Physics.RaycastNonAlloc(a, dir, _hits, dist, _physics.WorldMask, QueryTriggerInteraction.Ignore);
            float maxDist = dist - EndpointPaddingMeters;
            float loss = 0f;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance < EndpointPaddingMeters || hit.distance > maxDist || !_physics.IsWorldBlocker(hit.collider))
                {
                    continue;
                }

                loss += HitLoss(hit, dir, dist - hit.distance);
                if (loss >= AudioMath.MaxOcclusionWalls)
                {
                    return AudioMath.MaxOcclusionWalls;
                }
            }

            return loss;
        }

        private float HitLoss(RaycastHit hit, Vector3 dir, float remaining)
        {
            Collider col = hit.collider;
            if (col is TerrainCollider)
            {
                return OcclusionMath.TerrainLoss;
            }

            string mat = MaterialOf?.Invoke(col);
            if (mat == null && col is CapsuleCollider)
            {
                mat = "tree";
            }

            float thickness = 0.2f;
            if (!(col is CapsuleCollider))
            {
                // Đo bề dày: bắn ngược từ phía bên kia vào đúng collider này.
                float reach = Mathf.Min(remaining, ThicknessProbeMax);
                var back = new Ray(hit.point + dir * reach, -dir);
                thickness = col.Raycast(back, out RaycastHit exit, reach) ? reach - exit.distance : reach;
            }

            float clearance = col.bounds.max.y - hit.point.y;
            return OcclusionMath.BlockerLoss(mat, thickness, clearance);
        }

        private void SyncFrame()
        {
            int f = _frame();
            if (f != _currentFrame)
            {
                _currentFrame = f;
                RaysThisFrame = 0;
            }
        }

        private void Spend(int rays)
        {
            RaysThisFrame += rays;
            if (RaysThisFrame > PeakRaysPerFrame) PeakRaysPerFrame = RaysThisFrame;
        }

        private void Prune(double now)
        {
            _pruneScratch.Clear();
            foreach (KeyValuePair<long, Entry> kv in _cache)
            {
                if (now - kv.Value.At >= CacheSeconds) _pruneScratch.Add(kv.Key);
            }

            for (int i = 0; i < _pruneScratch.Count; i++) _cache.Remove(_pruneScratch[i]);
            if (_cache.Count >= MaxCacheEntries) _cache.Clear();
        }

        private static long CellKey(Vector3 p)
        {
            long x = (long)Mathf.Floor(p.x / CacheCell) + (1 << 20);
            long y = (long)Mathf.Floor(p.y / CacheCell) + (1 << 10);
            long z = (long)Mathf.Floor(p.z / CacheCell) + (1 << 20);
            return (x << 43) ^ (z << 22) ^ y;
        }
    }
}
