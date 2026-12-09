using System;
using System.Collections.Generic;

namespace TenTides.Net
{
    public struct NetPose
    {
        public double x;
        public double y;
        public double z;
        public double rotY;
    }

    /// <summary>
    /// Đồng hồ nhịp gói: thời điểm (giây) của từng gói, làm mượt quanh nhịp đều của server.
    /// Port từ apps/client/src/game/netInterp.ts dòng 21–47, thêm chế độ bám nhanh (<c>fastCatchUp</c>).
    /// <para>
    /// Sau một quãng nghẽn (TCP gửi lại sau RTO ≥ 200 ms) các gói tới dồn cục; mỗi gói dồn được đẩy thêm một nhịp, nên đồng hồ chạy
    /// TRƯỚC giờ thật và hình người khác bị vẽ lệch (thấy chỗ cũ/mới sai) nhiều giây trong lúc kéo 10% mỗi gói. Chế độ nhanh: gói đến
    /// SỚM hơn dự đoán (đồng hồ đang chạy trước) thì kéo 50% mỗi gói; gói đến muộn vẫn kéo 10% (có thể chỉ là một lần nghẽn,
    /// không để một gói muộn kéo hình về sau). Đo bằng scripts/unity/netsim ở 150 ms/2% mất gói: tỉ lệ phát bắn được server nhận
    /// 77,8 → 92,8% (dung sai cũ) và 95,4 → 97,8% (dung sai theo vận tốc của server mới), xem docs/NET-REAL.md §5.
    /// </para>
    /// </summary>
    public sealed class PatchClock
    {
        /// <summary>Hệ số kéo về giờ đến thật mỗi gói (bản web).</summary>
        public const double PullGain = 0.1;
        /// <summary>Hệ số kéo khi gói đến sớm hơn dự đoán, chế độ bám nhanh.</summary>
        public const double EarlyPullGain = 0.5;
        /// <summary>Lệch quá ngưỡng này (s) thì đặt thẳng về giờ đến.</summary>
        public const double SnapError = 0.25;

        public double Time { get; private set; } = double.NegativeInfinity;
        public double Interval { get; private set; } = 0.05;
        public int Count { get; private set; }
        /// <summary>true: kéo nhanh khi gói đến sớm hơn dự đoán. false: đúng bản web (vector netInterp.json).</summary>
        public bool FastCatchUp { get; }

        private double _raw = double.NegativeInfinity;

        public PatchClock() : this(false)
        {
        }

        public PatchClock(bool fastCatchUp)
        {
            FastCatchUp = fastCatchUp;
        }

        public void Reset()
        {
            Time = double.NegativeInfinity;
            Interval = 0.05;
            _raw = double.NegativeInfinity;
            Count = 0;
        }

        public double Tick(double now)
        {
            double gap = now - _raw;
            _raw = now;
            Count++;

            if (!double.IsFinite(Time) || gap > 0.5)
            {
                Time = now;
                return now;
            }

            if (gap > 0.005)
            {
                Interval += (Math.Min(0.25, gap) - Interval) * 0.05;
            }

            double predicted = Time + Interval;
            double err = now - predicted;
            double gain = FastCatchUp && err < 0.0 ? EarlyPullGain : PullGain;
            Time = Math.Abs(err) > SnapError ? now : predicted + err * gain;
            return Time;
        }
    }

    /// <summary>
    /// Băng vị trí của một vật: vài gói gần nhất, nội suy Hermite theo thời gian.
    /// Port từ apps/client/src/game/netInterp.ts.
    /// </summary>
    public sealed class Track
    {
        public const double Extrapolate = 0.12;
        public const double Teleport = 12.0;
        public const int Cap = 8;

        private readonly double[] _t = new double[Cap];
        private readonly double[] _v = new double[Cap * 4];
        private int _n;
        private int _head;

        public int Size => _n;

        public void Clear()
        {
            _n = 0;
        }

        public void Push(double t, double x, double y, double z, double yaw)
        {
            if (_n > 0)
            {
                int last = _head;
                double lt = _t[last];
                int lv = last * 4;
                double dx = x - _v[lv];
                double dz = z - _v[lv + 2];
                double jump = Math.Sqrt(dx * dx + dz * dz);
                if (jump > Teleport)
                {
                    _n = 0;
                }
                else
                {
                    double prev = _v[lv + 3];
                    yaw = prev + Math.Atan2(Math.Sin(yaw - prev), Math.Cos(yaw - prev));
                    if (t <= lt)
                    {
                        Set(last, lt, x, y, z, yaw);
                        return;
                    }
                }
            }

            _head = _n == 0 ? 0 : (_head + 1) % Cap;
            _n = Math.Min(Cap, _n + 1);
            Set(_head, t, x, y, z, yaw);
        }

        private void Set(int i, double t, double x, double y, double z, double yaw)
        {
            _t[i] = t;
            int o = i * 4;
            _v[o] = x;
            _v[o + 1] = y;
            _v[o + 2] = z;
            _v[o + 3] = yaw;
        }

        private int At(int k)
        {
            return (_head - (_n - 1 - k) + Cap * 2) % Cap;
        }

        private double Slope(int k, int c)
        {
            int a = At(Math.Max(0, k - 1));
            int b = At(Math.Min(_n - 1, k + 1));
            double dt = _t[b] - _t[a];
            return dt > 1e-6 ? (_v[b * 4 + c] - _v[a * 4 + c]) / dt : 0.0;
        }

        public bool Sample(double rt, out NetPose pose)
        {
            int n = _n;
            if (n == 0)
            {
                pose = default;
                return false;
            }

            int newest = At(n - 1);
            if (n == 1 || rt >= _t[newest])
            {
                double over = n == 1 ? 0.0 : Math.Min(Extrapolate, rt - _t[newest]);
                int o = newest * 4;
                pose.x = _v[o] + (n > 1 ? Slope(n - 1, 0) * over : 0.0);
                pose.y = _v[o + 1] + (n > 1 ? Slope(n - 1, 1) * over : 0.0);
                pose.z = _v[o + 2] + (n > 1 ? Slope(n - 1, 2) * over : 0.0);
                pose.rotY = _v[o + 3];
                return true;
            }

            int oldest = At(0);
            if (rt <= _t[oldest])
            {
                int o = oldest * 4;
                pose.x = _v[o];
                pose.y = _v[o + 1];
                pose.z = _v[o + 2];
                pose.rotY = _v[o + 3];
                return true;
            }

            int k = n - 2;
            while (k > 0 && _t[At(k)] > rt)
            {
                k--;
            }

            int i0 = At(k);
            int i1 = At(k + 1);
            double t0 = _t[i0];
            double h = _t[i1] - t0;
            double u = h > 1e-6 ? (rt - t0) / h : 1.0;
            double u2 = u * u;
            double u3 = u2 * u;
            double h00 = 2.0 * u3 - 3.0 * u2 + 1.0;
            double h10 = u3 - 2.0 * u2 + u;
            double h01 = -2.0 * u3 + 3.0 * u2;
            double h11 = u3 - u2;
            int o0 = i0 * 4;
            int o1 = i1 * 4;

            pose.x = h00 * _v[o0] + h10 * h * Slope(k, 0) + h01 * _v[o1] + h11 * h * Slope(k + 1, 0);
            pose.y = h00 * _v[o0 + 1] + h10 * h * Slope(k, 1) + h01 * _v[o1 + 1] + h11 * h * Slope(k + 1, 1);
            pose.z = h00 * _v[o0 + 2] + h10 * h * Slope(k, 2) + h01 * _v[o1 + 2] + h11 * h * Slope(k + 1, 2);
            pose.rotY = _v[o0 + 3] + (_v[o1 + 3] - _v[o0 + 3]) * u;
            return true;
        }
    }

    public static class NetInterp
    {
        public const double INTERP_DELAY = 0.1;

        public static double RenderTime(double nowSeconds)
        {
            return nowSeconds - INTERP_DELAY;
        }

        public static bool SampleTrack(IDictionary<string, Track> tracks, string id, double rt, out NetPose pose)
        {
            if (tracks != null && id != null && tracks.TryGetValue(id, out Track track))
            {
                return track.Sample(rt, out pose);
            }

            pose = default;
            return false;
        }
    }
}
