using System;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Phát hiện chân chạm đất từ pha bước của Gait. Quy ước (Core/Character/Gait.cs): mỗi bước là π rad, chân chạm đất
    /// (gót chạm, <c>FootPathAt</c> bắt đầu pha đứng) ở pha = n·π; n chẵn là chân phải (side = +1), n lẻ là chân trái.
    /// Mỗi lần pha vượt qua một bội của π thì có đúng một tiếng; pha lùi (đặt lại) chỉ đồng bộ lại, không phát.
    /// </summary>
    public sealed class FootstepPhase
    {
        private long _index;
        private bool _has;

        /// <summary>Số thứ tự bước vừa chạm (floor(pha / π)).</summary>
        public long Index => _index;

        /// <summary>Chân vừa chạm: +1 phải, −1 trái.</summary>
        public int Side => (_index & 1) == 0 ? 1 : -1;

        /// <summary>Quên trạng thái cũ (đổi người, hồi sinh): lần <see cref="Advance"/> sau chỉ đồng bộ.</summary>
        public void Reset() => _has = false;

        /// <summary>
        /// Cập nhật pha hiện tại; trả true nếu có chân chạm đất kể từ lần gọi trước. Nhảy qua nhiều bước trong một khung
        /// (khung dài) chỉ tính một tiếng, vì không có hai bàn chân nào chạm cùng lúc.
        /// </summary>
        public bool Advance(double phase)
        {
            long idx = (long)Math.Floor(phase / Math.PI);
            if (!_has)
            {
                _has = true;
                _index = idx;
                return false;
            }

            bool stepped = idx > _index;
            _index = idx;
            return stepped;
        }
    }

    /// <summary>
    /// Giới hạn số người được phát bước chân cùng lúc: chỉ <see cref="Cap"/> người gần nhất (đề B-AUD-2: "chỉ 8 người gần nhất").
    /// Mỗi người báo khoảng cách mỗi khi có bước; người nào còn hoạt động trong <see cref="ActiveWindow"/> giây gần đây
    /// và gần hơn thì chiếm chỗ.
    /// </summary>
    public sealed class FootstepBudget
    {
        public const int DefaultCap = 8;
        public const double ActiveWindow = 1.0;

        private struct Entry
        {
            public int Id;
            public float Distance;
            public double Seen;
        }

        private Entry[] _entries = new Entry[32];
        private int _count;

        public int Cap { get; }
        public int Tracked => _count;

        public FootstepBudget(int cap = DefaultCap)
        {
            Cap = Math.Max(1, cap);
        }

        /// <summary>Có cho người <paramref name="id"/> ở cách <paramref name="distance"/> (m) phát bước lúc <paramref name="now"/> không.</summary>
        public bool Allow(int id, float distance, double now)
        {
            int self = -1;
            int closer = 0;
            int w = 0;
            for (int i = 0; i < _count; i++)
            {
                Entry e = _entries[i];
                if (now - e.Seen > ActiveWindow && e.Id != id) continue; // hết hạn: bỏ
                _entries[w] = e;
                if (e.Id == id) self = w;
                w++;
            }
            _count = w;

            for (int i = 0; i < _count; i++)
            {
                if (i == self) continue;
                Entry e = _entries[i];
                // Hoà khoảng cách thì người nhỏ id hơn thắng, để kết quả ổn định.
                if (e.Distance < distance || (e.Distance == distance && e.Id < id)) closer++;
            }

            if (self < 0)
            {
                if (_count == _entries.Length) Array.Resize(ref _entries, _count * 2);
                self = _count++;
            }

            _entries[self] = new Entry { Id = id, Distance = distance, Seen = now };
            return closer < Cap;
        }

        public void Clear() => _count = 0;
    }
}
