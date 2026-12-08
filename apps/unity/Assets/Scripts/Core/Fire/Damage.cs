// Sát thương vào người chơi phía server (BattleRoom.damage, dòng 1499–1532): giảm bởi Juggernaut, giáp / mũ chặn một
// phần rồi mất độ bền, máu mất tối thiểu 1. Bảng giáp và mũ (battleItems.ts ARMOR / HELMETS) cùng hệ số chặn.
using TenTides.Core;
using TenTides.Core.Weapons;

namespace TenTides.Core.Fire
{
    public enum DamagePart { Head, Body, Blast, Zone }

    /// <summary>Trạng thái chịu đòn của một người (PlayerState + kit).</summary>
    public sealed class VictimKit
    {
        public double Hp;
        public bool Juggernaut;
        /// <summary>Cấp mũ / giáp 1–3 (0 là không có).</summary>
        public int Helmet;
        public int HelmetHp;
        public int Armor;
        public int ArmorHp;
    }

    public sealed class DamageResult
    {
        /// <summary>Sát thương còn lại sau Juggernaut và giáp (chưa làm tròn).</summary>
        public double Amount;
        public bool Armor;
        public bool Killed;
    }

    /// <summary>Gói HurtMessage (protocol) gửi người bị trúng.</summary>
    public sealed class HurtMsg
    {
        public int Amount;
        public bool Armor;
    }

    /// <summary>Gói HitMessage (protocol) gửi người bắn: kind, giáp, số sát thương, cờ đầu khi hạ gục bằng đầu.</summary>
    public sealed class HitMsg
    {
        public string Kind;
        public bool Armor;
        public double Amount;
        public bool Head;
    }

    public static class Damage
    {
        /// <summary>Juggernaut chịu đòn gấp ba (streaks.ts JUGGERNAUT.soak).</summary>
        public const double JuggernautSoak = 3;

        /// <summary>Phần chặn của giáp / mũ cấp 1–3 (battleItems.ts ARMOR và HELMETS đều 0,3 / 0,4 / 0,55).</summary>
        public static readonly double[] Absorb = { 0.3, 0.4, 0.55 };

        /// <summary>
        /// Áp một đòn. `raw` là sát thương đã tính (ServerHits.Resolve). Trả null nếu không áp được (đã chết).
        /// Giáp chặn phần `absorb`, độ bền trừ round(chặn × 1,5); mũ chỉ với đầu, giáp với thân và nổ.
        /// </summary>
        public static DamageResult Apply(VictimKit v, double raw, DamagePart part, bool alive = true)
        {
            if (!alive) return null;
            double amount = part == DamagePart.Zone ? raw : (v.Juggernaut ? raw / JuggernautSoak : raw);
            bool armor = false;
            if (part == DamagePart.Head && v.Helmet > 0)
            {
                ArmorStep st = ArmorRules.Absorb(amount, Absorb[v.Helmet - 1], v.HelmetHp);
                amount = st.Amount;
                v.HelmetHp = st.Durability;
                if (v.HelmetHp <= 0) v.Helmet = 0;
                armor = true;
            }
            else if ((part == DamagePart.Body || part == DamagePart.Blast) && v.Armor > 0)
            {
                ArmorStep st = ArmorRules.Absorb(amount, Absorb[v.Armor - 1], v.ArmorHp);
                amount = st.Amount;
                v.ArmorHp = st.Durability;
                if (v.ArmorHp <= 0) v.Armor = 0;
                armor = true;
            }
            v.Hp = System.Math.Max(0, v.Hp - ArmorRules.HpLoss(amount));
            return new DamageResult { Amount = amount, Armor = armor, Killed = v.Hp <= 0 };
        }

        /// <summary>Gói báo người bị trúng (dòng 1523–1524): làm tròn sát thương.</summary>
        public static HurtMsg HurtFor(DamageResult r) => new HurtMsg { Amount = (int)JsMath.Round(r.Amount), Armor = r.Armor };

        /// <summary>
        /// Gói báo người bắn (dòng 1420–1421): "kill" nếu hạ gục, không thì "head" / "body"; cờ `head` chỉ khi hạ gục bằng đầu.
        /// </summary>
        public static HitMsg HitFor(DamageResult r, bool headPart) => new HitMsg
        {
            Kind = r.Killed ? "kill" : headPart ? "head" : "body",
            Armor = r.Armor,
            Amount = JsMath.Round(r.Amount),
            Head = r.Killed && headPart,
        };
    }
}
