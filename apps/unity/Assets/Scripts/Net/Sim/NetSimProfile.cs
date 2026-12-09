using System;
using System.Collections.Generic;
using System.Globalization;

namespace TenTides.Net.Sim
{
    /// <summary>Cách tính mất gói: Reliable = như TCP/WebSocket (gói mất được gửi lại, tới trễ và dồn cục), Datagram = mất hẳn (UDP).</summary>
    public enum NetSimLossMode
    {
        Reliable,
        Datagram,
    }

    /// <summary>
    /// Một cấu hình mạng xấu giả lập: RTT (đi + về), jitter mỗi hướng (±), xác suất mất gói mỗi hướng.
    /// Thuần dữ liệu, không phụ thuộc Unity. Mỗi hướng chịu trễ một chiều = RTT/2.
    /// </summary>
    public sealed class NetSimProfile
    {
        /// <summary>RTO tối thiểu khi gói mất (Linux: 200 ms). Gói mất bị gửi lại sau max(RTO tối thiểu, RTT).</summary>
        public const double MinRetransmitSeconds = 0.2;
        public const double MaxRttMs = 2000.0;
        public const double MaxLossPercent = 50.0;

        public static readonly NetSimProfile Off = new NetSimProfile("off", 0, 0, 0);
        public static readonly NetSimProfile P50 = new NetSimProfile("p50", 50, 5, 0);
        public static readonly NetSimProfile P100 = new NetSimProfile("p100", 100, 10, 1);
        public static readonly NetSimProfile P150 = new NetSimProfile("p150", 150, 15, 2);
        public static readonly NetSimProfile P200 = new NetSimProfile("p200", 200, 30, 3);
        public static readonly NetSimProfile P200Loss5 = new NetSimProfile("p200l5", 200, 50, 5);

        private static readonly NetSimProfile[] PresetList = { Off, P50, P100, P150, P200, P200Loss5 };

        /// <summary>Tên hiển thị / dùng trong cờ `-netsim`.</summary>
        public string Name { get; }
        /// <summary>RTT (ms): trễ đi cộng trễ về.</summary>
        public double RttMs { get; }
        /// <summary>Jitter (ms), trễ mỗi gói lệch đều trong khoảng ±JitterMs quanh trễ một chiều.</summary>
        public double JitterMs { get; }
        /// <summary>Tỉ lệ mất gói mỗi hướng (%).</summary>
        public double LossPercent { get; }

        public NetSimProfile(string name, double rttMs, double jitterMs, double lossPercent)
        {
            Name = string.IsNullOrEmpty(name) ? "custom" : name;
            RttMs = Clamp(rttMs, 0, MaxRttMs);
            JitterMs = Clamp(jitterMs, 0, MaxRttMs);
            LossPercent = Clamp(lossPercent, 0, MaxLossPercent);
        }

        public bool IsOff => RttMs <= 0 && JitterMs <= 0 && LossPercent <= 0;
        public double OneWaySeconds => RttMs / 2000.0;
        public double JitterSeconds => JitterMs / 1000.0;
        public double LossProbability => LossPercent / 100.0;
        public double RetransmitSeconds => Math.Max(MinRetransmitSeconds, RttMs / 1000.0);

        public static IReadOnlyList<NetSimProfile> Presets => PresetList;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} (RTT {1:0.#} ms, jitter ±{2:0.#} ms, mất {3:0.#}%)", Name, RttMs, JitterMs, LossPercent);
        }

        /// <summary>Phần tử kế tiếp trong danh sách preset (phím debug đổi mức mạng). Hồ sơ tuỳ chỉnh coi như đứng trước `off`.</summary>
        public static NetSimProfile Next(NetSimProfile current, int step)
        {
            int idx = -1;
            for (int i = 0; i < PresetList.Length; i++)
            {
                if (ReferenceEquals(PresetList[i], current) || PresetList[i].Name == current?.Name)
                {
                    idx = i;
                    break;
                }
            }

            int n = PresetList.Length;
            int next = idx < 0 ? 0 : ((idx + step) % n + n) % n;
            return PresetList[next];
        }

        /// <summary>
        /// Đọc "off", tên preset ("p150"), hay "RTT[/jitter[/mất%]]" (dấu phân cách `/` hoặc `,`), vd "150/20/2".
        /// Sai cú pháp thì trả false (cờ lỗi không bao giờ làm hỏng game).
        /// </summary>
        public static bool TryParse(string text, out NetSimProfile profile)
        {
            profile = Off;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            string t = text.Trim();
            foreach (NetSimProfile p in PresetList)
            {
                if (string.Equals(p.Name, t, StringComparison.OrdinalIgnoreCase))
                {
                    profile = p;
                    return true;
                }
            }

            string[] parts = t.Split(new[] { '/', ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 1 || parts.Length > 3)
            {
                return false;
            }

            var nums = new double[3];
            for (int i = 0; i < parts.Length; i++)
            {
                if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out nums[i]) ||
                    double.IsNaN(nums[i]) || double.IsInfinity(nums[i]) || nums[i] < 0)
                {
                    return false;
                }
            }

            profile = new NetSimProfile(string.Format(CultureInfo.InvariantCulture, "{0:0.#}/{1:0.#}/{2:0.#}", nums[0], nums[1], nums[2]), nums[0], nums[1], nums[2]);
            return true;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            return v < lo ? lo : (v > hi ? hi : v);
        }
    }
}
