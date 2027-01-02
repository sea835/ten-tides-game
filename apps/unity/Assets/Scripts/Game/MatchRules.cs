// Luật thuần của vòng đời trận (không UnityEngine): chọn màn hình theo phase, sắp bảng điểm, chữ hiển thị, vai trò hồi sinh.
// Bám apps/client/src/game/battle (BattleHud.tsx DeathAndWin/Scoreboard, WarHud.tsx Deploy) và packages/content/classes.ts.
using System;
using System.Collections.Generic;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;
using TenTides.Net.Schema;
using TenTides.Localization;

namespace TenTides.Game
{
    public enum MatchScreen
    {
        Connecting = 0,
        Disconnected = 1,
        Lobby = 2,
        Playing = 3,
        Deploy = 4,
        Dead = 5,
        Summary = 6,
    }

    public struct ScoreRow
    {
        public string Id;
        public string Name;
        public string Team;
        public int Kills;
        public bool Alive;
        public bool Bot;
        public bool IsMe;
        public string ClassName;
    }

    public static class MatchRules
    {
        public const string PhaseLobby = "lobby";
        public const string PhasePrep = "prep";
        public const string PhaseBattle = "battle";
        public const string PhaseEnded = "ended";
        public const string ModeSolo = "solo";
        public const string ModeWar = "war";
        public const string ModeNaval = "naval";
        public const string TeamBlue = "blue";
        public const string TeamRed = "red";

        /// <summary>Vai trò hồi sinh (RespawnMessage.role) theo thứ tự nút 1–5 của màn Deploy web (WarHud.tsx ROLE_LIST).</summary>
        public static readonly string[] RoleIds = { "rifle", "sniper", "support", "antitank", "tanker" };

        private static readonly Comparison<ScoreRow> RowOrder = CompareRows;

        public static bool IsFighting(string phase) => phase == PhasePrep || phase == PhaseBattle;

        /// <summary>Màn đang hiện, theo trạng thái kết nối, phase của phòng và nhân vật của mình.</summary>
        public static MatchScreen ResolveScreen(bool connected, bool leftByUser, string phase, bool hasMe, bool alive, string battleMode)
        {
            if (!connected) return leftByUser ? MatchScreen.Disconnected : MatchScreen.Connecting;
            if (phase == PhaseEnded) return MatchScreen.Summary;
            if (!IsFighting(phase)) return MatchScreen.Lobby;
            if (!hasMe) return MatchScreen.Connecting;
            if (alive) return MatchScreen.Playing;
            return battleMode == ModeWar ? MatchScreen.Deploy : MatchScreen.Dead;
        }

        /// <summary>Đang điều khiển nhân vật: khóa chuột, nhận phím đi và bắn. Tạm dừng thì không.</summary>
        public static bool IsGameplay(MatchScreen screen, bool pauseOpen) => screen == MatchScreen.Playing && !pauseOpen;

        /// <summary>Esc chỉ mở tạm dừng khi đang trong trận (sảnh và tổng kết không có).</summary>
        public static bool CanPause(MatchScreen screen) =>
            screen == MatchScreen.Playing || screen == MatchScreen.Deploy || screen == MatchScreen.Dead;

        /// <summary>Chỗ hồi sinh sẽ xin: chỗ người chơi đã chọn khi còn mở, không thì chỗ server gợi ý (gần mặt trận nhất).</summary>
        public static string EffectiveSpawn(SpawnOptionsMessage m, string chosen)
        {
            if (m?.options == null) return "hq";
            foreach (SpawnOptionsMessage.OptionsItem o in m.options)
            {
                if (o.at == chosen && string.IsNullOrEmpty(o.why)) return chosen;
            }

            return string.IsNullOrEmpty(m.pick) ? "hq" : m.pick;
        }

        /// <summary>Phím ← →: sang chỗ đang mở kế tiếp theo hướng `step` (±1), vòng lại đầu.</summary>
        public static string CycleSpawn(SpawnOptionsMessage m, string current, int step)
        {
            if (m?.options == null || m.options.Length == 0) return current;
            int n = m.options.Length;
            int at = Array.FindIndex(m.options, o => o.at == current);
            if (at < 0) at = 0;
            for (int k = 1; k <= n; k++)
            {
                SpawnOptionsMessage.OptionsItem o = m.options[((at + step * k) % n + n) % n];
                if (string.IsNullOrEmpty(o.why)) return o.at;
            }

            return current;
        }

        /// <summary>Lý do một chỗ hồi sinh đang đóng (SpawnWhy của server).</summary>
        public static string SpawnWhyText(string why)
        {
            switch (why)
            {
                case "owner": return Loc.Tr("Chưa chiếm");
                case "contested": return Loc.Tr("Đang tranh chấp");
                case "enemy": return Loc.Tr("Địch ở gần");
                case "fire": return Loc.Tr("Đồng đội đang bị bắn");
                case "none": return Loc.Tr("Không còn đồng đội");
                case "blocked": return Loc.Tr("Không có chỗ đứng");
                default: return "";
            }
        }

        /// <summary>Vai trò mặc định khi mở màn Deploy: lớp đã chọn ở sảnh (web: isSoldierClass → ROLE_LIST).</summary>
        public static string RoleForClass(string cls)
        {
            switch (cls)
            {
                case "recon": return "sniper";
                case "support": return "support";
                case "engineer": return "antitank";
                default: return "rifle";
            }
        }

        public static string RoleName(string role) =>
            role == "tanker" ? Loc.Tr("Lái tăng") : ClassName(ClassCatalog.ClassOfRole(role));

        public static string RoleInfo(string role) =>
            role == "tanker"
                ? Loc.Tr("Lên xe tăng trống ở căn cứ · mỏ lết, mìn chống tăng")
                : Loc.Tr(ClassCatalog.Get(ClassCatalog.ClassOfRole(role))?.Info) ?? "";

        public static string ClassName(string cls) => Loc.Tr(ClassCatalog.Get(cls)?.Name) ?? "";

        /// <summary>Chữ cái ký hiệu lớp trên thanh đội hình (web SquadHud: A, R, S, E).</summary>
        public static string RoleTag(string cls)
        {
            switch (cls)
            {
                case "assault": return "A";
                case "recon": return "R";
                case "support": return "S";
                case "engineer": return "E";
                default: return "";
            }
        }

        public static string SideName(string team)
        {
            if (team == TeamBlue) return Loc.Tr("Phe Xanh");
            if (team == TeamRed) return Loc.Tr("Phe Đỏ");
            return "";
        }

        public static string ModeName(string mode)
        {
            switch (mode)
            {
                case ModeSolo: return "Solo";
                case ModeWar: return Loc.Tr("Chiến trường 50 vs 50");
                case "squad": return Loc.Tr("Đồng đội");
                case "naval": return Loc.Tr("Hải chiến");
                default: return mode ?? "";
            }
        }

        public static string KillsText(int kills) => Loc.Tr("{0} hạ gục", kills);

        public static string StatusText(bool alive) => alive ? Loc.Tr("còn sống") : Loc.Tr("đã gục");

        /// <summary>Bảng điểm: đội xanh, đội đỏ, rồi còn sống trước, nhiều hạ gục trước, cuối cùng theo tên.</summary>
        public static void BuildScoreRows(IslandState s, string myId, List<ScoreRow> dest)
        {
            dest.Clear();
            if (s?.players == null) return;
            bool team = s.battleMode != ModeSolo;
            foreach (KeyValuePair<string, PlayerState> kv in s.players)
            {
                PlayerState p = kv.Value;
                if (p == null) continue;
                dest.Add(new ScoreRow
                {
                    Id = kv.Key,
                    Name = p.name ?? "",
                    Team = p.team ?? "",
                    Kills = p.kills,
                    Alive = p.alive,
                    Bot = p.bot,
                    IsMe = kv.Key == myId,
                    ClassName = team && p.gear != null ? ClassName(p.gear.cls) : "",
                });
            }

            dest.Sort(RowOrder);
        }

        private static int TeamOrder(string team)
        {
            if (team == TeamBlue) return 0;
            if (team == TeamRed) return 1;
            return 2;
        }

        private static int CompareRows(ScoreRow a, ScoreRow b)
        {
            int c = TeamOrder(a.Team).CompareTo(TeamOrder(b.Team));
            if (c != 0) return c;
            c = b.Alive.CompareTo(a.Alive);
            if (c != 0) return c;
            c = b.Kills.CompareTo(a.Kills);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Name, b.Name);
        }

        /// <summary>Dòng chữ người thắng trên màn tổng kết (phe, hoặc tên người; rỗng là không ai sống sót).</summary>
        public static string WinnerText(string winner, Func<string, string> nameOf)
        {
            if (string.IsNullOrEmpty(winner)) return Loc.Tr("Không ai sống sót");
            if (winner == TeamBlue || winner == TeamRed) return Loc.Tr("{0} chiến thắng", SideName(winner));
            return Loc.Tr("{0} chiến thắng", nameOf?.Invoke(winner) ?? winner);
        }

        public static string MvpKindText(string kind)
        {
            switch (kind)
            {
                case "kills": return Loc.Tr("Hạ gục nhiều nhất");
                case "captures": return Loc.Tr("Chiếm cứ điểm nhiều nhất");
                case "support": return Loc.Tr("Hỗ trợ nhiều nhất");
                default: return kind ?? "";
            }
        }

        /// <summary>Vết thương/sự kiện của vũ khí trên bảng kill feed: súng theo tên trong bảng, còn lại theo mã (web WEAPON).</summary>
        public static string SpecialWeaponLabel(string weaponId)
        {
            switch (weaponId)
            {
                case "zone": return Loc.Tr("vùng độc");
                case "mine": return Loc.Tr("mìn");
                case "frag": return Loc.Tr("lựu đạn");
                case "tank": return Loc.Tr("pháo xe tăng");
                case "fueltank": return Loc.Tr("bồn nhiên liệu");
                case "jetbomb": return Loc.Tr("bom máy bay");
                case "jetmissile": return Loc.Tr("tên lửa máy bay");
                case "jetcannon": return Loc.Tr("pháo máy bay");
                default: return null;
            }
        }
    }
}
