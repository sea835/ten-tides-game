// Chi viện chiến thuật (điểm, gọi UAV / mưa pháo / thùng chi viện): port packages/content/src/streaks.ts (TACTICAL_POINTS 15–23,
// MAX_POINTS 40, STREAKS 54–58, mưa pháo 68–88, SPECIAL_LOOT 85–88, JUGGERNAUT 91) và apps/server/src/battle/streaks.ts
// (earn 139–148, call 159–195 kiểm tra và trừ điểm, uav 201–219, artillery 221–252, airdrop 254–268, tick 270–283, tickStrikes 285–311, soak 316–318).
// Dùng lại: UAV và TOW (Air/AirStreaks.cs: CanCallUav, UavLeft/Alive/Shown, TowSteer), Minigun (Weapons/WeaponRules.cs,
// Fire/ServerGate.cs AllowShot), mặt sàn (Gadgets/Deploy.cs Floor.Below), thùng (Airdrop.cs, AirdropSim.cs).
// Chưa port: vòng bay TOW trên server (tickMissiles) và đường đạn nổ của pháo (room.explode): ở đây chỉ báo ra danh sách.
using System;
using System.Collections.Generic;
using System.Linq;
using TenTides.Core.Air;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;

namespace TenTides.Core.Destruction
{
    public enum StreakKind { Uav, Artillery, Airdrop }

    /// <summary>Sự kiện được điểm chiến thuật (TS: PointKind).</summary>
    public enum PointKind { Kill, Headshot, Capture, Resupply, Repair, Revive, Vehicle }

    /// <summary>Đồ thả được chọn cho thùng chi viện (TS: SpecialPick).</summary>
    public enum SpecialPick { Jugg, Tow }

    public static class StreakTable
    {
        /// <summary>Tối đa điểm tích được (streaks.ts: MAX_POINTS).</summary>
        public const double MaxPoints = 5000;

        /// <summary>Điểm mỗi sự kiện (streaks.ts: TACTICAL_POINTS 15–23).</summary>
        public static double PointsOf(PointKind k)
        {
            switch (k)
            {
                case PointKind.Kill: return 100;
                case PointKind.Headshot: return 125;
                case PointKind.Capture: return 250;
                case PointKind.Resupply: return 40;
                case PointKind.Repair: return 40;
                case PointKind.Revive: return 100;
                default: return 300;
            }
        }

        /// <summary>Giá (điểm) (streaks.ts: STREAKS 54–58).</summary>
        public static double Cost(StreakKind k) => k == StreakKind.Uav ? 500 : k == StreakKind.Artillery ? 1200 : 2000;

        /// <summary>Thời gian chờ sau khi gọi, giây, mỗi người mỗi loại (streaks.ts: cooldown).</summary>
        public static double Cooldown(StreakKind k) => k == StreakKind.Uav ? 25 : k == StreakKind.Artillery ? 45 : 60;

        /// <summary>Có cần chấm toạ độ trên bản đồ không (streaks.ts: target).</summary>
        public static bool NeedsTarget(StreakKind k) => k != StreakKind.Uav;

        /// <summary>
        /// Cộng điểm cho sự kiện `times` lần (server earn 139–148): số lần lấy phần nguyên không âm; tối đa MaxPoints. Trả về
        /// điểm sau và số đã cộng. Người không đủ điều kiện được gọi trước (xem StreakDirector.Earn).
        /// </summary>
        public static (double Tp, double Amount) Earn(double before, PointKind kind, double times)
        {
            double n = Math.Max(0, Math.Floor(times));
            if (!(n > 0)) return (before, 0);
            double tp = Math.Min(MaxPoints, before + PointsOf(kind) * n);
            return (tp, tp - before);
        }

        /// <summary>Đồ trong thùng chi viện theo lựa chọn (streaks.ts: SPECIAL_LOOT 85–88).</summary>
        public static List<string> SpecialLoot(SpecialPick pick) =>
            pick == SpecialPick.Jugg ? new List<string> { "jugg" } : new List<string> { "tow", "ammo:rocket:4", "medkit" };

        /// <summary>Sát thương sau giáp Juggernaut: chịu đòn gấp Soak lần (server soak 316–318; streaks.ts JUGGERNAUT 91).</summary>
        public const double JuggSoak = 3;

        public static double Soak(bool jugg, double amount) => jugg ? amount / JuggSoak : amount;
    }

    /// <summary>Mưa pháo (streaks.ts ARTILLERY 68): báo động, số loạt, cách nhau, số quả, độ rải, nổ.</summary>
    public static class ArtilleryFire
    {
        public const double Warn = 5;
        public const int Salvos = 5;
        public const double Every = 1.6;
        public const int Shells = 4;
        public const double Spread = 14;
        public const double Radius = 7;
        public const double Damage = 150;
        public const double Whistle = 1.4;
        public const double MinRange = 30;
        public const double Siren = 120;

        /// <summary>Giờ (giây kể từ lúc gọi) từng loạt chạm đất (streaks.ts: artilleryImpacts 71–73).</summary>
        public static double[] Impacts()
        {
            var at = new double[Salvos];
            for (int i = 0; i < Salvos; i++) at[i] = Warn + i * Every;
            return at;
        }

        /// <summary>Tổng thời gian một trận mưa pháo, tới loạt cuối (streaks.ts: artilleryDuration 76–78).</summary>
        public static double Duration() => Warn + (Salvos - 1) * Every;
    }

    /// <summary>Một loạt pháo: giờ chạm đất, các điểm rơi, đã báo rít chưa (TS: Salvo).</summary>
    public sealed class Salvo
    {
        public double At;
        public List<double[]> Pts = new List<double[]>();
        public bool Warned;
    }

    /// <summary>Một mưa pháo đang chạy (TS: Strike).</summary>
    public sealed class Strike
    {
        public string Key, Owner;
        public double T;
        public List<Salvo> Salvos = new List<Salvo>();
    }

    /// <summary>Thực thể trên bản đồ: UAV hoặc khói chấm pháo (TS: TrapState các trường dùng đến).</summary>
    public sealed class Trap
    {
        public string DefId, Team, Owner;
        public double X, Y, Z, Hp;
    }

    /// <summary>Một quả nổ đã đến giờ (TS: room.explode).</summary>
    public readonly struct Explosion
    {
        public readonly double X, Y, Z, Radius, Damage;
        public readonly string Owner, Weapon;
        public Explosion(double x, double y, double z, string owner, double radius, double damage, string weapon)
        {
            X = x; Y = y; Z = z; Owner = owner; Radius = radius; Damage = damage; Weapon = weapon;
        }
    }

    /// <summary>Người gọi chi viện, phần cần để kiểm tra (TS: PlayerState).</summary>
    public sealed class StreakPlayer
    {
        public string Id, Name, Team;
        public double X, Z, Tp;
        public bool Alive, Bot;
    }

    /// <summary>Trạng thái trận cần cho chi viện: pha, chế độ, nửa cạnh bản đồ.</summary>
    public sealed class StreakContext
    {
        public string Phase = "battle";
        public string BattleMode = "war";
        public double Half = 240;
        public bool Enabled => BattleMode == "war" || BattleMode == "squad";
    }

    /// <summary>
    /// Máy chi viện của một phòng: điểm, thời gian chờ, UAV, mưa pháo, thùng chi viện. Mọi thông báo (announce, points,
    /// rejected) và quả nổ được ghi vào danh sách để kiểm tra; phòng gửi đi như server.
    /// </summary>
    public sealed class StreakDirector
    {
        private readonly Airdrop.Map _map;
        private readonly Func<double> _random;
        private readonly AirdropSim _airdrops;
        private int _seq;

        /// <summary>Hạn chờ (ms) theo "id|loại".</summary>
        public readonly Dictionary<string, double> Ready = new Dictionary<string, double>();
        /// <summary>UAV đang bay: khoá trap, phe, giây còn lại.</summary>
        public readonly List<(string Key, string Team, double Left)> Uavs = new List<(string, string, double)>();
        public readonly Dictionary<string, Trap> Traps = new Dictionary<string, Trap>();
        public readonly List<Strike> Strikes = new List<Strike>();
        public readonly List<StreakFxMessage> Announced = new List<StreakFxMessage>();
        public readonly List<Explosion> Explosions = new List<Explosion>();
        public readonly List<string> Rejected = new List<string>();
        public readonly List<PointsMessage> PointsSent = new List<PointsMessage>();

        public StreakDirector(Airdrop.Map map, Func<double> random, AirdropSim airdrops)
        {
            _map = map;
            _random = random;
            _airdrops = airdrops;
        }

        /// <summary>Cộng điểm cho một sự kiện, chỉ người thật, đang đánh, chế độ có chi viện (TS: earn). Trả về số đã cộng.</summary>
        public double Earn(StreakPlayer p, StreakContext ctx, PointKind kind, double times = 1)
        {
            if (p == null || p.Bot || !ctx.Enabled || ctx.Phase != "battle") return 0;
            var (tp, amount) = StreakTable.Earn(p.Tp, kind, times);
            p.Tp = tp;
            if (amount > 0) Tell(p.Id, kind.ToString().ToLowerInvariant(), amount, tp);
            return amount;
        }

        private void Tell(string id, string kind, double amount, double total) =>
            PointsSent.Add(new PointsMessage { kind = kind, amount = amount, total = total });

        private void Reject(string reason) => Rejected.Add(reason);

        /// <summary>
        /// Người p gọi chi viện `kind` lúc `now` (ms). Kiểm tra theo thứ tự TS (server call 159–195): còn sống, đủ điểm, hết chờ,
        /// toạ độ trong bản đồ, rồi luật riêng của từng loại. Thành công thì trừ điểm và bắt đầu chờ. Trả về true nếu gọi được.
        /// </summary>
        public bool Call(StreakPlayer p, StreakContext ctx, StreakKind kind, double now, double? x = null, double? z = null, SpecialPick pick = SpecialPick.Jugg)
        {
            if (p == null || p.Bot || !p.Alive || !ctx.Enabled || ctx.Phase != "battle") return false;
            double cost = StreakTable.Cost(kind);
            if (p.Tp < cost)
            {
                Reject($"Chưa đủ điểm chiến thuật (cần {cost}).");
                return false;
            }
            string key = $"{p.Id}|{KindId(kind)}";
            double ready = Ready.TryGetValue(key, out var r) ? r : 0;
            if (now < ready)
            {
                Reject($"{Name(kind)}: chờ thêm {Math.Ceiling((ready - now) / 1000)} giây.");
                return false;
            }
            string side = string.IsNullOrEmpty(p.Team) ? p.Id : p.Team;
            bool ok;
            if (kind == StreakKind.Uav) ok = Uav(p, side);
            else
            {
                if (x == null || z == null) return false;
                double xv = x.Value, zv = z.Value;
                if (double.IsNaN(xv) || double.IsInfinity(xv) || double.IsNaN(zv) || double.IsInfinity(zv) || Math.Abs(xv) > ctx.Half || Math.Abs(zv) > ctx.Half)
                {
                    Reject("Toạ độ nằm ngoài bản đồ.");
                    return false;
                }
                ok = kind == StreakKind.Artillery ? ArtilleryCall(p, side, xv, zv) : DropCall(p, side, xv, zv, pick);
            }
            if (!ok) return false;
            p.Tp -= cost;
            Ready[key] = now + StreakTable.Cooldown(kind) * 1000;
            Tell(p.Id, KindId(kind), -cost, p.Tp);
            return true;
        }

        /// <summary>Id loại chi viện như streaks.ts (def.id), dùng trong thông báo điểm.</summary>
        private static string KindId(StreakKind k) => k == StreakKind.Uav ? "uav" : k == StreakKind.Artillery ? "artillery" : "airdrop";

        private static string Name(StreakKind k) => k == StreakKind.Uav ? "UAV Trinh Sát" : k == StreakKind.Artillery ? "Mưa Pháo Kích" : "Hòm Tiếp Tế Siêu Cấp";

        private bool Uav(StreakPlayer p, string side)
        {
            if (!AirStreaks.CanCallUav(Uavs.Select(u => u.Team), side))
            {
                Reject("UAV của phe mình đang bay.");
                return false;
            }
            string key = $"uav{++_seq}";
            Traps[key] = new Trap { DefId = "uav", Team = side, Owner = p.Id, Y = UavSpec.Height, Hp = UavSpec.Seconds };
            Uavs.Add((key, side, UavSpec.Seconds));
            Announced.Add(new StreakFxMessage { kind = "uav", team = side, name = p.Name, x = 0, y = UavSpec.Height, z = 0, t = UavSpec.Seconds });
            return true;
        }

        private bool ArtilleryCall(StreakPlayer p, string side, double x, double z)
        {
            if (JsMath.Hypot(x - p.X, z - p.Z) < ArtilleryFire.MinRange)
            {
                Reject($"Quá gần vị trí của mình (tối thiểu {ArtilleryFire.MinRange} m).");
                return false;
            }
            double y = Floor.Below(_map.Index, _map.World.HeightAt, x, 160, z);
            string key = $"arty{++_seq}";
            var salvos = new List<Salvo>();
            foreach (double at in ArtilleryFire.Impacts())
            {
                var sv = new Salvo { At = at };
                for (int k = 0; k < ArtilleryFire.Shells; k++)
                {
                    double a = _random() * Math.PI * 2;
                    double r = Math.Sqrt(_random()) * ArtilleryFire.Spread;
                    double sx = x + Math.Cos(a) * r;
                    double sz = z + Math.Sin(a) * r;
                    sv.Pts.Add(new[] { sx, Floor.Below(_map.Index, _map.World.HeightAt, sx, 160, sz) + 0.3, sz });
                }
                salvos.Add(sv);
            }
            Strikes.Add(new Strike { Key = key, Owner = p.Id, T = 0, Salvos = salvos });
            Traps[key] = new Trap { DefId = "artillery", X = x, Y = y, Z = z, Team = side, Owner = p.Id, Hp = Math.Ceiling(salvos[salvos.Count - 1].At) };
            Announced.Add(new StreakFxMessage { kind = "artillery", team = side, name = p.Name, x = x, y = y, z = z, t = ArtilleryFire.Warn });
            return true;
        }

        private bool DropCall(StreakPlayer p, string side, double x, double z, SpecialPick pick)
        {
            if (JsMath.Hypot(x - p.X, z - p.Z) > SpecialDropRange)
            {
                Reject($"Chỗ thả quá xa (tối đa {SpecialDropRange} m).");
                return false;
            }
            (double X, double Y, double Z)? spot = Airdrop.Clear(_map, x, z)
                ? (x, _map.World.HeightAt(x, z), z)
                : Airdrop.Spot(_map, x, z, SpecialDropSearch, _random);
            if (spot == null)
            {
                Reject("Không có chỗ trống để thả dù ở đó.");
                return false;
            }
            var s = spot.Value;
            if (_airdrops.DropAt("battle", s.X, s.Y, s.Z, StreakTable.SpecialLoot(pick)) == null) return false;
            Announced.Add(new StreakFxMessage { kind = "airdrop", team = side, name = p.Name, x = s.X, y = s.Y, z = s.Z, t = 0 });
            return true;
        }

        /// <summary>Thùng chi viện: chấm xa nhất chừng này mét; chỗ không trống tìm trong SpecialDropSearch (streaks.ts SPECIAL_DROP).</summary>
        public const double SpecialDropRange = 320;
        public const double SpecialDropSearch = 30;

        /// <summary>Một khung: UAV đếm ngược, mưa pháo báo rít và nổ (TS: tick, tickStrikes).</summary>
        public void Tick(double dt)
        {
            var keep = new List<(string Key, string Team, double Left)>();
            foreach (var u in Uavs)
            {
                double left = AirStreaks.UavLeft(u.Left, dt);
                Traps.TryGetValue(u.Key, out var t);
                if (!AirStreaks.UavAlive(left) || t == null)
                {
                    Traps.Remove(u.Key);
                    continue;
                }
                t.Hp = AirStreaks.UavShown(left);
                keep.Add((u.Key, u.Team, left));
            }
            Uavs.Clear();
            Uavs.AddRange(keep);
            TickStrikes(dt);
        }

        private void TickStrikes(double dt)
        {
            var keep = new List<Strike>();
            foreach (var st in Strikes)
            {
                st.T += dt;
                foreach (var sv in st.Salvos)
                {
                    if (!sv.Warned && st.T >= sv.At - ArtilleryFire.Whistle)
                    {
                        sv.Warned = true;
                        var p0 = sv.Pts[0];
                        Announced.Add(new StreakFxMessage { kind = "salvo", team = "", name = "", x = p0[0], y = p0[1], z = p0[2], t = Math.Max(0, sv.At - st.T), pts = sv.Pts.ToArray() });
                    }
                }
                while (st.Salvos.Count > 0 && st.T >= st.Salvos[0].At)
                {
                    var sv = st.Salvos[0];
                    st.Salvos.RemoveAt(0);
                    foreach (var p in sv.Pts) Explosions.Add(new Explosion(p[0], p[1], p[2], st.Owner, ArtilleryFire.Radius, ArtilleryFire.Damage, "artillery"));
                }
                Traps.TryGetValue(st.Key, out var t);
                if (st.Salvos.Count == 0 || t == null)
                {
                    Traps.Remove(st.Key);
                    continue;
                }
                t.Hp = Math.Ceiling(st.Salvos[st.Salvos.Count - 1].At - st.T);
                keep.Add(st);
            }
            Strikes.Clear();
            Strikes.AddRange(keep);
        }
    }
}
