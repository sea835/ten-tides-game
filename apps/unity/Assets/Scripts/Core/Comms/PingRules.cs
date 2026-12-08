// Dấu (chuột giữa): server kiểm (validatePing, audience), vòng chọn (wheelSlice), chữ dấu, bảng dấu trên màn hình (addPing,
// updatePings). TS: apps/server/src/battle/comms.ts dòng 30–81; apps/client/src/game/battle/comms.ts dòng 54–86, 117–122.
using System;
using System.Collections.Generic;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;

namespace TenTides.Core.Comms
{
    /// <summary>Số liệu thân người lúc cập nhật dấu địch (bodies của client).</summary>
    public sealed class BodyAt
    {
        public bool Alive;
        public double X, Y, Z;
    }

    /// <summary>Một dấu đang hiện (comms.ts dòng 10–26): hết hạn lúc `Until` (ms).</summary>
    public sealed class PingMarker
    {
        public int Key;
        public string From = "";
        public string Name = "";
        public string Kind = "";
        public double X, Y, Z;
        public string Target = "";
        public double Until;
        public bool Mine;
        public string Item = "";
    }

    public static class PingRules
    {
        /// <summary>
        /// Kiểm một dấu (comms.ts dòng 41–71): người gửi còn sống; điểm trong bản đồ (+40 m) và độ cao −60…400; không quá
        /// PingMaxDistance so với người gửi. Dấu địch: người bị đánh dấu sống, là địch, ở gần chỗ đánh dấu (6 m ngang, 6 m
        /// dọc), lấy vị trí trên server; không thì hạ thành dấu chỗ thường. Dấu đồ: món còn gần (3 m), lấy toạ độ món; không
        /// thì hạ thành chỗ thường. Trả null nếu bỏ.
        /// </summary>
        public static PingBroadcast Validate(CommsState s, string id, PingMessage m, double half = CommsRules.MapHalf)
        {
            var p = s.Player(id);
            if (p == null || !p.Alive) return null;
            if (Math.Abs(m.x) > half + 40 || Math.Abs(m.z) > half + 40 || m.y < -60 || m.y > 400) return null;
            if (JsMath.Hypot(m.x - p.X, m.y - p.Y, m.z - p.Z) > CommsRules.PingMaxDistance) return null;
            string kind = m.kind;
            double x = m.x, y = m.y, z = m.z;
            string target = "";
            if (kind == "enemy")
            {
                var t = !string.IsNullOrEmpty(m.target) && m.target != id ? s.Player(m.target) : null;
                if (t != null && t.Alive && Spot.Hostile(p.Team, t.Team)
                    && JsMath.Hypot(t.X - m.x, t.Z - m.z) <= CommsRules.PingTargetSlack && Math.Abs(t.Y - m.y) <= CommsRules.PingTargetSlack)
                {
                    target = m.target;
                    x = t.X;
                    y = t.Y;
                    z = t.Z;
                }
                else kind = "spot";
            }
            string item = "";
            if (kind == "loot")
            {
                var g = !string.IsNullOrEmpty(m.item) ? s.Ground(m.item) : null;
                if (g != null && JsMath.Hypot(g.X - m.x, g.Z - m.z) <= CommsRules.PingLootSlack && Math.Abs(g.Y - m.y) <= CommsRules.PingLootSlack)
                {
                    item = g.ItemId;
                    x = g.X;
                    y = g.Y;
                    z = g.Z;
                }
                else kind = "spot";
            }
            return new PingBroadcast { from = id, name = p.Name, kind = kind, x = x, y = y, z = z, target = target, ttl = CommsRules.PingTtl(kind), item = item };
        }

        /// <summary>Những người nghe được `id` (comms.ts dòng 74–81): cả đội không bot (cả người đã gục); không đội thì chỉ mình.</summary>
        public static List<string> Audience(CommsState s, string id)
        {
            var outIds = new List<string>();
            var p = s.Player(id);
            if (p == null) return outIds;
            if (string.IsNullOrEmpty(p.Team))
            {
                outIds.Add(id);
                return outIds;
            }
            foreach (var q in s.Players) if (q.Team == p.Team && !q.Bot) outIds.Add(q.Id);
            return outIds;
        }

        /// <summary>
        /// Ô vòng (n ô, ô 0 trên cùng, theo chiều kim đồng hồ) theo chuột đã đi (dx, dy); trong vùng chết thì −1
        /// (comms.ts dòng 118–122). Dùng cho vòng dấu (chuột giữa).
        /// </summary>
        public static int WheelSlice(double dx, double dy, int n, double dead)
        {
            if (JsMath.Hypot(dx, dy) <= dead) return -1;
            double a = Math.Atan2(dx, -dy);
            return (int)(((JsMath.Round(a / ((Math.PI * 2) / n)) % n) + n) % n);
        }

        /// <summary>Chữ của một dấu: dấu đồ thì ghép tên món (comms.ts dòng 55–57). `lootLabel` do lớp gọi cung cấp.</summary>
        public static string PingText(string kind, string item, Func<string, string> lootLabel)
        {
            if (kind == "loot" && !string.IsNullOrEmpty(item)) return "Ở đây có " + lootLabel(item) + "!";
            return CommsRules.PingLabel[kind];
        }
    }

    /// <summary>Bảng dấu trên màn hình (comms.ts dòng 59–86): một người một dấu, trinh sát mỗi mục tiêu một dấu.</summary>
    public sealed class PingBoard
    {
        public readonly List<PingMarker> Pings = new List<PingMarker>();
        private int _seq;

        /// <summary>addPing (comms.ts dòng 61–68). `now` là giờ (ms) lúc nhận, để tính hạn `Until` = now + ttl.</summary>
        public void Add(PingBroadcast b, string me, double now)
        {
            bool spotted = b.kind == "spotted";
            string target = b.target ?? "";
            int idx = -1;
            for (int k = 0; k < Pings.Count; k++)
            {
                var p = Pings[k];
                bool hit = spotted
                    ? p.Kind == "spotted" && (target != "" ? p.Target == target : JsMath.Hypot(p.X - b.x, p.Z - b.z) < 4)
                    : p.From == b.from && p.Kind != "spotted";
                if (hit)
                {
                    idx = k;
                    break;
                }
            }
            if (idx >= 0) Pings.RemoveAt(idx);
            if (Pings.Count >= CommsRules.MaxPings) Pings.RemoveAt(0);
            Pings.Add(new PingMarker
            {
                Key = ++_seq,
                From = b.from,
                Name = b.name,
                Kind = b.kind,
                X = b.x,
                Y = b.y,
                Z = b.z,
                Target = target,
                Until = now + b.ttl,
                Mine = b.from == me,
                Item = b.item ?? "",
            });
        }

        /// <summary>
        /// updatePings (comms.ts dòng 71–86): bỏ dấu quá hạn (now > Until); dấu địch bám theo vị trí người bị đánh dấu,
        /// người đó gục hay không còn thì bỏ bám (Target = ""). `bodyOf` trả null nếu không có người đó.
        /// </summary>
        public void Update(double now, Func<string, BodyAt> bodyOf)
        {
            for (int i = Pings.Count - 1; i >= 0; i--)
            {
                var p = Pings[i];
                if (now > p.Until)
                {
                    Pings.RemoveAt(i);
                    continue;
                }
                if (p.Target == "") continue;
                var b = bodyOf(p.Target);
                if (b != null && b.Alive)
                {
                    p.X = b.X;
                    p.Y = b.Y;
                    p.Z = b.Z;
                }
                else p.Target = "";
            }
        }
    }
}
