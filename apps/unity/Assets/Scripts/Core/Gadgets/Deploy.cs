// Khí tài đặt xuống và tiếp tế: hộp tiếp đạn (nhịp nạp, hồi máu, tuổi thọ), bờ bao cát (chỗ đặt), nạp đạn từ hộp
// (gadgets.ts resupply, dòng 398–420) và điều kiện hồi máu của hộp (BOX_HEAL). Server: apps/server/src/battle/gadgets.ts dòng 336–510.
// Hàm thuần: không đụng state; lớp gọi giữ danh sách hộp, slot bao cát, XP.
using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Weapons;

namespace TenTides.Core.Gadgets
{
    /// <summary>Bộ đếm của một hộp tiếp đạn (tick của Gadgets): tuổi thọ, nhịp hồi máu, nhịp nạp đạn.</summary>
    public sealed class AmmoBoxTimer
    {
        public double Life = GadgetConst.AmmoBoxLife;
        public double Pulse;
        public double Mend;

        /// <summary>
        /// Một khung (dt giây). Trả về false nếu hộp hết hạn (bị gỡ). healPulse: tới nhịp hồi máu; resupplyPulse: tới nhịp nạp.
        /// Thứ tự như gadgets.ts tick: tuổi thọ, hồi máu (cần đội), rồi nạp.
        /// </summary>
        public bool Step(double dt, bool hasTeam, out bool healPulse, out bool resupplyPulse)
        {
            healPulse = false;
            resupplyPulse = false;
            Life -= dt;
            if (Life <= 0) return false;
            Mend -= dt;
            if (Mend <= 0 && hasTeam)
            {
                Mend = GadgetConst.BoxHealEvery;
                healPulse = true;
            }
            Pulse -= dt;
            if (Pulse > 0) return true;
            Pulse = GadgetConst.AmmoBoxEvery;
            resupplyPulse = true;
            return true;
        }
    }

    public static class BoxHeal
    {
        /// <summary>Người được hồi từ hộp (BOX_HEAL, gadgets.ts dòng 489–493): cùng đội, còn sống, đi bộ, dưới 70 máu, trong 4 m, lệch độ cao dưới 2 m, ngừng giao tranh đủ 2 s.</summary>
        public static bool Eligible(bool alive, bool inVehicle, bool sameTeam, double hp, double dxz, double dy, double msSinceFight)
        {
            if (!alive || inVehicle || !sameTeam || hp >= GadgetConst.BoxHealCap) return false;
            if (dxz > GadgetConst.BoxHealRadius || Math.Abs(dy) > 2) return false;
            return !(msSinceFight < GadgetConst.BoxHealCalm * 1000);
        }

        /// <summary>Máu sau một nhịp hồi (min(cap, hp + rate·every)).</summary>
        public static double Heal(double hp) => Math.Min(GadgetConst.BoxHealCap, hp + GadgetConst.BoxHealRate * GadgetConst.BoxHealEvery);

        /// <summary>XP tiếp tế: người đặt được XP nhờ người nhận, tối đa mỗi 20 s một cặp (ms).</summary>
        public static bool XpDue(double nowMs, double lastMs) => !(nowMs - lastMs < GadgetConst.AmmoBoxXpEvery * 1000);
    }

    /// <summary>Kho của một lính để nạp đạn (kit): ba ô súng (null nếu trống), đạn dự trữ theo loại, lựu đạn, khí tài.</summary>
    public sealed class ResupplyKit
    {
        /// <summary>primary1, primary2, pistol.</summary>
        public WeaponDef[] Guns = new WeaponDef[3];
        public Dictionary<string, int> Ammo = new Dictionary<string, int>();
        public int Frag;
        /// <summary>Khí tài ô 1, ô 2 của lớp (id) và lượt còn lại.</summary>
        public string[] GadgetIds = new string[2];
        public int[] GadgetLeft = new int[2];
    }

    public static class Resupply
    {
        /// <summary>Trần đạn dự trữ của một súng: lựu 4 quả, súng lục 3 băng, súng máy 2 băng, còn lại 4 băng (gadgets.ts resupply, dòng 398–420).</summary>
        public static int Cap(WeaponDef def) =>
            def.Class == "launcher" ? 4 : def.Class == "pistol" ? def.Mag * 3 : def.Mag * (def.Class == "lmg" ? 2 : 4);

        /// <summary>Lượng nạp một lần: lựu 1 quả, còn lại một băng (tối đa tới trần). Mức đạn tổng không quá 999 (addAmmo).</summary>
        public static int Give(WeaponDef def, int cur)
        {
            int cap = Cap(def);
            if (cur >= cap) return 0;
            return Math.Min(def.Class == "launcher" ? 1 : def.Mag, cap - cur);
        }

        /// <summary>
        /// Nạp từ hộp: mỗi súng một băng dự trữ tới trần, lựu đạn tới 2 quả (receive: tối đa 4), M203 và mìn chống tăng
        /// thêm một lượt. Trả về true nếu có nhận được gì. Sửa kho tại chỗ.
        /// </summary>
        public static bool Apply(ResupplyKit k)
        {
            bool gave = false;
            foreach (var def in k.Guns)
            {
                if (def == null) continue;
                k.Ammo.TryGetValue(def.Ammo, out int cur);
                int add = Give(def, cur);
                if (add <= 0) continue;
                k.Ammo[def.Ammo] = Math.Min(999, cur + add);
                gave = true;
            }
            if (k.Frag < 2) // receive: tối đa 4 quả, mà chỉ nhận khi dưới 2
            {
                k.Frag++;
                gave = true;
            }
            for (int i = 0; i < 2; i++)
            {
                string g = k.GadgetIds[i];
                if (g != "m203" && g != "atmine") continue;
                int charges = GadgetCatalog.Get(g).Charges;
                if (k.GadgetLeft[i] >= charges) continue;
                k.GadgetLeft[i]++;
                gave = true;
            }
            return gave;
        }
    }

    /// <summary>Kết quả đặt bờ bao cát (placeSandbag, phần kiểm tra chỗ).</summary>
    public struct SandbagPlan
    {
        public bool Ok;
        public double X, Z, Ground;
        public BattleBox Box;
    }

    public static class Floor
    {
        /// <summary>
        /// Mặt sàn cao nhất dưới điểm (x, yTop, z) (battle.ts floorBelow): địa hình, hoặc đỉnh khối đặc trúng bởi tia thẳng xuống.
        /// t = 0 (điểm nằm trong khối) bị bỏ, không coi là sàn.
        /// </summary>
        public static double Below(BoxIndex index, Func<double, double, double> heightAt, double x, double yTop, double z)
        {
            double best = heightAt(x, z);
            double t = Boxes.RaycastBoxes(index, new V3(x, yTop, z), new V3(0, -1, 0), yTop - best);
            if (t > 1e-6 && t < double.PositiveInfinity) best = Math.Max(best, yTop - t);
            return best;
        }
    }

    public static class Sandbag
    {
        public struct Body
        {
            public bool Alive, InVehicle;
            public double X, Y, Z;
        }

        /// <summary>
        /// Bờ bao cát trước mặt (placeSandbag, gadgets.ts dòng 336–376): cách 1,4 m, đáy trên mặt đất (mặt sàn cao nhất ở giữa và hai
        /// đầu), không dốc quá 0,8 m lệch chân, không chìm hơn 0,45 m ngang bờ, không lấn tường có sẵn (insideBox pad 0,05),
        /// không đè người (1,15 m ngang, 1,8 m dọc) hay xe (4,5 m).
        /// </summary>
        public static SandbagPlan Plan(double px, double py, double pz, double rotY, BoxIndex index, Func<double, double, double, double> floorBelow, IReadOnlyList<Body> people, IReadOnlyList<(double X, double Z)> vehicles)
        {
            double fx = Math.Sin(rotY);
            double fz = Math.Cos(rotY);
            double x = px + fx * GadgetConst.SandbagAhead;
            double z = pz + fz * GadgetConst.SandbagAhead;
            double rx = Math.Cos(rotY);
            double rz = -Math.Sin(rotY);
            double half = GadgetConst.SandbagW * 0.5;
            double hMid = floorBelow(x, py + 1.2, z);
            double hA = floorBelow(x + rx * half, py + 1.2, z + rz * half);
            double hB = floorBelow(x - rx * half, py + 1.2, z - rz * half);
            double ground = Math.Max(hMid, Math.Max(hA, hB));
            var none = new SandbagPlan { Ok = false };
            if (Math.Abs(ground - py) > 0.8 || ground < 0.3 || ground - Math.Min(hMid, Math.Min(hA, hB)) > 0.45) return none;
            double boxY = ground + GadgetConst.SandbagH / 2;
            foreach (double k in new[] { -0.5, 0, 0.5 })
                if (Boxes.InsideBox(index, x + rx * GadgetConst.SandbagW * k, boxY, z + rz * GadgetConst.SandbagW * k, 0.05)) return none;
            foreach (var q in people)
                if (q.Alive && !q.InVehicle && JsMath.Hypot(q.X - x, q.Z - z) < 1.15 && Math.Abs(q.Y - ground) < 1.8) return none;
            foreach (var v in vehicles)
                if (JsMath.Hypot(v.X - x, v.Z - z) < 4.5) return none;
            var box = new BattleBox
            {
                X = x, Y = boxY, Z = z, W = GadgetConst.SandbagW, H = GadgetConst.SandbagH, D = GadgetConst.SandbagD,
                Rot = rotY, Pitch = 0, Mat = BoxMat.Sandbag, Solid = true, Part = BoxPart.Prop,
            };
            return new SandbagPlan { Ok = true, X = x, Z = z, Ground = ground, Box = box };
        }
    }
}
