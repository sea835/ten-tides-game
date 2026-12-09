using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace TenTides.Map
{
    /// <summary>
    /// Theo dõi khối đã vỡ để chi tiết kiến trúc (khung cửa sổ, khung cửa, viền móng, gờ mái) KHÔNG lơ lửng khi tường vỡ / nhà sập.
    /// Mỗi chi tiết (<see cref="DetailBox.Owner"/>, <see cref="DetailBox.Owner2"/>) gắn với khối của nó; DestructionWorld gọi
    /// <see cref="SetBoxBroken"/> khi khối vỡ, mesh ô 96 m được dựng lại phần tam giác (không đụng đỉnh) theo ngân sách thời gian mỗi
    /// khung nên sập hàng loạt không gây khựng: mỗi khung dựng lại tối đa vài ô, ô còn lại để khung sau.
    /// </summary>
    public sealed class BuildingDetailsRuntime : MonoBehaviour
    {
        /// <summary>Số chỉ số tam giác của một chi tiết (6 mặt × 2 tam giác × 3).</summary>
        private const int IndicesPerDetail = 36;

        /// <summary>Ngân sách dựng lại mesh mỗi khung (ms); luôn dựng ít nhất một ô nếu còn việc.</summary>
        public const double FrameBudgetMs = 1.0;

        private sealed class Cell
        {
            public MeshRenderer Renderer;
            public Mesh Mesh;
            /// <summary>Chỉ số tam giác gốc theo submesh (mỗi chi tiết một khối 36 chỉ số liên tiếp).</summary>
            public int[][] SubTris;
            /// <summary>Chi tiết (chỉ số cục bộ trong ô) của từng khối 36 chỉ số, theo submesh.</summary>
            public int[][] SubDetail;
            public int[] OwnerA;
            public int[] OwnerB;
            public int Visible;
            public bool Queued;
        }

        private readonly List<Cell> _cells = new List<Cell>();
        private readonly Dictionary<int, List<Cell>> _cellsByBox = new Dictionary<int, List<Cell>>();
        private readonly Queue<Cell> _dirty = new Queue<Cell>();
        private readonly List<int> _scratch = new List<int>(4096);
        private bool[] _dead = new bool[0];
        private int _totalDetails;
        private int _rebuilds;

        /// <summary>Tổng số chi tiết đã sinh.</summary>
        public int DetailCount => _totalDetails;
        /// <summary>Số chi tiết còn hiện (chưa bị ẩn vì khối chủ vỡ), tính theo mesh đã dựng lại.</summary>
        public int VisibleDetailCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _cells.Count; i++) n += _cells[i].Visible;
                return n;
            }
        }
        public int CellCount => _cells.Count;
        /// <summary>Số ô đang chờ dựng lại.</summary>
        public int PendingCells => _dirty.Count;
        /// <summary>Tổng số lần dựng lại ô từ lúc tạo (để test đo ngân sách).</summary>
        public int RebuildCount => _rebuilds;

        internal void Init(int boxCount)
        {
            _dead = new bool[boxCount < 0 ? 0 : boxCount];
        }

        internal void AddCell(MeshRenderer renderer, Mesh mesh, List<DetailBox> items, List<List<int>> subTris, List<List<int>> subDetail)
        {
            var cell = new Cell
            {
                Renderer = renderer,
                Mesh = mesh,
                SubTris = new int[subTris.Count][],
                SubDetail = new int[subDetail.Count][],
                OwnerA = new int[items.Count],
                OwnerB = new int[items.Count],
                Visible = items.Count,
            };
            for (int s = 0; s < subTris.Count; s++)
            {
                cell.SubTris[s] = subTris[s].ToArray();
                cell.SubDetail[s] = subDetail[s].ToArray();
            }
            for (int i = 0; i < items.Count; i++)
            {
                cell.OwnerA[i] = items[i].Owner;
                cell.OwnerB[i] = items[i].Owner2;
                Register(items[i].Owner, cell);
                if (items[i].Owner2 != items[i].Owner) Register(items[i].Owner2, cell);
            }
            _cells.Add(cell);
            _totalDetails += items.Count;
        }

        private void Register(int box, Cell cell)
        {
            if (box < 0 || box >= _dead.Length) return;
            if (!_cellsByBox.TryGetValue(box, out List<Cell> list))
            {
                list = new List<Cell>(2);
                _cellsByBox[box] = list;
            }
            if (list.Count == 0 || !ReferenceEquals(list[list.Count - 1], cell)) list.Add(cell);
        }

        /// <summary>Khối vỡ (true) hoặc hồi lại (false). Chỉ đánh dấu ô cần dựng lại; việc dựng chạy ở <see cref="FlushPending"/>.</summary>
        public void SetBoxBroken(int box, bool broken)
        {
            if (box < 0 || box >= _dead.Length || _dead[box] == broken) return;
            _dead[box] = broken;
            if (!_cellsByBox.TryGetValue(box, out List<Cell> list)) return;
            for (int i = 0; i < list.Count; i++)
            {
                Cell c = list[i];
                if (c.Queued) continue;
                c.Queued = true;
                _dirty.Enqueue(c);
            }
        }

        /// <summary>Hồi mọi khối về nguyên (dùng khi gắn lại bản đồ).</summary>
        public void ResetAll()
        {
            for (int i = 0; i < _dead.Length; i++)
            {
                if (_dead[i]) SetBoxBroken(i, false);
            }
        }

        /// <summary>Dựng lại tối đa <paramref name="maxCells"/> ô đang chờ; trả số ô đã dựng.</summary>
        public int FlushPending(int maxCells = int.MaxValue)
        {
            int done = 0;
            while (done < maxCells && _dirty.Count > 0)
            {
                Rebuild(_dirty.Dequeue());
                done++;
            }
            return done;
        }

        private void LateUpdate()
        {
            if (_dirty.Count == 0) return;
            var sw = Stopwatch.StartNew();
            do
            {
                Rebuild(_dirty.Dequeue());
            }
            while (_dirty.Count > 0 && sw.Elapsed.TotalMilliseconds < FrameBudgetMs);
        }

        private bool IsHidden(Cell c, int detail)
        {
            int a = c.OwnerA[detail];
            if (a >= 0 && a < _dead.Length && _dead[a]) return true;
            int b = c.OwnerB[detail];
            return b >= 0 && b < _dead.Length && _dead[b];
        }

        private void Rebuild(Cell c)
        {
            c.Queued = false;
            if (c.Mesh == null) return;
            _rebuilds++;

            int visible = 0;
            for (int s = 0; s < c.SubTris.Length; s++)
            {
                int[] src = c.SubTris[s];
                int[] det = c.SubDetail[s];
                _scratch.Clear();
                for (int blk = 0; blk < det.Length; blk++)
                {
                    if (IsHidden(c, det[blk])) continue;
                    int at = blk * IndicesPerDetail;
                    for (int k = 0; k < IndicesPerDetail; k++) _scratch.Add(src[at + k]);
                    visible++;
                }
                // Giữ nguyên bounds gốc (chỉ bớt tam giác) để không tốn công tính lại.
                c.Mesh.SetTriangles(_scratch, s, false);
            }

            c.Visible = visible;
            if (c.Renderer != null) c.Renderer.enabled = visible > 0;
        }
    }
}
