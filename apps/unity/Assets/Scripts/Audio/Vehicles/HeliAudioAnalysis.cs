// AUD-HELI: công cụ đo phổ cho tiếng trực thăng (FFT tự viết, thuần C#, không phụ thuộc Unity). Dùng ở bàn đo Editor
// (Editor/Audio/Heli/HeliAudioBench) và ở test EditMode — chỉ chạy khi đo, không nằm trong đường phát âm thanh.
using System;

namespace TenTides.Audio
{
    /// <summary>Kết quả đo một đoạn tiếng (mono).</summary>
    public sealed class HeliMetrics
    {
        /// <summary>RMS và đỉnh tuyệt đối (dBFS).</summary>
        public double RmsDb, PeakDb;
        /// <summary>Năng lượng dải &gt; 6 kHz so với tổng (dB).</summary>
        public double HighRatioDb;
        /// <summary>Năng lượng dải 60–400 Hz so với tổng (dB): thân nhịp cánh.</summary>
        public double BodyRatioDb;
        /// <summary>Trọng tâm phổ (Hz).</summary>
        public double CentroidHz;
        /// <summary>Độ lớn K-weighted (BS.1770, không cổng; chỉ đúng ở 48 kHz) — LUFS.</summary>
        public double Lufs;
        /// <summary>Độ sâu điều biến biên độ ở nhịp cánh (0–2; 1 = 100 %) và tần số đỉnh tìm được (Hz).</summary>
        public double ModDepth, ModHz;
    }

    /// <summary>FFT, Welch, trọng tâm phổ, độ sâu điều biến đường bao. Cấp phát thoải mái — chỉ dùng khi đo.</summary>
    public static class HeliAudioAnalysis
    {
        /// <summary>Đo đủ bộ chỉ số. `bladeHz` là nhịp cánh kỳ vọng (tìm đỉnh điều biến trong ±35 %).</summary>
        public static HeliMetrics Analyze(float[] x, int sr, double bladeHz)
        {
            var m = new HeliMetrics();
            double sum = 0, peak = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double a = Math.Abs(x[i]);
                sum += (double)x[i] * x[i];
                if (a > peak) peak = a;
            }

            m.RmsDb = 10 * Math.Log10(sum / Math.Max(1, x.Length) + 1e-20);
            m.PeakDb = 20 * Math.Log10(peak + 1e-10);
            m.Lufs = LoudnessK(x);
            double binHz;
            double[] p = Welch(x, sr, 15, out binHz);
            m.HighRatioDb = BandDb(p, binHz, 6000, 1e9);
            m.BodyRatioDb = BandDb(p, binHz, 60, 400);
            m.CentroidHz = Centroid(p, binHz);
            double hz;
            m.ModDepth = ModulationDepth(x, sr, bladeHz * 0.65, bladeHz * 1.35, out hz);
            m.ModHz = hz;
            return m;
        }

        /// <summary>Phổ công suất trung bình (Welch, cửa sổ Hann, chồng 50 %): đoạn 2^log2n mẫu; trả mảng n/2 bin và độ rộng bin (Hz).</summary>
        public static double[] Welch(float[] x, int sr, int log2n, out double binHz)
        {
            int n = 1 << log2n;
            var acc = new double[n / 2];
            var re = new double[n];
            var im = new double[n];
            var win = new double[n];
            for (int i = 0; i < n; i++) win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
            int hop = n / 2, segs = 0;
            for (int start = 0; start + n <= x.Length || segs == 0; start += hop)
            {
                for (int i = 0; i < n; i++)
                {
                    int k = start + i;
                    re[i] = k < x.Length ? x[k] * win[i] : 0;
                    im[i] = 0;
                }

                Fft(re, im);
                for (int k = 0; k < n / 2; k++) acc[k] += re[k] * re[k] + im[k] * im[k];
                segs++;
                if (start + n >= x.Length) break;
            }

            binHz = (double)sr / n;
            return acc;
        }

        /// <summary>Tỉ lệ năng lượng dải [fLo, fHi) so với tổng (dB). Bỏ bin 0 (DC).</summary>
        public static double BandDb(double[] p, double binHz, double fLo, double fHi)
        {
            double tot = 0, band = 0;
            for (int k = 1; k < p.Length; k++)
            {
                double f = k * binHz;
                tot += p[k];
                if (f >= fLo && f < fHi) band += p[k];
            }

            return 10 * Math.Log10(band / Math.Max(tot, 1e-300) + 1e-30);
        }

        /// <summary>Trọng tâm phổ (Hz).</summary>
        public static double Centroid(double[] p, double binHz)
        {
            double num = 0, den = 0;
            for (int k = 1; k < p.Length; k++)
            {
                num += k * binHz * p[k];
                den += p[k];
            }

            return den > 0 ? num / den : 0;
        }

        /// <summary>
        /// Độ sâu điều biến biên độ ở nhịp cánh: đường bao = RMS từng đoạn 2 ms; độ sâu = 2·|E(f)| / trung bình, f là đỉnh trong
        /// [fLo, fHi]. Điều hoà sin thuần ở m = 100 % cho 1,0; xung hẹp có thể vượt 1.
        /// </summary>
        public static double ModulationDepth(float[] x, int sr, double fLo, double fHi, out double peakHz)
        {
            int blk = Math.Max(1, sr / 500);
            int n = x.Length / blk;
            peakHz = 0;
            if (n < 8) return 0;
            double rate = (double)sr / blk;
            var e = new double[n];
            double mean = 0;
            for (int i = 0; i < n; i++)
            {
                double s = 0;
                for (int k = 0; k < blk; k++) s += (double)x[i * blk + k] * x[i * blk + k];
                e[i] = Math.Sqrt(s / blk);
                mean += e[i];
            }

            mean /= n;
            if (mean < 1e-12) return 0;
            var w = new double[n];
            double wsum = 0;
            for (int i = 0; i < n; i++)
            {
                w[i] = (e[i] - mean) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)));
                wsum += 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
            }

            double best = 0;
            for (double f = fLo; f <= fHi; f += 0.05)
            {
                double cr = 0, ci = 0, ang = 2 * Math.PI * f / rate;
                for (int i = 0; i < n; i++)
                {
                    cr += w[i] * Math.Cos(ang * i);
                    ci -= w[i] * Math.Sin(ang * i);
                }

                double mag = 2 * Math.Sqrt(cr * cr + ci * ci) / wsum;
                if (mag > best)
                {
                    best = mag;
                    peakHz = f;
                }
            }

            return best / mean;
        }

        /// <summary>Độ lớn K-weighted theo ITU-R BS.1770 (hai biquad, hệ số 48 kHz), trung bình toàn đoạn, không cổng.</summary>
        public static double LoudnessK(float[] x)
        {
            double s1 = 0, s2 = 0, h1 = 0, h2 = 0, sum = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double v = x[i];
                double y = 1.53512485958697 * v + s1;
                s1 = -2.69169618940638 * v + 1.69065929318241 * y + s2;
                s2 = 1.19839281085285 * v - 0.73248077421585 * y;
                double z = y + h1;
                h1 = -2 * y + 1.99004745483398 * z + h2;
                h2 = y - 0.99007225036621 * z;
                sum += z * z;
            }

            return -0.691 + 10 * Math.Log10(sum / Math.Max(1, x.Length) + 1e-20);
        }

        /// <summary>Lớn nhất của |x[i] − x[i−1]| (bước nhảy giữa hai mẫu liền nhau) — phát hiện click.</summary>
        public static double MaxStep(float[] x, int from, int to)
        {
            double m = 0;
            for (int i = Math.Max(1, from); i < Math.Min(x.Length, to); i++)
            {
                double d = Math.Abs(x[i] - x[i - 1]);
                if (d > m) m = d;
            }

            return m;
        }

        /// <summary>FFT radix-2 tại chỗ (n là luỹ thừa của 2).</summary>
        public static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double t = re[i]; re[i] = re[j]; re[j] = t;
                    t = im[i]; im[i] = im[j]; im[j] = t;
                }
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - tr;
                        im[b] = im[a] - ti;
                        re[a] += tr;
                        im[a] += ti;
                        double ncr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = ncr;
                    }
                }
            }
        }
    }
}
