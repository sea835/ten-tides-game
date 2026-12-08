// Server kiểm tra từng điểm trúng client báo (BattleRoom.shootRays, dòng 1361–1400, và tổng hợp đòn dòng 1405–1415).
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
        public const double DefaultSlack = 1.6;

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
            Func<string, BodyPose> rewound)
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
                double slack = tuned != null ? LagSlack : DefaultSlack;
                RayStops st = stops[h.Ray];
                RicoStop rico = st.Rico;

                // Phát thẳng (trước chỗ găm), hoặc viên nảy (sau chỗ găm, trong quãng bay của viên nảy).
                PointCheck? check = h.D <= st.Wall + WallSlack
                    ? HitBody.CheckBodyPoint(BulletPhysics.BulletAt(o, d, def.Velocity, h.D), body, h.Part == HitPart.Head, slack)
                    : null;
                double bounce = 1;
                if (!check.HasValue && rico != null && h.D > rico.S && h.D <= rico.S + rico.Len + WallSlack)
                {
                    double k = h.D - rico.S;
                    V3 pk = new V3(rico.P.X + rico.D.X * k, rico.P.Y + rico.D.Y * k, rico.P.Z + rico.D.Z * k);
                    check = HitBody.CheckBodyPoint(pk, body, h.Part == HitPart.Head, slack);
                    bounce = rico.Mult;
                }
                if (!check.HasValue) continue;
                bool head = check.Value.Head;

                hitRay[h.Ray] = bounce < 1 ? rico.S : h.D;
                // Bắn xuyên vách mỏng thì đạn yếu đi, mỗi lớp xuyên trước người.
                double through = bounce;
                foreach (PenStop pen in st.Pens)
                    if (pen.S < h.D) through *= pen.Mult;
                double amount = WeaponRules.HitAmount(def, h.D, head, through);

                int idx;
                if (dealtIdx.TryGetValue(h.Target, out idx))
                {
                    DealtDamage prev = outc.Dealt[idx];
                    prev.Amount += amount;
                    prev.Head = prev.Head || head;
                    prev.D = h.D;
                }
                else
                {
                    dealtIdx[h.Target] = outc.Dealt.Count;
                    outc.Dealt.Add(new DealtDamage { Target = h.Target, Amount = amount, Head = head, D = h.D });
                }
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
