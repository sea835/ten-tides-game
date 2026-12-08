// Liên lạc trong đội (đánh dấu, bộ đàm, chat, killcam, xem trận, đội): hằng số và bảng chữ.
// Nguồn: packages/protocol/src/index.ts (PING_*, RADIO_*, CHAT_*), apps/server/src/battle/comms.ts (PING_TARGET_SLACK,
// PING_BURST, FLAG_NEAR, ack 1,5 s), apps/client/src/game/battle/comms.ts (PING_HOLD_MS, MAX_PINGS, MARKER_POOL, FEED).
using System.Collections.Generic;

namespace TenTides.Core.Comms
{
    public static class CommsRules
    {
        /// <summary>Người bị đánh dấu "địch" phải ở gần chỗ đánh dấu chừng này mét (comms.ts dòng 24).</summary>
        public const double PingTargetSlack = 6;
        /// <summary>Chống spam: tối đa PingBurstCount dấu trong PingBurstMs (comms.ts dòng 26).</summary>
        public const int PingBurstCount = 5;
        public const double PingBurstMs = 5000;
        /// <summary>Câu tấn công / phòng thủ gắn tên cứ điểm trong tầm này (comms.ts dòng 28).</summary>
        public const double FlagNear = 140;
        /// <summary>Dấu đồ: món phải nằm trong tầm này (protocol/index.ts dòng 1149).</summary>
        public const double PingLootSlack = 3;
        /// <summary>Mỗi người một dấu / khoảng này (ms), không xa hơn PingMaxDistance (protocol dòng 1154–1155).</summary>
        public const double PingMinIntervalMs = 500;
        public const double PingMaxDistance = 450;
        /// <summary>Bộ đàm: mỗi người một câu / khoảng này (ms) (protocol dòng 1176).</summary>
        public const double RadioMinIntervalMs = 1000;
        /// <summary>"Rõ" của máy trong đội: không quá một lần / 1,5 s mỗi đội (comms.ts dòng 142).</summary>
        public const double AckIntervalMs = 1500;
        /// <summary>Bảng tin bộ đàm giữ 4 dòng cũ (comms.ts dòng 163, slice(-4)).</summary>
        public const int RadioFeedKeep = 4;
        /// <summary>Đồng bộ với content island.ts dòng 10 (MAP_HALF_SIZE).</summary>
        public const double MapHalf = 240;

        /// <summary>Chat: khoảng cách tối thiểu giữa hai tin của một người (protocol dòng 963–964; IslandRoom.ts 398, BattleRoom.ts 629).</summary>
        public const double ChatMinIntervalMs = 700;
        /// <summary>Lùi lịch sử tư thế của lag comp (lagComp.ts dòng 16): trần tua lại của máy chủ.</summary>
        public const double LagMaxRewind = 0.6;

        // Phía client (đọc từ tay người chơi).
        /// <summary>Giữ chuột giữa lâu hơn chừng này (ms) thì mở vòng chọn (client comms.ts dòng 91).</summary>
        public const double PingHoldMs = 220;
        /// <summary>Bấm đúp trong khoảng này (ms) là dấu nguy hiểm (CommsWorld.tsx dòng 21).</summary>
        public const double DoubleMs = 260;
        /// <summary>Tia dò dấu dài tới đâu (CommsWorld.tsx dòng 22).</summary>
        public const double PingRange = 400;
        /// <summary>Chuột đi chừng này điểm ảnh khỏi tâm mới chọn ô (CommsWorld.tsx dòng 24; CommsHud.tsx dòng 18).</summary>
        public const double WheelDead = 24;
        /// <summary>Chuột trong vòng chọn bị kẹp trong bán kính này (CommsWorld.tsx dòng 199; CommsHud.tsx dòng 63).</summary>
        public const double LookClamp = 120;
        /// <summary>Dòng bộ đàm hiện bao lâu (ms) (CommsHud.tsx dòng 16).</summary>
        public const double FeedMs = 9000;
        /// <summary>Tối đa chừng này dấu cùng lúc; mỗi dấu một ô (client comms.ts dòng 29, 33).</summary>
        public const int MaxPings = 12;
        public const int MarkerPool = 16;

        /// <summary>Thứ tự kind dấu (protocol dòng 1145).</summary>
        public static readonly string[] PingKinds = { "spot", "enemy", "danger", "loot", "attack", "defend", "coming", "armor", "seen", "careful" };
        /// <summary>Các ô vòng chọn dấu, theo chiều kim đồng hồ từ trên (protocol dòng 1147).</summary>
        public static readonly string[] PingWheel = { "attack", "defend", "coming", "armor", "seen", "careful" };
        /// <summary>Câu bộ đàm trong protocol (dòng 1174).</summary>
        public static readonly string[] RadioLines = { "help", "ammo", "medic", "attack", "defend", "ack", "retreat", "thanks" };
        /// <summary>Tám câu trên vòng khẩu lệnh, theo chiều kim đồng hồ từ trên (client comms.ts dòng 127).</summary>
        public static readonly string[] RadioWheel = { "help", "ammo", "medic", "attack", "ack", "defend", "retreat", "thanks" };

        /// <summary>Chữ trên ô dấu (client comms.ts dòng 37–49).</summary>
        public static readonly Dictionary<string, string> PingLabel = new Dictionary<string, string>
        {
            ["spot"] = "Di chuyển tới đây!",
            ["enemy"] = "Phát hiện địch!",
            ["danger"] = "Nguy hiểm!",
            ["spotted"] = "Trinh sát",
            ["loot"] = "Ở đây có đồ!",
            ["attack"] = "Tấn công",
            ["defend"] = "Phòng thủ",
            ["coming"] = "Đang tới",
            ["armor"] = "Cần giáp",
            ["seen"] = "Nhìn thấy địch",
            ["careful"] = "Cẩn thận",
        };

        /// <summary>Chữ của từng câu bộ đàm (client comms.ts dòng 128–137).</summary>
        public static readonly Dictionary<string, string> RadioText = new Dictionary<string, string>
        {
            ["help"] = "Cần hỗ trợ",
            ["ammo"] = "Cần đạn",
            ["medic"] = "Cần y tế",
            ["attack"] = "Tấn công cứ điểm",
            ["defend"] = "Phòng thủ cứ điểm",
            ["ack"] = "Rõ / Đã hiểu",
            ["retreat"] = "Rút lui",
            ["thanks"] = "Cảm ơn",
        };

        /// <summary>Thời gian sống của dấu theo loại (ms) (protocol dòng 1157).</summary>
        public static double PingTtl(string kind)
        {
            switch (kind)
            {
                case "spot": return 8000;
                case "enemy": return 6000;
                case "danger": return 8000;
                case "spotted": return 15000;
                case "loot": return 12000;
                case "attack": return 10000;
                case "defend": return 10000;
                case "coming": return 8000;
                case "armor": return 10000;
                case "seen": return 8000;
                case "careful": return 8000;
                default: return 0;
            }
        }
    }
}
