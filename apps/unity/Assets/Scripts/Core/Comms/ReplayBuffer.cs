// Băng ghi hình cho killcam (TS: apps/client/src/game/battle/replay.ts): 20 khung/giây, giữ 320 khung (16 s), mỗi khung ghi
// vị trí, hướng, góc ngắm, lean, cờ tư thế, bộ đếm phát bắn; ring 256 phát bắn để vẽ vệt đạn. Số lưu float32 như Float32Array
// của TS để đọc lại đúng từng bit. Phát lại: nội suy giữa hai khung kẹp thời điểm.
using System;
using System.Collections.Generic;
using TenTides.Core.Protocol;

namespace TenTides.Core.Comms
{
    /// <summary>Số liệu một người ở một khung (chỉ các trường băng cần).</summary>
    public sealed class ReplayPlayer
    {
        public string Id = "";
        public double X, Y, Z, RotY, AimPitch, Lean, Shots;
        public bool Crouching, Prone, Aiming, Moving, Alive;
        public string Vehicle = "";
        public string Color = "";
        public string KitActive = "";
        public string Primary1 = "", Primary2 = "", Pistol = "", Outfit = "";
    }

    /// <summary>Tư thế phát lại của một người (replayPose).</summary>
    public sealed class ReplayPose
    {
        public double X, Y, Z, RotY, AimPitch, Lean, Shots;
        public bool Crouching, Prone, Aiming, Moving, Alive;
    }

    /// <summary>Một phát bắn đã ghi (Messages.shot): vệt đạn từ (O) tới (E).</summary>
    public sealed class ShotRec
    {
        public double T = -1;
        public string Id = "";
        public string W = "";
        public double Ox, Oy, Oz, Ex, Ey, Ez;
        public bool Quiet;
    }

    public sealed class KillcamBuffer
    {
        /// <summary>Số khung giữ (320) và số ô mỗi khung (8): x, y, z, rotY, aimPitch, lean, cờ, bộ đếm phát bắn.</summary>
        public const int N = 320;
        private const int F = 8;
        /// <summary>Ghi 20 lần mỗi giây (replay.ts dòng 11).</summary>
        public const double Rate = 1.0 / 20;
        /// <summary>Thời lượng băng (giây) = N × Rate = 16 s (replay.ts dòng 10).</summary>
        public const double Span = N * Rate;
        private const int CROUCH = 1, PRONE = 2, AIM = 4, MOVE = 8, ALIVE = 16;
        private const int SHOTS = 256;

        private sealed class Track
        {
            public float[] Data = new float[N * F];
            public int[] Frame = new int[N];
            public string Weapon = "";
            public string Outfit = "";
            public string Color = "";
            public int Last;
        }

        private readonly double[] _times = new double[N];
        private int _frameNo;
        private double _lastRec = -1;
        private readonly Dictionary<string, Track> _tracks = new Dictionary<string, Track>();
        private readonly ShotRec[] _shots = new ShotRec[SHOTS];
        /// <summary>Danh sách tạm để dọn băng cũ mỗi 100 khung, dùng lại (trước đây `new List` mỗi lần).</summary>
        private readonly List<string> _staleScratch = new List<string>();
        private int _shotHead;

        /// <summary>Đang phát lại; hai khung kẹp (Fa, Fb) và tỉ lệ nội suy K.</summary>
        public bool Active;
        public int Fa, Fb;
        public double K;

        public KillcamBuffer()
        {
            for (int i = 0; i < SHOTS; i++) _shots[i] = new ShotRec();
        }

        /// <summary>Ghi một khung nếu đã qua Rate giây kể từ khung trước (record, replay.ts dòng 61–96). `now` tính bằng giây.</summary>
        public void Record(double now, IList<ReplayPlayer> players)
        {
            if (now - _lastRec < Rate) return;
            _lastRec = now;
            int f = ++_frameNo;
            int slot = f % N;
            _times[slot] = now;
            int o = slot * F;
            // `for` thay `foreach`: foreach trên IList đóng hộp enumerator (1 lần cấp phát mỗi lần ghi, 20 Hz). Wave M perf-gc2.
            for (int pi = 0; pi < players.Count; pi++)
            {
                var p = players[pi];
                if (!_tracks.TryGetValue(p.Id, out var tr))
                {
                    tr = new Track();
                    _tracks[p.Id] = tr;
                }
                var d = tr.Data;
                d[o] = (float)p.X;
                d[o + 1] = (float)p.Y;
                d[o + 2] = (float)p.Z;
                d[o + 3] = (float)p.RotY;
                d[o + 4] = (float)p.AimPitch;
                d[o + 5] = (float)p.Lean;
                int flags = (p.Crouching ? CROUCH : 0) | (p.Prone ? PRONE : 0) | (p.Aiming ? AIM : 0) | (p.Moving ? MOVE : 0) | (p.Alive && p.Vehicle == "" ? ALIVE : 0);
                d[o + 6] = flags;
                d[o + 7] = (float)p.Shots;
                tr.Frame[slot] = f;
                tr.Last = f;
                if (p.Alive)
                {
                    string w = p.KitActive == "primary1" ? p.Primary1 : p.KitActive == "primary2" ? p.Primary2 : p.KitActive == "pistol" ? p.Pistol : "";
                    if (w != "") tr.Weapon = w;
                    tr.Outfit = p.Outfit;
                    tr.Color = p.Color;
                }
            }
            // Dọn băng của người đã rời phòng (lâu rồi không ghi).
            if (f % 100 == 0)
            {
                var stale = _staleScratch;
                stale.Clear();
                foreach (var kv in _tracks) if (f - kv.Value.Last > N) stale.Add(kv.Key);
                for (int si = 0; si < stale.Count; si++) _tracks.Remove(stale[si]);
                stale.Clear();
            }
        }

        /// <summary>Có băng của người này không, đủ để phát lại (hasTrack, replay.ts dòng 99–102).</summary>
        public bool HasTrack(string id) => _tracks.TryGetValue(id, out var tr) && _frameNo - tr.Last < 10;

        /// <summary>
        /// Súng, áo, màu ghi lần cuối còn sống (trackLook, replay.ts dòng 105–108). Ghi chú: có băng nhưng chưa từng sống thì
        /// màu là "" (TS dùng ?? nên chỉ đổi khi không có băng).
        /// </summary>
        public (string Weapon, string Outfit, string Color) TrackLook(string id)
        {
            if (!_tracks.TryGetValue(id, out var tr)) return ("", "", "#ffffff");
            return (tr.Weapon, tr.Outfit, tr.Color);
        }

        private int OldestFrame() => Math.Max(1, _frameNo - N + 1);

        /// <summary>Thời điểm cũ nhất còn trong băng, giây (oldestTime, replay.ts dòng 116–118).</summary>
        public double OldestTime() => _times[OldestFrame() % N];

        /// <summary>Chọn hai khung kẹp `t` (seek, replay.ts dòng 121–131).</summary>
        public void Seek(double t)
        {
            int stop = OldestFrame();
            int fa = _frameNo;
            while (fa > stop && _times[fa % N] > t) fa--;
            int fb = Math.Min(_frameNo, fa + 1);
            double ta = _times[fa % N];
            double tb = _times[fb % N];
            Fa = fa;
            Fb = fb;
            K = tb > ta ? Math.Min(1, Math.Max(0, (t - ta) / (tb - ta))) : 1;
        }

        /// <summary>
        /// Tư thế người `id` lúc đang phát (replayPose, replay.ts dòng 138–165). Null nếu không phát lại hay không có băng,
        /// hoặc cả hai khung kẹp đều không còn của người đó.
        /// </summary>
        public ReplayPose ReplayPose(string id)
        {
            if (!Active) return null;
            if (!_tracks.TryGetValue(id, out var tr)) return null;
            int sa = Fa % N;
            int sb = Fb % N;
            bool okA = tr.Frame[sa] == Fa;
            bool okB = tr.Frame[sb] == Fb;
            if (!okA && !okB) return null;
            int a = (okA ? sa : sb) * F;
            int b = (okB ? sb : sa) * F;
            double k = K;
            var d = tr.Data;
            double da0 = d[a], db0 = d[b];
            var pose = new ReplayPose
            {
                X = da0 + (db0 - da0) * k,
                Y = d[a + 1] + (d[b + 1] - d[a + 1]) * k,
                Z = d[a + 2] + (d[b + 2] - d[a + 2]) * k,
                RotY = LerpAngle(d[a + 3], d[b + 3], k),
                AimPitch = d[a + 4] + (d[b + 4] - d[a + 4]) * k,
                Lean = d[a + 5] + (d[b + 5] - d[a + 5]) * k,
            };
            int flags = (int)(k < 0.5 ? d[a + 6] : d[b + 6]);
            pose.Crouching = (flags & CROUCH) != 0;
            pose.Prone = (flags & PRONE) != 0;
            pose.Aiming = (flags & AIM) != 0;
            pose.Moving = (flags & MOVE) != 0;
            pose.Alive = (flags & ALIVE) != 0;
            pose.Shots = k < 0.5 ? d[a + 7] : d[b + 7];
            return pose;
        }

        private static double LerpAngle(float af, float bf, double k)
        {
            double a = af, b = bf;
            return a + Math.Atan2(Math.Sin(b - a), Math.Cos(b - a)) * k;
        }

        /// <summary>Ghi một phát bắn lúc `now` (recordShot, replay.ts dòng 186–200). `e` rỗng thì điểm đến là gốc `o`.</summary>
        public void RecordShot(string id, string w, double[] o, double[][] e, bool quiet, double now)
        {
            var s = _shots[_shotHead];
            _shotHead = (_shotHead + 1) % SHOTS;
            double[] to = e != null && e.Length > 0 ? e[0] : o;
            s.T = now;
            s.Id = id;
            s.W = w;
            s.Ox = o[0];
            s.Oy = o[1];
            s.Oz = o[2];
            s.Ex = to[0];
            s.Ey = to[1];
            s.Ez = to[2];
            s.Quiet = quiet;
        }

        /// <summary>Các phát bắn có thời điểm trong (from, to], theo thứ tự chỉ số ring (shotsBetween, replay.ts dòng 203–208).</summary>
        public List<ShotRec> ShotsBetween(double from, double to)
        {
            var list = new List<ShotRec>();
            for (int i = 0; i < SHOTS; i++)
            {
                var s = _shots[i];
                if (s.T > from && s.T <= to) list.Add(s);
            }
            return list;
        }

        /// <summary>Xoá băng khi vào phòng khác (clearReplay, replay.ts dòng 211–217).</summary>
        public void Clear()
        {
            _tracks.Clear();
            _frameNo = 0;
            _lastRec = -1;
            foreach (var s in _shots) s.T = -1;
            Active = false;
        }
    }
}
