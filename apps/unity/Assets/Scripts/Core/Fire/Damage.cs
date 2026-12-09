// Sát thương vào người chơi phía server (BattleRoom.damage, dòng 1499–1532): giảm bởi Juggernaut, giáp / mũ chặn một
// phần rồi mất độ bền, máu mất tối thiểu 1. Bảng giáp và mũ (battleItems.ts ARMOR / HELMETS) cùng hệ số chặn.
// Luật 09/12: đạn trúng theo bộ phận (HitZone), giáp theo Wounds.ArmorOf (mũ cho đầu, áo giáp cho ngực / bụng, cổ tay chân
// không giáp). TS: apps/server/src/battle/BattleRoom.ts dòng 1520–1545.
using TenTides.Core;
using TenTides.Core.Combat;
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
            ZoneArmor guard = part == DamagePart.Head ? ZoneArmor.Helmet
                : part == DamagePart.Body || part == DamagePart.Blast ? ZoneArmor.Vest
                : ZoneArmor.None;
            return ApplyCore(v, raw, part != DamagePart.Zone, guard, alive);
        }

        /// <summary>
        /// Áp một đòn đạn trúng bộ phận zone (shootRays gọi damage(target, amount, zone)): Juggernaut đỡ như thường,
        /// giáp theo Wounds.ArmorOf(zone). Trả null nếu đã chết.
        /// </summary>
        public static DamageResult Apply(VictimKit v, double raw, HitZone zone, bool alive = true) =>
            ApplyCore(v, raw, true, Wounds.ArmorOf(zone), alive);

        private static DamageResult ApplyCore(VictimKit v, double raw, bool soak, ZoneArmor guard, bool alive)
        {
            if (!alive) return null;
            double amount = !soak ? raw : (v.Juggernaut ? raw / JuggernautSoak : raw);
            bool armor = false;
            if (guard == ZoneArmor.Helmet && v.Helmet > 0)
            {
                ArmorStep st = ArmorRules.Absorb(amount, Absorb[v.Helmet - 1], v.HelmetHp);
                amount = st.Amount;
                v.HelmetHp = st.Durability;
                if (v.HelmetHp <= 0) v.Helmet = 0;
                armor = true;
            }
            else if (guard == ZoneArmor.Vest && v.Armor > 0)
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
