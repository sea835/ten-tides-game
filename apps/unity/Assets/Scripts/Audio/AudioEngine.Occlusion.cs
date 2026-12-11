// AUD-FIX: che khuất ổn định theo thời gian.
// Trước đây (AudioEngine.cs PlayClipInternal): tiếng mới chỉ được đo che khuất khi `_raycastsThisFrame < _maxRaycastsPerFrame`;
// vòng round-robin trong Tick dùng hết 16 tia mỗi khung khi trận đông, nên súng nổ trong Update của hệ khác (sau Tick) hầu như
// không được đo → coi như "hở" (độ mất 0): tiếng sau tường phát to, sáng rồi 1–2 khung sau mới bí lại. Hết tia trong
// BudgetedOcclusionProbe với ô nguồn chưa đo cũng trả 0. Nay:
//  - tiếng mới có thêm OcclusionSpawnReserveRays lượt đo riêng; hết lượt / probe báo không đo được thì lấy kết quả gần nhất
//    đã đo quanh chỗ đó (≤ 2,5 m, ≤ 1 s, người nghe dịch ≤ 1,5 m) thay vì 0;
//  - round-robin hết tia thì GIỮ giá trị cũ (IAudioWorldProbe.TryMeasureOcclusionLoss);
//  - độ mất và hệ số gain che khuất làm mượt một cực τ = 0,1 s, thay đổi nhỏ hơn 0,1 (đơn vị tường) bị bỏ qua (trễ ngưỡng).
using UnityEngine;

namespace TenTides.Audio
{
    public sealed partial class AudioEngine
    {
        /// <summary>Lượt đo che khuất thêm cho tiếng mới mỗi khung (ngoài ngân sách round-robin).</summary>
        public const int OcclusionSpawnReserveRays = 4;
        /// <summary>Hằng thời gian làm mượt che khuất (giây).</summary>
        public const float OcclusionSmoothSeconds = 0.1f;
        /// <summary>Thay đổi độ mất nhỏ hơn mức này (đơn vị tường) không được áp dụng.</summary>
        public const float OcclusionHysteresis = 0.1f;

        private const int OccMemorySize = 32;
        private const float OccMemoryRadius = 2.5f;
        private const float OccMemoryListenerMove = 1.5f;
        private const double OccMemorySeconds = 1.0;

        private struct OccMemory
        {
            public Vector3 Source;
            public Vector3 Listener;
            public double At;
            public float Loss;
        }

        private readonly OccMemory[] _occMemory = new OccMemory[OccMemorySize];
        private int _occMemoryNext;

        /// <summary>Số tiếng mới phải lấy che khuất từ kết quả gần đó (không đo được ngay).</summary>
        public int OcclusionSpawnRecalled { get; private set; }
        /// <summary>Số tiếng mới không có số đo nào (coi như hở).</summary>
        public int OcclusionSpawnUnknown { get; private set; }

        /// <summary>Che khuất cho tiếng mới ở `source`.</summary>
        private float OcclusionAtSpawn(Vector3 listener, Vector3 source)
        {
            double now = Clock();
            if (_raycastsThisFrame < _maxRaycastsPerFrame + OcclusionSpawnReserveRays)
            {
                _raycastsThisFrame++;
                if (_worldProbe.TryMeasureOcclusionLoss(listener, source, out float loss))
                {
                    OcclusionRemember(source, listener, loss, now);
                    return loss;
                }
            }
            if (OcclusionRecall(source, listener, now, out float guess))
            {
                OcclusionSpawnRecalled++;
                return guess;
            }
            OcclusionSpawnUnknown++;
            return 0f;
        }

        /// <summary>Round-robin: đo lại voice `v`; hết tia thì giữ giá trị cũ.</summary>
        private void OcclusionRefresh(PooledVoice v, Vector3 listener)
        {
            if (_worldProbe.TryMeasureOcclusionLoss(listener, v.WorldPosition, out float loss))
            {
                v.OcclusionLoss = loss;
                OcclusionRemember(v.WorldPosition, listener, loss, Clock());
            }
        }

        /// <summary>Độ mất (cho lọc thấp) và hệ số gain che khuất đã làm mượt của voice, bước `dt`.</summary>
        private float OcclusionSmooth(PooledVoice v, float dt, out float gainFactor)
        {
            float target = v.OcclusionLoss;
            if (Mathf.Abs(target - v.OccHeld) >= OcclusionHysteresis || target <= 0f)
            {
                v.OccHeld = target;
            }
            float k = dt > 0f ? 1f - Mathf.Exp(-dt / OcclusionSmoothSeconds) : 0f;
            v.OccSmoothed += (v.OccHeld - v.OccSmoothed) * k;
            v.OccGainSmoothed += (AudioMath.OcclusionGain(v.OccHeld) - v.OccGainSmoothed) * k;
            gainFactor = v.OccGainSmoothed;
            return v.OccSmoothed;
        }

        private void OcclusionRemember(Vector3 source, Vector3 listener, float loss, double now)
        {
            _occMemory[_occMemoryNext] = new OccMemory { Source = source, Listener = listener, At = now, Loss = loss };
            _occMemoryNext = (_occMemoryNext + 1) % OccMemorySize;
        }

        private bool OcclusionRecall(Vector3 source, Vector3 listener, double now, out float loss)
        {
            loss = 0f;
            float best = OccMemoryRadius * OccMemoryRadius;
            bool found = false;
            for (int i = 0; i < OccMemorySize; i++)
            {
                OccMemory m = _occMemory[i];
                if (m.At <= 0 || now - m.At > OccMemorySeconds) continue;
                if ((m.Listener - listener).sqrMagnitude > OccMemoryListenerMove * OccMemoryListenerMove) continue;
                float d2 = (m.Source - source).sqrMagnitude;
                if (d2 > best) continue;
                best = d2;
                loss = m.Loss;
                found = true;
            }
            return found;
        }
    }
}
