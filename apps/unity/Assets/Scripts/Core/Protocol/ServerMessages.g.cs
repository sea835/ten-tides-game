// Sinh bởi scripts/unity/serverMessages.ts (pnpm messages:unity:server) từ packages/protocol và apps/server/src. Đừng sửa tay: sửa nguồn rồi chạy lại.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Protocol
{
    /// <summary>Tên message server → client (packages/protocol: Messages, VoiceMessages, SurvivalMessages).</summary>
    public static class ServerMessageNames
    {
        public const string AirFx = "airFx";
        public const string Bag = "bag";
        public const string Boom = "boom";
        public const string Chat = "chat";
        public const string Collapse = "collapse";
        public const string Correct = "correct";
        public const string Encounter = "encounter";
        public const string Flag = "flag";
        public const string Fx = "fx";
        public const string Hit = "hit";
        public const string Hurt = "hurt";
        public const string Knock = "knock";
        public const string MatchSummary = "matchSummary";
        public const string MineClick = "mineClick";
        public const string MortarFx = "mortarFx";
        public const string MyMines = "myMines";
        public const string NavalFx = "navalFx";
        public const string Ping = "ping";
        public const string Points = "points";
        public const string Private = "private";
        public const string Radio = "radio";
        public const string Rejected = "rejected";
        public const string Rtt = "rtt";
        public const string Shot = "shot";
        public const string SpawnOptions = "spawnOptions";
        public const string Starred = "starred";
        public const string StreakFx = "streakFx";
        public const string VehicleFx = "vehicleFx";
        public const string Signal = "voiceSignal";
        public const string Talk = "voiceTalk";
        public const string Volcano = "volcano";
        public const string Wound = "wound";
        public const string Xp = "xp";
    }

    /// <summary>Server báo mọi người hiệu ứng trên không: tên lửa vừa phóng / đang bay ("missile": vị trí hiện tại, vị trí trước đó, tốc độ — máy khác vẽ đoạn khói), tên lửa nổ / tắt ("end"), trực thăng thả pháo sáng ("flare": vị trí, vận tốc trực thăng).</summary>
    /// <remarks>Message "airFx" (Messages.airFx). Server gửi: battle/air.ts:170, battle/air.ts:258, battle/air.ts:376, battle/air.ts:384.</remarks>
    [Serializable]
    public sealed class AirFxMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>id</summary>
        public string id;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>px</summary>
        public double px;
        /// <summary>py</summary>
        public double py;
        /// <summary>pz</summary>
        public double pz;
        /// <summary>speed</summary>
        public double speed;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Flare = "flare";
            public const string Missile = "missile";
            public const string End = "end";
            public static readonly string[] All = { Flare, Missile, End };
        }
    }

    /// <summary>Server báo riêng chủ túi: đồ trong túi, mã như cửa hàng (`att:comp`, `sight:x4`), tối đa 12 món.</summary>
    /// <remarks>Message "bag" (Messages.bag). Server gửi: battle/BattleRoom.ts:2136.</remarks>
    [Serializable]
    public sealed class BagMessage
    {
        /// <summary>items</summary>
        public string[] items;
    }

    /// <summary>Payload BoomMessage.</summary>
    /// <remarks>Message "boom" (Messages.boom). Server gửi: battle/BattleRoom.ts:2030, battle/BattleRoom.ts:2041, battle/BattleRoom.ts:2072, battle/vehicles.ts:657.</remarks>
    [Serializable]
    public sealed class BoomMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Smoke = "smoke";
            public const string Frag = "frag";
            public const string Flash = "flash";
            public const string Mine = "mine";
            public const string Shell = "shell";
            public static readonly string[] All = { Smoke, Frag, Flash, Mine, Shell };
        }
    }

    /// <summary>Server chuyển tin nhắn tới đúng những người được nghe.</summary>
    /// <remarks>Message "chat" (Messages.chat). Server gửi: battle/BattleRoom.ts:720, IslandRoom.ts:404.</remarks>
    [Serializable]
    public sealed class ChatBroadcast
    {
        /// <summary>from</summary>
        public string from;
        /// <summary>name</summary>
        public string name;
        /// <summary>text</summary>
        public string text;
        /// <summary>channel</summary>
        public string channel;

        /// <summary>Giá trị hợp lệ của field Channel (union trong TS).</summary>
        public static class ChannelValues
        {
            public const string Room = "room";
            public const string Camp = "camp";
            public const string Ghost = "ghost";
            public static readonly string[] All = { Room, Camp, Ghost };
        }
    }

    /// <summary>Battleground: toà nhà sập (tâm chân nhà, bán kính, chiều cao) để vẽ bụi, gạch đổ, rung màn hình.</summary>
    /// <remarks>Message "collapse" (Messages.collapse). Server gửi: battle/destruction.ts:193.</remarks>
    [Serializable]
    public sealed class CollapseMessage
    {
        /// <summary>building</summary>
        public double building;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>r</summary>
        public double r;
        /// <summary>h</summary>
        public double h;
    }

    /// <summary>Server gửi xuống khi từ chối một vị trí: client phải dịch về đúng chỗ này.</summary>
    /// <remarks>Message "correct" (Messages.correct). Server gửi: battle/air.ts:116, battle/BattleRoom.ts:1021, battle/BattleRoom.ts:1094, battle/BattleRoom.ts:347, battle/BattleRoom.ts:737, battle/BattleRoom.ts:890, battle/jets.ts:145, battle/naval.ts:382, battle/naval.ts:428, battle/naval.ts:996, battle/vehicles.ts:233, battle/vehicles.ts:338, battle/vehicles.ts:439, battle/war.ts:429, battle/wounds.ts:297, IslandRoom.ts:180, playRoom.ts:329.</remarks>
    [Serializable]
    public sealed class CorrectMessage
    {
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>Hải chiến: chỗ trên boong tàu (toạ độ riêng của tàu): máy mình đặt theo tàu mình đang vẽ.</summary>
        public CorrectMessage.Deck deck;

        /// <summary>Payload Deck.</summary>
        /// <remarks>Lớp lồng của CorrectMessage.</remarks>
        [Serializable]
        public sealed class Deck
        {
            /// <summary>ship</summary>
            public string ship;
            /// <summary>x</summary>
            public double x;
            /// <summary>y</summary>
            public double y;
            /// <summary>z</summary>
            public double z;
        }
    }

    /// <summary>Server báo riêng cho người vừa chạm trán: tìm thấy gì, bị gì, kèm lời kể ngắn.</summary>
    /// <remarks>Message "encounter" (Messages.encounter). Server gửi: IslandRoom.ts:691, playRoom.ts:369.</remarks>
    [Serializable]
    public sealed class EncounterMessage
    {
        /// <summary>title</summary>
        public string title;
        /// <summary>text</summary>
        public string text;
        /// <summary>tone</summary>
        public string tone;
        /// <summary>effects</summary>
        public EncounterMessage.EncounterEffects effects;
        /// <summary>gained</summary>
        public string gained;

        /// <summary>Giá trị hợp lệ của field Tone (union trong TS).</summary>
        public static class ToneValues
        {
            public const string Bad = "bad";
            public const string Good = "good";
            public const string Neutral = "neutral";
            public static readonly string[] All = { Bad, Good, Neutral };
        }

        /// <summary>Hệ quả của một lần chạm trán ngoài thẻ sự kiện: nhặt easter egg, chạm điểm bất thường, sập bẫy, bị sinh vật tấn công, vuốt ve sinh vật thân thiện, đuối nước. Chỉ số cá nhân áp cho người gặp; lương thực và kho báu áp cho cả đội.</summary>
        /// <remarks>Lớp lồng của EncounterMessage.</remarks>
        [Serializable]
        public sealed class EncounterEffects
        {
            /// <summary>hp</summary>
            public double? hp;
            /// <summary>morale</summary>
            public double? morale;
            /// <summary>hunger</summary>
            public double? hunger;
            /// <summary>stamina</summary>
            public double? stamina;
            /// <summary>food</summary>
            public double? food;
            /// <summary>treasure</summary>
            public double? treasure;
            /// <summary>gainItem</summary>
            public string gainItem;
        }
    }

    /// <summary>Payload FlagPayload.</summary>
    /// <remarks>Message "flag" (Messages.flag). Server gửi: battle/BattleRoom.ts:1140 (payload suy từ mã server, không có kiểu tên).</remarks>
    [Serializable]
    public sealed class FlagPayload
    {
        /// <summary>name</summary>
        public string name;
        /// <summary>side</summary>
        public string side;

        /// <summary>Giá trị hợp lệ của field Side (union trong TS).</summary>
        public static class SideValues
        {
            public const string Blue = "blue";
            public const string Red = "red";
            public static readonly string[] All = { Blue, Red };
        }
    }

    /// <summary>Server gửi cho mọi người để vẽ hiệu ứng: trúng đòn, trượt, chặt cây, cây đổ, thú chết, ăn uống...</summary>
    /// <remarks>Message "fx" (Messages.fx). Server gửi: battle/destruction.ts:205, battle/gadgets.ts:383, IslandRoom.ts:361, IslandRoom.ts:611, IslandRoom.ts:623, IslandRoom.ts:633, IslandRoom.ts:637, IslandRoom.ts:650, playRoom.ts:197.</remarks>
    [Serializable]
    public sealed class FxMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>Tiếng kêu vui hiện lên (BỐP!, PHẬP!...) và số Máu mất.</summary>
        public string word;
        /// <summary>amount</summary>
        public double? amount;
        /// <summary>Cây đổ theo hướng này (radian), id cây.</summary>
        public double? dir;
        /// <summary>treeId</summary>
        public string treeId;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Give = "give";
            public const string Craft = "craft";
            public const string Build = "build";
            public const string Hit = "hit";
            public const string Cook = "cook";
            public const string Repair = "repair";
            public const string Chop = "chop";
            public const string Eat = "eat";
            public const string Plant = "plant";
            public const string Fell = "fell";
            public const string Miss = "miss";
            public const string Poof = "poof";
            public const string Kill = "kill";
            public const string Splash = "splash";
            public const string Shoot = "shoot";
            public const string Page = "page";
            public const string Lava = "lava";
            public const string Burn = "burn";
            public const string Drown = "drown";
            public static readonly string[] All = { Give, Craft, Build, Hit, Cook, Repair, Chop, Eat, Plant, Fell, Miss, Poof, Kill, Splash, Shoot, Page, Lava, Burn, Drown };
        }
    }

    /// <summary>Server báo riêng người bắn: trúng thân, trúng đầu, hạ gục, trúng giáp.</summary>
    /// <remarks>Message "hit" (Messages.hit). Server gửi: battle/BattleRoom.ts:1556, battle/BattleRoom.ts:1931, battle/BattleRoom.ts:2100, battle/BattleRoom.ts:289, battle/naval.ts:1103, battle/naval.ts:1537, battle/vehicles.ts:647, battle/vehicles.ts:814, battle/wounds.ts:365.</remarks>
    [Serializable]
    public sealed class HitMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>armor</summary>
        public bool armor;
        /// <summary>amount</summary>
        public double amount;
        /// <summary>Chỉ có khi `kind` là "kill": phát hạ gục trúng đầu (tiếng chuông kim loại, đầu lâu viền vàng).</summary>
        public int? head;
        /// <summary>Chỉ có khi `kind` là "kill" do phá nổ xe: số người trên xe chết theo (0 = xe trống, không tính mạng).</summary>
        public int? crew;
        /// <summary>Trúng/hạ gục đồng đội (bắn nhầm): HUD hiện dấu trúng khác, "bắn nhầm đồng đội".</summary>
        public int? friendly;
        /// <summary>Phát dao (cận chiến): client phát tiếng hạ bằng dao thay vì tiếng súng.</summary>
        public int? melee;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Kill = "kill";
            public const string Head = "head";
            public const string Body = "body";
            public static readonly string[] All = { Kill, Head, Body };
        }
    }

    /// <summary>Server báo riêng người bị trúng: từ hướng nào, mất bao nhiêu.</summary>
    /// <remarks>Message "hurt" (Messages.hurt). Server gửi: battle/BattleRoom.ts:1686.</remarks>
    [Serializable]
    public sealed class HurtMessage
    {
        /// <summary>x</summary>
        public double x;
        /// <summary>z</summary>
        public double z;
        /// <summary>amount</summary>
        public double amount;
        /// <summary>armor</summary>
        public bool armor;
        /// <summary>Phát trúng đầu (mũ chặn hay không): client dùng để giật mình/âm đầu thay vì đoán theo sát thương.</summary>
        public int? head;
    }

    /// <summary>Server gửi riêng cho người bị đánh: bị đẩy lùi theo hướng này.</summary>
    /// <remarks>Message "knock" (Messages.knock). Server gửi: battle/BattleRoom.ts:2098, IslandRoom.ts:612, IslandRoom.ts:654, playRoom.ts:263, playRoom.ts:668.</remarks>
    [Serializable]
    public sealed class KnockMessage
    {
        /// <summary>dx</summary>
        public double dx;
        /// <summary>dz</summary>
        public double dz;
        /// <summary>force</summary>
        public double force;
    }

    /// <summary>Hết trận: chế độ, bên thắng (id người, id đội hay phe), MVP từng hạng mục (thiếu là không ai đạt), bảng điểm đã xếp.</summary>
    /// <remarks>Message "matchSummary" (Messages.matchSummary). Server gửi: battle/BattleRoom.ts:1131, battle/BattleRoom.ts:1135.</remarks>
    [Serializable]
    public sealed class MatchSummaryMessage
    {
        /// <summary>mode</summary>
        public string mode;
        /// <summary>winner</summary>
        public string winner;
        /// <summary>mvp</summary>
        public MatchSummaryMessage.MvpEntry[] mvp;
        /// <summary>rows</summary>
        public MatchSummaryMessage.MatchSummaryRow[] rows;

        /// <summary>Payload MvpEntry.</summary>
        /// <remarks>Lớp lồng của MatchSummaryMessage.</remarks>
        [Serializable]
        public sealed class MvpEntry
        {
            /// <summary>kind</summary>
            public string kind;
            /// <summary>id</summary>
            public string id;
            /// <summary>value</summary>
            public double value;

            /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
            public static class KindValues
            {
                public const string Kills = "kills";
                public const string Captures = "captures";
                public const string Support = "support";
                public static readonly string[] All = { Kills, Captures, Support };
            }
        }

        /// <summary>Một dòng bảng điểm cuối trận. `support` là tiếp tế, sửa xe, hồi sinh đồng đội; `score` để xếp hạng.</summary>
        /// <remarks>Lớp lồng của MatchSummaryMessage.</remarks>
        [Serializable]
        public sealed class MatchSummaryRow
        {
            /// <summary>id</summary>
            public string id;
            /// <summary>name</summary>
            public string name;
            /// <summary>team</summary>
            public string team;
            /// <summary>bot</summary>
            public bool bot;
            /// <summary>rank</summary>
            public double rank;
            /// <summary>card</summary>
            public string card;
            /// <summary>emblem</summary>
            public string emblem;
            /// <summary>kills</summary>
            public double kills;
            /// <summary>deaths</summary>
            public double deaths;
            /// <summary>assists</summary>
            public double assists;
            /// <summary>captures</summary>
            public double captures;
            /// <summary>support</summary>
            public double support;
            /// <summary>score</summary>
            public double score;
        }
    }

    /// <summary>Payload MineClickPayload.</summary>
    /// <remarks>Message "mineClick" (Messages.mineClick). Server gửi: battle/BattleRoom.ts:2164, battle/BattleRoom.ts:2174 (payload suy từ mã server, không có kiểu tên).</remarks>
    [Serializable]
    public sealed class MineClickPayload
    {
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
    }

    /// <summary>Server báo mọi người: cối vừa bắn ("fire": đầu nòng, vận tốc ban đầu — máy khác tự vẽ quả đạn bay cầu vồng) hay đạn cối sắp rơi ("whistle": chỗ rơi dự đoán, còn `t` giây — tiếng rít cho người quanh đó).</summary>
    /// <remarks>Message "mortarFx" (Messages.mortarFx). Server gửi: battle/emplacements.ts:135, battle/emplacements.ts:218.</remarks>
    [Serializable]
    public sealed class MortarFxMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>vid</summary>
        public string vid;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>vx</summary>
        public double vx;
        /// <summary>vy</summary>
        public double vy;
        /// <summary>vz</summary>
        public double vz;
        /// <summary>t</summary>
        public double t;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Fire = "fire";
            public const string Whistle = "whistle";
            public static readonly string[] All = { Fire, Whistle };
        }
    }

    /// <summary>Payload MyMinesPayload.</summary>
    /// <remarks>Message "myMines" (Messages.myMines). Server gửi: battle/BattleRoom.ts:2141 (payload suy từ mã server, không có kiểu tên).</remarks>
    /// <remarks>Payload là MẢNG: đọc bằng OnMessage&lt;MyMinesPayload[]&gt;.</remarks>
    [Serializable]
    public sealed class MyMinesPayload
    {
        /// <summary>at</summary>
        public bool? at;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
    }

    /// <summary>Hiệu ứng hải chiến server gửi mọi người. `k`: "shell" (đạn pháo bay: o, v), "bomb" (bom rơi: o, v), "splash" (đạn rơi xuống nước), "hit" (trúng tàu: ship, part), "blast" (nổ lớn: tên lửa, ngư lôi), "aa" (loạt phòng không, đạn vạch: o, v), "jet" (máy bay bắn: o, v), "fire" (bộ phận bốc cháy), "wreck" (bộ phận hỏng), "sink" (tàu chìm), "launch" (phóng tên lửa / ngư lôi / máy bay), "depth" (bom chìm nổ), "decoy" (phóng mồi nhử), "down" (bắn rơi), "dmg" (tàu `ship` mất `dmg` máu ở chỗ trúng).</summary>
    /// <remarks>Message "navalFx" (Messages.navalFx). Server gửi: battle/naval.ts:633.</remarks>
    [Serializable]
    public sealed class NavalFxMessage
    {
        /// <summary>k</summary>
        public string k;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>v</summary>
        public double[] v;
        /// <summary>ship</summary>
        public string ship;
        /// <summary>part</summary>
        public string part;
        /// <summary>weapon</summary>
        public string weapon;
        /// <summary>team</summary>
        public string team;
        /// <summary>"dmg": sát thương thân tàu vừa nhận (đã tính giáp), hiện số bay lên chỗ trúng.</summary>
        public double? dmg;
    }

    /// <summary>Server chuyển dấu tới đồng đội (solo thì chỉ mình thấy). Dấu địch: vị trí là chỗ người đó lúc đánh dấu.</summary>
    /// <remarks>Message "ping" (Messages.ping). Server gửi: battle/comms.ts:112, battle/gadgets.ts:272.</remarks>
    [Serializable]
    public sealed class PingBroadcast
    {
        /// <summary>from</summary>
        public string from;
        /// <summary>name</summary>
        public string name;
        /// <summary>kind</summary>
        public string kind;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>target</summary>
        public string target;
        /// <summary>ttl</summary>
        public double ttl;
        /// <summary>Dấu đồ dưới đất: id món đồ (vd. "armor:3"), để hiện "Ở đây có Giáp cấp 3!".</summary>
        public string item;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Armor = "armor";
            public const string Loot = "loot";
            public const string Attack = "attack";
            public const string Spot = "spot";
            public const string Enemy = "enemy";
            public const string Danger = "danger";
            public const string Defend = "defend";
            public const string Coming = "coming";
            public const string Seen = "seen";
            public const string Careful = "careful";
            public const string Spotted = "spotted";
            public static readonly string[] All = { Armor, Loot, Attack, Spot, Enemy, Danger, Defend, Coming, Seen, Careful, Spotted };
        }
    }

    /// <summary>Server báo riêng: vừa được (hay vừa tiêu, `amount` âm) điểm chiến thuật; `total` là số điểm hiện có.</summary>
    /// <remarks>Message "points" (Messages.points). Server gửi: battle/streaks.ts:133.</remarks>
    [Serializable]
    public sealed class PointsMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>amount</summary>
        public double amount;
        /// <summary>total</summary>
        public double total;
    }

    /// <summary>Thông tin riêng server gửi cho đúng một người: vai, hành động đêm, ghi chú, balo, lời kể riêng.</summary>
    /// <remarks>Message "private" (Messages.private). Server gửi: IslandRoom.ts:769.</remarks>
    [Serializable]
    public sealed class PrivateMessage
    {
        /// <summary>role</summary>
        public string role;
        /// <summary>nightActions</summary>
        public string[] nightActions;
        /// <summary>nightChoice</summary>
        public PrivateMessage.NightChoice nightChoice;
        /// <summary>clues</summary>
        public PrivateMessage.Clue[] clues;
        /// <summary>Tiến độ mục tiêu bí mật của kẻ phản bội.</summary>
        public PrivateMessage.Goal goal;
        /// <summary>loot</summary>
        public string[] loot;
        /// <summary>Balo đầy đủ, kể cả ngăn bí mật; đồng đội chỉ thấy phần ngoài ngăn bí mật.</summary>
        public PrivateMessage.Placement[] bag;
        /// <summary>tray</summary>
        public PrivateMessage.TrayItem[] tray;
        /// <summary>budget</summary>
        public double budget;
        /// <summary>weightKg</summary>
        public double weightKg;
        /// <summary>capacityKg</summary>
        public double capacityKg;
        /// <summary>pairs</summary>
        public string[] pairs;
        /// <summary>Kẻ phản bội: hôm nay còn kết liễu được không.</summary>
        public bool canAssassinate;
        /// <summary>Nhật ký chỉ số của riêng mình: được mất gì, vì sao.</summary>
        public PrivateMessage.StatChange[] statLog;
        /// <summary>Số lần trượt liên tiếp (để hiện "Quyết tâm" sắp có).</summary>
        public double failStreak;
        /// <summary>Hồn ma: việc đã chọn đêm nay.</summary>
        public PrivateMessage.GhostChoice ghostChoice;
        /// <summary>Khảo sát kín: đêm nay mình đang nghi ai ("" là chưa ghi, null là không nghi ai).</summary>
        public string suspicion;
        /// <summary>Số khoảnh khắc mình đã đánh dấu.</summary>
        public double stars;
        /// <summary>story</summary>
        public PrivateMessage.StoryItem[] story;

        /// <summary>Giá trị hợp lệ của field Role (union trong TS).</summary>
        public static class RoleValues
        {
            public const string Villager = "villager";
            public const string Nurse = "nurse";
            public const string Pirate = "pirate";
            public const string Con = "con";
            public static readonly string[] All = { Villager, Nurse, Pirate, Con };
        }

        /// <summary>Giá trị hợp lệ của field NightActions (union trong TS).</summary>
        public static class NightActionsValues
        {
            public const string Repair = "repair";
            public const string Sleep = "sleep";
            public const string Guard = "guard";
            public const string Search = "search";
            public const string Protect = "protect";
            public const string Sabotage = "sabotage";
            public const string Signal = "signal";
            public const string Forge = "forge";
            public const string Pocket = "pocket";
            public static readonly string[] All = { Repair, Sleep, Guard, Search, Protect, Sabotage, Signal, Forge, Pocket };
        }

        /// <summary>Giá trị hợp lệ của field Pairs (union trong TS).</summary>
        public static class PairsValues
        {
            public const string NightReading = "night_reading";
            public const string PowderKeg = "powder_keg";
            public const string RepairKit = "repair_kit";
            public const string TrueNorth = "true_north";
            public static readonly string[] All = { NightReading, PowderKeg, RepairKit, TrueNorth };
        }

        /// <summary>Payload NightChoice.</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class NightChoice
        {
            /// <summary>action</summary>
            public string action;
            /// <summary>target</summary>
            public string target;

            /// <summary>Giá trị hợp lệ của field Action (union trong TS).</summary>
            public static class ActionValues
            {
                public const string Repair = "repair";
                public const string Sleep = "sleep";
                public const string Guard = "guard";
                public const string Search = "search";
                public const string Protect = "protect";
                public const string Sabotage = "sabotage";
                public const string Signal = "signal";
                public const string Forge = "forge";
                public const string Pocket = "pocket";
                public static readonly string[] All = { Repair, Sleep, Guard, Search, Protect, Sabotage, Signal, Forge, Pocket };
            }
        }

        /// <summary>Ghi chú riêng chỉ người đó thấy (vd. điều người canh gác nhìn thấy).</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class Clue
        {
            /// <summary>day</summary>
            public double day;
            /// <summary>text</summary>
            public string text;
        }

        /// <summary>Payload Goal.</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class Goal
        {
            /// <summary>current</summary>
            public double current;
            /// <summary>needed</summary>
            public double needed;
        }

        /// <summary>Payload Placement.</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class Placement
        {
            /// <summary>uid</summary>
            public string uid;
            /// <summary>itemId</summary>
            public string itemId;
            /// <summary>x</summary>
            public double x;
            /// <summary>y</summary>
            public double y;
            /// <summary>rot</summary>
            public int rot;

            /// <summary>Giá trị hợp lệ của field Rot (union trong TS).</summary>
            public static class RotValues
            {
                public const int V0 = 0;
                public const int V1 = 1;
                public static readonly int[] All = { V0, V1 };
            }
        }

        /// <summary>Payload TrayItem.</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class TrayItem
        {
            /// <summary>uid</summary>
            public string uid;
            /// <summary>itemId</summary>
            public string itemId;
        }

        /// <summary>Một lần chỉ số của một người thay đổi, và vì sao (mã lý do, client dịch ra lời).</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class StatChange
        {
            /// <summary>day</summary>
            public double day;
            /// <summary>Mã lý do: "card:&lt;id&gt;", "encounter:&lt;nguồn&gt;:&lt;id&gt;", "eat:&lt;món&gt;", "night", "dusk", "twist"...</summary>
            public string reason;
            /// <summary>hp</summary>
            public double? hp;
            /// <summary>hunger</summary>
            public double? hunger;
            /// <summary>morale</summary>
            public double? morale;
            /// <summary>stamina</summary>
            public double? stamina;
        }

        /// <summary>Payload GhostChoice.</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class GhostChoice
        {
            /// <summary>action</summary>
            public string action;
            /// <summary>target</summary>
            public string target;
            /// <summary>Lời thì thầm (chỉ với "whisper"), đã cắt ngắn.</summary>
            public string text;

            /// <summary>Giá trị hợp lệ của field Action (union trong TS).</summary>
            public static class ActionValues
            {
                public const string Guide = "guide";
                public const string Whisper = "whisper";
                public const string Chill = "chill";
                public static readonly string[] All = { Guide, Whisper, Chill };
            }
        }

        /// <summary>Payload StoryItem.</summary>
        /// <remarks>Lớp lồng của PrivateMessage.</remarks>
        [Serializable]
        public sealed class StoryItem
        {
            /// <summary>day</summary>
            public double day;
            /// <summary>text</summary>
            public string text;
        }
    }

    /// <summary>Server chuyển câu bộ đàm tới đồng đội; `flag`: cứ điểm gần người nói (chiến trường, câu tấn công / phòng thủ).</summary>
    /// <remarks>Message "radio" (Messages.radio). Server gửi: battle/comms.ts:135.</remarks>
    [Serializable]
    public sealed class RadioBroadcast
    {
        /// <summary>from</summary>
        public string from;
        /// <summary>name</summary>
        public string name;
        /// <summary>line</summary>
        public string line;
        /// <summary>flag</summary>
        public string flag;

        /// <summary>Giá trị hợp lệ của field Line (union trong TS).</summary>
        public static class LineValues
        {
            public const string Ammo = "ammo";
            public const string Attack = "attack";
            public const string Defend = "defend";
            public const string Help = "help";
            public const string Medic = "medic";
            public const string Ack = "ack";
            public const string Retreat = "retreat";
            public const string Thanks = "thanks";
            public static readonly string[] All = { Ammo, Attack, Defend, Help, Medic, Ack, Retreat, Thanks };
        }
    }

    /// <summary>Server báo khi từ chối một hành động (vd. đứng quá xa điểm sự kiện).</summary>
    /// <remarks>Message "rejected" (Messages.rejected). Server gửi: battle/BattleRoom.ts:2221, battle/streaks.ts:137, IslandRoom.ts:788.</remarks>
    [Serializable]
    public sealed class RejectedMessage
    {
        /// <summary>reason</summary>
        public string reason;
        /// <summary>Mã lỗi ổn định (vd `buy.noMoney`) để client tự dịch: client Unity tra khoá `server.&lt;code&gt;`. Thiếu thì dùng `reason`.</summary>
        public string code;
        /// <summary>Đối số cho mẫu `{0}`, `{1}` của khoá `server.&lt;code&gt;` (số đã đổi sang chuỗi).</summary>
        public string[] args;
    }

    /// <summary>Payload RttPayload.</summary>
    /// <remarks>Message "rtt" (Messages.rtt). Server gửi: battle/BattleRoom.ts:1263 (payload suy từ mã server, không có kiểu tên).</remarks>
    [Serializable]
    public sealed class RttPayload
    {
        /// <summary>t</summary>
        public long t;
    }

    /// <summary>Server báo mọi người: một phát bắn (để vẽ vệt đạn, chớp lửa, phát tiếng). `e` là điểm cuối từng tia.</summary>
    /// <remarks>Message "shot" (Messages.shot). Server gửi: battle/BattleRoom.ts:1528, battle/streaks.ts:379, battle/vehicles.ts:633.</remarks>
    [Serializable]
    public sealed class ShotMessage
    {
        /// <summary>id</summary>
        public string id;
        /// <summary>w</summary>
        public string w;
        /// <summary>o</summary>
        public double[] o;
        /// <summary>e</summary>
        public double[][] e;
        /// <summary>Súng lắp giảm thanh: tiếng nhỏ, nghe gần mới thấy, không loé lửa.</summary>
        public int? s;
    }

    /// <summary>Server báo riêng người đang chờ hồi sinh: các chỗ (why rỗng là chọn được) và chỗ gần mặt trận nhất (`pick`).</summary>
    /// <remarks>Message "spawnOptions" (Messages.spawnOptions). Server gửi: battle/war.ts:419.</remarks>
    [Serializable]
    public sealed class SpawnOptionsMessage
    {
        /// <summary>pick</summary>
        public string pick;
        /// <summary>options</summary>
        public SpawnOptionsMessage.OptionsItem[] options;

        /// <summary>Payload OptionsItem.</summary>
        /// <remarks>Lớp lồng của SpawnOptionsMessage.</remarks>
        [Serializable]
        public sealed class OptionsItem
        {
            /// <summary>at</summary>
            public string at;
            /// <summary>why</summary>
            public string why;
            /// <summary>name</summary>
            public string name;

            /// <summary>Giá trị hợp lệ của field Why (union trong TS).</summary>
            public static class WhyValues
            {
                public const string Empty = "";
                public const string Owner = "owner";
                public const string Fire = "fire";
                public const string Enemy = "enemy";
                public const string Contested = "contested";
                public const string None = "none";
                public const string Blocked = "blocked";
                public static readonly string[] All = { Empty, Owner, Fire, Enemy, Contested, None, Blocked };
            }
        }
    }

    /// <summary>Payload StarredPayload.</summary>
    /// <remarks>Message "starred" (Messages.starred). Server gửi: IslandRoom.ts:316 (payload suy từ mã server, không có kiểu tên).</remarks>
    [Serializable]
    public sealed class StarredPayload
    {
        /// <summary>count</summary>
        public int count;
    }

    /// <summary>Server báo mọi người một chi viện vừa được gọi: UAV (phe `team` thấy địch trong `t` giây), mưa pháo (chỗ chấm, còn `t` giây tới loạt đầu), loạt pháo sắp rơi ("salvo": các điểm rơi `pts`, còn `t` giây — tiếng rít), thùng chi viện.</summary>
    /// <remarks>Message "streakFx" (Messages.streakFx). Server gửi: battle/streaks.ts:200.</remarks>
    [Serializable]
    public sealed class StreakFxMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>team</summary>
        public string team;
        /// <summary>name</summary>
        public string name;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;
        /// <summary>t</summary>
        public double t;
        /// <summary>pts</summary>
        public double[][] pts;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Uav = "uav";
            public const string Artillery = "artillery";
            public const string Salvo = "salvo";
            public const string Airdrop = "airdrop";
            public static readonly string[] All = { Uav, Artillery, Salvo, Airdrop };
        }
    }

    /// <summary>Server báo mọi người: đạn nảy khỏi giáp trước, xe tăng đứt xích (để vẽ tia lửa, khói, phát tiếng).</summary>
    /// <remarks>Message "vehicleFx" (Messages.vehicleFx). Server gửi: battle/vehicles.ts:686, battle/vehicles.ts:813.</remarks>
    [Serializable]
    public sealed class VehicleFxMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>vid</summary>
        public string vid;
        /// <summary>x</summary>
        public double x;
        /// <summary>y</summary>
        public double y;
        /// <summary>z</summary>
        public double z;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Tracks = "tracks";
            public const string Ricochet = "ricochet";
            public static readonly string[] All = { Tracks, Ricochet };
        }
    }

    /// <summary>Server chuyển xuống: giống gói gửi lên nhưng `from` thay cho `to`.</summary>
    /// <remarks>Message "voiceSignal" (VoiceMessages.signal). Server gửi: battle/voice.ts:56.</remarks>
    [Serializable]
    public sealed class VoiceSignalRelay
    {
        /// <remarks>Union TS theo field kind: offer → sdp, from; answer → sdp, from; ice → candidate, sdpMid, sdpMLineIndex, from; hello → from; bye → from. Field của biến thể khác để null.</remarks>
        /// <summary>kind</summary>
        public string kind;
        /// <summary>sdp</summary>
        public string sdp;
        /// <summary>from</summary>
        public string from;
        /// <summary>candidate</summary>
        public string candidate;
        /// <summary>sdpMid</summary>
        public string sdpMid;
        /// <summary>sdpMLineIndex</summary>
        public double? sdpMLineIndex;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Offer = "offer";
            public const string Answer = "answer";
            public const string Ice = "ice";
            public const string Hello = "hello";
            public const string Bye = "bye";
            public static readonly string[] All = { Offer, Answer, Ice, Hello, Bye };
        }
    }

    /// <summary>Payload VoiceTalkBroadcast.</summary>
    /// <remarks>Message "voiceTalk" (VoiceMessages.talk). Server gửi: battle/voice.ts:84.</remarks>
    [Serializable]
    public sealed class VoiceTalkBroadcast
    {
        /// <summary>from</summary>
        public string from;
        /// <summary>on</summary>
        public bool on;
        /// <summary>radio</summary>
        public bool radio;
    }

    /// <summary>Payload VolcanoMessage.</summary>
    /// <remarks>Message "volcano" (SurvivalMessages.volcano). Server gửi: IslandRoom.ts:409, IslandRoom.ts:605.</remarks>
    [Serializable]
    public sealed class VolcanoMessage
    {
        /// <remarks>Union TS theo field kind: quake → duration, strength; bomb → id, x, y, z, flight; land → id, x, y, z, seconds. Field của biến thể khác để null.</remarks>
        /// <summary>kind</summary>
        public string kind;
        /// <summary>duration</summary>
        public double? duration;
        /// <summary>strength</summary>
        public double? strength;
        /// <summary>id</summary>
        public string id;
        /// <summary>x</summary>
        public double? x;
        /// <summary>y</summary>
        public double? y;
        /// <summary>z</summary>
        public double? z;
        /// <summary>flight</summary>
        public double? flight;
        /// <summary>seconds</summary>
        public double? seconds;

        /// <summary>Giá trị hợp lệ của field Kind (union trong TS).</summary>
        public static class KindValues
        {
            public const string Quake = "quake";
            public const string Bomb = "bomb";
            public const string Land = "land";
            public static readonly string[] All = { Quake, Bomb, Land };
        }
    }

    /// <summary>Server báo mọi người: một người vừa trúng. Toạ độ thế giới web.</summary>
    /// <remarks>Message "wound" (Messages.wound). Server gửi: battle/BattleRoom.ts:2132.</remarks>
    [Serializable]
    public sealed class WoundMessage
    {
        /// <summary>id</summary>
        public string id;
        /// <summary>Bộ phận (HitZone trong content).</summary>
        public string z;
        /// <summary>Bên trúng: -1 trái, 0 giữa, 1 phải (của người bị trúng).</summary>
        public int s;
        /// <summary>Điểm trúng.</summary>
        public double[] p;
        /// <summary>Hướng đạn (đơn vị).</summary>
        public double[] d;
        /// <summary>Sát thương sau giáp, 0–255.</summary>
        public int n;
        /// <summary>1: giáp chặn.</summary>
        public int? a;
        /// <summary>1: phát này làm mất chi.</summary>
        public int? lost;

        /// <summary>Giá trị hợp lệ của field Z (union trong TS).</summary>
        public static class ZValues
        {
            public const string Head = "head";
            public const string Neck = "neck";
            public const string Chest = "chest";
            public const string Stomach = "stomach";
            public const string Arm = "arm";
            public const string Leg = "leg";
            public static readonly string[] All = { Head, Neck, Chest, Stomach, Arm, Leg };
        }

        /// <summary>Giá trị hợp lệ của field S (union trong TS).</summary>
        public static class SValues
        {
            public const int V0 = 0;
            public const int V1 = 1;
            public const int Minus1 = (-1);
            public static readonly int[] All = { V0, V1, Minus1 };
        }
    }

    /// <summary>Vừa được cộng XP: loại sự kiện (XpKind trong content), số XP, tổng XP trận này, quân hàm hiện tại.</summary>
    /// <remarks>Message "xp" (Messages.xp). Server gửi: battle/BattleRoom.ts:249.</remarks>
    [Serializable]
    public sealed class XpMessage
    {
        /// <summary>kind</summary>
        public string kind;
        /// <summary>amount</summary>
        public double amount;
        /// <summary>match</summary>
        public double match;
        /// <summary>rank</summary>
        public double rank;
    }
}
