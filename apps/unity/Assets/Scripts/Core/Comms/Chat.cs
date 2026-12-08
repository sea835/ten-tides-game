// Chat trong trận và sảnh: độ dài (zod trim + 1…200 ký tự), nhịp (700 ms mỗi người), và phòng nghe (sảnh, quanh lửa ban
// đêm, hồn ma). TS: packages/protocol/src/index.ts dòng 963–967 (CHAT_MAX_LENGTH, ChatMessage); apps/server/src/IslandRoom.ts
// dòng 386–404 (onMessage chat), 777–785 (chatRoute); apps/server/src/battle/BattleRoom.ts dòng 624–632 (chat trận: cả phòng).
// Không có bộ lọc từ cấm nào trong server hay client (đã tìm, không có): không port.
using System.Collections.Generic;
using TenTides.Core.Protocol;

namespace TenTides.Core.Comms
{
    public sealed class ChatRoute
    {
        public string Channel = "";
        public List<string> To = new List<string>();
    }

    public static class ChatRules
    {
        /// <summary>Tin nhắn có hợp lệ không (zod ChatMessage đã sinh trong Validate.g.cs: trim rồi 1…200 ký tự).</summary>
        public static bool IsValid(string text) => MessageValidator.Validate(new ChatMessage { text = text }) == null;

        /// <summary>Nội dung sau khi cắt khoảng trắng (zod .trim(), đúng bộ khoảng trắng JS).</summary>
        public static string Trimmed(string text) => WireUtil.JsTrim(text);

        /// <summary>
        /// Nhịp chat (IslandRoom.ts 398, BattleRoom.ts 629): chưa từng nói (lastAt = 0) hoặc đã qua ChatMinIntervalMs thì được.
        /// Giờ tính bằng ms.
        /// </summary>
        public static bool RateOk(double now, double lastAt) => !(now - lastAt < CommsRules.ChatMinIntervalMs);

        /// <summary>
        /// Phòng nghe ở sảnh và đêm trại (IslandRoom.chatRoute, dòng 777–785). Sảnh: cả phòng, kênh "room". Ban ngày / ngoài
        /// trại: không ai nghe (null). Hồn ma (đã gục) nói với hồn ma (kênh "ghost"). Đêm: người còn sống trong trại nói với
        /// nhau và hồn ma (kênh "camp"). `gamePlayers`: (id, sống) theo thứ tự; `campers`: người ngủ trong trại; `allIds`:
        /// mọi người trong sảnh.
        /// </summary>
        public static ChatRoute Route(string phase, string sender, IList<(string Id, bool Alive)> gamePlayers, IList<string> campers, IList<string> allIds)
        {
            if (phase == "lobby") return new ChatRoute { Channel = "room", To = new List<string>(allIds) };
            var ghosts = new List<string>();
            foreach (var p in gamePlayers) if (!p.Alive) ghosts.Add(p.Id);
            if (ghosts.Contains(sender)) return new ChatRoute { Channel = "ghost", To = ghosts };
            if (phase != "night") return null;
            var aliveCampers = new List<string>();
            foreach (var c in campers)
            {
                foreach (var p in gamePlayers) if (p.Id == c && p.Alive) aliveCampers.Add(c);
            }
            if (!aliveCampers.Contains(sender)) return null;
            var to = new List<string>(aliveCampers);
            to.AddRange(ghosts);
            return new ChatRoute { Channel = "camp", To = to };
        }
    }
}
