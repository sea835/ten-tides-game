// Mỏ lết sửa xe: server (apps/server/src/battle/gadgets.ts repair, dòng 429–455) và máy mình chọn xe
// (client gadgets.ts repairTarget, dòng 48–66). Hàm thuần: lớp gọi giữ repairAt, repaired.
using System;
using TenTides.Core;

namespace TenTides.Core.Gadgets
{
    public struct RepairResult
    {
        /// <summary>Có nhận lần sửa này không (false nếu chưa đủ 120 ms từ lần trước: không cập nhật repairAt).</summary>
        public bool Accepted;
        /// <summary>Máu đã hồi (0 nếu xe đầy hoặc gói quá sát).</summary>
        public double Amount;
        public double Hp;
        /// <summary>Máu sửa chưa đổi thành XP sau lần này.</summary>
        public double Acc;
        /// <summary>Số lần được XP "repair" trong lần này.</summary>
        public int Xp;
    }

    public static class Repair
    {
        /// <summary>Khoảng cách ngang từ mép thân xe tới người (REPAIR reach tính từ mép thân xe).</summary>
        public static double Distance(double px, double pz, double vx, double vz, double rotY, double halfX, double halfZ)
        {
            double dx = px - vx;
            double dz = pz - vz;
            double c = Math.Cos(rotY);
            double sn = Math.Sin(rotY);
            double side = Math.Max(0, Math.Abs(dx * c - dz * sn) - halfX);
            double along = Math.Max(0, Math.Abs(dx * sn + dz * c) - halfZ);
            return JsMath.Hypot(side, along);
        }

        /// <summary>Server: người đứng trong tầm mỏ lết (2,2 m từ mép) và lệch độ cao dưới 3 m.</summary>
        public static bool InReach(double dist, double dy) => !(dist > GadgetConst.RepairReach) && !(Math.Abs(dy) > 3);

        /// <summary>
        /// Một gói sửa (repair, server): xe còn hư, cùng phe hoặc chưa của ai. Gói cách lần trước dưới 120 ms bị bỏ;
        /// lượng sửa = min(thiếu máu, 70 × dt), dt tối đa 0,5 s (lần đầu coi như 250 ms trước). Mỗi 250 máu sửa được một XP.
        /// lastMs < 0 nghĩa là chưa có lần nào (repairAt mặc định now − 250).
        /// </summary>
        public static RepairResult Step(double hp, double maxHp, double lastMs, double nowMs, double acc)
        {
            var r = new RepairResult { Hp = hp, Acc = acc };
            if (hp >= maxHp) return r;
            double last = lastMs < 0 ? nowMs - 250 : lastMs;
            if (nowMs - last < 120) return r;
            r.Accepted = true;
            double dt = Math.Min(0.5, Math.Max(0, nowMs - last) / 1000);
            double amount = Math.Min(maxHp - hp, GadgetConst.RepairRate * dt);
            if (amount <= 0) return r;
            r.Hp = Math.Min(maxHp, JsMath.Round(hp + amount));
            r.Amount = amount;
            double a = acc + amount;
            while (a >= GadgetConst.RepairXpPer)
            {
                a -= GadgetConst.RepairXpPer;
                r.Xp++;
            }
            r.Acc = a;
            return r;
        }
    }
}
