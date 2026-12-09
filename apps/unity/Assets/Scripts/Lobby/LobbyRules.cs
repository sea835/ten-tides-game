using System;
using TenTides.Core.Gadgets;
using TenTides.Core.Protocol;
using TenTides.Localization;

namespace TenTides.Lobby
{
    public enum LobbyScreen
    {
        None = 0,
        Entry = 1,
        Room = 2,
    }

    /// <summary>
    /// Luật thuần của sảnh (không UnityEngine): kiểm tên, hiện/ẩn màn, quyền chủ phòng, khoảng số máy và vé, chữ hiển thị.
    /// Gói gửi server dựng ở đây; LobbyView kiểm bằng MessageValidator trước khi Send.
    /// </summary>
    public static class LobbyRules
    {
        public const int MaxNameLength = 20;
        public const string PhaseLobby = "lobby";
        public const string ModeSolo = "solo";
        public const string ModeSquad = "squad";
        public const string ModeWar = "war";
        public const string ModeNaval = "naval";

        // Theo packages/protocol: MIN_BATTLE_BOTS 10, MAX_BATTLE_BOTS 100, WAR_MAX_PER_SIDE 50, vé 150–500 (mặc định 300).
        public const int MinBattleBots = 10;
        public const int MaxBattleBots = 100;
        public const int WarMaxPerSide = 50;
        public const int WarTicketsMin = 150;
        public const int WarTicketsMax = 500;
        public const int WarTicketsDefault = 300;

        public static readonly string[] Modes = BattleSettingsMessage.ModeValues.All;
        public static readonly string[] Weathers = BattleSettingsMessage.WeatherValues.All;
        public static readonly string[] Times = BattleSettingsMessage.TimeValues.All;

        /// <summary>Tên bản đồ chiến trường theo packages/content (WAR_MAP_LIST), thứ tự như WarMaps.Ids.</summary>
        public static readonly string[] MapIds = { "frontier", "dienbien", "normandy", "verdun", "stalingrad", "alamein", "phadin" };

        public static bool TryNormalizeName(string raw, out string name)
        {
            name = (raw ?? "").Trim();
            return name.Length >= 1 && name.Length <= MaxNameLength;
        }

        /// <summary>Màn nào hiện. Đang tự nối lại thì nhường cho trạng thái kết nối của MatchFlow.</summary>
        public static LobbyScreen ScreenFor(bool inRoom, bool busy, bool resuming, bool hasState, string phase)
        {
            if (resuming)
            {
                return LobbyScreen.None;
            }

            if (busy || !inRoom)
            {
                return LobbyScreen.Entry;
            }

            return hasState && phase == PhaseLobby ? LobbyScreen.Room : LobbyScreen.None;
        }

        public static bool IsHost(string hostId, string myId) => !string.IsNullOrEmpty(myId) && hostId == myId;

        /// <summary>Chủ phòng mới bật được nút Bắt đầu và chỉnh cấu hình, và chỉ ở sảnh.</summary>
        public static bool CanStart(bool isHost, string phase) => isHost && phase == PhaseLobby;

        public static int BotMin(string mode) => mode == ModeWar ? MinBattleBots / 2 : MinBattleBots;

        public static int BotMax(string mode) => mode == ModeWar ? WarMaxPerSide : MaxBattleBots;

        public static int ClampBots(string mode, int n) => Math.Clamp(n, BotMin(mode), BotMax(mode));

        public static int ClampTickets(int n) => Math.Clamp(n, WarTicketsMin, WarTicketsMax);

        public static string ModeTitle(string mode)
        {
            switch (mode)
            {
                case ModeSolo: return Loc.Tr("Sinh tồn sa trường");
                case ModeSquad: return Loc.Tr("Chỉ huy tiểu đội");
                case ModeWar: return Loc.Tr("Đại chiến 50v50");
                case ModeNaval: return Loc.Tr("Hải chiến 3v3");
                default: return mode ?? "";
            }
        }

        public static string WeatherName(string weather)
        {
            switch (weather)
            {
                case "random": return Loc.Tr("Ngẫu nhiên");
                case "sunny": return Loc.Tr("Nắng");
                case "cloudy": return Loc.Tr("Nhiều mây");
                case "rain": return Loc.Tr("Mưa");
                case "fog": return Loc.Tr("Sương mù");
                case "storm": return Loc.Tr("Bão");
                case "snow": return Loc.Tr("Tuyết");
                default: return weather ?? "";
            }
        }

        public static string TimeName(string time)
        {
            switch (time)
            {
                case "random": return Loc.Tr("Ngẫu nhiên");
                case "dawn": return Loc.Tr("Bình minh");
                case "day": return Loc.Tr("Ban ngày");
                case "dusk": return Loc.Tr("Hoàng hôn");
                case "night": return Loc.Tr("Ban đêm");
                default: return time ?? "";
            }
        }

        public static string MapName(string id)
        {
            switch (id)
            {
                case "frontier": return Loc.Tr("Tiền Tuyến Sông Xanh");
                case "dienbien": return Loc.Tr("Lòng Chảo Điện Biên");
                case "normandy": return Loc.Tr("Bãi Omaha");
                case "verdun": return Loc.Tr("Địa Ngục Verdun");
                case "stalingrad": return Loc.Tr("Thành Phố Stalingrad");
                case "alamein": return Loc.Tr("Sa Mạc El Alamein");
                case "phadin": return Loc.Tr("Sống Núi Pha Đin");
                default: return id ?? "";
            }
        }

        public static string SideName(string team)
        {
            if (team == "blue") return Loc.Tr("Phe Xanh");
            if (team == "red") return Loc.Tr("Phe Đỏ");
            return "";
        }

        public static string ClassName(string cls)
        {
            string name = ClassCatalog.Get(cls)?.Name;
            return name != null ? Loc.Tr(name) : cls ?? "";
        }

        /// <summary>Lỗi vào phòng thành câu dễ hiểu (như describeJoinError bên web).</summary>
        public static string ErrorText(string message) => ErrorText(null, message);

        /// <summary>
        /// Như <see cref="ErrorText(string)"/> nhưng ưu tiên mã lỗi server (<c>room.kicked</c>, ... xem <c>JoinErrorText</c>): có mã và bảng có khoá
        /// <c>server.&lt;code&gt;</c> thì dùng chuỗi đó. Không có mã thì xét message như cũ; message tiếng Việt của server được dịch qua bảng vi→en.
        /// </summary>
        public static string ErrorText(string code, string message)
        {
            string coded = TenTides.Net.JoinErrorText.Resolve(code);
            if (coded != null) return coded;
            string m = message ?? "";
            if (Has(m, "not found", "invalid")) return Loc.Tr("Không tìm thấy phòng với mã này.");
            if (Has(m, "full", "locked")) return Loc.Tr("Phòng đã đủ người hoặc ván đã bắt đầu.");
            if (Has(m, "connect", "network", "refused", "timed out", "timeout")) return Loc.Tr("Không kết nối được tới server. Server đã chạy chưa?");
            return string.IsNullOrEmpty(m) ? Loc.Tr("Có lỗi, thử lại sau.") : Loc.Tr(m);
        }

        // Gói cấu hình: chỉ đặt đúng một trường, như CommandCenter bên web (server giữ các trường còn lại).
        public static BattleSettingsMessage ModeMessage(string mode) => new BattleSettingsMessage { mode = mode };

        public static BattleSettingsMessage BotsMessage(string mode, int bots) => new BattleSettingsMessage { bots = ClampBots(mode, bots) };

        public static BattleSettingsMessage TicketsMessage(int tickets) => new BattleSettingsMessage { tickets = ClampTickets(tickets) };

        public static BattleSettingsMessage WeatherMessage(string weather) => new BattleSettingsMessage { weather = weather };

        public static BattleSettingsMessage TimeMessage(string time) => new BattleSettingsMessage { time = time };

        public static BattleSettingsMessage VehiclesMessage(bool on) => new BattleSettingsMessage { vehicles = on };

        public static BattleSettingsMessage MapMessage(string map) => new BattleSettingsMessage { map = map };

        public static PickSideMessage SideMessage(string side) => new PickSideMessage { side = side };

        public static PickClassMessage ClassMessage(string cls) => new PickClassMessage { cls = cls };

        private static bool Has(string text, params string[] needles)
        {
            foreach (string n in needles)
            {
                if (text.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
