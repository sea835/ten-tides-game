namespace TenTides.Weapons.Impacts
{
    /// <summary>
    /// Hàng đợi va chạm đạn theo thời gian bay (B-GUN-1): mỗi điểm cuối, lỗ vào / ra, tiếng va chạm phát đúng lúc đạn
    /// (hay tiếng) tới nơi thay vì ngay lúc bắn. Mảng cố định cấp một lần; đầy thì phát sớm sự kiện đến hạn sớm nhất để
    /// lấy chỗ (không mất hiệu ứng, không cấp phát).
    /// </summary>
    public sealed class ImpactQueue
    {
        public const int DefaultCapacity = 256;

        private readonly ImpactEvent[] _items;
        private int _count;

        public ImpactQueue(int capacity = DefaultCapacity)
        {
            _items = new ImpactEvent[capacity < 1 ? 1 : capacity];
        }

        public int Count => _count;
        public int Capacity => _items.Length;

        /// <summary>Số lần phải phát sớm vì hàng đầy (chẩn đoán).</summary>
        public int Evicted { get; private set; }

        /// <summary>Thời điểm đến hạn sớm nhất (+∞ nếu rỗng).</summary>
        public double NextAt
        {
            get
            {
                double best = double.PositiveInfinity;
                for (int i = 0; i < _count; i++)
                    if (_items[i].At < best) best = _items[i].At;
                return best;
            }
        }

        /// <summary>Xếp một sự kiện. Hàng đầy thì sự kiện đến hạn sớm nhất được phát ngay qua sink để lấy chỗ.</summary>
        public void Enqueue(in ImpactEvent e, IImpactSink sink)
        {
            if (_count == _items.Length)
            {
                int first = 0;
                for (int i = 1; i < _count; i++)
                    if (_items[i].At < _items[first].At) first = i;
                ImpactEvent early = _items[first];
                _items[first] = _items[--_count];
                Evicted++;
                sink?.Play(in early);
            }
            _items[_count++] = e;
        }

        /// <summary>Phát mọi sự kiện đã tới hạn (At ≤ now). Trả số sự kiện đã phát.</summary>
        public int Drain(double now, IImpactSink sink)
        {
            int played = 0;
            int i = 0;
            while (i < _count)
            {
                if (_items[i].At <= now)
                {
                    ImpactEvent e = _items[i];
                    _items[i] = _items[--_count];
                    played++;
                    sink?.Play(in e);
                }
                else
                {
                    i++;
                }
            }
            return played;
        }

        public void Clear() => _count = 0;
    }
}
