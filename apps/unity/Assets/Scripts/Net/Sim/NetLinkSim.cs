using System;
using System.Collections.Generic;

namespace TenTides.Net.Sim
{
    /// <summary>
    /// Bộ giả lập MỘT hướng của đường truyền: cho thời điểm gửi, trả thời điểm tới (hoặc mất).
    /// Thuần C#, định trước theo hạt giống: cùng hạt giống + cùng chuỗi lần gọi thì cùng kết quả, và khớp từng bit với bản
    /// TypeScript ở scripts/unity/netsim/linkSim.ts (vector Tests/EditMode/Net/Sim/netsimVector.json).
    ///
    /// Mô hình: trễ một chiều = RTT/2 + jitter đều ±J. Mất gói:
    ///  - Reliable (WebSocket = TCP): mỗi lần mất cộng thêm một RTO (max(200 ms, RTT), gấp đôi sau mỗi lần mất tiếp, tối đa 4 lần),
    ///    và gói sau không tới trước gói trước (nghẽn đầu hàng), nên gói dồn cục lúc hết nghẽn.
    ///  - Datagram: gói mất hẳn, gói có thể tới đảo thứ tự theo jitter.
    /// Số lần rút số ngẫu nhiên mỗi gói: 1 (jitter) + các lần thử mất gói (Reliable: tới khi không mất hay đủ 4 lần;
    /// Datagram: đúng 1 lần nếu có mất gói).
    /// </summary>
    public sealed class NetLinkSim
    {
        public const int MaxRetries = 4;

        private readonly NetSimProfile _profile;
        private readonly NetSimLossMode _mode;
        private uint _state;
        private double _lastDelivery = double.NegativeInfinity;

        public int Sent { get; private set; }
        public int Dropped { get; private set; }
        /// <summary>Số gói bị mất rồi gửi lại (Reliable).</summary>
        public int Retransmitted { get; private set; }
        /// <summary>Tổng trễ thêm (giây) do gửi lại và nghẽn đầu hàng.</summary>
        public double ExtraDelaySum { get; private set; }

        public NetLinkSim(NetSimProfile profile, uint seed, NetSimLossMode mode = NetSimLossMode.Reliable)
        {
            _profile = profile ?? NetSimProfile.Off;
            _mode = mode;
            _state = seed;
        }

        /// <summary>Số ngẫu nhiên [0,1) kiểu mulberry32 (cùng công thức với bản TS).</summary>
        public double NextUnit()
        {
            unchecked
            {
                _state += 0x6D2B79F5u;
                uint a = _state;
                uint t = (a ^ (a >> 15)) * (a | 1u);
                t = (t + (t ^ (t >> 7)) * (t | 61u)) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        /// <summary>Thời điểm (giây) gói gửi lúc `sendTime` sẽ tới; NaN nếu mất (chỉ chế độ Datagram).</summary>
        public double Schedule(double sendTime)
        {
            Sent++;
            double jitter = _profile.JitterSeconds * (2.0 * NextUnit() - 1.0);
            double delay = Math.Max(0.0, _profile.OneWaySeconds + jitter);
            double p = _profile.LossProbability;

            if (_mode == NetSimLossMode.Datagram)
            {
                if (p > 0.0 && NextUnit() < p)
                {
                    Dropped++;
                    return double.NaN;
                }

                return sendTime + delay;
            }

            double extra = 0.0;
            if (p > 0.0)
            {
                double rto = _profile.RetransmitSeconds;
                int tries = 0;
                while (tries < MaxRetries && NextUnit() < p)
                {
                    extra += rto;
                    rto *= 2.0;
                    tries++;
                }

                if (tries > 0)
                {
                    Retransmitted++;
                }
            }

            double at = sendTime + delay + extra;
            if (at < _lastDelivery)
            {
                at = _lastDelivery;
            }

            _lastDelivery = at;
            ExtraDelaySum += at - (sendTime + delay);
            return at;
        }
    }

    /// <summary>
    /// Hàng đợi giao gói theo giờ tới do NetLinkSim tính. Gói tới cùng lúc giữ thứ tự gửi.
    /// Không an toàn luồng: bên dùng tự khoá.
    /// </summary>
    public sealed class NetSimQueue<T>
    {
        private struct Entry
        {
            public double Due;
            public long Seq;
            public T Item;
        }

        private readonly NetLinkSim _link;
        private readonly List<Entry> _items = new List<Entry>();
        private long _seq;

        public NetSimQueue(NetLinkSim link)
        {
            _link = link ?? throw new ArgumentNullException(nameof(link));
        }

        public NetLinkSim Link => _link;
        public int Count => _items.Count;

        /// <summary>Gửi một gói lúc `now`. False nếu bị mất.</summary>
        public bool Enqueue(double now, T item)
        {
            double due = _link.Schedule(now);
            if (double.IsNaN(due))
            {
                return false;
            }

            var e = new Entry { Due = due, Seq = _seq++, Item = item };
            int i = _items.Count;
            while (i > 0 && _items[i - 1].Due > due)
            {
                i--;
            }

            _items.Insert(i, e);
            return true;
        }

        /// <summary>Giao mọi gói đã tới hạn (Due ≤ now), theo thứ tự tới.</summary>
        public int Drain(double now, Action<T> deliver)
        {
            // Vòng riêng, không bọc deliver vào lambda (lambda bắt biến cấp phát closure + delegate mỗi lần gọi; Pump gọi mỗi khung).
            int n = 0;
            while (_items.Count > 0 && _items[0].Due <= now)
            {
                Entry e = _items[0];
                _items.RemoveAt(0);
                n++;
                deliver(e.Item);
            }

            return n;
        }

        /// <summary>Như trên, kèm giờ tới đã định của từng gói (cho bộ đo).</summary>
        public int Drain(double now, Action<T, double> deliver)
        {
            int n = 0;
            while (_items.Count > 0 && _items[0].Due <= now)
            {
                Entry e = _items[0];
                _items.RemoveAt(0);
                n++;
                deliver(e.Item, e.Due);
            }

            return n;
        }

        public void Clear()
        {
            _items.Clear();
        }
    }
}
