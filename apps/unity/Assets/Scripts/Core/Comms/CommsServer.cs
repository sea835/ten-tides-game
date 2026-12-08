// Lớp server của liên lạc (apps/server/src/battle/comms.ts dòng 83–153): nhịp gửi, chặn spam, bộ đàm, lệnh "Rõ" của máy.
// Gửi gói qua ICommsSink (server thật gọi clientOf(id).send). Trước khi đi vào luật, dấu và bộ đàm qua kiểm schema như zod
// ở onMessage (BattleRoom.ts dòng 542–557): sai là bỏ, không đụng tới nhịp gửi.
using System.Collections.Generic;
using TenTides.Core.Protocol;

namespace TenTides.Core.Comms
{
    /// <summary>Nơi nhận gói (mỗi người nghe một lần gọi).</summary>
    public interface ICommsSink
    {
        void Deliver(string to, string type, object msg);
    }

    public sealed class CommsServer
    {
        private readonly CommsState _s;
        private readonly ICommsSink _sink;
        private readonly Dictionary<string, double> _lastPing = new Dictionary<string, double>();
        private readonly Dictionary<string, List<double>> _recent = new Dictionary<string, List<double>>();
        private readonly Dictionary<string, double> _lastRadio = new Dictionary<string, double>();

        public CommsServer(CommsState state, ICommsSink sink)
        {
            _s = state;
            _sink = sink;
        }

        public void Clear()
        {
            _lastPing.Clear();
            _recent.Clear();
            _lastRadio.Clear();
        }

        /// <summary>
        /// Người `id` đánh dấu (comms.ts dòng 102–114). Thứ tự kiểm: đang đánh; nhịp tối thiểu; chặn spam (5 dấu / 5 s);
        /// kiểm dấu. Trả về dấu đã chuyển đi, hay null nếu bỏ.
        /// </summary>
        public PingBroadcast Ping(string id, PingMessage m, double now)
        {
            if (MessageValidator.Validate(m) != null) return null;
            if (!_s.Fighting) return null;
            if (now - Last(_lastPing, id) < CommsRules.PingMinIntervalMs) return null;
            var recent = new List<double>();
            if (_recent.TryGetValue(id, out var old))
                foreach (var t in old) if (now - t < CommsRules.PingBurstMs) recent.Add(t);
            if (recent.Count >= CommsRules.PingBurstCount) return null;
            var outMsg = PingRules.Validate(_s, id, m, CommsRules.MapHalf);
            if (outMsg == null) return null;
            _lastPing[id] = now;
            recent.Add(now);
            _recent[id] = recent;
            foreach (var to in PingRules.Audience(_s, id)) _sink.Deliver(to, ServerMessageNames.Ping, outMsg);
            return outMsg;
        }

        /// <summary>
        /// Người (hay máy) `id` nói một câu bộ đàm (comms.ts dòng 117–137). `force`: máy trả lời lệnh, bỏ qua nhịp gửi.
        /// Câu tấn công / phòng thủ ở chiến trường gắn cứ điểm gần nhất trong FlagNear.
        /// </summary>
        public RadioBroadcast Radio(string id, string line, double now, bool force = false)
        {
            if (System.Array.IndexOf(CommsRules.RadioLines, line) < 0) return null;
            var p = _s.Player(id);
            if (p == null || !p.Alive || !_s.Fighting) return null;
            if (!force && now - Last(_lastRadio, id) < CommsRules.RadioMinIntervalMs) return null;
            _lastRadio[id] = now;
            string flag = "";
            if ((line == "attack" || line == "defend") && _s.BattleMode == "war")
            {
                double best = CommsRules.FlagNear;
                foreach (var f in _s.Flags)
                {
                    double d = JsMath.Hypot(f.X - p.X, f.Z - p.Z);
                    if (d < best)
                    {
                        best = d;
                        flag = f.Id;
                    }
                }
            }
            var outMsg = new RadioBroadcast { from = id, name = ReplaceFirst(p.Name, "🤖 ", ""), line = line, flag = flag };
            foreach (var to in PingRules.Audience(_s, id)) _sink.Deliver(to, ServerMessageNames.Radio, outMsg);
            return outMsg;
        }

        /// <summary>
        /// Đội trưởng vừa ra lệnh: một máy còn sống trong đội đáp "Rõ", không quá một lần / 1,5 s mỗi đội (comms.ts dòng
        /// 139–152). Ưu tiên `prefer` nếu máy đó còn sống trong đội.
        /// </summary>
        public RadioBroadcast Acknowledge(string team, double now, string prefer = "")
        {
            string key = "team:" + team;
            if (now - Last(_lastRadio, key) < CommsRules.AckIntervalMs) return null;
            string bot = "";
            foreach (var q in _s.Players)
            {
                if (!q.Bot || !q.Alive || q.Team != team) continue;
                if (bot == "" || q.Id == prefer) bot = q.Id;
                if (q.Id == prefer) break;
            }
            if (bot == "") return null;
            _lastRadio[key] = now;
            return Radio(bot, "ack", now, true);
        }

        private static double Last(Dictionary<string, double> m, string key) =>
            m.TryGetValue(key, out var v) ? v : double.NegativeInfinity;

        /// <summary>String.prototype.replace với chuỗi: chỉ thay lần xuất hiện đầu tiên (như TS).</summary>
        private static string ReplaceFirst(string s, string from, string to)
        {
            int i = s.IndexOf(from, System.StringComparison.Ordinal);
            return i < 0 ? s : s.Substring(0, i) + to + s.Substring(i + from.Length);
        }
    }
}
