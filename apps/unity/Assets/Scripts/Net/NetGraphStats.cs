using System;
using System.Text;

namespace TenTides.Net
{
    /// <summary>
    /// Số liệu mạng cho netgraph trong PerfOverlay (F3): ping, số lần server sửa lệch (`correct`) trong phút qua,
    /// và tuổi gói trạng thái mới nhất so với độ trễ nội suy. Thuần logic, thời gian truyền vào (giây), không cấp phát khi ghi.
    /// </summary>
    public sealed class NetGraphStats
    {
        public const int CorrectCapacity = 128;
        public const int PingCapacity = 8;
        public const int GapCapacity = 32;
        /// <summary>Cửa sổ đếm `correct` (giây).</summary>
        public const double CorrectWindowSeconds = 60.0;
        /// <summary>Cửa sổ ngắn nhất dùng để quy ra "mỗi phút" (tránh nhân lên quá lớn ngay giây đầu).</summary>
        public const double MinRateWindowSeconds = 10.0;

        private readonly double[] _correctTimes = new double[CorrectCapacity];
        private int _correctHead;
        private int _correctCount;

        private readonly int[] _pings = new int[PingCapacity];
        private int _pingHead;
        private int _pingCount;

        private readonly double[] _gaps = new double[GapCapacity];
        private int _gapHead;
        private int _gapCount;

        private double _startTime;
        private double _lastPatchTime = double.NegativeInfinity;

        public int TotalCorrections { get; private set; }
        public int TotalPatches { get; private set; }
        /// <summary>Ping gần nhất (ms), -1 nếu chưa đo.</summary>
        public int LastPingMs { get; private set; } = -1;

        /// <summary>Bắt đầu phiên mới (vào phòng / kết nối lại): xoá mọi số đo.</summary>
        public void Reset(double now)
        {
            _startTime = now;
            _correctHead = _correctCount = 0;
            _pingHead = _pingCount = 0;
            _gapHead = _gapCount = 0;
            _lastPatchTime = double.NegativeInfinity;
            TotalCorrections = 0;
            TotalPatches = 0;
            LastPingMs = -1;
        }

        /// <summary>Ghi một gói trạng thái vừa tới (lúc `now`).</summary>
        public void RecordPatch(double now)
        {
            if (double.IsFinite(_lastPatchTime))
            {
                double gap = now - _lastPatchTime;
                if (gap >= 0.0)
                {
                    _gaps[_gapHead] = gap;
                    _gapHead = (_gapHead + 1) % GapCapacity;
                    if (_gapCount < GapCapacity) _gapCount++;
                }
            }

            _lastPatchTime = now;
            TotalPatches++;
        }

        /// <summary>Ghi một lần server sửa lệch vị trí (`correct`).</summary>
        public void RecordCorrection(double now)
        {
            _correctTimes[_correctHead] = now;
            _correctHead = (_correctHead + 1) % CorrectCapacity;
            if (_correctCount < CorrectCapacity) _correctCount++;
            TotalCorrections++;
        }

        /// <summary>Ghi một lần đo ping (ms).</summary>
        public void RecordPing(int ms)
        {
            if (ms < 0) return;
            LastPingMs = ms;
            _pings[_pingHead] = ms;
            _pingHead = (_pingHead + 1) % PingCapacity;
            if (_pingCount < PingCapacity) _pingCount++;
        }

        /// <summary>Ping trung bình của vài lần đo gần nhất (ms), -1 nếu chưa đo.</summary>
        public double AveragePingMs
        {
            get
            {
                if (_pingCount == 0) return -1.0;
                double sum = 0.0;
                for (int i = 0; i < _pingCount; i++) sum += _pings[i];
                return sum / _pingCount;
            }
        }

        /// <summary>Ping lớn nhất trong vài lần đo gần nhất (ms), -1 nếu chưa đo.</summary>
        public int MaxPingMs
        {
            get
            {
                if (_pingCount == 0) return -1;
                int max = 0;
                for (int i = 0; i < _pingCount; i++) if (_pings[i] > max) max = _pings[i];
                return max;
            }
        }

        /// <summary>
        /// Số lần `correct` quy ra mỗi phút: đếm trong 60 s qua; phiên mới ngắn hơn 60 s thì chia theo thời gian đã qua
        /// (tối thiểu 10 s) để không thổi phồng số.
        /// </summary>
        public double CorrectionsPerMinute(double now)
        {
            double cutoff = now - CorrectWindowSeconds;
            int n = 0;
            for (int i = 0; i < _correctCount; i++)
            {
                if (_correctTimes[i] >= cutoff) n++;
            }

            double window = Math.Min(CorrectWindowSeconds, Math.Max(MinRateWindowSeconds, now - _startTime));
            return n * 60.0 / window;
        }

        /// <summary>Tuổi gói trạng thái mới nhất (ms): từ lúc nhận tới `now`. -1 nếu chưa có gói.</summary>
        public double PatchAgeMs(double now)
        {
            return double.IsFinite(_lastPatchTime) ? Math.Max(0.0, (now - _lastPatchTime) * 1000.0) : -1.0;
        }

        /// <summary>
        /// Phần đệm nội suy còn lại (ms) = độ trễ nội suy trừ tuổi gói mới nhất. Âm nghĩa là đang vẽ vượt gói mới nhất
        /// (ngoại suy, nhìn thấy giật khi gói tới trễ). NaN nếu chưa có gói.
        /// </summary>
        public double InterpBufferMs(double now, double interpDelaySeconds)
        {
            double age = PatchAgeMs(now);
            return age < 0.0 ? double.NaN : interpDelaySeconds * 1000.0 - age;
        }

        /// <summary>Khoảng cách giữa hai gói liên tiếp, trung bình (ms) trong 32 gói gần nhất; -1 nếu chưa đủ.</summary>
        public double AverageGapMs
        {
            get
            {
                if (_gapCount == 0) return -1.0;
                double sum = 0.0;
                for (int i = 0; i < _gapCount; i++) sum += _gaps[i];
                return sum / _gapCount * 1000.0;
            }
        }

        /// <summary>Khoảng cách lớn nhất giữa hai gói trong 32 gói gần nhất (ms); -1 nếu chưa đủ. Gói trễ/mất làm số này vọt lên.</summary>
        public double MaxGapMs
        {
            get
            {
                if (_gapCount == 0) return -1.0;
                double max = 0.0;
                for (int i = 0; i < _gapCount; i++) if (_gaps[i] > max) max = _gaps[i];
                return max * 1000.0;
            }
        }

        /// <summary>
        /// Hai dòng netgraph không cấp phát, ví dụ:
        /// "net ping 23 ms (avg 25 · max 40) · correct 0.0/min (total 0)" và
        /// "packet 31 ms old · gap avg 50 / max 62 ms · interp buffer +69 ms". Đệm âm thì thêm "EXTRAPOLATING".
        /// </summary>
        public void AppendSummary(StringBuilder sb, double now, double interpDelaySeconds)
        {
            sb.Append("net ping ");
            if (LastPingMs < 0)
            {
                sb.Append("n/a");
            }
            else
            {
                sb.Append(LastPingMs);
                sb.Append(" ms (avg ");
                AppendFixed(sb, AveragePingMs, 0);
                sb.Append(" · max ");
                sb.Append(MaxPingMs);
                sb.Append(')');
            }

            sb.Append(" · correct ");
            AppendFixed(sb, CorrectionsPerMinute(now), 1);
            sb.Append("/min (total ");
            sb.Append(TotalCorrections);
            sb.Append(")\n");

            sb.Append("packet ");
            double age = PatchAgeMs(now);
            if (age < 0.0)
            {
                sb.Append("n/a");
                return;
            }

            AppendFixed(sb, age, 0);
            sb.Append(" ms old · gap avg ");
            AppendFixed(sb, AverageGapMs, 0);
            sb.Append(" / max ");
            AppendFixed(sb, MaxGapMs, 0);
            sb.Append(" ms · interp buffer ");
            double buf = InterpBufferMs(now, interpDelaySeconds);
            if (buf >= 0.0) sb.Append('+');
            AppendFixed(sb, buf, 0);
            sb.Append(" ms");
            if (buf < 0.0) sb.Append(" EXTRAPOLATING");
        }

        private static void AppendFixed(StringBuilder sb, double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                sb.Append("n/a");
                return;
            }

            if (value < 0.0)
            {
                sb.Append('-');
                value = -value;
            }

            long scale = decimals == 0 ? 1L : 10L;
            long scaled = (long)Math.Round(value * scale, MidpointRounding.AwayFromZero);
            sb.Append(scaled / scale);
            if (decimals > 0)
            {
                sb.Append('.');
                sb.Append(scaled % scale);
            }
        }
    }
}
