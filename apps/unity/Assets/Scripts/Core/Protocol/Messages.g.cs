// Sinh bởi scripts/unity/messages.ts (pnpm messages:unity) từ packages/protocol. Đừng sửa tay: sửa zod rồi chạy lại.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Protocol
{
    /// <summary>Tên message: Messages (packages/protocol).</summary>
    public static class MessageNames
    {
        public const string Move = "move";
        public const string Correct = "correct";
        public const string Settings = "settings";
        public const string CreateCharacter = "createCharacter";
        public const string Buy = "buy";
        public const string Sell = "sell";
        public const string Place = "place";
        public const string Unplace = "unplace";
        public const string Kick = "kick";
        public const string Start = "start";
        public const string Pause = "pause";
        public const string Ready = "ready";
        public const string Trigger = "trigger";
        public const string Choose = "choose";
        public const string Ration = "ration";
        public const string Nominate = "nominate";
        public const string Ballot = "ballot";
        public const string NightAction = "nightAction";
        public const string Dig = "dig";
        public const string Interact = "interact";
        public const string Encounter = "encounter";
        public const string Hold = "hold";
        public const string Attack = "attack";
        public const string Throw = "throw";
        public const string Drop = "drop";
        public const string Use = "use";
        public const string Pickup = "pickup";
        public const string Climb = "climb";
        public const string PackCamp = "packCamp";
        public const string Campfire = "campfire";
        public const string Give = "give";
        public const string Craft = "craft";
        public const string GhostAction = "ghostAction";
        public const string Suspect = "suspect";
        public const string Star = "star";
        public const string Starred = "starred";
        public const string Build = "build";
        public const string Assassinate = "assassinate";
        public const string Fx = "fx";
        public const string Knock = "knock";
        public const string Private = "private";
        public const string Chat = "chat";
        public const string Rejected = "rejected";
        public const string Fire = "fire";
        public const string Reload = "reload";
        public const string SwitchSlot = "switchSlot";
        public const string BattleBuy = "battleBuy";
        public const string BattleThrow = "battleThrow";
        public const string PlaceMine = "placeMine";
        public const string Melee = "melee";
        public const string Heal = "heal";
        public const string BattleSettings = "battleSettings";
        public const string Shot = "shot";
        public const string Hit = "hit";
        public const string Hurt = "hurt";
        public const string Boom = "boom";
        public const string Collapse = "collapse";
        public const string MyMines = "myMines";
        public const string MineClick = "mineClick";
        public const string VehicleEnter = "vehicleEnter";
        public const string VehicleExit = "vehicleExit";
        public const string VehicleMove = "vehicleMove";
        public const string TankFire = "tankFire";
        public const string VehicleSeat = "vehicleSeat";
        public const string VehicleAim = "vehicleAim";
        public const string VehicleGun = "vehicleGun";
        public const string VehicleFx = "vehicleFx";
        public const string HeliFlare = "heliFlare";
        public const string AaLock = "aaLock";
        public const string JetFire = "jetFire";
        public const string AirFx = "airFx";
        public const string MortarFire = "mortarFire";
        public const string MortarFx = "mortarFx";
        public const string SquadOrder = "squadOrder";
        public const string WarCommand = "warCommand";
        public const string Possess = "possess";
        public const string SquadBoard = "squadBoard";
        public const string Ping = "ping";
        public const string Rtt = "rtt";
        public const string Radio = "radio";
        public const string Respawn = "respawn";
        public const string SpawnOptions = "spawnOptions";
        public const string Cook = "cook";
        public const string PickSide = "pickSide";
        public const string Flag = "flag";
        public const string Xp = "xp";
        public const string MatchSummary = "matchSummary";
        public const string Gadget = "gadget";
        public const string PickClass = "pickClass";
        public const string Streak = "streak";
        public const string TowSteer = "towSteer";
        public const string StreakFx = "streakFx";
        public const string Points = "points";
        public const string NavalPick = "navalPick";
        public const string NavalStation = "navalStation";
        public const string NavalHelm = "navalHelm";
        public const string NavalAim = "navalAim";
        public const string NavalFire = "navalFire";
        public const string NavalUnit = "navalUnit";
        public const string NavalAct = "navalAct";
        public const string NavalFx = "navalFx";
        public const string Wound = "wound";
        public const string Bag = "bag";
        public const string BagAct = "bagAct";
        public const string Aid = "aid";
        public const string Drag = "drag";
        public const string Light = "light";
        public const string RepairPower = "repairPower";
    }

    /// <summary>Tên message: VoiceMessages.</summary>
    public static class VoiceMessageNames
    {
        public const string Signal = "voiceSignal";
        public const string Talk = "voiceTalk";
    }

    /// <summary>Tên message: SurvivalMessages.</summary>
    public static class SurvivalMessageNames
    {
        public const string Volcano = "volcano";
    }

    /// <summary>Người cầm IGLA đang giữ tâm ngắm lên trực thăng `vid` (gửi đều đặn ~5 lần / giây khi ngắm khoá).</summary>
    /// <remarks>Message "aaLock" (zod AaLockMessage). Gửi: Room.Send(MessageNames.AaLock, m.ToWire()).</remarks>
    [Serializable]
    public sealed class AaLockMessage
    {
        /// <summary>vid (zod: length &lt;= 64)</summary>
        public string vid;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["vid"] = this.vid;
            return w;
        }
    }

    /// <summary>Bắt đầu garô cho mình (id của mình) hay đồng đội cạnh bên.</summary>
    /// <remarks>Message "aid" (zod AidMessage). Gửi: Room.Send(MessageNames.Aid, m.ToWire()).</remarks>
    [Serializable]
    public sealed class AidMessage
    {
        /// <summary>target (zod: length &lt;= 64)</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["target"] = this.target;
            return w;
        }
    }

    /// <summary>Payload AssassinateMessage.</summary>
    /// <remarks>Message "assassinate" (zod AssassinateMessage). Gửi: Room.Send(MessageNames.Assassinate, m.ToWire()).</remarks>
    [Serializable]
    public sealed class AssassinateMessage
    {
        /// <summary>target (zod: length &lt;= 64)</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["target"] = this.target;
            return w;
        }
    }

    /// <summary>Đánh (hoặc bắn) theo hướng đang nhìn.</summary>
    /// <remarks>Message "attack" (zod AttackMessage). Gửi: Room.Send(MessageNames.Attack, m.ToWire()).</remarks>
    [Serializable]
    public sealed class AttackMessage
    {
        /// <summary>yaw (zod: finite, &gt;= -100, &lt;= 100)</summary>
        public double yaw;
        /// <summary>pitch (zod: finite, &gt;= -100, &lt;= 100)</summary>
        public double pitch;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["yaw"] = this.yaw;
            w["pitch"] = this.pitch;
            return w;
        }
    }

    /// <summary>Thao tác túi đồ: lắp món trong túi, tháo về túi, đổi giữa hai súng, vứt.</summary>
    /// <remarks>Message "bagAct" (zod BagActMessage). Gửi: Room.Send(MessageNames.BagAct, m.ToWire()). Union theo "op".</remarks>
    [Serializable]
    public sealed class BagActMessage
    {
        /// <summary>op (zod: one of "equip", "unequip", "swap", "drop")</summary>
        public string op;
        /// <summary>i (zod: integer, &gt;= 0, &lt;= 11, optional (bỏ khi rỗng))</summary>
        public int? i;
        /// <summary>slot (zod: one of "primary1", "primary2", "pistol", optional (bỏ khi rỗng))</summary>
        public string slot;
        /// <summary>part (zod: one of "sight", "muzzle", "grip", "mag", "stock", "light", optional (bỏ khi rỗng))</summary>
        public string part;
        /// <summary>from (zod: one of "primary1", "primary2", "pistol", optional (bỏ khi rỗng))</summary>
        public string from;
        /// <summary>to (zod: one of "primary1", "primary2", "pistol", optional (bỏ khi rỗng))</summary>
        public string to;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["op"] = this.op;
            if (this.i.HasValue) w["i"] = this.i.Value;
            if (this.slot != null) w["slot"] = this.slot;
            if (this.part != null) w["part"] = this.part;
            if (this.from != null) w["from"] = this.from;
            if (this.to != null) w["to"] = this.to;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Op (zod enum/literal).</summary>
        public static class OpValues
        {
            public const string Equip = "equip";
            public const string Unequip = "unequip";
            public const string Swap = "swap";
            public const string Drop = "drop";
            public static readonly string[] All = { Equip, Unequip, Swap, Drop };
        }

        /// <summary>Giá trị hợp lệ của field Slot (zod enum/literal).</summary>
        public static class SlotValues
        {
            public const string Primary1 = "primary1";
            public const string Primary2 = "primary2";
            public const string Pistol = "pistol";
            public static readonly string[] All = { Primary1, Primary2, Pistol };
        }

        /// <summary>Giá trị hợp lệ của field Part (zod enum/literal).</summary>
        public static class PartValues
        {
            public const string Sight = "sight";
            public const string Muzzle = "muzzle";
            public const string Grip = "grip";
            public const string Mag = "mag";
            public const string Stock = "stock";
            public const string Light = "light";
            public static readonly string[] All = { Sight, Muzzle, Grip, Mag, Stock, Light };
        }

        /// <summary>Giá trị hợp lệ của field From (zod enum/literal).</summary>
        public static class FromValues
        {
            public const string Primary1 = "primary1";
            public const string Primary2 = "primary2";
            public const string Pistol = "pistol";
            public static readonly string[] All = { Primary1, Primary2, Pistol };
        }

        /// <summary>Giá trị hợp lệ của field To (zod enum/literal).</summary>
        public static class ToValues
        {
            public const string Primary1 = "primary1";
            public const string Primary2 = "primary2";
            public const string Pistol = "pistol";
            public static readonly string[] All = { Primary1, Primary2, Pistol };
        }
    }

    /// <summary>Payload BallotMessage.</summary>
    /// <remarks>Message "ballot" (zod BallotMessage). Gửi: Room.Send(MessageNames.Ballot, m.ToWire()).</remarks>
    [Serializable]
    public sealed class BallotMessage
    {
        /// <summary>tie (zod: boolean)</summary>
        public bool tie;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["tie"] = this.tie;
            return w;
        }
    }

    /// <summary>Payload BattleBuyMessage.</summary>
    /// <remarks>Message "battleBuy" (zod BattleBuyMessage). Gửi: Room.Send(MessageNames.BattleBuy, m.ToWire()).</remarks>
    [Serializable]
    public sealed class BattleBuyMessage
    {
        /// <summary>item (zod: length &lt;= 40)</summary>
        public string item;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["item"] = this.item;
            return w;
        }
    }

    /// <summary>Chủ phòng chỉnh (chỉ ở sảnh): số máy (chiến trường: mỗi phe), thời tiết và giờ trong ngày ("random" là để máy bốc thăm), chế độ, vé quân, bật / tắt xe cơ giới. Khung ở đây chỉ chặn số vô lý; server tự kẹp về khoảng hợp lệ.</summary>
    /// <remarks>Message "battleSettings" (zod BattleSettingsMessage). Gửi: Room.Send(MessageNames.BattleSettings, m.ToWire()).</remarks>
    [Serializable]
    public sealed class BattleSettingsMessage
    {
        /// <summary>bots (zod: integer, &gt;= 0, &lt;= 255, optional (bỏ khi rỗng))</summary>
        public int? bots;
        /// <summary>weather (zod: one of "random", "sunny", "cloudy", "rain", "fog", "storm", "snow", optional (bỏ khi rỗng))</summary>
        public string weather;
        /// <summary>time (zod: one of "random", "dawn", "day", "dusk", "night", optional (bỏ khi rỗng))</summary>
        public string time;
        /// <summary>mode (zod: one of "solo", "squad", "war", "naval", optional (bỏ khi rỗng))</summary>
        public string mode;
        /// <summary>tickets (zod: integer, &gt;= 0, &lt;= 5000, optional (bỏ khi rỗng))</summary>
        public int? tickets;
        /// <summary>vehicles (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? vehicles;
        /// <summary>map (zod: length &lt;= 32, optional (bỏ khi rỗng))</summary>
        public string map;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            if (this.bots.HasValue) w["bots"] = this.bots.Value;
            if (this.weather != null) w["weather"] = this.weather;
            if (this.time != null) w["time"] = this.time;
            if (this.mode != null) w["mode"] = this.mode;
            if (this.tickets.HasValue) w["tickets"] = this.tickets.Value;
            if (this.vehicles.HasValue) w["vehicles"] = this.vehicles.Value;
            if (this.map != null) w["map"] = this.map;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Weather (zod enum/literal).</summary>
        public static class WeatherValues
        {
            public const string Random = "random";
            public const string Sunny = "sunny";
            public const string Cloudy = "cloudy";
            public const string Rain = "rain";
            public const string Fog = "fog";
            public const string Storm = "storm";
            public const string Snow = "snow";
            public static readonly string[] All = { Random, Sunny, Cloudy, Rain, Fog, Storm, Snow };
        }

        /// <summary>Giá trị hợp lệ của field Time (zod enum/literal).</summary>
        public static class TimeValues
        {
            public const string Random = "random";
            public const string Dawn = "dawn";
            public const string Day = "day";
            public const string Dusk = "dusk";
            public const string Night = "night";
            public static readonly string[] All = { Random, Dawn, Day, Dusk, Night };
        }

        /// <summary>Giá trị hợp lệ của field Mode (zod enum/literal).</summary>
        public static class ModeValues
        {
            public const string Solo = "solo";
            public const string Squad = "squad";
            public const string War = "war";
            public const string Naval = "naval";
            public static readonly string[] All = { Solo, Squad, War, Naval };
        }
    }

    /// <summary>Payload BattleThrowMessage.</summary>
    /// <remarks>Message "battleThrow" (zod BattleThrowMessage). Gửi: Room.Send(MessageNames.BattleThrow, m.ToWire()).</remarks>
    [Serializable]
    public sealed class BattleThrowMessage
    {
        /// <summary>kind (zod: one of "frag", "smoke", "flash")</summary>
        public string kind;
        /// <summary>o (zod: exactly 3 items)</summary>
        public double[] o;
        /// <summary>v (zod: exactly 3 items)</summary>
        public double[] v;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            w["o"] = this.o;
            w["v"] = this.v;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Frag = "frag";
            public const string Smoke = "smoke";
            public const string Flash = "flash";
            public static readonly string[] All = { Frag, Smoke, Flash };
        }
    }

    /// <summary>Dựng công trình; `level` là tầng của mảnh lắp ghép (sàn, vách, cầu thang, tháp canh).</summary>
    /// <remarks>Message "build" (zod BuildMessage). Gửi: Room.Send(MessageNames.Build, m.ToWire()).</remarks>
    [Serializable]
    public sealed class BuildMessage
    {
        /// <summary>kind (zod: length &lt;= 64)</summary>
        public string kind;
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>z (zod: finite)</summary>
        public double z;
        /// <summary>rot (zod: finite, &gt;= -100, &lt;= 100)</summary>
        public double rot;
        /// <summary>level (zod: integer, &gt;= 0, &lt;= 3, optional (bỏ khi rỗng))</summary>
        public int? level;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            w["x"] = this.x;
            w["z"] = this.z;
            w["rot"] = this.rot;
            if (this.level.HasValue) w["level"] = this.level.Value;
            return w;
        }
    }

    /// <summary>Payload BuyMessage.</summary>
    /// <remarks>Message "buy" (zod BuyMessage). Gửi: Room.Send(MessageNames.Buy, m.ToWire()).</remarks>
    [Serializable]
    public sealed class BuyMessage
    {
        /// <summary>itemId (zod: length &lt;= 64)</summary>
        public string itemId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["itemId"] = this.itemId;
            return w;
        }
    }

    /// <summary>Tin nhắn chat là dữ liệu người chơi nhập: cắt khoảng trắng, giới hạn độ dài.</summary>
    /// <remarks>Message "chat" (zod ChatMessage). Gửi: Room.Send(MessageNames.Chat, m.ToWire()).</remarks>
    [Serializable]
    public sealed class ChatMessage
    {
        /// <summary>text (zod: trimmed, length &gt;= 1, length &lt;= 200)</summary>
        public string text;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["text"] = this.text;
            return w;
        }
    }

    /// <summary>Payload ChooseMessage.</summary>
    /// <remarks>Message "choose" (zod ChooseMessage). Gửi: Room.Send(MessageNames.Choose, m.ToWire()).</remarks>
    [Serializable]
    public sealed class ChooseMessage
    {
        /// <summary>anchorId (zod: length &lt;= 64)</summary>
        public string anchorId;
        /// <summary>choiceId (zod: length &lt;= 64)</summary>
        public string choiceId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["anchorId"] = this.anchorId;
            w["choiceId"] = this.choiceId;
            return w;
        }
    }

    /// <summary>Leo lên cây (id cây) hoặc tụt xuống (rỗng).</summary>
    /// <remarks>Message "climb" (zod ClimbMessage). Gửi: Room.Send(MessageNames.Climb, m.ToWire()).</remarks>
    [Serializable]
    public sealed class ClimbMessage
    {
        /// <summary>treeId (zod: length &lt;= 64)</summary>
        public string treeId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["treeId"] = this.treeId;
            return w;
        }
    }

    /// <summary>Payload CookMessage.</summary>
    /// <remarks>Message "cook" (zod CookMessage). Gửi: Room.Send(MessageNames.Cook, m.ToWire()).</remarks>
    [Serializable]
    public sealed class CookMessage
    {
        /// <summary>kind (zod: one of "frag", "smoke", "flash")</summary>
        public string kind;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Frag = "frag";
            public const string Smoke = "smoke";
            public const string Flash = "flash";
            public static readonly string[] All = { Frag, Smoke, Flash };
        }
    }

    /// <summary>Chế tạo một món theo công thức (id món muốn làm ra).</summary>
    /// <remarks>Message "craft" (zod CraftMessage). Gửi: Room.Send(MessageNames.Craft, m.ToWire()).</remarks>
    [Serializable]
    public sealed class CraftMessage
    {
        /// <summary>itemId (zod: length &lt;= 64)</summary>
        public string itemId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["itemId"] = this.itemId;
            return w;
        }
    }

    /// <summary>Payload CreateCharacterMessage.</summary>
    /// <remarks>Message "createCharacter" (zod CreateCharacterMessage). Gửi: Room.Send(MessageNames.CreateCharacter, m.ToWire()).</remarks>
    [Serializable]
    public sealed class CreateCharacterMessage
    {
        /// <summary>stats (zod: object)</summary>
        public Stats stats;
        /// <summary>background (zod: one of "old_sailor", "ex_medic", "hunter", "archaeologist", "rich_kid", "gambler", "carpenter", "guide")</summary>
        public string background;
        /// <summary>flaw (zod: one of "fear_heights", "fear_dark", "greedy", "alcoholic", "liar", "clumsy")</summary>
        public string flaw;
        /// <summary>Dòng tự mô tả: dữ liệu người chơi nhập, chỉ để kể chuyện. (zod: length &lt;= 280)</summary>
        public string bio;
        /// <summary>color (zod: one of "#e4572e", "#29335c", "#f3a712", "#669bbc", "#8a4fff", "#2a9d8f", "#d1495b", "#6a994e")</summary>
        public string color;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["stats"] = this.stats?.ToWire();
            w["background"] = this.background;
            w["flaw"] = this.flaw;
            w["bio"] = this.bio;
            w["color"] = this.color;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Background (zod enum/literal).</summary>
        public static class BackgroundValues
        {
            public const string OldSailor = "old_sailor";
            public const string ExMedic = "ex_medic";
            public const string Hunter = "hunter";
            public const string Archaeologist = "archaeologist";
            public const string RichKid = "rich_kid";
            public const string Gambler = "gambler";
            public const string Carpenter = "carpenter";
            public const string Guide = "guide";
            public static readonly string[] All = { OldSailor, ExMedic, Hunter, Archaeologist, RichKid, Gambler, Carpenter, Guide };
        }

        /// <summary>Giá trị hợp lệ của field Flaw (zod enum/literal).</summary>
        public static class FlawValues
        {
            public const string FearHeights = "fear_heights";
            public const string FearDark = "fear_dark";
            public const string Greedy = "greedy";
            public const string Alcoholic = "alcoholic";
            public const string Liar = "liar";
            public const string Clumsy = "clumsy";
            public static readonly string[] All = { FearHeights, FearDark, Greedy, Alcoholic, Liar, Clumsy };
        }

        /// <summary>Giá trị hợp lệ của field Color (zod enum/literal).</summary>
        public static class ColorValues
        {
            public const string E4572e = "#e4572e";
            public const string V29335c = "#29335c";
            public const string F3a712 = "#f3a712";
            public const string V669bbc = "#669bbc";
            public const string V8a4fff = "#8a4fff";
            public const string V2a9d8f = "#2a9d8f";
            public const string D1495b = "#d1495b";
            public const string V6a994e = "#6a994e";
            public static readonly string[] All = { E4572e, V29335c, F3a712, V669bbc, V8a4fff, V2a9d8f, D1495b, V6a994e };
        }

        /// <summary>Payload Stats.</summary>
        [Serializable]
        public sealed class Stats
        {
            /// <summary>strength (zod: integer, &gt;= 1, &lt;= 5)</summary>
            public int strength;
            /// <summary>dexterity (zod: integer, &gt;= 1, &lt;= 5)</summary>
            public int dexterity;
            /// <summary>intellect (zod: integer, &gt;= 1, &lt;= 5)</summary>
            public int intellect;
            /// <summary>charisma (zod: integer, &gt;= 1, &lt;= 5)</summary>
            public int charisma;
            /// <summary>nerve (zod: integer, &gt;= 1, &lt;= 5)</summary>
            public int nerve;

            /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
            public Dictionary<string, object> ToWire()
            {
                var w = new Dictionary<string, object>();
                w["strength"] = this.strength;
                w["dexterity"] = this.dexterity;
                w["intellect"] = this.intellect;
                w["charisma"] = this.charisma;
                w["nerve"] = this.nerve;
                return w;
            }
        }
    }

    /// <summary>Bắt đầu kéo đồng đội; `target` rỗng là thả.</summary>
    /// <remarks>Message "drag" (zod DragMessage). Gửi: Room.Send(MessageNames.Drag, m.ToWire()).</remarks>
    [Serializable]
    public sealed class DragMessage
    {
        /// <summary>target (zod: length &lt;= 64)</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["target"] = this.target;
            return w;
        }
    }

    /// <summary>Bắn một phát: gốc tia (đầu nòng), các tia (shotgun nhiều tia), và những gì client thấy trúng (người nào, phần nào, ở khoảng cách bao xa). Server kiểm tra lại (tốc độ bắn, đạn, vị trí, tường chắn) rồi mới tính sát thương.</summary>
    /// <remarks>Message "fire" (zod FireMessage). Gửi: Room.Send(MessageNames.Fire, m.ToWire()).</remarks>
    [Serializable]
    public sealed class FireMessage
    {
        /// <summary>weapon (zod: length &lt;= 64)</summary>
        public string weapon;
        /// <summary>o (zod: exactly 3 items)</summary>
        public double[] o;
        /// <summary>rays (zod: array, length &gt;= 1, length &lt;= 12)</summary>
        public double[][] rays;
        /// <summary>hits (zod: array, length &lt;= 12)</summary>
        public HitsItem[] hits;
        /// <summary>TUỲ CHỌN. Giờ server (giây, cùng đồng hồ `Date.now()/1000` của server) mà client ước lượng lúc bóp cò: giờ của trạng thái mới nhất client đang thấy. Có thì server tua lại theo `t − LAG_INTERP` thay vì `giờ nhận − rtt − LAG_INTERP`, nên phát bắn bị nghẽn chiều đi vẫn dò đúng chỗ người bắn đã nhắm; luật kẹp ở apps/server/src/battle/lagComp.ts `rewindTime`. Thiếu thì server chạy như cũ (bản web không gửi). (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? t;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["weapon"] = this.weapon;
            w["o"] = this.o;
            w["rays"] = this.rays;
            w["hits"] = WireUtil.Each(this.hits, e => e.ToWire());
            if (this.t.HasValue) w["t"] = this.t.Value;
            return w;
        }

        /// <summary>Payload HitsItem.</summary>
        [Serializable]
        public sealed class HitsItem
        {
            /// <summary>target (zod: length &lt;= 64)</summary>
            public string target;
            /// <summary>part (zod: one of "head", "body")</summary>
            public string part;
            /// <summary>d (zod: finite, &gt;= 0, &lt;= 1000)</summary>
            public double d;
            /// <summary>ray (zod: integer, &gt;= 0, &lt;= 11)</summary>
            public int ray;

            /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
            public Dictionary<string, object> ToWire()
            {
                var w = new Dictionary<string, object>();
                w["target"] = this.target;
                w["part"] = this.part;
                w["d"] = this.d;
                w["ray"] = this.ray;
                return w;
            }

            /// <summary>Giá trị hợp lệ của field Part (zod enum/literal).</summary>
            public static class PartValues
            {
                public const string Head = "head";
                public const string Body = "body";
                public static readonly string[] All = { Head, Body };
            }
        }
    }

    /// <summary>Dùng khí tài lớp lính: bơm tiêm, đặt hộp đạn / bao cát / mìn chống tăng thì chỉ cần `use`; M203 kèm đầu nòng `o`, hướng `d`; ống nhòm kèm `target` (id người, hay "v:&lt;id xe&gt;"); mỏ lết kèm `target` là id xe đang sửa.</summary>
    /// <remarks>Message "gadget" (zod GadgetMessage). Gửi: Room.Send(MessageNames.Gadget, m.ToWire()).</remarks>
    [Serializable]
    public sealed class GadgetMessage
    {
        /// <summary>use (zod: one of "syringe", "m203", "binoculars", "ammobox", "sandbag", "repair", "atmine")</summary>
        public string use;
        /// <summary>o (zod: exactly 3 items, optional (bỏ khi rỗng))</summary>
        public double[] o;
        /// <summary>d (zod: exactly 3 items, optional (bỏ khi rỗng))</summary>
        public double[] d;
        /// <summary>target (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["use"] = this.use;
            if (this.o != null) w["o"] = this.o;
            if (this.d != null) w["d"] = this.d;
            if (this.target != null) w["target"] = this.target;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Use (zod enum/literal).</summary>
        public static class UseValues
        {
            public const string Syringe = "syringe";
            public const string M203 = "m203";
            public const string Binoculars = "binoculars";
            public const string Ammobox = "ammobox";
            public const string Sandbag = "sandbag";
            public const string Repair = "repair";
            public const string Atmine = "atmine";
            public static readonly string[] All = { Syringe, M203, Binoculars, Ammobox, Sandbag, Repair, Atmine };
        }
    }

    /// <summary>Payload GhostActionMessage.</summary>
    /// <remarks>Message "ghostAction" (zod GhostActionMessage). Gửi: Room.Send(MessageNames.GhostAction, m.ToWire()).</remarks>
    [Serializable]
    public sealed class GhostActionMessage
    {
        /// <summary>action (zod: one of "whisper", "chill", "guide")</summary>
        public string action;
        /// <summary>target (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string target;
        /// <summary>text (zod: length &lt;= 200, optional (bỏ khi rỗng))</summary>
        public string text;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["action"] = this.action;
            if (this.target != null) w["target"] = this.target;
            if (this.text != null) w["text"] = this.text;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Action (zod enum/literal).</summary>
        public static class ActionValues
        {
            public const string Whisper = "whisper";
            public const string Chill = "chill";
            public const string Guide = "guide";
            public static readonly string[] All = { Whisper, Chill, Guide };
        }
    }

    /// <summary>Trao món đang cầm cho người đứng cạnh.</summary>
    /// <remarks>Message "give" (zod GiveMessage). Gửi: Room.Send(MessageNames.Give, m.ToWire()).</remarks>
    [Serializable]
    public sealed class GiveMessage
    {
        /// <summary>target (zod: length &lt;= 64)</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["target"] = this.target;
            return w;
        }
    }

    /// <summary>Payload HealMessage.</summary>
    /// <remarks>Message "heal" (zod HealMessage). Gửi: Room.Send(MessageNames.Heal, m.ToWire()).</remarks>
    [Serializable]
    public sealed class HealMessage
    {
        /// <summary>kind (zod: one of "bandage", "medkit")</summary>
        public string kind;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Bandage = "bandage";
            public const string Medkit = "medkit";
            public static readonly string[] All = { Bandage, Medkit };
        }
    }

    /// <summary>Chọn món cầm trên tay (uid trong balo, rỗng là cất tay không).</summary>
    /// <remarks>Message "hold" (zod HoldMessage). Gửi: Room.Send(MessageNames.Hold, m.ToWire()).</remarks>
    [Serializable]
    public sealed class HoldMessage
    {
        /// <summary>uid (zod: length &lt;= 64)</summary>
        public string uid;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["uid"] = this.uid;
            return w;
        }
    }

    /// <summary>Nhấn E cạnh easter egg, điểm bất thường hoặc sinh vật thân thiện.</summary>
    /// <remarks>Message "interact" (zod InteractMessage). Gửi: Room.Send(MessageNames.Interact, m.ToWire()).</remarks>
    [Serializable]
    public sealed class InteractMessage
    {
        /// <summary>targetId (zod: length &lt;= 64)</summary>
        public string targetId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["targetId"] = this.targetId;
            return w;
        }
    }

    /// <summary>Phi công máy bay phản lực thả một quả bom, hay phóng tên lửa vào xe bay địch đang khoá (pháo dùng `vehicleGun`).</summary>
    /// <remarks>Message "jetFire" (zod JetFireMessage). Gửi: Room.Send(MessageNames.JetFire, m.ToWire()). Union theo "w".</remarks>
    [Serializable]
    public sealed class JetFireMessage
    {
        /// <summary>w (zod: one of "bomb", "missile")</summary>
        public string w;
        /// <summary>target (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["w"] = this.w;
            if (this.target != null) w["target"] = this.target;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field W (zod enum/literal).</summary>
        public static class WValues
        {
            public const string Bomb = "bomb";
            public const string Missile = "missile";
            public static readonly string[] All = { Bomb, Missile };
        }
    }

    /// <summary>Payload KickMessage.</summary>
    /// <remarks>Message "kick" (zod KickMessage). Gửi: Room.Send(MessageNames.Kick, m.ToWire()).</remarks>
    [Serializable]
    public sealed class KickMessage
    {
        /// <summary>playerId (zod: length &lt;= 64)</summary>
        public string playerId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["playerId"] = this.playerId;
            return w;
        }
    }

    /// <summary>Bật / tắt đèn gắn súng (khẩu đang cầm phải có đèn). Trạng thái đọc ở bit `GAIT.light`.</summary>
    /// <remarks>Message "light" (zod LightMessage). Gửi: Room.Send(MessageNames.Light, m.ToWire()).</remarks>
    [Serializable]
    public sealed class LightMessage
    {
        /// <summary>on (zod: boolean)</summary>
        public bool on;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["on"] = this.on;
            return w;
        }
    }

    /// <summary>Đâm dao: người bị đâm (máy mình dò trước, server kiểm tra lại tầm với, hướng, tường). Không trúng ai thì để trống.</summary>
    /// <remarks>Message "melee" (zod MeleeMessage). Gửi: Room.Send(MessageNames.Melee, m.ToWire()).</remarks>
    [Serializable]
    public sealed class MeleeMessage
    {
        /// <summary>target (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string target;
        /// <summary>yaw (zod: finite)</summary>
        public double yaw;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            if (this.target != null) w["target"] = this.target;
            w["yaw"] = this.yaw;
            return w;
        }
    }

    /// <summary>Pháo thủ cối bắn một phát: phương vị (thế giới) và góc ngẩng (server kẹp về 45°–85°).</summary>
    /// <remarks>Message "mortarFire" (zod MortarFireMessage). Gửi: Room.Send(MessageNames.MortarFire, m.ToWire()).</remarks>
    [Serializable]
    public sealed class MortarFireMessage
    {
        /// <summary>turret (zod: finite)</summary>
        public double turret;
        /// <summary>elev (zod: finite, &gt;= 0, &lt;= 1.6)</summary>
        public double elev;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["turret"] = this.turret;
            w["elev"] = this.elev;
            return w;
        }
    }

    /// <summary>Client gửi lên khoảng 15 lần/giây khi đang di chuyển.</summary>
    /// <remarks>Message "move" (zod MoveMessage). Gửi: Room.Send(MessageNames.Move, m.ToWire()).</remarks>
    [Serializable]
    public sealed class MoveMessage
    {
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>y (zod: finite)</summary>
        public double y;
        /// <summary>z (zod: finite)</summary>
        public double z;
        /// <summary>rotY (zod: finite)</summary>
        public double rotY;
        /// <summary>moving (zod: boolean)</summary>
        public bool moving;
        /// <summary>sitting (zod: boolean)</summary>
        public bool sitting;
        /// <summary>swimming (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? swimming;
        /// <summary>Battleground: ngồi xổm, đang ngắm, góc ngắm lên xuống. (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? crouching;
        /// <summary>prone (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? prone;
        /// <summary>aiming (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? aiming;
        /// <summary>aimPitch (zod: finite, &gt;= -2, &lt;= 2, optional (bỏ khi rỗng))</summary>
        public double? aimPitch;
        /// <summary>Nghiêng người (Q trái / E phải), −1..1. (zod: finite, &gt;= -1, &lt;= 1, optional (bỏ khi rỗng))</summary>
        public double? lean;
        /// <summary>Dáng di chuyển nhất thời: trượt, lao người, trên không (xem `GAIT`). (zod: integer, &gt;= 0, &lt;= 7, optional (bỏ khi rỗng))</summary>
        public int? gait;
        /// <summary>Hải chiến: đang đứng trên boong tàu `ship` ở toạ độ riêng của tàu (x ngang, y cao, z dọc). Server đặt người theo tàu của server (hai máy thấy tàu lệch nhau một chút theo độ trễ mạng, đứng trên boong thì không bị lệch theo). (zod: object, optional (bỏ khi rỗng))</summary>
        public Deck deck;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["x"] = this.x;
            w["y"] = this.y;
            w["z"] = this.z;
            w["rotY"] = this.rotY;
            w["moving"] = this.moving;
            w["sitting"] = this.sitting;
            if (this.swimming.HasValue) w["swimming"] = this.swimming.Value;
            if (this.crouching.HasValue) w["crouching"] = this.crouching.Value;
            if (this.prone.HasValue) w["prone"] = this.prone.Value;
            if (this.aiming.HasValue) w["aiming"] = this.aiming.Value;
            if (this.aimPitch.HasValue) w["aimPitch"] = this.aimPitch.Value;
            if (this.lean.HasValue) w["lean"] = this.lean.Value;
            if (this.gait.HasValue) w["gait"] = this.gait.Value;
            if (this.deck != null) w["deck"] = this.deck.ToWire();
            return w;
        }

        /// <summary>Payload Deck.</summary>
        [Serializable]
        public sealed class Deck
        {
            /// <summary>ship (zod: length &lt;= 8)</summary>
            public string ship;
            /// <summary>x (zod: finite)</summary>
            public double x;
            /// <summary>y (zod: finite)</summary>
            public double y;
            /// <summary>z (zod: finite)</summary>
            public double z;

            /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
            public Dictionary<string, object> ToWire()
            {
                var w = new Dictionary<string, object>();
                w["ship"] = this.ship;
                w["x"] = this.x;
                w["y"] = this.y;
                w["z"] = this.z;
                return w;
            }
        }
    }

    /// <summary>Payload NavalActMessage.</summary>
    /// <remarks>Message "navalAct" (zod NavalActMessage). Gửi: Room.Send(MessageNames.NavalAct, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalActMessage
    {
        /// <summary>act (zod: one of "extinguish", "board", "bomb", "cluster", "airTorpedo", "rocket", "eject", "land", "release")</summary>
        public string act;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["act"] = this.act;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Act (zod enum/literal).</summary>
        public static class ActValues
        {
            public const string Extinguish = "extinguish";
            public const string Board = "board";
            public const string Bomb = "bomb";
            public const string Cluster = "cluster";
            public const string AirTorpedo = "airTorpedo";
            public const string Rocket = "rocket";
            public const string Eject = "eject";
            public const string Land = "land";
            public const string Release = "release";
            public static readonly string[] All = { Extinguish, Board, Bomb, Cluster, AirTorpedo, Rocket, Eject, Land, Release };
        }
    }

    /// <summary>Pháo thủ: điểm ngắm (x, z) và góc nâng; phòng không: hướng (yaw, pitch).</summary>
    /// <remarks>Message "navalAim" (zod NavalAimMessage). Gửi: Room.Send(MessageNames.NavalAim, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalAimMessage
    {
        /// <summary>yaw (zod: finite)</summary>
        public double yaw;
        /// <summary>pitch (zod: finite, &gt;= -1.6, &lt;= 1.6)</summary>
        public double pitch;
        /// <summary>x (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? x;
        /// <summary>z (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? z;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["yaw"] = this.yaw;
            w["pitch"] = this.pitch;
            if (this.x.HasValue) w["x"] = this.x.Value;
            if (this.z.HasValue) w["z"] = this.z.Value;
            return w;
        }
    }

    /// <summary>Payload NavalFireMessage.</summary>
    /// <remarks>Message "navalFire" (zod NavalFireMessage). Gửi: Room.Send(MessageNames.NavalFire, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalFireMessage
    {
        /// <summary>weapon (zod: length &lt;= 16)</summary>
        public string weapon;
        /// <summary>yaw (zod: finite)</summary>
        public double yaw;
        /// <summary>pitch (zod: finite, &gt;= -1.6, &lt;= 1.6)</summary>
        public double pitch;
        /// <summary>x (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? x;
        /// <summary>z (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? z;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["weapon"] = this.weapon;
            w["yaw"] = this.yaw;
            w["pitch"] = this.pitch;
            if (this.x.HasValue) w["x"] = this.x.Value;
            if (this.z.HasValue) w["z"] = this.z.Value;
            return w;
        }
    }

    /// <summary>Payload NavalHelmMessage.</summary>
    /// <remarks>Message "navalHelm" (zod NavalHelmMessage). Gửi: Room.Send(MessageNames.NavalHelm, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalHelmMessage
    {
        /// <summary>throttle (zod: finite, &gt;= -1, &lt;= 1)</summary>
        public double throttle;
        /// <summary>rudder (zod: finite, &gt;= -1, &lt;= 1)</summary>
        public double rudder;
        /// <summary>dive (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? dive;
        /// <summary>Tàu ngầm: độ sâu muốn lặn tới (m, âm). (zod: finite, &gt;= -60, &lt;= 0, optional (bỏ khi rỗng))</summary>
        public double? depth;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["throttle"] = this.throttle;
            w["rudder"] = this.rudder;
            if (this.dive.HasValue) w["dive"] = this.dive.Value;
            if (this.depth.HasValue) w["depth"] = this.depth.Value;
            return w;
        }
    }

    /// <summary>Sảnh hải chiến: chọn lớp tàu (`side`: chủ phòng chọn cho phe toàn máy), chọn vị trí trên tàu.</summary>
    /// <remarks>Message "navalPick" (zod NavalPickMessage). Gửi: Room.Send(MessageNames.NavalPick, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalPickMessage
    {
        /// <summary>ship (zod: length &lt;= 16, optional (bỏ khi rỗng))</summary>
        public string ship;
        /// <summary>side (zod: one of "blue", "red", optional (bỏ khi rỗng))</summary>
        public string side;
        /// <summary>station (zod: integer, &gt;= 0, &lt;= 2, optional (bỏ khi rỗng))</summary>
        public int? station;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            if (this.ship != null) w["ship"] = this.ship;
            if (this.side != null) w["side"] = this.side;
            if (this.station.HasValue) w["station"] = this.station.Value;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Side (zod enum/literal).</summary>
        public static class SideValues
        {
            public const string Blue = "blue";
            public const string Red = "red";
            public static readonly string[] All = { Blue, Red };
        }
    }

    /// <summary>Vào vị trí điều khiển số `station` (0–2) trên tàu mình; −1 là rời vị trí.</summary>
    /// <remarks>Message "navalStation" (zod NavalStationMessage). Gửi: Room.Send(MessageNames.NavalStation, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalStationMessage
    {
        /// <summary>station (zod: integer, &gt;= -1, &lt;= 2)</summary>
        public int station;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["station"] = this.station;
            return w;
        }
    }

    /// <summary>Máy người lái báo vị trí tên lửa / ngư lôi dẫn đường / máy bay của mình (server kiểm tra tốc độ, va chạm).</summary>
    /// <remarks>Message "navalUnit" (zod NavalUnitMessage). Gửi: Room.Send(MessageNames.NavalUnit, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NavalUnitMessage
    {
        /// <summary>id (zod: length &lt;= 64)</summary>
        public string id;
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>y (zod: finite)</summary>
        public double y;
        /// <summary>z (zod: finite)</summary>
        public double z;
        /// <summary>yaw (zod: finite)</summary>
        public double yaw;
        /// <summary>pitch (zod: finite, &gt;= -1.6, &lt;= 1.6)</summary>
        public double pitch;
        /// <summary>roll (zod: finite, &gt;= -3.2, &lt;= 3.2)</summary>
        public double roll;
        /// <summary>speed (zod: finite, &gt;= 0, &lt;= 400)</summary>
        public double speed;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["id"] = this.id;
            w["x"] = this.x;
            w["y"] = this.y;
            w["z"] = this.z;
            w["yaw"] = this.yaw;
            w["pitch"] = this.pitch;
            w["roll"] = this.roll;
            w["speed"] = this.speed;
            return w;
        }
    }

    /// <summary>Payload NightActionMessage.</summary>
    /// <remarks>Message "nightAction" (zod NightActionMessage). Gửi: Room.Send(MessageNames.NightAction, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NightActionMessage
    {
        /// <summary>action (zod: one of "repair", "sleep", "guard", "search", "protect", "sabotage", "signal", "forge", "pocket")</summary>
        public string action;
        /// <summary>target (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["action"] = this.action;
            if (this.target != null) w["target"] = this.target;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Action (zod enum/literal).</summary>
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

    /// <summary>Payload NominateMessage.</summary>
    /// <remarks>Message "nominate" (zod NominateMessage). Gửi: Room.Send(MessageNames.Nominate, m.ToWire()).</remarks>
    [Serializable]
    public sealed class NominateMessage
    {
        /// <summary>target (zod: length &lt;= 64)</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["target"] = this.target;
            return w;
        }
    }

    /// <summary>Ở sảnh (Đồng đội, Chiến trường): chọn lớp lính cho trận tới.</summary>
    /// <remarks>Message "pickClass" (zod PickClassMessage). Gửi: Room.Send(MessageNames.PickClass, m.ToWire()).</remarks>
    [Serializable]
    public sealed class PickClassMessage
    {
        /// <summary>cls (zod: one of "assault", "recon", "support", "engineer")</summary>
        public string cls;
        /// <summary>aa (zod: boolean, optional (bỏ khi rỗng))</summary>
        public bool? aa;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["cls"] = this.cls;
            if (this.aa.HasValue) w["aa"] = this.aa.Value;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Cls (zod enum/literal).</summary>
        public static class ClsValues
        {
            public const string Assault = "assault";
            public const string Recon = "recon";
            public const string Support = "support";
            public const string Engineer = "engineer";
            public static readonly string[] All = { Assault, Recon, Support, Engineer };
        }
    }

    /// <summary>Chiến trường (ở sảnh): chọn phe.</summary>
    /// <remarks>Message "pickSide" (zod PickSideMessage). Gửi: Room.Send(MessageNames.PickSide, m.ToWire()).</remarks>
    [Serializable]
    public sealed class PickSideMessage
    {
        /// <summary>side (zod: one of "blue", "red")</summary>
        public string side;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["side"] = this.side;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Side (zod enum/literal).</summary>
        public static class SideValues
        {
            public const string Blue = "blue";
            public const string Red = "red";
            public static readonly string[] All = { Blue, Red };
        }
    }

    /// <summary>Payload PickupMessage.</summary>
    /// <remarks>Message "pickup" (zod PickupMessage). Gửi: Room.Send(MessageNames.Pickup, m.ToWire()).</remarks>
    [Serializable]
    public sealed class PickupMessage
    {
        /// <summary>id (zod: length &lt;= 64)</summary>
        public string id;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["id"] = this.id;
            return w;
        }
    }

    /// <summary>Payload PingMessage.</summary>
    /// <remarks>Message "ping" (zod PingMessage). Gửi: Room.Send(MessageNames.Ping, m.ToWire()).</remarks>
    [Serializable]
    public sealed class PingMessage
    {
        /// <summary>kind (zod: one of "spot", "enemy", "danger", "loot", "attack", "defend", "coming", "armor", "seen", "careful")</summary>
        public string kind;
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>y (zod: finite)</summary>
        public double y;
        /// <summary>z (zod: finite)</summary>
        public double z;
        /// <summary>target (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string target;
        /// <summary>item (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string item;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            w["x"] = this.x;
            w["y"] = this.y;
            w["z"] = this.z;
            if (this.target != null) w["target"] = this.target;
            if (this.item != null) w["item"] = this.item;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Spot = "spot";
            public const string Enemy = "enemy";
            public const string Danger = "danger";
            public const string Loot = "loot";
            public const string Attack = "attack";
            public const string Defend = "defend";
            public const string Coming = "coming";
            public const string Armor = "armor";
            public const string Seen = "seen";
            public const string Careful = "careful";
            public static readonly string[] All = { Spot, Enemy, Danger, Loot, Attack, Defend, Coming, Armor, Seen, Careful };
        }
    }

    /// <summary>Payload PlaceMessage.</summary>
    /// <remarks>Message "place" (zod PlaceMessage). Gửi: Room.Send(MessageNames.Place, m.ToWire()).</remarks>
    [Serializable]
    public sealed class PlaceMessage
    {
        /// <summary>uid (zod: length &lt;= 64)</summary>
        public string uid;
        /// <summary>x (zod: integer, &gt;= 0, &lt;= 15)</summary>
        public int x;
        /// <summary>y (zod: integer, &gt;= 0, &lt;= 15)</summary>
        public int y;
        /// <summary>rot (zod: one of 0, 1)</summary>
        public int rot;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["uid"] = this.uid;
            w["x"] = this.x;
            w["y"] = this.y;
            w["rot"] = this.rot;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Rot (zod enum/literal).</summary>
        public static class RotValues
        {
            public const int V0 = 0;
            public const int V1 = 1;
            public static readonly int[] All = { V0, V1 };
        }
    }

    /// <summary>Đã gục: nhập vào một máy còn sống trong đội mình (theo id, hay theo ô 1–5 trong đội: xem `squadSlots`).</summary>
    /// <remarks>Message "possess" (zod PossessMessage). Gửi: Room.Send(MessageNames.Possess, m.ToWire()).</remarks>
    [Serializable]
    public sealed class PossessMessage
    {
        /// <summary>id (zod: length &lt;= 64, optional (bỏ khi rỗng))</summary>
        public string id;
        /// <summary>slot (zod: integer, &gt;= 1, &lt;= 5, optional (bỏ khi rỗng))</summary>
        public int? slot;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            if (this.id != null) w["id"] = this.id;
            if (this.slot.HasValue) w["slot"] = this.slot.Value;
            return w;
        }
    }

    /// <summary>Payload RadioMessage.</summary>
    /// <remarks>Message "radio" (zod RadioMessage). Gửi: Room.Send(MessageNames.Radio, m.ToWire()).</remarks>
    [Serializable]
    public sealed class RadioMessage
    {
        /// <summary>line (zod: one of "help", "ammo", "medic", "attack", "defend", "ack", "retreat", "thanks")</summary>
        public string line;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["line"] = this.line;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Line (zod enum/literal).</summary>
        public static class LineValues
        {
            public const string Help = "help";
            public const string Ammo = "ammo";
            public const string Medic = "medic";
            public const string Attack = "attack";
            public const string Defend = "defend";
            public const string Ack = "ack";
            public const string Retreat = "retreat";
            public const string Thanks = "thanks";
            public static readonly string[] All = { Help, Ammo, Medic, Attack, Defend, Ack, Retreat, Thanks };
        }
    }

    /// <summary>Payload RationMessage.</summary>
    /// <remarks>Message "ration" (zod RationMessage). Gửi: Room.Send(MessageNames.Ration, m.ToWire()).</remarks>
    [Serializable]
    public sealed class RationMessage
    {
        /// <summary>choice (zod: one of "normal", "half", "skip")</summary>
        public string choice;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["choice"] = this.choice;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Choice (zod enum/literal).</summary>
        public static class ChoiceValues
        {
            public const string Normal = "normal";
            public const string Half = "half";
            public const string Skip = "skip";
            public static readonly string[] All = { Normal, Half, Skip };
        }
    }

    /// <summary>Đứng cạnh máy phát hỏng: `hold` true khi bắt đầu giữ E, false khi thả.</summary>
    /// <remarks>Message "repairPower" (zod RepairPowerMessage). Gửi: Room.Send(MessageNames.RepairPower, m.ToWire()).</remarks>
    [Serializable]
    public sealed class RepairPowerMessage
    {
        /// <summary>hold (zod: boolean)</summary>
        public bool hold;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["hold"] = this.hold;
            return w;
        }
    }

    /// <summary>Chiến trường: hồi sinh ở căn cứ ("hq"), cứ điểm phe mình giữ (chữ cái), cạnh tổ trưởng ("lead") hay cạnh một đồng đội cùng tổ do server chọn ("mate"), với lớp lính đã chọn. Client chỉ xin chỗ: vị trí luôn do server tính và có thể từ chối.</summary>
    /// <remarks>Message "respawn" (zod RespawnMessage). Gửi: Room.Send(MessageNames.Respawn, m.ToWire()).</remarks>
    [Serializable]
    public sealed class RespawnMessage
    {
        /// <summary>at (zod: length &lt;= 8)</summary>
        public string at;
        /// <summary>role (zod: one of "rifle", "sniper", "support", "antitank", "tanker")</summary>
        public string role;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["at"] = this.at;
            w["role"] = this.role;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Role (zod enum/literal).</summary>
        public static class RoleValues
        {
            public const string Rifle = "rifle";
            public const string Sniper = "sniper";
            public const string Support = "support";
            public const string Antitank = "antitank";
            public const string Tanker = "tanker";
            public static readonly string[] All = { Rifle, Sniper, Support, Antitank, Tanker };
        }
    }

    /// <summary>Payload SellMessage.</summary>
    /// <remarks>Message "sell" (zod SellMessage). Gửi: Room.Send(MessageNames.Sell, m.ToWire()).</remarks>
    [Serializable]
    public sealed class SellMessage
    {
        /// <summary>uid (zod: length &lt;= 64)</summary>
        public string uid;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["uid"] = this.uid;
            return w;
        }
    }

    /// <summary>Payload SettingsMessage.</summary>
    /// <remarks>Message "settings" (zod SettingsMessage). Gửi: Room.Send(MessageNames.Settings, m.ToWire()).</remarks>
    [Serializable]
    public sealed class SettingsMessage
    {
        /// <summary>difficulty (zod: one of "easy", "normal", "hard", optional (bỏ khi rỗng))</summary>
        public string difficulty;
        /// <summary>nightSeconds (zod: one of 60, 90, 120, optional (bỏ khi rỗng))</summary>
        public int? nightSeconds;
        /// <summary>Chủ phòng chọn bản đồ: nhập seed để chơi lại một bản đồ hay, hoặc gieo ngẫu nhiên. (zod: integer, &gt;= 1, &lt;= 4294967295, optional (bỏ khi rỗng))</summary>
        public long? worldSeed;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            if (this.difficulty != null) w["difficulty"] = this.difficulty;
            if (this.nightSeconds.HasValue) w["nightSeconds"] = this.nightSeconds.Value;
            if (this.worldSeed.HasValue) w["worldSeed"] = this.worldSeed.Value;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Difficulty (zod enum/literal).</summary>
        public static class DifficultyValues
        {
            public const string Easy = "easy";
            public const string Normal = "normal";
            public const string Hard = "hard";
            public static readonly string[] All = { Easy, Normal, Hard };
        }

        /// <summary>Giá trị hợp lệ của field NightSeconds (zod enum/literal).</summary>
        public static class NightSecondsValues
        {
            public const int V60 = 60;
            public const int V90 = 90;
            public const int V120 = 120;
            public static readonly int[] All = { V60, V90, V120 };
        }
    }

    /// <summary>Ra lệnh cho máy lái tăng trong đội lên chiếc xe tăng trống (cùng đội) mình đang nhìn.</summary>
    /// <remarks>Message "squadBoard" (zod SquadBoardMessage). Gửi: Room.Send(MessageNames.SquadBoard, m.ToWire()).</remarks>
    [Serializable]
    public sealed class SquadBoardMessage
    {
        /// <summary>vid (zod: length &lt;= 64)</summary>
        public string vid;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["vid"] = this.vid;
            return w;
        }
    }

    /// <summary>Ra lệnh cho máy trong đội: đi theo mình, giữ chỗ, tới điểm (x, z).</summary>
    /// <remarks>Message "squadOrder" (zod SquadOrderMessage). Gửi: Room.Send(MessageNames.SquadOrder, m.ToWire()).</remarks>
    [Serializable]
    public sealed class SquadOrderMessage
    {
        /// <summary>kind (zod: one of "follow", "hold", "move")</summary>
        public string kind;
        /// <summary>x (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? x;
        /// <summary>z (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? z;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            if (this.x.HasValue) w["x"] = this.x.Value;
            if (this.z.HasValue) w["z"] = this.z.Value;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Follow = "follow";
            public const string Hold = "hold";
            public const string Move = "move";
            public static readonly string[] All = { Follow, Hold, Move };
        }
    }

    /// <summary>Gọi chi viện (phím K): UAV, mưa pháo (toạ độ x, z), thùng chi viện (toạ độ, chọn giáp Juggernaut hay TOW).</summary>
    /// <remarks>Message "streak" (zod StreakMessage). Gửi: Room.Send(MessageNames.Streak, m.ToWire()).</remarks>
    [Serializable]
    public sealed class StreakMessage
    {
        /// <summary>kind (zod: one of "uav", "artillery", "airdrop")</summary>
        public string kind;
        /// <summary>x (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? x;
        /// <summary>z (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? z;
        /// <summary>pick (zod: one of "jugg", "tow", optional (bỏ khi rỗng))</summary>
        public string pick;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            if (this.x.HasValue) w["x"] = this.x.Value;
            if (this.z.HasValue) w["z"] = this.z.Value;
            if (this.pick != null) w["pick"] = this.pick;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Uav = "uav";
            public const string Artillery = "artillery";
            public const string Airdrop = "airdrop";
            public static readonly string[] All = { Uav, Artillery, Airdrop };
        }

        /// <summary>Giá trị hợp lệ của field Pick (zod enum/literal).</summary>
        public static class PickValues
        {
            public const string Jugg = "jugg";
            public const string Tow = "tow";
            public static readonly string[] All = { Jugg, Tow };
        }
    }

    /// <summary>Khảo sát kín: đêm nay nghi ai (null là không nghi ai).</summary>
    /// <remarks>Message "suspect" (zod SuspectMessage). Gửi: Room.Send(MessageNames.Suspect, m.ToWire()).</remarks>
    [Serializable]
    public sealed class SuspectMessage
    {
        /// <summary>target (zod: length &lt;= 64, nullable)</summary>
        public string target;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["target"] = this.target;
            return w;
        }
    }

    /// <summary>Payload SwitchMessage.</summary>
    /// <remarks>Message "switchSlot" (zod SwitchMessage). Gửi: Room.Send(MessageNames.SwitchSlot, m.ToWire()).</remarks>
    [Serializable]
    public sealed class SwitchMessage
    {
        /// <summary>slot (zod: one of "primary1", "primary2", "pistol", "frag", "smoke", "flash", "mine", "gadget1", "gadget2", "")</summary>
        public string slot;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["slot"] = this.slot;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Slot (zod enum/literal).</summary>
        public static class SlotValues
        {
            public const string Primary1 = "primary1";
            public const string Primary2 = "primary2";
            public const string Pistol = "pistol";
            public const string Frag = "frag";
            public const string Smoke = "smoke";
            public const string Flash = "flash";
            public const string Mine = "mine";
            public const string Gadget1 = "gadget1";
            public const string Gadget2 = "gadget2";
            public const string Empty = "";
            public static readonly string[] All = { Primary1, Primary2, Pistol, Frag, Smoke, Flash, Mine, Gadget1, Gadget2, Empty };
        }
    }

    /// <summary>Bắn pháo xe tăng theo hướng tháp pháo, góc nòng hiện tại.</summary>
    /// <remarks>Message "tankFire" (zod TankFireMessage). Gửi: Room.Send(MessageNames.TankFire, m.ToWire()).</remarks>
    [Serializable]
    public sealed class TankFireMessage
    {
        /// <summary>turret (zod: finite)</summary>
        public double turret;
        /// <summary>pitch (zod: finite, &gt;= -1, &lt;= 1)</summary>
        public double pitch;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["turret"] = this.turret;
            w["pitch"] = this.pitch;
            return w;
        }
    }

    /// <summary>Ném món đang cầm theo hướng đang nhìn; `power` 0–1 là lực ném.</summary>
    /// <remarks>Message "throw" (zod ThrowMessage). Gửi: Room.Send(MessageNames.Throw, m.ToWire()).</remarks>
    [Serializable]
    public sealed class ThrowMessage
    {
        /// <summary>yaw (zod: finite, &gt;= -100, &lt;= 100)</summary>
        public double yaw;
        /// <summary>pitch (zod: finite, &gt;= -100, &lt;= 100)</summary>
        public double pitch;
        /// <summary>power (zod: finite, &gt;= 0, &lt;= 1)</summary>
        public double power;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["yaw"] = this.yaw;
            w["pitch"] = this.pitch;
            w["power"] = this.power;
            return w;
        }
    }

    /// <summary>Đang giữ chuột lái tên lửa TOW: mắt (camera) và hướng ngắm, gửi đều đặn trong lúc tên lửa còn bay.</summary>
    /// <remarks>Message "towSteer" (zod TowSteerMessage). Gửi: Room.Send(MessageNames.TowSteer, m.ToWire()).</remarks>
    [Serializable]
    public sealed class TowSteerMessage
    {
        /// <summary>o (zod: exactly 3 items)</summary>
        public double[] o;
        /// <summary>d (zod: exactly 3 items)</summary>
        public double[] d;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["o"] = this.o;
            w["d"] = this.d;
            return w;
        }
    }

    /// <summary>Payload TriggerMessage.</summary>
    /// <remarks>Message "trigger" (zod TriggerMessage). Gửi: Room.Send(MessageNames.Trigger, m.ToWire()).</remarks>
    [Serializable]
    public sealed class TriggerMessage
    {
        /// <summary>anchorId (zod: length &lt;= 64)</summary>
        public string anchorId;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["anchorId"] = this.anchorId;
            return w;
        }
    }

    /// <summary>Payload UnplaceMessage.</summary>
    /// <remarks>Message "unplace" (zod UnplaceMessage). Gửi: Room.Send(MessageNames.Unplace, m.ToWire()).</remarks>
    [Serializable]
    public sealed class UnplaceMessage
    {
        /// <summary>uid (zod: length &lt;= 64)</summary>
        public string uid;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["uid"] = this.uid;
            return w;
        }
    }

    /// <summary>Dùng món đang cầm: ăn uống, trồng cây, đặt lửa trại (ở vị trí x, z trước mặt).</summary>
    /// <remarks>Message "use" (zod UseMessage). Gửi: Room.Send(MessageNames.Use, m.ToWire()).</remarks>
    [Serializable]
    public sealed class UseMessage
    {
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>z (zod: finite)</summary>
        public double z;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["x"] = this.x;
            w["z"] = this.z;
            return w;
        }
    }

    /// <summary>Xạ thủ đại liên xoay súng (hướng thế giới, góc ngẩng; cối ngẩng tới 85° nên cho tới 1,6 rad).</summary>
    /// <remarks>Message "vehicleAim" (zod VehicleAimMessage). Gửi: Room.Send(MessageNames.VehicleAim, m.ToWire()).</remarks>
    [Serializable]
    public sealed class VehicleAimMessage
    {
        /// <summary>turret (zod: finite)</summary>
        public double turret;
        /// <summary>pitch (zod: finite, &gt;= -1, &lt;= 1.6)</summary>
        public double pitch;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["turret"] = this.turret;
            w["pitch"] = this.pitch;
            return w;
        }
    }

    /// <summary>Xạ thủ đại liên bắn một phát: đầu nòng, hướng tia, người máy mình thấy trúng (server kiểm tra lại như súng cầm tay).</summary>
    /// <remarks>Message "vehicleGun" (zod VehicleGunMessage). Gửi: Room.Send(MessageNames.VehicleGun, m.ToWire()).</remarks>
    [Serializable]
    public sealed class VehicleGunMessage
    {
        /// <summary>o (zod: exactly 3 items)</summary>
        public double[] o;
        /// <summary>d (zod: exactly 3 items)</summary>
        public double[] d;
        /// <summary>hits (zod: array, length &lt;= 1)</summary>
        public HitsItem[] hits;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["o"] = this.o;
            w["d"] = this.d;
            w["hits"] = WireUtil.Each(this.hits, e => e.ToWire());
            return w;
        }

        /// <summary>Payload HitsItem.</summary>
        [Serializable]
        public sealed class HitsItem
        {
            /// <summary>target (zod: length &lt;= 64)</summary>
            public string target;
            /// <summary>part (zod: one of "head", "body")</summary>
            public string part;
            /// <summary>d (zod: finite, &gt;= 0, &lt;= 1000)</summary>
            public double d;
            /// <summary>ray (zod: integer, &gt;= 0, &lt;= 0)</summary>
            public int ray;

            /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
            public Dictionary<string, object> ToWire()
            {
                var w = new Dictionary<string, object>();
                w["target"] = this.target;
                w["part"] = this.part;
                w["d"] = this.d;
                w["ray"] = this.ray;
                return w;
            }

            /// <summary>Giá trị hợp lệ của field Part (zod enum/literal).</summary>
            public static class PartValues
            {
                public const string Head = "head";
                public const string Body = "body";
                public static readonly string[] All = { Head, Body };
            }
        }
    }

    /// <summary>Lái xe tăng: vị trí, hướng thân, hướng tháp pháo, góc nòng (máy người lái tự tính, server kiểm tra tốc độ).</summary>
    /// <remarks>Message "vehicleMove" (zod VehicleMoveMessage). Gửi: Room.Send(MessageNames.VehicleMove, m.ToWire()).</remarks>
    [Serializable]
    public sealed class VehicleMoveMessage
    {
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>y (zod: finite)</summary>
        public double y;
        /// <summary>z (zod: finite)</summary>
        public double z;
        /// <summary>rotY (zod: finite)</summary>
        public double rotY;
        /// <summary>turret (zod: finite)</summary>
        public double turret;
        /// <summary>pitch (zod: finite, &gt;= -1, &lt;= 1)</summary>
        public double pitch;
        /// <summary>moving (zod: boolean)</summary>
        public bool moving;
        /// <summary>Trực thăng: góc chúc mũi, nghiêng cánh, tốc độ va chạm máy phi công vừa tính (m/s, 0 là không va chạm). (zod: finite, &gt;= -1, &lt;= 1, optional (bỏ khi rỗng))</summary>
        public double? tilt;
        /// <summary>roll (zod: finite, &gt;= -1.3, &lt;= 1.3, optional (bỏ khi rỗng))</summary>
        public double? roll;
        /// <summary>impact (zod: finite, &gt;= 0, &lt;= 200, optional (bỏ khi rỗng))</summary>
        public double? impact;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["x"] = this.x;
            w["y"] = this.y;
            w["z"] = this.z;
            w["rotY"] = this.rotY;
            w["turret"] = this.turret;
            w["pitch"] = this.pitch;
            w["moving"] = this.moving;
            if (this.tilt.HasValue) w["tilt"] = this.tilt.Value;
            if (this.roll.HasValue) w["roll"] = this.roll.Value;
            if (this.impact.HasValue) w["impact"] = this.impact.Value;
            return w;
        }
    }

    /// <summary>Đổi ghế trên xe đang ngồi (0 là ghế lái).</summary>
    /// <remarks>Message "vehicleSeat" (zod VehicleSeatMessage). Gửi: Room.Send(MessageNames.VehicleSeat, m.ToWire()).</remarks>
    [Serializable]
    public sealed class VehicleSeatMessage
    {
        /// <summary>seat (zod: integer, &gt;= 0, &lt;= 4)</summary>
        public int seat;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["seat"] = this.seat;
            return w;
        }
    }

    /// <summary>Client gửi lên: `to` là id người nhận.</summary>
    /// <remarks>Message "voiceSignal" (zod VoiceSignalMessage). Gửi: Room.Send(VoiceMessageNames.Signal, m.ToWire()). Union theo "kind".</remarks>
    [Serializable]
    public sealed class VoiceSignalMessage
    {
        /// <summary>kind (zod: one of "offer", "answer", "ice", "hello", "bye")</summary>
        public string kind;
        /// <summary>to (zod: length &gt;= 1, length &lt;= 64)</summary>
        public string to;
        /// <summary>sdp (zod: length &gt;= 1, length &lt;= 16000, optional (bỏ khi rỗng))</summary>
        public string sdp;
        /// <summary>candidate (zod: length &lt;= 1024, optional (bỏ khi rỗng))</summary>
        public string candidate;
        /// <summary>sdpMid (zod: length &lt;= 64, optional (bỏ khi rỗng), nullable)</summary>
        public string sdpMid;
        /// <summary>sdpMLineIndex (zod: integer, &gt;= 0, &lt;= 64, optional (bỏ khi rỗng), nullable)</summary>
        public int? sdpMLineIndex;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["kind"] = this.kind;
            w["to"] = this.to;
            if (this.sdp != null) w["sdp"] = this.sdp;
            if (this.candidate != null) w["candidate"] = this.candidate;
            if (this.sdpMid != null) w["sdpMid"] = this.sdpMid;
            if (this.sdpMLineIndex.HasValue) w["sdpMLineIndex"] = this.sdpMLineIndex.Value;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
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

    /// <summary>Payload VoiceTalkMessage.</summary>
    /// <remarks>Message "voiceTalk" (zod VoiceTalkMessage). Gửi: Room.Send(VoiceMessageNames.Talk, m.ToWire()).</remarks>
    [Serializable]
    public sealed class VoiceTalkMessage
    {
        /// <summary>on (zod: boolean)</summary>
        public bool on;
        /// <summary>radio (zod: boolean)</summary>
        public bool radio;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["on"] = this.on;
            w["radio"] = this.radio;
            return w;
        }
    }

    /// <summary>Chiến trường: lệnh cho các máy cùng phe (chọn trên bản đồ lớn): "attack" đánh chiếm vùng tròn (x, z, r), "hold" vào vùng đó nấp giữ, "free" thôi lệnh (máy tự chọn cứ điểm như cũ).</summary>
    /// <remarks>Message "warCommand" (zod WarCommandMessage). Gửi: Room.Send(MessageNames.WarCommand, m.ToWire()).</remarks>
    [Serializable]
    public sealed class WarCommandMessage
    {
        /// <summary>ids (zod: array, length &lt;= 60)</summary>
        public string[] ids;
        /// <summary>kind (zod: one of "attack", "hold", "free")</summary>
        public string kind;
        /// <summary>x (zod: finite)</summary>
        public double x;
        /// <summary>z (zod: finite)</summary>
        public double z;
        /// <summary>r (zod: finite, optional (bỏ khi rỗng))</summary>
        public double? r;

        /// <summary>Dict gửi đi (MsgPack): bỏ field optional đang rỗng, giữ đúng tên trên dây. Gửi cái này, không gửi thẳng object.</summary>
        public Dictionary<string, object> ToWire()
        {
            var w = new Dictionary<string, object>();
            w["ids"] = this.ids;
            w["kind"] = this.kind;
            w["x"] = this.x;
            w["z"] = this.z;
            if (this.r.HasValue) w["r"] = this.r.Value;
            return w;
        }

        /// <summary>Giá trị hợp lệ của field Kind (zod enum/literal).</summary>
        public static class KindValues
        {
            public const string Attack = "attack";
            public const string Hold = "hold";
            public const string Free = "free";
            public static readonly string[] All = { Attack, Hold, Free };
        }
    }
}
