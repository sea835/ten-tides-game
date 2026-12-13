using System;
using System.Text;
using System.Threading.Tasks;
using Colyseus;

namespace TenTides.Net.Sim
{
    /// <summary>
    /// Chèn bộ giả lập mạng vào MỘT Connection của Colyseus SDK, ở mức byte: bọc `Connection.Dispatch` (mọi sự kiện tới) và
    /// `Connection.Transmit` (mọi gói đi). Vì vậy trễ, jitter, mất gói áp lên TẤT CẢ tin (bản vá trạng thái, correct, rtt, shot,
    /// hit, tin bắn của WeaponController…) mà không phải sửa từng chỗ nhận/gửi. Dùng chế độ Reliable (WebSocket là TCP: mất gói =
    /// gửi lại + dồn cục, không bao giờ mất tin thật, nếu không trạng thái delta của Colyseus hỏng).
    ///
    /// Gọi `Pump()` mỗi khung hình từ luồng chính; đồng hồ `clock` phải an toàn luồng (NetClient dùng Stopwatch). Hồ sơ Off và hàng đợi rỗng: đi thẳng, không trễ, không sao chép.
    /// </summary>
    public sealed class NetSimTransport
    {
        private readonly Func<double> _clock;
        private readonly object _gate = new object();
        private NetSimQueue<ConnectionEvent> _inbound;
        private NetSimQueue<byte[]> _outbound;
        private Connection _conn;
        private Action<ConnectionEvent> _innerDispatch;
        private Func<byte[], Task> _innerTransmit;
        private uint _seed;
        // Hàng chờ giao dùng lại giữa các khung Pump + delegate dựng sẵn: Pump chạy mỗi khung, không được cấp phát khi không có gói.
        private readonly System.Collections.Generic.List<ConnectionEvent> _dueIn = new System.Collections.Generic.List<ConnectionEvent>();
        private readonly System.Collections.Generic.List<byte[]> _dueOut = new System.Collections.Generic.List<byte[]>();
        private readonly Action<ConnectionEvent> _collectIn;
        private readonly Action<byte[]> _collectOut;
        private bool _pumping;

        public NetSimProfile Profile { get; private set; } = NetSimProfile.Off;
        public Connection Attached => _conn;
        public int InboundMessages { get; private set; }
        public int OutboundMessages { get; private set; }

        public NetSimTransport(Func<double> clock, uint seed = 20260610u)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _seed = seed;
            _collectIn = e => _dueIn.Add(e);
            _collectOut = d => _dueOut.Add(d);
            Rebuild();
        }

        /// <summary>Số gói đang chờ giao (đến + đi).</summary>
        public int Pending
        {
            get
            {
                lock (_gate)
                {
                    return _inbound.Count + _outbound.Count;
                }
            }
        }

        /// <summary>Gói tới (Reliable) đã bị gửi lại / gói đi đã bị gửi lại: số lần mất gói giả lập.</summary>
        public int InboundLossEvents { get { lock (_gate) return _inbound.Link.Retransmitted; } }
        public int OutboundLossEvents { get { lock (_gate) return _outbound.Link.Retransmitted; } }

        /// <summary>Đổi mức mạng. Hàng đợi hiện có giữ nguyên (đang bay tiếp tục tới theo giờ đã định). Hạt giống mới nếu truyền vào.</summary>
        public void SetProfile(NetSimProfile profile, uint? seed = null)
        {
            lock (_gate)
            {
                Profile = profile ?? NetSimProfile.Off;
                if (seed.HasValue)
                {
                    _seed = seed.Value;
                }

                // Giữ hàng đợi cũ, chỉ đổi bộ tính trễ cho các gói sau: dựng hàng mới rồi chuyển gói còn lại qua.
                var oldIn = _inbound;
                var oldOut = _outbound;
                Rebuild();
                // Gói đang bay chuyển sang hàng mới ngay (giao liền khi Pump), giữ thứ tự.
                if (oldIn != null) oldIn.Drain(double.PositiveInfinity, e => _inbound.Enqueue(double.NegativeInfinity, e));
                if (oldOut != null) oldOut.Drain(double.PositiveInfinity, d => _outbound.Enqueue(double.NegativeInfinity, d));
            }
        }

        private void Rebuild()
        {
            // Hai hướng dùng hai dòng ngẫu nhiên độc lập từ cùng hạt giống.
            _inbound = new NetSimQueue<ConnectionEvent>(new NetLinkSim(Profile, _seed, NetSimLossMode.Reliable));
            _outbound = new NetSimQueue<byte[]>(new NetLinkSim(Profile, _seed ^ 0x9E3779B9u, NetSimLossMode.Reliable));
        }

        /// <summary>Bọc kết nối. Gọi lại với kết nối khác (nối lại phòng) thì bỏ kết nối cũ và xoá gói đang chờ.</summary>
        public void Attach(Connection conn)
        {
            if (conn == null)
            {
                throw new ArgumentNullException(nameof(conn));
            }

            if (ReferenceEquals(conn, _conn))
            {
                return;
            }

            lock (_gate)
            {
                _conn = conn;
                _innerDispatch = conn.Dispatch;
                _innerTransmit = conn.Transmit;
                _inbound.Clear();
                _outbound.Clear();
                InboundMessages = 0;
                OutboundMessages = 0;
                Rebuild();
            }

            conn.Dispatch = OnInbound;
            conn.Transmit = OnOutbound;
        }

        /// <summary>Gỡ khỏi kết nối (trả lại hai hàm gốc) và bỏ gói đang chờ.</summary>
        public void Detach()
        {
            Connection c;
            lock (_gate)
            {
                c = _conn;
                _conn = null;
                _inbound.Clear();
                _outbound.Clear();
            }

            if (c != null && _innerDispatch != null)
            {
                c.Dispatch = _innerDispatch;
                c.Transmit = _innerTransmit;
            }

            _innerDispatch = null;
            _innerTransmit = null;
        }

        private void OnInbound(ConnectionEvent e)
        {
            Action<ConnectionEvent> inner = _innerDispatch;
            if (inner == null)
            {
                return;
            }

            // Mở kết nối đi thẳng: chưa có gì để đảo thứ tự.
            if (e.Type == ConnectionEvent.Kind.Open)
            {
                inner(e);
                return;
            }

            bool passthrough;
            lock (_gate)
            {
                InboundMessages++;
                passthrough = Profile.IsOff && _inbound.Count == 0;
                if (!passthrough)
                {
                    ConnectionEvent copy = e.Type == ConnectionEvent.Kind.Message && e.Data != null
                        ? ConnectionEvent.Received((byte[])e.Data.Clone())
                        : e;
                    _inbound.Enqueue(_clock(), copy);
                }
            }

            if (passthrough)
            {
                inner(e);
            }
        }

        private Task OnOutbound(byte[] data)
        {
            Func<byte[], Task> inner = _innerTransmit;
            if (inner == null)
            {
                return Task.CompletedTask;
            }

            bool passthrough;
            lock (_gate)
            {
                OutboundMessages++;
                passthrough = Profile.IsOff && _outbound.Count == 0;
                if (!passthrough)
                {
                    _outbound.Enqueue(_clock(), data != null ? (byte[])data.Clone() : null);
                }
            }

            return passthrough ? inner(data) : Task.CompletedTask;
        }

        /// <summary>Giao các gói đã tới hạn. Gọi mỗi khung hình ở luồng chính.</summary>
        public void Pump()
        {
            Action<ConnectionEvent> dispatch = _innerDispatch;
            Func<byte[], Task> transmit = _innerTransmit;
            if (dispatch == null || transmit == null)
            {
                return;
            }

            double now = _clock();
            // Lấy ra dưới khoá, giao ngoài khoá (trình xử lý tin có thể gửi tin mới).
            // Pump gọi lồng (trình xử lý gọi lại Pump) thì dùng danh sách riêng để không giẫm lên vòng đang chạy.
            System.Collections.Generic.List<ConnectionEvent> due;
            System.Collections.Generic.List<byte[]> dueOut;
            bool reentrant = _pumping;
            lock (_gate)
            {
                if (_inbound.Count == 0 && _outbound.Count == 0)
                {
                    return; // hàng đợi rỗng: không có gì để giao, không cấp phát
                }

                if (reentrant)
                {
                    DrainFresh(now, out due, out dueOut);
                }
                else
                {
                    due = _dueIn;
                    dueOut = _dueOut;
                    due.Clear();
                    dueOut.Clear();
                    _inbound.Drain(now, _collectIn);
                    _outbound.Drain(now, _collectOut);
                }
            }

            if (!reentrant) _pumping = true;
            try
            {
                for (int i = 0; i < due.Count; i++)
                {
                    dispatch(due[i]);
                }

                for (int i = 0; i < dueOut.Count; i++)
                {
                    if (dueOut[i] == null)
                    {
                        continue;
                    }

                    try
                    {
                        Task t = transmit(dueOut[i]);
                        // Gói đi vào socket đã đóng: bỏ qua lỗi, đừng để Task lỗi không ai đọc.
                        t?.ContinueWith(x => { _ = x.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    }
                    catch (Exception)
                    {
                        // socket đã đóng giữa chừng
                    }
                }
            }
            finally
            {
                if (!reentrant)
                {
                    _pumping = false;
                    due.Clear();
                    dueOut.Clear();
                }
            }
        }

        /// <summary>
        /// Đường gọi lồng của Pump: danh sách mới + lambda bắt biến. Tách thành hàm riêng vì lambda bắt biến cục bộ làm C# dựng closure
        /// ngay đầu hàm chứa nó (kể cả khi nhánh này không chạy), tức mỗi khung Pump một lần cấp phát.
        /// </summary>
        private void DrainFresh(double now, out System.Collections.Generic.List<ConnectionEvent> due, out System.Collections.Generic.List<byte[]> dueOut)
        {
            var inList = new System.Collections.Generic.List<ConnectionEvent>();
            var outList = new System.Collections.Generic.List<byte[]>();
            _inbound.Drain(now, e => inList.Add(e));
            _outbound.Drain(now, d => outList.Add(d));
            due = inList;
            dueOut = outList;
        }

        /// <summary>Một dòng trạng thái cho nhãn debug trên màn hình.</summary>
        public string StatusLine()
        {
            var sb = new StringBuilder(96);
            sb.Append("NETSIM ").Append(Profile.ToString());
            sb.Append(" | in ").Append(InboundMessages).Append(" (mất ").Append(InboundLossEvents).Append(')');
            sb.Append(" out ").Append(OutboundMessages).Append(" (mất ").Append(OutboundLossEvents).Append(')');
            sb.Append(" | chờ ").Append(Pending);
            return sb.ToString();
        }
    }
}
