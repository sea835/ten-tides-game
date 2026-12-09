using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TenTides.Core;
using TenTides.Core.Fire;
using TenTides.Core.Movement;
using TenTides.Net;
using TenTides.Net.Sim;

namespace TenTides.Tests.EditMode.NetSim
{
    /// <summary>Cấu hình một lần chạy mô hình: mạng giả lập + chuyển động mục tiêu/người chơi + nhịp gói.</summary>
    public sealed class NetSimRunConfig
    {
        public NetSimProfile Profile = NetSimProfile.Off;
        /// <summary>Cách tính mất gói của luồng bản vá trạng thái (Reliable = WebSocket thật; Datagram chỉ để thử độ bền của Track).</summary>
        public NetSimLossMode PatchMode = NetSimLossMode.Reliable;
        public uint Seed = 1;
        public double Seconds = 60.0;
        /// <summary>Bỏ số liệu của những giây đầu (đồng hồ gói chưa ổn).</summary>
        public double WarmupSeconds = 3.0;
        /// <summary>Tốc độ mục tiêu (m/s) chạy vòng tròn: 5,6 = đi bộ của LocalPlayerController.</summary>
        public double TargetSpeed = 5.6;
        public double TargetRadius = 12.0;
        /// <summary>Tốc độ người chơi (m/s): 8,6 = chạy nước rút.</summary>
        public double SelfSpeed = 8.6;
        public double SelfRadius = 100.0;
        public double FrameHz = 60.0;
        /// <summary>Nhịp tick/bản vá của server (BattleRoom TICK_MS = 50).</summary>
        public double PatchHz = 20.0;
        public double MoveHz = 15.0;
        public double ShotHz = 4.0;
        /// <summary>Tốc độ bắn của súng (M416 = 700): server bỏ phát tới sớm hơn 0,8 × 60000/rpm sau phát trước.</summary>
        public double Rpm = 700.0;
        /// <summary>LAG_INTERP của server (lagComp.ts): test truyền giá trị đọc từ vector netLag.json. Client vẽ lùi NetInterp.INTERP_DELAY.</summary>
        public double ServerLagInterp = 0.1;
        /// <summary>true: PatchClock bản web (kéo 10% mọi hướng); false: bản Unity mới (NetClient: <c>new PatchClock(true)</c>).</summary>
        public bool LegacyClock;
        /// <summary>true: server cũ (rtt trung bình trượt 0,7/0,3, dung sai cố định 0,5 m, nhịp bắn cứng); false: server mới (lagComp.ts: rtt trung vị, dung sai theo vận tốc, nhịp bắn có xô).</summary>
        public bool LegacyServer;
    }

    /// <summary>Kết quả một lần chạy. Mọi khoảng cách tính bằng mét trên mặt ngang.</summary>
    public sealed class NetSimRunResult
    {
        public string Name;
        public int Frames;
        /// <summary>Sai số vị trí vẽ (nội suy) so với vị trí thật của server tại đúng thời điểm lẽ ra phải vẽ (render − trễ một chiều).</summary>
        public double InterpMean, InterpP95, InterpMax;
        /// <summary>Tỉ lệ khung hình phải ngoại suy (băng cạn: gói tới muộn quá).</summary>
        public double StarvedFraction;
        public int Shots, ShotsAccepted;
        /// <summary>Phát bắn bị server bỏ lặng lẽ trước khi dò trúng: gốc tia cách chỗ server biết quá 4 m (BattleRoom.fire dòng 1245), hay tới dồn cục sau một quãng nghẽn (nhịp bắn 0,8 × 60000/rpm, dòng 1226).</summary>
        public int OriginRejected, RateRejected;
        /// <summary>Lệch ngang (m) giữa chỗ người bắn thấy đối thủ và chỗ server tua lại: server nhận khi ≤ 0,5 m (LAG_SLACK).</summary>
        public double MissMean, MissP95, MissMax;
        /// <summary>Trung bình rtt đã làm mượt của server (ms) lúc bắn.</summary>
        public double RttEstimateMeanMs;
        /// <summary>Tua lại lớn nhất server đã dùng (ms); không bao giờ vượt LagMaxRewind × 1000.</summary>
        public double RewindMaxMs;
        public int Moves, Rejected;
        public double MeasuredSeconds;
        /// <summary>Quãng đã đi / quãng tối đa server cho phép, lớn nhất trong các gói move (≥ 1 = bị `correct`).</summary>
        public double MoveMarginMax;
        /// <summary>Lệch giữa chỗ người chơi đang đứng và chỗ server biết (move đã nhận gần nhất): giá của trễ + nghẽn mạng lên đường đi của chính mình.</summary>
        public double OwnDevMean, OwnDevP95, OwnDevMax;
        public double AcceptRatio => Shots > 0 ? (double)ShotsAccepted / Shots : 0.0;
        public double CorrectsPerMinute => MeasuredSeconds > 0 ? Rejected * 60.0 / MeasuredSeconds : 0.0;
    }

    /// <summary>
    /// Mô hình hai đầu (client, server) chạy trên NetLinkSim, dùng ĐÚNG mã sản xuất: PatchClock/Track (nội suy), NetInterp.RenderTime,
    /// HitBody.CheckBodyPoint + LAG_SLACK (server dò trúng), PlausibleMove (server nhận `move`). Phần server nhân bản từ
    /// lagComp.ts (rewind = rtt làm mượt + LAG_INTERP, poseAt nội suy tuyến tính vòng đệm 1 s) và BattleRoom.ts (move, rtt).
    /// Thuần C#, không UnityEngine: chạy cả trong dotnet console khi cần hiệu chỉnh nhanh.
    /// </summary>
    public static class NetSimScenario
    {
        // TS: apps/server/src/battle/lagComp.ts (LAG_MAX_REWIND, LAG_WINDOW, DEFAULT_RTT, LAG_SLACK, LAG_SLACK_RUN_TIME, LAG_SLACK_RUN_MAX,
        // LAG_RTT_SAMPLES, LAG_RTT_CAP, LAG_FIRE_BURST).
        public const double LagMaxRewind = 0.6;
        public const double LagWindow = 1.0;
        public const double DefaultRtt = 0.1;
        public const double LagSlack = 0.5;
        public const double LagSlackRunTime = 0.1;
        public const double LagSlackRunMax = 0.8;
        public const int LagRttSamples = 9;
        public const double LagRttCap = 0.5;
        public const double LagFireBurst = 0.15;
        /// <summary>Đo vận tốc ngang của người bị bắn trên quãng này (lagComp.ts SPEED_WINDOW).</summary>
        public const double SpeedWindow = 0.1;

        private enum UpKind { Move, Rtt, Shot }

        private struct UpEvent
        {
            public double Due;
            public UpKind Kind;
            public double SentAt;
            public V3 Pos;
            public V3 Origin;
            public double RttSentAtServer;
        }

        private struct DownEvent
        {
            public bool IsPatch;
            public double ServerTime;
            public V3 Pos;
            public double Yaw;
        }

        private static V3 Circle(double t, double speed, double radius, out double yaw)
        {
            double w = speed / radius;
            double a = w * t;
            yaw = a + Math.PI / 2.0;
            return new V3(radius * Math.Cos(a), 0.0, radius * Math.Sin(a));
        }

        public static NetSimRunResult Run(NetSimRunConfig cfg)
        {
            var down = new NetSimQueue<DownEvent>(new NetLinkSim(cfg.Profile, cfg.Seed, cfg.PatchMode));
            var up = new NetSimQueue<UpEvent>(new NetLinkSim(cfg.Profile, cfg.Seed ^ 0x9E3779B9u, NetSimLossMode.Reliable));
            var clock = new PatchClock(!cfg.LegacyClock);
            var track = new Track();

            double frameDt = 1.0 / cfg.FrameHz;
            double tickDt = 1.0 / cfg.PatchHz;
            double moveDt = 1.0 / cfg.MoveHz;
            double shotDt = 1.0 / cfg.ShotHz;
            double nominalOneWay = cfg.Profile.OneWaySeconds;

            double nextMove = 0.0;
            double nextShot = cfg.WarmupSeconds;
            int tickIndex = 0;
            double nextRtt = 1.0;

            var interpErrors = new List<double>();
            var frameTimes = new List<double>();
            int starved = 0;
            int totalFrames = (int)Math.Round(cfg.Seconds * cfg.FrameHz);

            for (int fi = 0; fi < totalFrames; fi++)
            {
                double f = fi * frameDt;

                // 1) Server: mỗi tick gửi (rtt mỗi giây) rồi bản vá, theo thứ tự thời gian tăng dần.
                while (tickIndex * tickDt <= f + 1e-12)
                {
                    double ts = tickIndex * tickDt;
                    if (ts >= nextRtt - 1e-12)
                    {
                        down.Enqueue(ts, new DownEvent { IsPatch = false, ServerTime = ts });
                        nextRtt += 1.0;
                    }

                    V3 tp = Circle(ts, cfg.TargetSpeed, cfg.TargetRadius, out double yaw);
                    down.Enqueue(ts, new DownEvent { IsPatch = true, ServerTime = ts, Pos = tp, Yaw = yaw });
                    tickIndex++;
                }

                // 2) Client: nhận mọi gói tới hạn ở khung này; rtt thì dội lại ngay trong khung.
                down.Drain(f, e =>
                {
                    if (e.IsPatch)
                    {
                        double t = clock.Tick(f);
                        track.Push(t, e.Pos.X, e.Pos.Y, e.Pos.Z, e.Yaw);
                    }
                    else
                    {
                        up.Enqueue(f, new UpEvent { Kind = UpKind.Rtt, SentAt = f, RttSentAtServer = e.ServerTime });
                    }
                });

                // 3) Client: gửi move 15 Hz.
                while (nextMove <= f + 1e-12)
                {
                    V3 sp = Circle(f, cfg.SelfSpeed, cfg.SelfRadius, out _);
                    up.Enqueue(f, new UpEvent { Kind = UpKind.Move, SentAt = f, Pos = sp });
                    nextMove += moveDt;
                }

                // 4) Client: vẽ người kia và bắn vào chỗ thấy (bỏ giai đoạn khởi động).
                if (f < cfg.WarmupSeconds)
                {
                    continue;
                }

                double rt = NetInterp.RenderTime(f);
                if (!track.Sample(rt, out NetPose pose))
                {
                    continue;
                }

                frameTimes.Add(f);
                V3 truth = Circle(rt - nominalOneWay, cfg.TargetSpeed, cfg.TargetRadius, out _);
                interpErrors.Add(Math.Sqrt((pose.x - truth.X) * (pose.x - truth.X) + (pose.z - truth.Z) * (pose.z - truth.Z)));
                if (rt > clock.Time)
                {
                    starved++;
                }

                if (f >= nextShot - 1e-12)
                {
                    V3 origin = Circle(f, cfg.SelfSpeed, cfg.SelfRadius, out _);
                    up.Enqueue(f, new UpEvent { Kind = UpKind.Shot, SentAt = f, Pos = new V3(pose.x, 0.0, pose.z), Origin = origin });
                    while (nextShot <= f + 1e-12)
                    {
                        nextShot += shotDt;
                    }
                }
            }

            var ups = new List<UpEvent>();
            up.Drain(double.PositiveInfinity, (e, due) =>
            {
                e.Due = due;
                ups.Add(e);
            });

            return ServerSide(cfg, ups, interpErrors, frameTimes, starved);
        }

        /// <summary>Phía server xử lý gói đi theo thứ tự tới: rtt (làm mượt), move (PlausibleMove), bắn (tua lại + CheckBodyPoint).</summary>
        private static NetSimRunResult ServerSide(NetSimRunConfig cfg, List<UpEvent> ups, List<double> interpErrors, List<double> frameTimes, int starved)
        {
            var r = new NetSimRunResult
            {
                Name = cfg.Profile.Name,
                Frames = interpErrors.Count,
                MeasuredSeconds = cfg.Seconds - cfg.WarmupSeconds,
            };

            if (interpErrors.Count > 0)
            {
                r.InterpMean = Mean(interpErrors);
                r.InterpP95 = Percentile(interpErrors, 0.95);
                r.InterpMax = Max(interpErrors);
                r.StarvedFraction = (double)starved / interpErrors.Count;
            }

            double? rtt = null;
            var rttRing = new List<double>();
            double lastShotTheory = 0.0;
            double tickDt = 1.0 / cfg.PatchHz;
            V3 serverPos = Circle(0.0, cfg.SelfSpeed, cfg.SelfRadius, out _);
            double? lastMoveAt = null;
            double? lastShotAt = null;
            double minShotGap = 60.0 / cfg.Rpm * 0.8;
            var misses = new List<double>();
            var accepted = new List<UpEvent>();
            double rttSum = 0.0;

            foreach (UpEvent e in ups)
            {
                switch (e.Kind)
                {
                    case UpKind.Rtt:
                    {
                        // TS: lagComp.ts noteRtt.
                        double ms = (e.Due - e.RttSentAtServer) * 1000.0;
                        if (cfg.LegacyServer)
                        {
                            // Server cũ: trung bình trượt 0,7 cũ + 0,3 mới, mẫu chặn ở 1 s.
                            double s = Math.Min(1.0, ms / 1000.0);
                            rtt = rtt.HasValue ? rtt.Value * 0.7 + s * 0.3 : s;
                        }
                        else
                        {
                            rttRing.Add(Math.Min(LagRttCap, ms / 1000.0));
                            if (rttRing.Count > LagRttSamples)
                            {
                                rttRing.RemoveAt(0);
                            }

                            rtt = LowerMedian(rttRing);
                        }

                        break;
                    }
                    case UpKind.Move:
                    {
                        double elapsedMs = lastMoveAt.HasValue ? (e.Due - lastMoveAt.Value) * 1000.0 : 0.0;
                        bool counted = e.SentAt >= cfg.WarmupSeconds;
                        double dist = Math.Sqrt((e.Pos.X - serverPos.X) * (e.Pos.X - serverPos.X) + (e.Pos.Z - serverPos.Z) * (e.Pos.Z - serverPos.Z));
                        double allowed = MoveProtocol.MAX_RUN_SPEED * MoveProtocol.MAX_SPEED_BOOST * PlausibleMove.SPEED_TOLERANCE
                            * Math.Max(elapsedMs, PlausibleMove.MIN_WINDOW_MS) / 1000.0;
                        bool ok = PlausibleMove.IsPlausible(serverPos, e.Pos, elapsedMs, (x, z) => 0.0, PlausibleMove.MAP_HALF_SIZE, 1.0, 0.0);
                        if (counted)
                        {
                            r.Moves++;
                            r.MoveMarginMax = Math.Max(r.MoveMarginMax, dist / allowed);
                            if (!ok)
                            {
                                r.Rejected++;
                            }
                        }

                        if (ok)
                        {
                            serverPos = e.Pos;
                            lastMoveAt = e.Due;
                            accepted.Add(e);
                        }

                        break;
                    }
                    case UpKind.Shot:
                    {
                        r.Shots++;
                        // TS: BattleRoom.ts fire(): nhịp bắn (xô token LAG_FIRE_BURST) và gốc tia trong 4 m quanh chỗ server biết.
                        double burst = cfg.LegacyServer ? 0.0 : LagFireBurst;
                        if (cfg.LegacyServer ? lastShotAt.HasValue && e.Due - lastShotAt.Value < minShotGap : e.Due - lastShotTheory < minShotGap - burst)
                        {
                            r.RateRejected++;
                            break;
                        }

                        if (Math.Sqrt((e.Origin.X - serverPos.X) * (e.Origin.X - serverPos.X) + (e.Origin.Z - serverPos.Z) * (e.Origin.Z - serverPos.Z)) > 4.0)
                        {
                            r.OriginRejected++;
                            break;
                        }

                        lastShotAt = e.Due;
                        lastShotTheory = Math.Max(lastShotTheory + minShotGap, e.Due);
                        // TS: BattleRoom.ts fire(): tua lại min(0,6, rtt + LAG_INTERP), dò ở tư thế cũ; dung sai LAG_SLACK + quãng đi được trong
                        // LAG_SLACK_RUN_TIME (tối đa LAG_SLACK_RUN_MAX) theo vận tốc ngang của mục tiêu (lagComp.ts slackAt).
                        double rewind = Math.Min(LagMaxRewind, (rtt ?? DefaultRtt) + cfg.ServerLagInterp);
                        r.RewindMaxMs = Math.Max(r.RewindMaxMs, rewind * 1000.0);
                        double tr = e.Due - rewind;
                        double lastTick = Math.Floor(e.Due / tickDt + 1e-9) * tickDt;
                        V3 now = RingPose(cfg, Math.Min(tr, lastTick), tickDt, out double yawA);
                        V3 before = RingPose(cfg, Math.Min(tr - SpeedWindow, lastTick), tickDt, out _);
                        var body = new BodyPose
                        {
                            X = now.X,
                            Y = 0.0,
                            Z = now.Z,
                            RotY = yawA,
                        };
                        double speed = Math.Sqrt((now.X - before.X) * (now.X - before.X) + (now.Z - before.Z) * (now.Z - before.Z)) / SpeedWindow;
                        double slack = cfg.LegacyServer ? LagSlack : LagSlack + Math.Min(LagSlackRunMax, speed * LagSlackRunTime);
                        double miss = Math.Sqrt((e.Pos.X - body.X) * (e.Pos.X - body.X) + (e.Pos.Z - body.Z) * (e.Pos.Z - body.Z));
                        PointCheck? check = HitBody.CheckBodyPoint(new V3(e.Pos.X, 1.0, e.Pos.Z), body, false, slack);
                        misses.Add(miss);
                        rttSum += (rtt ?? DefaultRtt) * 1000.0;
                        if (check.HasValue)
                        {
                            r.ShotsAccepted++;
                        }

                        break;
                    }
                }
            }

            // Lệch vị trí của chính mình theo từng khung hình đã đo.
            var own = new List<double>();
            int ai = -1;
            foreach (double f in frameTimes)
            {
                while (ai + 1 < accepted.Count && accepted[ai + 1].Due <= f)
                {
                    ai++;
                }

                if (ai < 0)
                {
                    continue;
                }

                V3 client = Circle(f, cfg.SelfSpeed, cfg.SelfRadius, out _);
                V3 known = accepted[ai].Pos;
                own.Add(Math.Sqrt((client.X - known.X) * (client.X - known.X) + (client.Z - known.Z) * (client.Z - known.Z)));
            }

            if (own.Count > 0)
            {
                r.OwnDevMean = Mean(own);
                r.OwnDevP95 = Percentile(own, 0.95);
                r.OwnDevMax = Max(own);
            }

            if (misses.Count > 0)
            {
                r.MissMean = Mean(misses);
                r.MissP95 = Percentile(misses, 0.95);
                r.MissMax = Max(misses);
                r.RttEstimateMeanMs = rttSum / misses.Count;
            }
            else if (r.Shots > 0)
            {
                r.RttEstimateMeanMs = 0.0;
            }

            return r;
        }

        /// <summary>Tư thế mục tiêu trong vòng đệm server (mỗi tick một mẫu), nội suy tuyến tính giữa hai mẫu (lagComp.ts poseAt).</summary>
        private static V3 RingPose(NetSimRunConfig cfg, double t, double tickDt, out double yaw)
        {
            double ia = Math.Floor(t / tickDt + 1e-9);
            double ta = ia * tickDt;
            double tb = ta + tickDt;
            double k = Math.Min(1.0, Math.Max(0.0, (t - ta) / (tb - ta)));
            V3 a = Circle(ta, cfg.TargetSpeed, cfg.TargetRadius, out yaw);
            V3 b = Circle(tb, cfg.TargetSpeed, cfg.TargetRadius, out _);
            return new V3(a.X + (b.X - a.X) * k, 0.0, a.Z + (b.Z - a.Z) * k);
        }

        /// <summary>Trung vị dưới (lagComp.ts rttOf): mẫu ở chỉ số (n−1)/2 sau khi sắp xếp.</summary>
        public static double LowerMedian(List<double> xs)
        {
            var sorted = new List<double>(xs);
            sorted.Sort();
            return sorted[(sorted.Count - 1) >> 1];
        }

        public static double Mean(List<double> xs)
        {
            double s = 0.0;
            foreach (double x in xs) s += x;
            return xs.Count > 0 ? s / xs.Count : 0.0;
        }

        public static double Max(List<double> xs)
        {
            double m = 0.0;
            foreach (double x in xs) m = Math.Max(m, x);
            return m;
        }

        /// <summary>Phân vị p (0..1), gần nhất theo thứ hạng.</summary>
        public static double Percentile(List<double> xs, double p)
        {
            if (xs.Count == 0) return 0.0;
            var sorted = new List<double>(xs);
            sorted.Sort();
            int i = (int)Math.Ceiling(p * sorted.Count) - 1;
            return sorted[Math.Max(0, Math.Min(sorted.Count - 1, i))];
        }

        /// <summary>Bảng văn bản (Markdown) để dán vào docs/NET-REAL.md.</summary>
        public static string FormatTable(IReadOnlyList<NetSimRunResult> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("| mức | nội suy TB / p95 / max (m) | khung ngoại suy | bắn được nhận | bỏ vì nhịp / gốc tia | lệch dò trúng TB / p95 / max (m) | rtt server TB / tua lại max (ms) | move bị từ chối | dư địa move | lệch vị trí mình TB / p95 / max (m) |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            foreach (NetSimRunResult r in rows)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "| {0} | {1:0.000} / {2:0.000} / {3:0.00} | {4:0.0}% | {5}/{6} ({7:0.0}%) | {8} / {9} | {10:0.000} / {11:0.00} / {12:0.00} | {13:0} / {20:0} | {14}/{15} | {16:0.00} | {17:0.00} / {18:0.00} / {19:0.00} |",
                    r.Name, r.InterpMean, r.InterpP95, r.InterpMax, r.StarvedFraction * 100.0,
                    r.ShotsAccepted, r.Shots, r.AcceptRatio * 100.0, r.RateRejected, r.OriginRejected,
                    r.MissMean, r.MissP95, r.MissMax,
                    r.RttEstimateMeanMs, r.Rejected, r.Moves, r.MoveMarginMax, r.OwnDevMean, r.OwnDevP95, r.OwnDevMax, r.RewindMaxMs));
            }

            return sb.ToString();
        }
    }
}
