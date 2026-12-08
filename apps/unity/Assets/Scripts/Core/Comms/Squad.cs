// Đội (chế độ Đồng đội): ô 1–5 theo vai, số máy, chia đội máy, đội trưởng, nhập vào máy cùng đội (hồi sinh).
// TS: packages/content/src/squad.ts dòng 242, 259–282 (SQUAD_BOTS, SQUAD_ROLES, squadSlots);
// apps/server/src/battle/bots.ts dòng 393–411 (buildSquads), 656–670 (leaderOf, updateLeaders);
// apps/server/src/battle/BattleRoom.ts dòng 828 (số máy), 959–972 (squadSlotBot, possess).
using System;
using System.Collections.Generic;
using System.Linq;

namespace TenTides.Core.Comms
{
    /// <summary>Một máy được chia: id, đội, vai (đội trưởng là "leader").</summary>
    public sealed class PlannedBot
    {
        public string Id = "";
        public string Team = "";
        public string Role = "";
    }

    public static class Squad
    {
        /// <summary>Mỗi người chơi được chừng này máy đi theo (squad.ts dòng 242).</summary>
        public const int SquadBots = 5;
        /// <summary>Trần số máy trong phòng (protocol/index.ts dòng 1029).</summary>
        public const int MaxBattleBots = 100;
        /// <summary>Vai của 5 máy đi theo một người, theo thứ tự ô 1–5 (squad.ts dòng 259).</summary>
        public static readonly string[] Roles = { "rifle", "sniper", "tanker", "support", "antitank" };
        /// <summary>Vai trò của một đội máy 6 người: đội trưởng rồi năm vai trên (bots.ts dòng 409).</summary>
        public const int MachineSquadSize = 6;

        /// <summary>Số trong id máy ("bot17" → 17), không có chữ số thì 0 (squad.ts dòng 268: Number(…) || 0).</summary>
        public static int NumOf(string id)
        {
            var digits = new string(id.Where(char.IsDigit).ToArray());
            return digits.Length == 0 ? 0 : int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Ô 1–5 của các máy trong đội (squadSlots, squad.ts dòng 266–282): máy đúng vai vào ô vai; máy trùng vai (hoặc vai lạ)
        /// lấp ô trống còn lại theo số hiệu. Sắp theo số hiệu bằng sắp xếp ổn định (như Array.sort của JS). Ô trống là null.
        /// </summary>
        public static string[] Slots(IList<(string Id, string Role)> mates)
        {
            var slots = new string[Roles.Length];
            var sorted = mates.OrderBy(m => NumOf(m.Id)).ToList();
            var rest = new List<string>();
            foreach (var m in sorted)
            {
                int k = Array.IndexOf(Roles, m.Role);
                if (k >= 0 && slots[k] == null) slots[k] = m.Id;
                else rest.Add(m.Id);
            }
            foreach (var id in rest)
            {
                int k = Array.IndexOf(slots, null);
                if (k < 0) break;
                slots[k] = id;
            }
            return slots;
        }

        /// <summary>Máy ở ô `slot` (1–5) trong đội của người `id` (BattleRoom.squadSlotBot, dòng 959–966). Rỗng nếu không có.</summary>
        public static string SlotBot(CommsState s, string id, int slot)
        {
            string team = s.Player(id)?.Team ?? "";
            if (team == "" || slot < 1 || slot > Roles.Length) return "";
            var mates = new List<(string Id, string Role)>();
            foreach (var b in s.Players) if (b.Bot && b.Team == team) mates.Add((b.Id, b.Role));
            return Slots(mates)[slot - 1] ?? "";
        }

        /// <summary>
        /// Số máy của trận đồng đội (BattleRoom.ts dòng 828): ít nhất SquadBots mỗi người, trần MaxBattleBots.
        /// </summary>
        public static int BotTotal(int bots, int humans) => Math.Min(MaxBattleBots, Math.Max(bots, humans * SquadBots));

        /// <summary>
        /// Chia máy (bots.ts dòng 393–411). Mỗi người chơi (đội = id người đó, vai "leader") được SquadBots máy vai 1–5
        /// theo thứ tự Roles. Phần còn lại chia thành các đội máy "ai1", "ai2"… mỗi đội tối đa 6 máy: máy đầu là đội trưởng
        /// ("leader"), các máy sau lấy vai theo thứ tự Roles. Id máy là "bot1", "bot2"… theo thứ tự tạo.
        /// </summary>
        public static List<PlannedBot> PlanBots(IList<string> humans, int total, int perHuman = SquadBots)
        {
            var bots = new List<PlannedBot>();
            int made = 0;
            foreach (var h in humans)
            {
                for (int k = 0; k < perHuman; k++, made++)
                    bots.Add(new PlannedBot { Id = "bot" + (made + 1), Team = h, Role = Roles[k % Roles.Length] });
            }
            int squad = 0;
            while (made < total)
            {
                squad++;
                string team = "ai" + squad;
                int size = Math.Min(MachineSquadSize, total - made);
                for (int k = 0; k < size; k++, made++)
                    bots.Add(new PlannedBot { Id = "bot" + (made + 1), Team = team, Role = k == 0 ? "leader" : Roles[(k - 1) % Roles.Length] });
            }
            return bots;
        }

        /// <summary>
        /// Thứ hạng làm đội trưởng (bots.ts dòng 668): người chơi trước, rồi máy đội trưởng, máy thường, xe tăng (nhỏ hơn
        /// là trước), trong mỗi bậc số hiệu nhỏ hơn thắng.
        /// </summary>
        public static double LeaderRank(CommsPlayer q) =>
            (!q.Bot ? 0 : q.Role == "leader" ? 1 : q.Vehicle != "" ? 3 : 2) * 1000 + NumOf(q.Id);

        /// <summary>
        /// Đội trưởng của từng đội (bots.ts dòng 660–670): chỉ người còn sống, có đội. Khi bằng hạng thì người đến trước giữ.
        /// Trả về đội → id đội trưởng.
        /// </summary>
        public static Dictionary<string, string> Leaders(CommsState s)
        {
            var lead = new Dictionary<string, string>();
            foreach (var p in s.Players)
            {
                if (p.Team == "" || !p.Alive) continue;
                string cur = lead.TryGetValue(p.Team, out var c) ? c : null;
                var curP = cur != null ? s.Player(cur) : null;
                if (curP == null || LeaderRank(p) < LeaderRank(curP)) lead[p.Team] = p.Id;
            }
            return lead;
        }

        /// <summary>
        /// Đã gục thì nhập được vào máy còn sống cùng đội không (BattleRoom.possess, dòng 968–972): người đó đã gục và không
        /// phải máy, có đội; máy đó là máy, còn sống, cùng đội; đang đánh; và không phải chiến trường (có hồi sinh riêng).
        /// </summary>
        public static bool CanPossess(CommsPlayer me, CommsPlayer bot, bool fighting, string battleMode) =>
            me != null && bot != null && !me.Alive && !me.Bot && me.Team != "" && bot.Bot && bot.Alive && bot.Team == me.Team && fighting && battleMode != "war";
    }
}
