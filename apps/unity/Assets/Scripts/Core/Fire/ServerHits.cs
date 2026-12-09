// Server kiểm tra từng điểm trúng client báo (BattleRoom.shootRays, dòng 1361–1400, và tổng hợp đòn dòng 1405–1415).
// Luật 09/12 (docs/SERVER-RULES-1209.md): bộ phận trúng tính lại từ điểm trên đường đạn (Wounds.HitZoneOf), sát thương theo
// bộ phận và năng lượng (Wounds.ShotDamage); giáp của đòn theo bộ phận nhận nhiều nhất, có viên vào đầu thì cả đòn là đầu.
// TS: apps/server/src/battle/BattleRoom.ts dòng 1362–1400 (vòng điểm trúng), 1429–1436 (chọn bộ phận cho giáp).
// Dùng chung cho client: máy mình chạy cùng hàm này để đoán trước phát nào server nhận và điểm trúng nào sẽ tính sát thương.
// Phần dò tường / cây / xe (dòng 1302–1360) cần thế giới map nên bên gọi truyền vào qua RayStops.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    /// <summary>Viên nảy: từ điểm P ở quãng S, hướng D, tối đa Len mét; người trúng viên nảy chỉ còn Mult sát thương.</summary>
    public sealed class RicoStop
    {
        public double S;
        public V3 P;
        public V3 D;
        public double Len;
        public double Mult;
    }

    /// <summary>Vách mỏng đạn đã xuyên ở quãng S, còn Mult sát thương.</summary>
    public sealed class PenStop
    {
        public double S;
        public double Mult;
    }

    /// <summary>Một tia phía server: quãng găm vào tường (Wall), các vách đã xuyên, và viên nảy nếu có.</summary>
    public sealed class RayStops
    {
        public double Wall;
        public List<PenStop> Pens = new List<PenStop>();
        public RicoStop Rico;
    }

    /// <summary>Tổng sát thương dồn cho một người trong một phát (dealt trong TS).</summary>
    public sealed class DealtDamage
    {
        public string Target;
        public double Amount;
        public bool Head;
        public double D;

        /// <summary>Sát thương dồn theo từng bộ phận (chỉ số = (int)HitZone).</summary>
        public readonly double[] ZoneAmount = new double[6];
        // Thứ tự bộ phận xuất hiện lần đầu (như thứ tự chèn của Map trong TS) để hoà thì chọn bộ phận đến trước.
        private readonly HitZone[] _order = new HitZone[6];
        private int _orderCount;

        /// <summary>Cộng sát thương một viên vào bộ phận zone (zones.set trong TS).</summary>
        public void AddZone(HitZone zone, double amount)
        {
            int z = (int)zone;
            bool seen = false;
            for (int i = 0; i < _orderCount; i++)
                if (_order[i] == zone) { seen = true; break; }
            if (!seen) _order[_orderCount++] = zone;
            ZoneAmount[z] += amount;
        }

        /// <summary>
        /// Bộ phận giáp tính cho cả đòn (dòng 1429–1434): có viên vào đầu thì đầu, không thì bộ phận nhận nhiều nhất
        /// (hoà thì bộ phận trúng trước); chưa có viên nào thì ngực.
        /// </summary>
        public HitZone Zone
        {
            get
            {
                if (Head) return HitZone.Head;
                HitZone zone = HitZone.Chest;
                double most = -1;
                for (int i = 0; i < _orderCount; i++)
                {
                    double a = ZoneAmount[(int)_order[i]];
                    if (a > most) { zone = _order[i]; most = a; }
                }
                return zone;
            }
        }
    }

    public sealed class ServerShotOutcome
    {
        /// <summary>Theo thứ tự chèn (như Map của TS): người bị đòn đầu tiên đứng đầu.</summary>
        public List<DealtDamage> Dealt = new List<DealtDamage>();
        /// <summary>Tia → quãng đạn thực tế (điểm trúng hoặc tường).</summary>
        public Dictionary<int, double> HitRay = new Dictionary<int, double>();
        /// <summary>Đầu mút từng tia (vệt đạn gửi mọi người).</summary>
        public List<V3> Ends = new List<V3>();
    }

    public static class ServerHits
    {
        /// <summary>HITBOX.wallSlack: điểm trúng được lệch qua chỗ tường đã găm tới 0,6 m (packages/content/battleItems.ts).</summary>
        public const double WallSlack = 0.6;
        /// <summary>Dung sai khi tua lại được (lag comp LAG_SLACK) và khi không có lịch sử (mặc định checkBodyPoint).</summary>
        public const double LagSlack = 0.5;
        /// <summary>Người bị bắn đang chạy được nới dung sai thêm quãng đi trong chừng này giây (LAG_SLACK_RUN_TIME).</summary>
        public const double LagSlackRunTime = 0.1;
        /// <summary>Phần nới tối đa (m) (LAG_SLACK_RUN_MAX): dung sai lớn nhất 0,5 + 0,8 = 1,3 m, vẫn chặt hơn DefaultSlack.</summary>
        public const double LagSlackRunMax = 0.8;
        public const double DefaultSlack = 1.6;

        /// <summary>
        /// Dung sai (m) khi dò người đang chạy với vận tốc ngang <paramref name="speed"/> (m/s): LagSlack + min(LagSlackRunMax, speed × LagSlackRunTime).
        /// Người đứng yên: LagSlack. Phát bắn nghẽn chiều đi tới muộn hơn rtt đo được, người chạy đã đi thêm một quãng.
        /// // TS: apps/server/src/battle/lagComp.ts slackAt, dòng 140–146.
        /// </summary>
        public static double SlackAt(double speed)
        {
            if (!(speed > 0)) return LagSlack;
            return LagSlack + Math.Min(LagSlackRunMax, speed * LagSlackRunTime);
        }

        /// <summary>Hướng từng tia đã chuẩn hoá bằng chia (dòng 1307–1310): chỉ những tia trong số viên của súng.</summary>
        public static List<V3> NormalizedDirs(WeaponDef def, IList<V3> rays)
        {
            var dirs = new List<V3>();
            int n = Math.Min(def.Pellets, rays.Count);
            for (int i = 0; i < n; i++)
            {
                V3 r = rays[i];
                double l = JsMath.Hypot(r.X, r.Y, r.Z);
                if (l == 0) l = 1;
                dirs.Add(new V3(r.X / l, r.Y / l, r.Z / l));
            }
            return dirs;
        }

        /// <summary>
        /// Duyệt các điểm trúng (dòng 1361–1400). `current` trả người bị trúng hiện tại (null nếu không có); `rewound` trả tư thế
        /// đã tua theo độ trễ của người bắn (null nếu không tua được, khi đó dùng chỗ đứng hiện tại với dung sai rộng).
        /// `speedOf` (tuỳ chọn): vận tốc ngang của người bị bắn để nới dung sai như server (SlackAt).
        /// Tổng hợp dealt như TS: cộng dồn theo người, cờ đầu nếu bất kỳ viên nào trúng đầu.
        /// </summary>
        public static ServerShotOutcome Resolve(
            WeaponDef def,
            V3 o,
            IList<V3> rays,
            IList<FireHit> hits,
            IReadOnlyList<RayStops> stops,
            string shooter,
            string shooterTeam,
            bool shooterIsClient,
            Func<string, ShotTarget> current,
            Func<string, BodyPose> rewound,
            Func<string, double> speedOf = null)
        {
            double maxRange = WeaponRules.MaxRangeOf(def);
            List<V3> dirs = NormalizedDirs(def, rays);
            var outc = new ServerShotOutcome();
            var dealtIdx = new Dictionary<string, int>();
            var hitRay = new Dictionary<int, double>();

            foreach (FireHit h in hits)
            {
                if (h.Ray < 0 || h.Ray >= dirs.Count) continue;
                V3 d = dirs[h.Ray];
                ShotTarget target = current(h.Target);
                if (target == null || !target.Alive || h.Target == shooter || hitRay.ContainsKey(h.Ray)) continue;
                // Không bắn trúng đồng đội.
                if (shooterTeam != "" && target.Team == shooterTeam) continue;
                if (h.D > maxRange) continue;

                // Người chơi thật bắn: dò ở chỗ người kia đứng lúc client thấy (tua theo rtt), dung sai hẹp.
                BodyPose tuned = shooterIsClient ? rewound(h.Target) : null;
                BodyPose body = tuned ?? target.Pose;
                // speedOf (vận tốc ngang người bị bắn, m/s) cho thì nới dung sai như server (slackAt); không cho thì LagSlack như trước.
                double slack = tuned == null ? DefaultSlack : speedOf != null ? SlackAt(speedOf(h.Target)) : LagSlack;
                RayStops st = stops[h.Ray];
                RicoStop rico = st.Rico;

                // Phát thẳng (trước chỗ găm), hoặc viên nảy (sau chỗ găm, trong quãng bay của viên nảy).
                V3 pt = BulletPhysics.BulletAt(o, d, def.Velocity, h.D);
                PointCheck? check = h.D <= st.Wall + WallSlack
                    ? HitBody.CheckBodyPoint(pt, body, h.Part == HitPart.Head, slack)
                    : null;
                double bounce = 1;
                if (!check.HasValue && rico != null && h.D > rico.S && h.D <= rico.S + rico.Len + WallSlack)
                {
                    double k = h.D - rico.S;
                    pt = new V3(rico.P.X + rico.D.X * k, rico.P.Y + rico.D.Y * k, rico.P.Z + rico.D.Z * k);
                    check = HitBody.CheckBodyPoint(pt, body, h.Part == HitPart.Head, slack);
                    bounce = rico.Mult;
                }
                if (!check.HasValue) continue;
                bool head = check.Value.Head;
                // Bộ phận trúng (đầu / cổ / ngực / bụng / tay / chân) tính lại từ điểm trên đường đạn (dòng 1382).
                HitZone zone = Wounds.HitZoneOf(pt, body, head);

                hitRay[h.Ray] = bounce < 1 ? rico.S : h.D;
                // Bắn xuyên vách mỏng thì đạn yếu đi, mỗi lớp xuyên trước người.
                double through = bounce;
                foreach (PenStop pen in st.Pens)
                    if (pen.S < h.D) through *= pen.Mult;
                double amount = WeaponRules.HitAmount(def, h.D, zone, through);

                int idx;
                DealtDamage dealt;
                if (dealtIdx.TryGetValue(h.Target, out idx))
                {
                    dealt = outc.Dealt[idx];
                    dealt.Amount += amount;
                    dealt.Head = dealt.Head || head;
                    dealt.D = h.D;
                }
                else
                {
                    dealtIdx[h.Target] = outc.Dealt.Count;
                    dealt = new DealtDamage { Target = h.Target, Amount = amount, Head = head, D = h.D };
                    outc.Dealt.Add(dealt);
                }
                dealt.AddZone(zone, amount);
            }

            for (int i = 0; i < dirs.Count; i++)
            {
                double t;
                if (!hitRay.TryGetValue(i, out t)) t = stops[i].Wall;
                outc.HitRay[i] = t;
                outc.Ends.Add(BulletPhysics.BulletAt(o, dirs[i], def.Velocity, t));
            }
            return outc;
        }

        /// <summary>
        /// Dấu trúng máy mình hiện (fire() dòng 1049): đầu nếu có viên trúng đầu, không thì thân. Giống với cái server sẽ báo.
        /// </summary>
        public static string MarkKind(IEnumerable<FireHit> hits)
        {
            foreach (FireHit h in hits)
                if (h.Part == HitPart.Head) return "head";
            return "body";
        }
    }
}
