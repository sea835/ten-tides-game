// Bộ nhớ ô môi trường K6 có ngân sách tia dò: giống AcousticGrid.At của Core (ô 6 m, tầng 4 m, làm mới sau 15 s) nhưng chỉ dò ô
// mới khi khung hình còn đủ tia (mỗi lần dò tốn 9 tia: 8 hướng + mái), để AudioEngine giữ ≤ 16 tia/khung (B-PERF-3).
using System;
using System.Collections.Generic;
using TenTides.Core.Audio;

namespace TenTides.Audio.Mix
{
    public sealed class AcousticCellCache
    {
        /// <summary>Số tia một lần dò ô (AcousticGrid.Probe: 8 hướng + 1 mái).</summary>
        public const int ProbeRaycasts = Acoustics.ProbeDirs + 1;

        private sealed class Entry
        {
            public AcousticCell Cell;
            public double At;
        }

        private readonly Dictionary<long, Entry> _cache = new Dictionary<long, Entry>();
        private AcousticMap _map;

        public int CachedCount => _cache.Count;
        public int Probes { get; private set; }

        /// <summary>Gắn bản đồ (null: ngoài trận). Đổi bản đồ thì xoá bộ nhớ.</summary>
        public void SetMap(AcousticMap map)
        {
            if (!ReferenceEquals(map, _map)) _cache.Clear();
            _map = map;
        }

        public AcousticMap Map => _map;

        /// <summary>Khoá ô như AcousticGrid.At (TS: environment.ts dòng 76–79).</summary>
        public static long Key(double x, double y, double z)
        {
            long gx = (long)Math.Floor(x / AcousticGrid.Cell);
            long gz = (long)Math.Floor(z / AcousticGrid.Cell);
            long gy = (long)Math.Floor(y / AcousticGrid.Floor);
            return ((gx + 512) * 1024 + (gz + 512)) * 256 + ((gy + 64) & 255);
        }

        /// <summary>
        /// Ô môi trường tại (x, y, z). Có sẵn và còn hạn thì trả ngay; chưa có (hoặc hết hạn) thì chỉ dò khi `raycastBudget`
        /// ≥ ProbeRaycasts, trừ vào ngân sách; không đủ thì trả ô cũ hết hạn (nếu có) hoặc null.
        /// </summary>
        public AcousticCell TryGet(double x, double y, double z, double now, ref int raycastBudget)
        {
            if (_map == null) return null;
            long key = Key(x, y, z);
            bool has = _cache.TryGetValue(key, out Entry hit);
            if (has && now - hit.At < AcousticGrid.Ttl) return hit.Cell;
            if (raycastBudget < ProbeRaycasts) return has ? hit.Cell : null;
            raycastBudget -= ProbeRaycasts;
            AcousticCell cell;
            try
            {
                cell = AcousticGrid.Probe(_map, x, y, z);
            }
            catch (Exception)
            {
                return null;
            }
            Probes++;
            if (!has && _cache.Count >= AcousticGrid.MaxCells) _cache.Clear();
            if (has)
            {
                hit.Cell = cell;
                hit.At = now;
            }
            else
            {
                _cache[key] = new Entry { Cell = cell, At = now };
            }
            return cell;
        }

        /// <summary>Chỉ đọc ô có sẵn còn hạn (không dò).</summary>
        public AcousticCell Peek(double x, double y, double z, double now)
        {
            if (_map == null) return null;
            return _cache.TryGetValue(Key(x, y, z), out Entry hit) && now - hit.At < AcousticGrid.Ttl ? hit.Cell : null;
        }

        public void Clear() => _cache.Clear();
    }
}
