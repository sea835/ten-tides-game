using System;
using System.Collections.Generic;

namespace TenTides.Audio
{
    /// <summary>Mức chi tiết tiếng máy: không phát / 1 vòng ghi âm thật / các lớp tổng hợp (idle + rev + xích).</summary>
    public enum EngineDetail
    {
        None = 0,
        Basic = 1,
        Full = 2,
    }

    /// <summary>Một ứng viên tiếng máy trong khung (đối tượng dùng lại, không cấp phát mỗi khung).</summary>
    public sealed class EngineCandidate
    {
        public string Key;
        public EngineKind Kind;
        public float Distance;
        public float Hearing;
        public bool Local;
        /// <summary>Mức của khung trước (để trễ chuyển, tránh nhấp nháy ở biên).</summary>
        public EngineDetail Previous;
        /// <summary>Kết quả của Plan.</summary>
        public EngineDetail Detail;
        /// <summary>Số vòng thực dùng theo Detail.</summary>
        public int Loops;
    }

    /// <summary>
    /// Chia ngân sách vòng lặp: kho vòng của AudioEngine có 32 chỗ chung với gió/mưa/bộ đàm nên máy phương tiện
    /// chỉ được dùng tối đa `MaxLoops` (24). Gần người nghe thì nhiều lớp (Full), xa thì một vòng (Basic).
    /// </summary>
    public static class VehicleEngineBudget
    {
        public const int MaxLoops = 24;
        /// <summary>Tối đa số máy được chạy Full cùng lúc (ngoài xe của mình).</summary>
        public const int MaxFull = 4;
        /// <summary>AUD-HELI: tối đa số trực thăng có tiếng cùng lúc (mỗi chiếc là một vòng tổng hợp ~10 µs/ms trên luồng audio). Xe của mình luôn được.</summary>
        public const int MaxHeli = 4;
        /// <summary>Vào Full khi gần hơn, ra khỏi Full khi xa hơn (trễ 15 m).</summary>
        public const float FullEnter = 45f;
        public const float FullExit = 60f;

        private static readonly Comparison<EngineCandidate> ByPriority = (a, b) =>
        {
            if (a.Local != b.Local) return a.Local ? -1 : 1;
            return a.Distance.CompareTo(b.Distance);
        };

        /// <summary>Gán Detail/Loops cho từng ứng viên. Xe của mình luôn được trước, sau đó theo khoảng cách.</summary>
        public static void Plan(List<EngineCandidate> list, int maxLoops = MaxLoops, int maxFull = MaxFull, int maxHeli = MaxHeli)
        {
            if (list == null) return;
            list.Sort(ByPriority);
            int remaining = Math.Max(0, maxLoops);
            int full = 0, heli = 0;
            for (int i = 0; i < list.Count; i++)
            {
                EngineCandidate c = list[i];
                c.Detail = EngineDetail.None;
                c.Loops = 0;
                if (!c.Local && c.Distance > c.Hearing)
                {
                    continue;
                }

                if (c.Kind == EngineKind.Heli && !c.Local && heli >= maxHeli)
                {
                    continue; // quá số trực thăng cho phép: bỏ chiếc xa hơn (danh sách đã xếp theo khoảng cách)
                }

                VehicleEngineProfile p = VehicleEngineProfile.For(c.Kind);
                float limit = c.Previous == EngineDetail.Full ? FullExit : FullEnter;
                bool wantsFull = p.HasLayers && (c.Local || c.Distance <= limit);
                int fullCost = ModelCost(p, c);
                if (wantsFull && (c.Local || full < maxFull) && remaining >= fullCost)
                {
                    c.Detail = EngineDetail.Full;
                    c.Loops = fullCost;
                    remaining -= fullCost;
                    if (!c.Local) full++;
                    if (c.Kind == EngineKind.Heli) heli++;
                    continue;
                }

                if (remaining >= 1)
                {
                    // W23: xe tăng còn trong tầm xích thì vòng ghi âm kèm thêm vòng xích (trước đây ra khỏi 45 m là mất tiếng xích).
                    int loops = p.TrackGroup != null && (c.Local || c.Distance <= TrackRange) && remaining >= 2 ? 2 : 1;
                    c.Detail = EngineDetail.Basic;
                    c.Loops = loops;
                    remaining -= loops;
                    if (c.Kind == EngineKind.Heli) heli++;
                }
            }
        }

        /// <summary>Số vòng ở Full: idle + rev + lớp giữa; xích đến 70 m và lớp phụ (rít / lốp / nước) đến 30 m hoặc xe của mình.</summary>
        public static int ModelCost(VehicleEngineProfile p, EngineCandidate c)
        {
            int cost = (p.IdleGroup != null ? 1 : 0) + (p.RevGroup != null ? 1 : 0) + (p.MidGroup != null ? 1 : 0);
            if (p.TrackGroup != null && (c.Local || c.Distance <= TrackRange)) cost++;
            if (WantsAux(p, c)) cost++;
            return cost;
        }

        public static bool WantsAux(VehicleEngineProfile p, EngineCandidate c)
        {
            return p.AuxGroup != null && (c.Local || c.Distance <= AuxRange);
        }

        public const float TrackRange = 70f;
        public const float AuxRange = 30f;
    }
}
