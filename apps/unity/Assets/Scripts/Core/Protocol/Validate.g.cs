// Sinh bởi scripts/unity/messages.ts (pnpm messages:unity) từ packages/protocol. Đừng sửa tay: sửa zod rồi chạy lại.
using System;

namespace TenTides.Core.Protocol
{
    /// <summary>Hàm tiện ích: JS trim (đúng bộ khoảng trắng của JS), đếm code point (zod đếm như vậy), bọc mảng.</summary>
    public static class WireUtil
    {
        /// <summary>Đúng String.prototype.trim của JS (không gồm U+0085, có gồm U+FEFF).</summary>
        public static string JsTrim(string s)
        {
            int a = 0, b = s.Length;
            while (a < b && IsJsSpace(s[a])) a++;
            while (b > a && IsJsSpace(s[b - 1])) b--;
            return s.Substring(a, b - a);
        }

        private static bool IsJsSpace(char c)
        {
            return c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r' || c == ' ' || c == '\u00a0' || c == '\u1680'
                || (c >= '\u2000' && c <= '\u200a') || c == '\u2028' || c == '\u2029' || c == '\u202f' || c == '\u205f'
                || c == '\u3000' || c == '\ufeff';
        }

        /// <summary>Số code point (surrogate pair tính 1), giống codePointLength của zod.</summary>
        public static int CpLength(string s)
        {
            int count = s.Length;
            for (int i = 0; i < s.Length - 1; i++)
            {
                if (char.IsHighSurrogate(s[i]) && char.IsLowSurrogate(s[i + 1])) { count--; i++; }
            }
            return count;
        }

        public static string Err(string path, string msg) => path + ": " + msg;

        /// <summary>Mảng đối tượng thành mảng dict (null giữ null).</summary>
        public static object[] Each<T>(T[] items, Func<T, object> f)
        {
            if (items == null) return null;
            var r = new object[items.Length];
            for (int i = 0; i < items.Length; i++) r[i] = f(items[i]);
            return r;
        }
    }

    /// <summary>Kiểm payload theo đúng ràng buộc zod (server ngắt client nếu sai). Trả null nếu đúng, không thì lý do.</summary>
    public static class MessageValidator
    {
        /// <summary>Kiểm AaLockMessage (message "aaLock").</summary>
        public static string Validate(AaLockMessage m) => Check_AaLockMessage(m, "aaLock");

        /// <summary>Kiểm AidMessage (message "aid").</summary>
        public static string Validate(AidMessage m) => Check_AidMessage(m, "aid");

        /// <summary>Kiểm AssassinateMessage (message "assassinate").</summary>
        public static string Validate(AssassinateMessage m) => Check_AssassinateMessage(m, "assassinate");

        /// <summary>Kiểm AttackMessage (message "attack").</summary>
        public static string Validate(AttackMessage m) => Check_AttackMessage(m, "attack");

        /// <summary>Kiểm BagActMessage (message "bagAct").</summary>
        public static string Validate(BagActMessage m) => Check_BagActMessage(m, "bagAct");

        /// <summary>Kiểm BallotMessage (message "ballot").</summary>
        public static string Validate(BallotMessage m) => Check_BallotMessage(m, "ballot");

        /// <summary>Kiểm BattleBuyMessage (message "battleBuy").</summary>
        public static string Validate(BattleBuyMessage m) => Check_BattleBuyMessage(m, "battleBuy");

        /// <summary>Kiểm BattleSettingsMessage (message "battleSettings").</summary>
        public static string Validate(BattleSettingsMessage m) => Check_BattleSettingsMessage(m, "battleSettings");

        /// <summary>Kiểm BattleThrowMessage (message "battleThrow").</summary>
        public static string Validate(BattleThrowMessage m) => Check_BattleThrowMessage(m, "battleThrow");

        /// <summary>Kiểm BuildMessage (message "build").</summary>
        public static string Validate(BuildMessage m) => Check_BuildMessage(m, "build");

        /// <summary>Kiểm BuyMessage (message "buy").</summary>
        public static string Validate(BuyMessage m) => Check_BuyMessage(m, "buy");

        /// <summary>Kiểm ChatMessage (message "chat").</summary>
        public static string Validate(ChatMessage m) => Check_ChatMessage(m, "chat");

        /// <summary>Kiểm ChooseMessage (message "choose").</summary>
        public static string Validate(ChooseMessage m) => Check_ChooseMessage(m, "choose");

        /// <summary>Kiểm ClimbMessage (message "climb").</summary>
        public static string Validate(ClimbMessage m) => Check_ClimbMessage(m, "climb");

        /// <summary>Kiểm CookMessage (message "cook").</summary>
        public static string Validate(CookMessage m) => Check_CookMessage(m, "cook");

        /// <summary>Kiểm CraftMessage (message "craft").</summary>
        public static string Validate(CraftMessage m) => Check_CraftMessage(m, "craft");

        /// <summary>Kiểm CreateCharacterMessage (message "createCharacter").</summary>
        public static string Validate(CreateCharacterMessage m) => Check_CreateCharacterMessage(m, "createCharacter");

        /// <summary>Kiểm DragMessage (message "drag").</summary>
        public static string Validate(DragMessage m) => Check_DragMessage(m, "drag");

        /// <summary>Kiểm FireMessage (message "fire").</summary>
        public static string Validate(FireMessage m) => Check_FireMessage(m, "fire");

        /// <summary>Kiểm GadgetMessage (message "gadget").</summary>
        public static string Validate(GadgetMessage m) => Check_GadgetMessage(m, "gadget");

        /// <summary>Kiểm GhostActionMessage (message "ghostAction").</summary>
        public static string Validate(GhostActionMessage m) => Check_GhostActionMessage(m, "ghostAction");

        /// <summary>Kiểm GiveMessage (message "give").</summary>
        public static string Validate(GiveMessage m) => Check_GiveMessage(m, "give");

        /// <summary>Kiểm HealMessage (message "heal").</summary>
        public static string Validate(HealMessage m) => Check_HealMessage(m, "heal");

        /// <summary>Kiểm HoldMessage (message "hold").</summary>
        public static string Validate(HoldMessage m) => Check_HoldMessage(m, "hold");

        /// <summary>Kiểm InteractMessage (message "interact").</summary>
        public static string Validate(InteractMessage m) => Check_InteractMessage(m, "interact");

        /// <summary>Kiểm JetFireMessage (message "jetFire").</summary>
        public static string Validate(JetFireMessage m) => Check_JetFireMessage(m, "jetFire");

        /// <summary>Kiểm KickMessage (message "kick").</summary>
        public static string Validate(KickMessage m) => Check_KickMessage(m, "kick");

        /// <summary>Kiểm LightMessage (message "light").</summary>
        public static string Validate(LightMessage m) => Check_LightMessage(m, "light");

        /// <summary>Kiểm MeleeMessage (message "melee").</summary>
        public static string Validate(MeleeMessage m) => Check_MeleeMessage(m, "melee");

        /// <summary>Kiểm MortarFireMessage (message "mortarFire").</summary>
        public static string Validate(MortarFireMessage m) => Check_MortarFireMessage(m, "mortarFire");

        /// <summary>Kiểm MoveMessage (message "move").</summary>
        public static string Validate(MoveMessage m) => Check_MoveMessage(m, "move");

        /// <summary>Kiểm NavalActMessage (message "navalAct").</summary>
        public static string Validate(NavalActMessage m) => Check_NavalActMessage(m, "navalAct");

        /// <summary>Kiểm NavalAimMessage (message "navalAim").</summary>
        public static string Validate(NavalAimMessage m) => Check_NavalAimMessage(m, "navalAim");

        /// <summary>Kiểm NavalFireMessage (message "navalFire").</summary>
        public static string Validate(NavalFireMessage m) => Check_NavalFireMessage(m, "navalFire");

        /// <summary>Kiểm NavalHelmMessage (message "navalHelm").</summary>
        public static string Validate(NavalHelmMessage m) => Check_NavalHelmMessage(m, "navalHelm");

        /// <summary>Kiểm NavalPickMessage (message "navalPick").</summary>
        public static string Validate(NavalPickMessage m) => Check_NavalPickMessage(m, "navalPick");

        /// <summary>Kiểm NavalStationMessage (message "navalStation").</summary>
        public static string Validate(NavalStationMessage m) => Check_NavalStationMessage(m, "navalStation");

        /// <summary>Kiểm NavalUnitMessage (message "navalUnit").</summary>
        public static string Validate(NavalUnitMessage m) => Check_NavalUnitMessage(m, "navalUnit");

        /// <summary>Kiểm NightActionMessage (message "nightAction").</summary>
        public static string Validate(NightActionMessage m) => Check_NightActionMessage(m, "nightAction");

        /// <summary>Kiểm NominateMessage (message "nominate").</summary>
        public static string Validate(NominateMessage m) => Check_NominateMessage(m, "nominate");

        /// <summary>Kiểm PickClassMessage (message "pickClass").</summary>
        public static string Validate(PickClassMessage m) => Check_PickClassMessage(m, "pickClass");

        /// <summary>Kiểm PickSideMessage (message "pickSide").</summary>
        public static string Validate(PickSideMessage m) => Check_PickSideMessage(m, "pickSide");

        /// <summary>Kiểm PickupMessage (message "pickup").</summary>
        public static string Validate(PickupMessage m) => Check_PickupMessage(m, "pickup");

        /// <summary>Kiểm PingMessage (message "ping").</summary>
        public static string Validate(PingMessage m) => Check_PingMessage(m, "ping");

        /// <summary>Kiểm PlaceMessage (message "place").</summary>
        public static string Validate(PlaceMessage m) => Check_PlaceMessage(m, "place");

        /// <summary>Kiểm PossessMessage (message "possess").</summary>
        public static string Validate(PossessMessage m) => Check_PossessMessage(m, "possess");

        /// <summary>Kiểm RadioMessage (message "radio").</summary>
        public static string Validate(RadioMessage m) => Check_RadioMessage(m, "radio");

        /// <summary>Kiểm RationMessage (message "ration").</summary>
        public static string Validate(RationMessage m) => Check_RationMessage(m, "ration");

        /// <summary>Kiểm RepairPowerMessage (message "repairPower").</summary>
        public static string Validate(RepairPowerMessage m) => Check_RepairPowerMessage(m, "repairPower");

        /// <summary>Kiểm RespawnMessage (message "respawn").</summary>
        public static string Validate(RespawnMessage m) => Check_RespawnMessage(m, "respawn");

        /// <summary>Kiểm SellMessage (message "sell").</summary>
        public static string Validate(SellMessage m) => Check_SellMessage(m, "sell");

        /// <summary>Kiểm SettingsMessage (message "settings").</summary>
        public static string Validate(SettingsMessage m) => Check_SettingsMessage(m, "settings");

        /// <summary>Kiểm SquadBoardMessage (message "squadBoard").</summary>
        public static string Validate(SquadBoardMessage m) => Check_SquadBoardMessage(m, "squadBoard");

        /// <summary>Kiểm SquadOrderMessage (message "squadOrder").</summary>
        public static string Validate(SquadOrderMessage m) => Check_SquadOrderMessage(m, "squadOrder");

        /// <summary>Kiểm StreakMessage (message "streak").</summary>
        public static string Validate(StreakMessage m) => Check_StreakMessage(m, "streak");

        /// <summary>Kiểm SuspectMessage (message "suspect").</summary>
        public static string Validate(SuspectMessage m) => Check_SuspectMessage(m, "suspect");

        /// <summary>Kiểm SwitchMessage (message "switchSlot").</summary>
        public static string Validate(SwitchMessage m) => Check_SwitchMessage(m, "switchSlot");

        /// <summary>Kiểm TankFireMessage (message "tankFire").</summary>
        public static string Validate(TankFireMessage m) => Check_TankFireMessage(m, "tankFire");

        /// <summary>Kiểm ThrowMessage (message "throw").</summary>
        public static string Validate(ThrowMessage m) => Check_ThrowMessage(m, "throw");

        /// <summary>Kiểm TowSteerMessage (message "towSteer").</summary>
        public static string Validate(TowSteerMessage m) => Check_TowSteerMessage(m, "towSteer");

        /// <summary>Kiểm TriggerMessage (message "trigger").</summary>
        public static string Validate(TriggerMessage m) => Check_TriggerMessage(m, "trigger");

        /// <summary>Kiểm UnplaceMessage (message "unplace").</summary>
        public static string Validate(UnplaceMessage m) => Check_UnplaceMessage(m, "unplace");

        /// <summary>Kiểm UseMessage (message "use").</summary>
        public static string Validate(UseMessage m) => Check_UseMessage(m, "use");

        /// <summary>Kiểm VehicleAimMessage (message "vehicleAim").</summary>
        public static string Validate(VehicleAimMessage m) => Check_VehicleAimMessage(m, "vehicleAim");

        /// <summary>Kiểm VehicleGunMessage (message "vehicleGun").</summary>
        public static string Validate(VehicleGunMessage m) => Check_VehicleGunMessage(m, "vehicleGun");

        /// <summary>Kiểm VehicleMoveMessage (message "vehicleMove").</summary>
        public static string Validate(VehicleMoveMessage m) => Check_VehicleMoveMessage(m, "vehicleMove");

        /// <summary>Kiểm VehicleSeatMessage (message "vehicleSeat").</summary>
        public static string Validate(VehicleSeatMessage m) => Check_VehicleSeatMessage(m, "vehicleSeat");

        /// <summary>Kiểm VoiceSignalMessage (message "voiceSignal").</summary>
        public static string Validate(VoiceSignalMessage m) => Check_VoiceSignalMessage(m, "voiceSignal");

        /// <summary>Kiểm VoiceTalkMessage (message "voiceTalk").</summary>
        public static string Validate(VoiceTalkMessage m) => Check_VoiceTalkMessage(m, "voiceTalk");

        /// <summary>Kiểm WarCommandMessage (message "warCommand").</summary>
        public static string Validate(WarCommandMessage m) => Check_WarCommandMessage(m, "warCommand");

        private static string Check_AaLockMessage(AaLockMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.vid != null)) return WireUtil.Err(p + ".vid", "required");
            if (WireUtil.CpLength(m.vid) > 64) return WireUtil.Err(p + ".vid", "length must be <= 64");
            return null;
        }

        private static string Check_AidMessage(AidMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            return null;
        }

        private static string Check_AssassinateMessage(AssassinateMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            return null;
        }

        private static string Check_AttackMessage(AttackMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.yaw) || double.IsInfinity(m.yaw)) return WireUtil.Err(p + ".yaw", "must be a finite number");
            if (m.yaw < (-100)) return WireUtil.Err(p + ".yaw", "must be >= -100");
            if (m.yaw > 100) return WireUtil.Err(p + ".yaw", "must be <= 100");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-100)) return WireUtil.Err(p + ".pitch", "must be >= -100");
            if (m.pitch > 100) return WireUtil.Err(p + ".pitch", "must be <= 100");
            return null;
        }

        private static string Check_BagActMessage(BagActMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.op == null) return WireUtil.Err(p + ".op", "required");
            switch (m.op)
            {
                case BagActMessage.OpValues.Equip:
                {
                    if (!(m.i.HasValue)) return WireUtil.Err(p + ".i", "required");
                    if (m.i.Value < 0) return WireUtil.Err(p + ".i", "must be >= 0");
                    if (m.i.Value > 11) return WireUtil.Err(p + ".i", "must be <= 11");
                    if (!(m.slot != null)) return WireUtil.Err(p + ".slot", "required");
                    if (System.Array.IndexOf(BagActMessage.SlotValues.All, m.slot) < 0) return WireUtil.Err(p + ".slot", "not one of the allowed values");
                    break;
                }
                case BagActMessage.OpValues.Unequip:
                {
                    if (!(m.slot != null)) return WireUtil.Err(p + ".slot", "required");
                    if (System.Array.IndexOf(BagActMessage.SlotValues.All, m.slot) < 0) return WireUtil.Err(p + ".slot", "not one of the allowed values");
                    if (!(m.part != null)) return WireUtil.Err(p + ".part", "required");
                    if (System.Array.IndexOf(BagActMessage.PartValues.All, m.part) < 0) return WireUtil.Err(p + ".part", "not one of the allowed values");
                    break;
                }
                case BagActMessage.OpValues.Swap:
                {
                    if (!(m.from != null)) return WireUtil.Err(p + ".from", "required");
                    if (System.Array.IndexOf(BagActMessage.FromValues.All, m.from) < 0) return WireUtil.Err(p + ".from", "not one of the allowed values");
                    if (!(m.to != null)) return WireUtil.Err(p + ".to", "required");
                    if (System.Array.IndexOf(BagActMessage.ToValues.All, m.to) < 0) return WireUtil.Err(p + ".to", "not one of the allowed values");
                    if (!(m.part != null)) return WireUtil.Err(p + ".part", "required");
                    if (System.Array.IndexOf(BagActMessage.PartValues.All, m.part) < 0) return WireUtil.Err(p + ".part", "not one of the allowed values");
                    break;
                }
                case BagActMessage.OpValues.Drop:
                {
                    if (!(m.i.HasValue)) return WireUtil.Err(p + ".i", "required");
                    if (m.i.Value < 0) return WireUtil.Err(p + ".i", "must be >= 0");
                    if (m.i.Value > 11) return WireUtil.Err(p + ".i", "must be <= 11");
                    break;
                }
                default: return WireUtil.Err(p + ".op", "not one of the allowed values");
            }
            return null;
        }

        private static string Check_BallotMessage(BallotMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            return null;
        }

        private static string Check_BattleBuyMessage(BattleBuyMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.item != null)) return WireUtil.Err(p + ".item", "required");
            if (WireUtil.CpLength(m.item) > 40) return WireUtil.Err(p + ".item", "length must be <= 40");
            return null;
        }

        private static string Check_BattleSettingsMessage(BattleSettingsMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.bots.HasValue)
            {
                if (m.bots.Value < 0) return WireUtil.Err(p + ".bots", "must be >= 0");
                if (m.bots.Value > 255) return WireUtil.Err(p + ".bots", "must be <= 255");
            }
            if (m.weather != null)
            {
                if (System.Array.IndexOf(BattleSettingsMessage.WeatherValues.All, m.weather) < 0) return WireUtil.Err(p + ".weather", "not one of the allowed values");
            }
            if (m.time != null)
            {
                if (System.Array.IndexOf(BattleSettingsMessage.TimeValues.All, m.time) < 0) return WireUtil.Err(p + ".time", "not one of the allowed values");
            }
            if (m.mode != null)
            {
                if (System.Array.IndexOf(BattleSettingsMessage.ModeValues.All, m.mode) < 0) return WireUtil.Err(p + ".mode", "not one of the allowed values");
            }
            if (m.tickets.HasValue)
            {
                if (m.tickets.Value < 0) return WireUtil.Err(p + ".tickets", "must be >= 0");
                if (m.tickets.Value > 5000) return WireUtil.Err(p + ".tickets", "must be <= 5000");
            }
            if (m.map != null)
            {
                if (WireUtil.CpLength(m.map) > 32) return WireUtil.Err(p + ".map", "length must be <= 32");
            }
            return null;
        }

        private static string Check_BattleThrowMessage(BattleThrowMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(BattleThrowMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            if (!(m.o != null)) return WireUtil.Err(p + ".o", "required");
            if (m.o.Length != 3) return WireUtil.Err(p + ".o", "must have exactly 3 numbers");
            if (double.IsNaN(m.o[0]) || double.IsInfinity(m.o[0])) return WireUtil.Err(p + ".o" + "[0]", "must be a finite number");
            if (double.IsNaN(m.o[1]) || double.IsInfinity(m.o[1])) return WireUtil.Err(p + ".o" + "[1]", "must be a finite number");
            if (double.IsNaN(m.o[2]) || double.IsInfinity(m.o[2])) return WireUtil.Err(p + ".o" + "[2]", "must be a finite number");
            if (!(m.v != null)) return WireUtil.Err(p + ".v", "required");
            if (m.v.Length != 3) return WireUtil.Err(p + ".v", "must have exactly 3 numbers");
            if (double.IsNaN(m.v[0]) || double.IsInfinity(m.v[0])) return WireUtil.Err(p + ".v" + "[0]", "must be a finite number");
            if (double.IsNaN(m.v[1]) || double.IsInfinity(m.v[1])) return WireUtil.Err(p + ".v" + "[1]", "must be a finite number");
            if (double.IsNaN(m.v[2]) || double.IsInfinity(m.v[2])) return WireUtil.Err(p + ".v" + "[2]", "must be a finite number");
            return null;
        }

        private static string Check_BuildMessage(BuildMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (WireUtil.CpLength(m.kind) > 64) return WireUtil.Err(p + ".kind", "length must be <= 64");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            if (double.IsNaN(m.rot) || double.IsInfinity(m.rot)) return WireUtil.Err(p + ".rot", "must be a finite number");
            if (m.rot < (-100)) return WireUtil.Err(p + ".rot", "must be >= -100");
            if (m.rot > 100) return WireUtil.Err(p + ".rot", "must be <= 100");
            if (m.level.HasValue)
            {
                if (m.level.Value < 0) return WireUtil.Err(p + ".level", "must be >= 0");
                if (m.level.Value > 3) return WireUtil.Err(p + ".level", "must be <= 3");
            }
            return null;
        }

        private static string Check_BuyMessage(BuyMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.itemId != null)) return WireUtil.Err(p + ".itemId", "required");
            if (WireUtil.CpLength(m.itemId) > 64) return WireUtil.Err(p + ".itemId", "length must be <= 64");
            return null;
        }

        private static string Check_ChatMessage(ChatMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.text != null)) return WireUtil.Err(p + ".text", "required");
            var s0 = WireUtil.JsTrim(m.text);
            if (WireUtil.CpLength(s0) < 1) return WireUtil.Err(p + ".text", "length must be >= 1");
            if (WireUtil.CpLength(s0) > 200) return WireUtil.Err(p + ".text", "length must be <= 200");
            return null;
        }

        private static string Check_ChooseMessage(ChooseMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.anchorId != null)) return WireUtil.Err(p + ".anchorId", "required");
            if (WireUtil.CpLength(m.anchorId) > 64) return WireUtil.Err(p + ".anchorId", "length must be <= 64");
            if (!(m.choiceId != null)) return WireUtil.Err(p + ".choiceId", "required");
            if (WireUtil.CpLength(m.choiceId) > 64) return WireUtil.Err(p + ".choiceId", "length must be <= 64");
            return null;
        }

        private static string Check_ClimbMessage(ClimbMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.treeId != null)) return WireUtil.Err(p + ".treeId", "required");
            if (WireUtil.CpLength(m.treeId) > 64) return WireUtil.Err(p + ".treeId", "length must be <= 64");
            return null;
        }

        private static string Check_CookMessage(CookMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(CookMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            return null;
        }

        private static string Check_CraftMessage(CraftMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.itemId != null)) return WireUtil.Err(p + ".itemId", "required");
            if (WireUtil.CpLength(m.itemId) > 64) return WireUtil.Err(p + ".itemId", "length must be <= 64");
            return null;
        }

        private static string Check_CreateCharacterMessage(CreateCharacterMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.stats != null)) return WireUtil.Err(p + ".stats", "required");
            { var e0 = Check_CreateCharacterMessage_Stats(m.stats, p + ".stats"); if (e0 != null) return e0; }
            if (!(m.background != null)) return WireUtil.Err(p + ".background", "required");
            if (System.Array.IndexOf(CreateCharacterMessage.BackgroundValues.All, m.background) < 0) return WireUtil.Err(p + ".background", "not one of the allowed values");
            if (!(m.flaw != null)) return WireUtil.Err(p + ".flaw", "required");
            if (System.Array.IndexOf(CreateCharacterMessage.FlawValues.All, m.flaw) < 0) return WireUtil.Err(p + ".flaw", "not one of the allowed values");
            if (!(m.bio != null)) return WireUtil.Err(p + ".bio", "required");
            if (WireUtil.CpLength(m.bio) > 280) return WireUtil.Err(p + ".bio", "length must be <= 280");
            if (!(m.color != null)) return WireUtil.Err(p + ".color", "required");
            if (System.Array.IndexOf(CreateCharacterMessage.ColorValues.All, m.color) < 0) return WireUtil.Err(p + ".color", "not one of the allowed values");
            return null;
        }

        private static string Check_CreateCharacterMessage_Stats(CreateCharacterMessage.Stats m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.strength < 1) return WireUtil.Err(p + ".strength", "must be >= 1");
            if (m.strength > 5) return WireUtil.Err(p + ".strength", "must be <= 5");
            if (m.dexterity < 1) return WireUtil.Err(p + ".dexterity", "must be >= 1");
            if (m.dexterity > 5) return WireUtil.Err(p + ".dexterity", "must be <= 5");
            if (m.intellect < 1) return WireUtil.Err(p + ".intellect", "must be >= 1");
            if (m.intellect > 5) return WireUtil.Err(p + ".intellect", "must be <= 5");
            if (m.charisma < 1) return WireUtil.Err(p + ".charisma", "must be >= 1");
            if (m.charisma > 5) return WireUtil.Err(p + ".charisma", "must be <= 5");
            if (m.nerve < 1) return WireUtil.Err(p + ".nerve", "must be >= 1");
            if (m.nerve > 5) return WireUtil.Err(p + ".nerve", "must be <= 5");
            return null;
        }

        private static string Check_DragMessage(DragMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            return null;
        }

        private static string Check_FireMessage(FireMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.weapon != null)) return WireUtil.Err(p + ".weapon", "required");
            if (WireUtil.CpLength(m.weapon) > 64) return WireUtil.Err(p + ".weapon", "length must be <= 64");
            if (!(m.o != null)) return WireUtil.Err(p + ".o", "required");
            if (m.o.Length != 3) return WireUtil.Err(p + ".o", "must have exactly 3 numbers");
            if (double.IsNaN(m.o[0]) || double.IsInfinity(m.o[0])) return WireUtil.Err(p + ".o" + "[0]", "must be a finite number");
            if (double.IsNaN(m.o[1]) || double.IsInfinity(m.o[1])) return WireUtil.Err(p + ".o" + "[1]", "must be a finite number");
            if (double.IsNaN(m.o[2]) || double.IsInfinity(m.o[2])) return WireUtil.Err(p + ".o" + "[2]", "must be a finite number");
            if (!(m.rays != null)) return WireUtil.Err(p + ".rays", "required");
            if (m.rays.Length < 1) return WireUtil.Err(p + ".rays", "must have >= 1 items");
            if (m.rays.Length > 12) return WireUtil.Err(p + ".rays", "must have <= 12 items");
            for (int i0 = 0; i0 < m.rays.Length; i0++)
            {
                if (m.rays[i0] == null) return WireUtil.Err(p + ".rays" + "[" + i0 + "]", "required");
                if (m.rays[i0].Length != 3) return WireUtil.Err(p + ".rays" + "[" + i0 + "]", "must have exactly 3 numbers");
                if (double.IsNaN(m.rays[i0][0]) || double.IsInfinity(m.rays[i0][0])) return WireUtil.Err(p + ".rays" + "[" + i0 + "]" + "[0]", "must be a finite number");
                if (double.IsNaN(m.rays[i0][1]) || double.IsInfinity(m.rays[i0][1])) return WireUtil.Err(p + ".rays" + "[" + i0 + "]" + "[1]", "must be a finite number");
                if (double.IsNaN(m.rays[i0][2]) || double.IsInfinity(m.rays[i0][2])) return WireUtil.Err(p + ".rays" + "[" + i0 + "]" + "[2]", "must be a finite number");
            }
            if (!(m.hits != null)) return WireUtil.Err(p + ".hits", "required");
            if (m.hits.Length > 12) return WireUtil.Err(p + ".hits", "must have <= 12 items");
            for (int i1 = 0; i1 < m.hits.Length; i1++)
            {
                if (m.hits[i1] == null) return WireUtil.Err(p + ".hits" + "[" + i1 + "]", "required");
                { var e2 = Check_FireMessage_HitsItem(m.hits[i1], p + ".hits" + "[" + i1 + "]"); if (e2 != null) return e2; }
            }
            if (m.t.HasValue)
            {
                if (double.IsNaN(m.t.Value) || double.IsInfinity(m.t.Value)) return WireUtil.Err(p + ".t", "must be a finite number");
            }
            return null;
        }

        private static string Check_FireMessage_HitsItem(FireMessage.HitsItem m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            if (!(m.part != null)) return WireUtil.Err(p + ".part", "required");
            if (System.Array.IndexOf(FireMessage.HitsItem.PartValues.All, m.part) < 0) return WireUtil.Err(p + ".part", "not one of the allowed values");
            if (double.IsNaN(m.d) || double.IsInfinity(m.d)) return WireUtil.Err(p + ".d", "must be a finite number");
            if (m.d < 0) return WireUtil.Err(p + ".d", "must be >= 0");
            if (m.d > 1000) return WireUtil.Err(p + ".d", "must be <= 1000");
            if (m.ray < 0) return WireUtil.Err(p + ".ray", "must be >= 0");
            if (m.ray > 11) return WireUtil.Err(p + ".ray", "must be <= 11");
            return null;
        }

        private static string Check_GadgetMessage(GadgetMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.use != null)) return WireUtil.Err(p + ".use", "required");
            if (System.Array.IndexOf(GadgetMessage.UseValues.All, m.use) < 0) return WireUtil.Err(p + ".use", "not one of the allowed values");
            if (m.o != null)
            {
                if (m.o.Length != 3) return WireUtil.Err(p + ".o", "must have exactly 3 numbers");
                if (double.IsNaN(m.o[0]) || double.IsInfinity(m.o[0])) return WireUtil.Err(p + ".o" + "[0]", "must be a finite number");
                if (double.IsNaN(m.o[1]) || double.IsInfinity(m.o[1])) return WireUtil.Err(p + ".o" + "[1]", "must be a finite number");
                if (double.IsNaN(m.o[2]) || double.IsInfinity(m.o[2])) return WireUtil.Err(p + ".o" + "[2]", "must be a finite number");
            }
            if (m.d != null)
            {
                if (m.d.Length != 3) return WireUtil.Err(p + ".d", "must have exactly 3 numbers");
                if (double.IsNaN(m.d[0]) || double.IsInfinity(m.d[0])) return WireUtil.Err(p + ".d" + "[0]", "must be a finite number");
                if (double.IsNaN(m.d[1]) || double.IsInfinity(m.d[1])) return WireUtil.Err(p + ".d" + "[1]", "must be a finite number");
                if (double.IsNaN(m.d[2]) || double.IsInfinity(m.d[2])) return WireUtil.Err(p + ".d" + "[2]", "must be a finite number");
            }
            if (m.target != null)
            {
                if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            }
            return null;
        }

        private static string Check_GhostActionMessage(GhostActionMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.action != null)) return WireUtil.Err(p + ".action", "required");
            if (System.Array.IndexOf(GhostActionMessage.ActionValues.All, m.action) < 0) return WireUtil.Err(p + ".action", "not one of the allowed values");
            if (m.target != null)
            {
                if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            }
            if (m.text != null)
            {
                if (WireUtil.CpLength(m.text) > 200) return WireUtil.Err(p + ".text", "length must be <= 200");
            }
            return null;
        }

        private static string Check_GiveMessage(GiveMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            return null;
        }

        private static string Check_HealMessage(HealMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(HealMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            return null;
        }

        private static string Check_HoldMessage(HoldMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.uid != null)) return WireUtil.Err(p + ".uid", "required");
            if (WireUtil.CpLength(m.uid) > 64) return WireUtil.Err(p + ".uid", "length must be <= 64");
            return null;
        }

        private static string Check_InteractMessage(InteractMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.targetId != null)) return WireUtil.Err(p + ".targetId", "required");
            if (WireUtil.CpLength(m.targetId) > 64) return WireUtil.Err(p + ".targetId", "length must be <= 64");
            return null;
        }

        private static string Check_JetFireMessage(JetFireMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.w == null) return WireUtil.Err(p + ".w", "required");
            switch (m.w)
            {
                case JetFireMessage.WValues.Bomb:
                {
                    break;
                }
                case JetFireMessage.WValues.Missile:
                {
                    if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
                    if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
                    break;
                }
                default: return WireUtil.Err(p + ".w", "not one of the allowed values");
            }
            return null;
        }

        private static string Check_KickMessage(KickMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.playerId != null)) return WireUtil.Err(p + ".playerId", "required");
            if (WireUtil.CpLength(m.playerId) > 64) return WireUtil.Err(p + ".playerId", "length must be <= 64");
            return null;
        }

        private static string Check_LightMessage(LightMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            return null;
        }

        private static string Check_MeleeMessage(MeleeMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.target != null)
            {
                if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            }
            if (double.IsNaN(m.yaw) || double.IsInfinity(m.yaw)) return WireUtil.Err(p + ".yaw", "must be a finite number");
            return null;
        }

        private static string Check_MortarFireMessage(MortarFireMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.turret) || double.IsInfinity(m.turret)) return WireUtil.Err(p + ".turret", "must be a finite number");
            if (double.IsNaN(m.elev) || double.IsInfinity(m.elev)) return WireUtil.Err(p + ".elev", "must be a finite number");
            if (m.elev < 0) return WireUtil.Err(p + ".elev", "must be >= 0");
            if (m.elev > 1.6) return WireUtil.Err(p + ".elev", "must be <= 1.6");
            return null;
        }

        private static string Check_MoveMessage(MoveMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.y) || double.IsInfinity(m.y)) return WireUtil.Err(p + ".y", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            if (double.IsNaN(m.rotY) || double.IsInfinity(m.rotY)) return WireUtil.Err(p + ".rotY", "must be a finite number");
            if (m.aimPitch.HasValue)
            {
                if (double.IsNaN(m.aimPitch.Value) || double.IsInfinity(m.aimPitch.Value)) return WireUtil.Err(p + ".aimPitch", "must be a finite number");
                if (m.aimPitch.Value < (-2)) return WireUtil.Err(p + ".aimPitch", "must be >= -2");
                if (m.aimPitch.Value > 2) return WireUtil.Err(p + ".aimPitch", "must be <= 2");
            }
            if (m.lean.HasValue)
            {
                if (double.IsNaN(m.lean.Value) || double.IsInfinity(m.lean.Value)) return WireUtil.Err(p + ".lean", "must be a finite number");
                if (m.lean.Value < (-1)) return WireUtil.Err(p + ".lean", "must be >= -1");
                if (m.lean.Value > 1) return WireUtil.Err(p + ".lean", "must be <= 1");
            }
            if (m.gait.HasValue)
            {
                if (m.gait.Value < 0) return WireUtil.Err(p + ".gait", "must be >= 0");
                if (m.gait.Value > 7) return WireUtil.Err(p + ".gait", "must be <= 7");
            }
            if (m.deck != null)
            {
                { var e0 = Check_MoveMessage_Deck(m.deck, p + ".deck"); if (e0 != null) return e0; }
            }
            return null;
        }

        private static string Check_MoveMessage_Deck(MoveMessage.Deck m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.ship != null)) return WireUtil.Err(p + ".ship", "required");
            if (WireUtil.CpLength(m.ship) > 8) return WireUtil.Err(p + ".ship", "length must be <= 8");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.y) || double.IsInfinity(m.y)) return WireUtil.Err(p + ".y", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            return null;
        }

        private static string Check_NavalActMessage(NavalActMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.act != null)) return WireUtil.Err(p + ".act", "required");
            if (System.Array.IndexOf(NavalActMessage.ActValues.All, m.act) < 0) return WireUtil.Err(p + ".act", "not one of the allowed values");
            return null;
        }

        private static string Check_NavalAimMessage(NavalAimMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.yaw) || double.IsInfinity(m.yaw)) return WireUtil.Err(p + ".yaw", "must be a finite number");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-1.6)) return WireUtil.Err(p + ".pitch", "must be >= -1.6");
            if (m.pitch > 1.6) return WireUtil.Err(p + ".pitch", "must be <= 1.6");
            if (m.x.HasValue)
            {
                if (double.IsNaN(m.x.Value) || double.IsInfinity(m.x.Value)) return WireUtil.Err(p + ".x", "must be a finite number");
            }
            if (m.z.HasValue)
            {
                if (double.IsNaN(m.z.Value) || double.IsInfinity(m.z.Value)) return WireUtil.Err(p + ".z", "must be a finite number");
            }
            return null;
        }

        private static string Check_NavalFireMessage(NavalFireMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.weapon != null)) return WireUtil.Err(p + ".weapon", "required");
            if (WireUtil.CpLength(m.weapon) > 16) return WireUtil.Err(p + ".weapon", "length must be <= 16");
            if (double.IsNaN(m.yaw) || double.IsInfinity(m.yaw)) return WireUtil.Err(p + ".yaw", "must be a finite number");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-1.6)) return WireUtil.Err(p + ".pitch", "must be >= -1.6");
            if (m.pitch > 1.6) return WireUtil.Err(p + ".pitch", "must be <= 1.6");
            if (m.x.HasValue)
            {
                if (double.IsNaN(m.x.Value) || double.IsInfinity(m.x.Value)) return WireUtil.Err(p + ".x", "must be a finite number");
            }
            if (m.z.HasValue)
            {
                if (double.IsNaN(m.z.Value) || double.IsInfinity(m.z.Value)) return WireUtil.Err(p + ".z", "must be a finite number");
            }
            return null;
        }

        private static string Check_NavalHelmMessage(NavalHelmMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.throttle) || double.IsInfinity(m.throttle)) return WireUtil.Err(p + ".throttle", "must be a finite number");
            if (m.throttle < (-1)) return WireUtil.Err(p + ".throttle", "must be >= -1");
            if (m.throttle > 1) return WireUtil.Err(p + ".throttle", "must be <= 1");
            if (double.IsNaN(m.rudder) || double.IsInfinity(m.rudder)) return WireUtil.Err(p + ".rudder", "must be a finite number");
            if (m.rudder < (-1)) return WireUtil.Err(p + ".rudder", "must be >= -1");
            if (m.rudder > 1) return WireUtil.Err(p + ".rudder", "must be <= 1");
            if (m.depth.HasValue)
            {
                if (double.IsNaN(m.depth.Value) || double.IsInfinity(m.depth.Value)) return WireUtil.Err(p + ".depth", "must be a finite number");
                if (m.depth.Value < (-60)) return WireUtil.Err(p + ".depth", "must be >= -60");
                if (m.depth.Value > 0) return WireUtil.Err(p + ".depth", "must be <= 0");
            }
            return null;
        }

        private static string Check_NavalPickMessage(NavalPickMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.ship != null)
            {
                if (WireUtil.CpLength(m.ship) > 16) return WireUtil.Err(p + ".ship", "length must be <= 16");
            }
            if (m.side != null)
            {
                if (System.Array.IndexOf(NavalPickMessage.SideValues.All, m.side) < 0) return WireUtil.Err(p + ".side", "not one of the allowed values");
            }
            if (m.station.HasValue)
            {
                if (m.station.Value < 0) return WireUtil.Err(p + ".station", "must be >= 0");
                if (m.station.Value > 2) return WireUtil.Err(p + ".station", "must be <= 2");
            }
            return null;
        }

        private static string Check_NavalStationMessage(NavalStationMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.station < (-1)) return WireUtil.Err(p + ".station", "must be >= -1");
            if (m.station > 2) return WireUtil.Err(p + ".station", "must be <= 2");
            return null;
        }

        private static string Check_NavalUnitMessage(NavalUnitMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.id != null)) return WireUtil.Err(p + ".id", "required");
            if (WireUtil.CpLength(m.id) > 64) return WireUtil.Err(p + ".id", "length must be <= 64");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.y) || double.IsInfinity(m.y)) return WireUtil.Err(p + ".y", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            if (double.IsNaN(m.yaw) || double.IsInfinity(m.yaw)) return WireUtil.Err(p + ".yaw", "must be a finite number");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-1.6)) return WireUtil.Err(p + ".pitch", "must be >= -1.6");
            if (m.pitch > 1.6) return WireUtil.Err(p + ".pitch", "must be <= 1.6");
            if (double.IsNaN(m.roll) || double.IsInfinity(m.roll)) return WireUtil.Err(p + ".roll", "must be a finite number");
            if (m.roll < (-3.2)) return WireUtil.Err(p + ".roll", "must be >= -3.2");
            if (m.roll > 3.2) return WireUtil.Err(p + ".roll", "must be <= 3.2");
            if (double.IsNaN(m.speed) || double.IsInfinity(m.speed)) return WireUtil.Err(p + ".speed", "must be a finite number");
            if (m.speed < 0) return WireUtil.Err(p + ".speed", "must be >= 0");
            if (m.speed > 400) return WireUtil.Err(p + ".speed", "must be <= 400");
            return null;
        }

        private static string Check_NightActionMessage(NightActionMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.action != null)) return WireUtil.Err(p + ".action", "required");
            if (System.Array.IndexOf(NightActionMessage.ActionValues.All, m.action) < 0) return WireUtil.Err(p + ".action", "not one of the allowed values");
            if (m.target != null)
            {
                if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            }
            return null;
        }

        private static string Check_NominateMessage(NominateMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            return null;
        }

        private static string Check_PickClassMessage(PickClassMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.cls != null)) return WireUtil.Err(p + ".cls", "required");
            if (System.Array.IndexOf(PickClassMessage.ClsValues.All, m.cls) < 0) return WireUtil.Err(p + ".cls", "not one of the allowed values");
            return null;
        }

        private static string Check_PickSideMessage(PickSideMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.side != null)) return WireUtil.Err(p + ".side", "required");
            if (System.Array.IndexOf(PickSideMessage.SideValues.All, m.side) < 0) return WireUtil.Err(p + ".side", "not one of the allowed values");
            return null;
        }

        private static string Check_PickupMessage(PickupMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.id != null)) return WireUtil.Err(p + ".id", "required");
            if (WireUtil.CpLength(m.id) > 64) return WireUtil.Err(p + ".id", "length must be <= 64");
            return null;
        }

        private static string Check_PingMessage(PingMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(PingMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.y) || double.IsInfinity(m.y)) return WireUtil.Err(p + ".y", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            if (m.target != null)
            {
                if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            }
            if (m.item != null)
            {
                if (WireUtil.CpLength(m.item) > 64) return WireUtil.Err(p + ".item", "length must be <= 64");
            }
            return null;
        }

        private static string Check_PlaceMessage(PlaceMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.uid != null)) return WireUtil.Err(p + ".uid", "required");
            if (WireUtil.CpLength(m.uid) > 64) return WireUtil.Err(p + ".uid", "length must be <= 64");
            if (m.x < 0) return WireUtil.Err(p + ".x", "must be >= 0");
            if (m.x > 15) return WireUtil.Err(p + ".x", "must be <= 15");
            if (m.y < 0) return WireUtil.Err(p + ".y", "must be >= 0");
            if (m.y > 15) return WireUtil.Err(p + ".y", "must be <= 15");
            if (System.Array.IndexOf(PlaceMessage.RotValues.All, m.rot) < 0) return WireUtil.Err(p + ".rot", "not one of the allowed values");
            return null;
        }

        private static string Check_PossessMessage(PossessMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.id != null)
            {
                if (WireUtil.CpLength(m.id) > 64) return WireUtil.Err(p + ".id", "length must be <= 64");
            }
            if (m.slot.HasValue)
            {
                if (m.slot.Value < 1) return WireUtil.Err(p + ".slot", "must be >= 1");
                if (m.slot.Value > 5) return WireUtil.Err(p + ".slot", "must be <= 5");
            }
            return null;
        }

        private static string Check_RadioMessage(RadioMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.line != null)) return WireUtil.Err(p + ".line", "required");
            if (System.Array.IndexOf(RadioMessage.LineValues.All, m.line) < 0) return WireUtil.Err(p + ".line", "not one of the allowed values");
            return null;
        }

        private static string Check_RationMessage(RationMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.choice != null)) return WireUtil.Err(p + ".choice", "required");
            if (System.Array.IndexOf(RationMessage.ChoiceValues.All, m.choice) < 0) return WireUtil.Err(p + ".choice", "not one of the allowed values");
            return null;
        }

        private static string Check_RepairPowerMessage(RepairPowerMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            return null;
        }

        private static string Check_RespawnMessage(RespawnMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.at != null)) return WireUtil.Err(p + ".at", "required");
            if (WireUtil.CpLength(m.at) > 8) return WireUtil.Err(p + ".at", "length must be <= 8");
            if (!(m.role != null)) return WireUtil.Err(p + ".role", "required");
            if (System.Array.IndexOf(RespawnMessage.RoleValues.All, m.role) < 0) return WireUtil.Err(p + ".role", "not one of the allowed values");
            return null;
        }

        private static string Check_SellMessage(SellMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.uid != null)) return WireUtil.Err(p + ".uid", "required");
            if (WireUtil.CpLength(m.uid) > 64) return WireUtil.Err(p + ".uid", "length must be <= 64");
            return null;
        }

        private static string Check_SettingsMessage(SettingsMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.difficulty != null)
            {
                if (System.Array.IndexOf(SettingsMessage.DifficultyValues.All, m.difficulty) < 0) return WireUtil.Err(p + ".difficulty", "not one of the allowed values");
            }
            if (m.nightSeconds.HasValue)
            {
                if (System.Array.IndexOf(SettingsMessage.NightSecondsValues.All, m.nightSeconds.Value) < 0) return WireUtil.Err(p + ".nightSeconds", "not one of the allowed values");
            }
            if (m.worldSeed.HasValue)
            {
                if (m.worldSeed.Value < -9007199254740991L || m.worldSeed.Value > 9007199254740991L) return WireUtil.Err(p + ".worldSeed", "must be a safe integer");
                if (m.worldSeed.Value < 1L) return WireUtil.Err(p + ".worldSeed", "must be >= 1");
                if (m.worldSeed.Value > 4294967295L) return WireUtil.Err(p + ".worldSeed", "must be <= 4294967295");
            }
            return null;
        }

        private static string Check_SquadBoardMessage(SquadBoardMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.vid != null)) return WireUtil.Err(p + ".vid", "required");
            if (WireUtil.CpLength(m.vid) > 64) return WireUtil.Err(p + ".vid", "length must be <= 64");
            return null;
        }

        private static string Check_SquadOrderMessage(SquadOrderMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(SquadOrderMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            if (m.x.HasValue)
            {
                if (double.IsNaN(m.x.Value) || double.IsInfinity(m.x.Value)) return WireUtil.Err(p + ".x", "must be a finite number");
            }
            if (m.z.HasValue)
            {
                if (double.IsNaN(m.z.Value) || double.IsInfinity(m.z.Value)) return WireUtil.Err(p + ".z", "must be a finite number");
            }
            return null;
        }

        private static string Check_StreakMessage(StreakMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(StreakMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            if (m.x.HasValue)
            {
                if (double.IsNaN(m.x.Value) || double.IsInfinity(m.x.Value)) return WireUtil.Err(p + ".x", "must be a finite number");
            }
            if (m.z.HasValue)
            {
                if (double.IsNaN(m.z.Value) || double.IsInfinity(m.z.Value)) return WireUtil.Err(p + ".z", "must be a finite number");
            }
            if (m.pick != null)
            {
                if (System.Array.IndexOf(StreakMessage.PickValues.All, m.pick) < 0) return WireUtil.Err(p + ".pick", "not one of the allowed values");
            }
            return null;
        }

        private static string Check_SuspectMessage(SuspectMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.target != null)
            {
                if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            }
            return null;
        }

        private static string Check_SwitchMessage(SwitchMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.slot != null)) return WireUtil.Err(p + ".slot", "required");
            if (System.Array.IndexOf(SwitchMessage.SlotValues.All, m.slot) < 0) return WireUtil.Err(p + ".slot", "not one of the allowed values");
            return null;
        }

        private static string Check_TankFireMessage(TankFireMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.turret) || double.IsInfinity(m.turret)) return WireUtil.Err(p + ".turret", "must be a finite number");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-1)) return WireUtil.Err(p + ".pitch", "must be >= -1");
            if (m.pitch > 1) return WireUtil.Err(p + ".pitch", "must be <= 1");
            return null;
        }

        private static string Check_ThrowMessage(ThrowMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.yaw) || double.IsInfinity(m.yaw)) return WireUtil.Err(p + ".yaw", "must be a finite number");
            if (m.yaw < (-100)) return WireUtil.Err(p + ".yaw", "must be >= -100");
            if (m.yaw > 100) return WireUtil.Err(p + ".yaw", "must be <= 100");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-100)) return WireUtil.Err(p + ".pitch", "must be >= -100");
            if (m.pitch > 100) return WireUtil.Err(p + ".pitch", "must be <= 100");
            if (double.IsNaN(m.power) || double.IsInfinity(m.power)) return WireUtil.Err(p + ".power", "must be a finite number");
            if (m.power < 0) return WireUtil.Err(p + ".power", "must be >= 0");
            if (m.power > 1) return WireUtil.Err(p + ".power", "must be <= 1");
            return null;
        }

        private static string Check_TowSteerMessage(TowSteerMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.o != null)) return WireUtil.Err(p + ".o", "required");
            if (m.o.Length != 3) return WireUtil.Err(p + ".o", "must have exactly 3 numbers");
            if (double.IsNaN(m.o[0]) || double.IsInfinity(m.o[0])) return WireUtil.Err(p + ".o" + "[0]", "must be a finite number");
            if (double.IsNaN(m.o[1]) || double.IsInfinity(m.o[1])) return WireUtil.Err(p + ".o" + "[1]", "must be a finite number");
            if (double.IsNaN(m.o[2]) || double.IsInfinity(m.o[2])) return WireUtil.Err(p + ".o" + "[2]", "must be a finite number");
            if (!(m.d != null)) return WireUtil.Err(p + ".d", "required");
            if (m.d.Length != 3) return WireUtil.Err(p + ".d", "must have exactly 3 numbers");
            if (double.IsNaN(m.d[0]) || double.IsInfinity(m.d[0])) return WireUtil.Err(p + ".d" + "[0]", "must be a finite number");
            if (double.IsNaN(m.d[1]) || double.IsInfinity(m.d[1])) return WireUtil.Err(p + ".d" + "[1]", "must be a finite number");
            if (double.IsNaN(m.d[2]) || double.IsInfinity(m.d[2])) return WireUtil.Err(p + ".d" + "[2]", "must be a finite number");
            return null;
        }

        private static string Check_TriggerMessage(TriggerMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.anchorId != null)) return WireUtil.Err(p + ".anchorId", "required");
            if (WireUtil.CpLength(m.anchorId) > 64) return WireUtil.Err(p + ".anchorId", "length must be <= 64");
            return null;
        }

        private static string Check_UnplaceMessage(UnplaceMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.uid != null)) return WireUtil.Err(p + ".uid", "required");
            if (WireUtil.CpLength(m.uid) > 64) return WireUtil.Err(p + ".uid", "length must be <= 64");
            return null;
        }

        private static string Check_UseMessage(UseMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            return null;
        }

        private static string Check_VehicleAimMessage(VehicleAimMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.turret) || double.IsInfinity(m.turret)) return WireUtil.Err(p + ".turret", "must be a finite number");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-1)) return WireUtil.Err(p + ".pitch", "must be >= -1");
            if (m.pitch > 1.6) return WireUtil.Err(p + ".pitch", "must be <= 1.6");
            return null;
        }

        private static string Check_VehicleGunMessage(VehicleGunMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.o != null)) return WireUtil.Err(p + ".o", "required");
            if (m.o.Length != 3) return WireUtil.Err(p + ".o", "must have exactly 3 numbers");
            if (double.IsNaN(m.o[0]) || double.IsInfinity(m.o[0])) return WireUtil.Err(p + ".o" + "[0]", "must be a finite number");
            if (double.IsNaN(m.o[1]) || double.IsInfinity(m.o[1])) return WireUtil.Err(p + ".o" + "[1]", "must be a finite number");
            if (double.IsNaN(m.o[2]) || double.IsInfinity(m.o[2])) return WireUtil.Err(p + ".o" + "[2]", "must be a finite number");
            if (!(m.d != null)) return WireUtil.Err(p + ".d", "required");
            if (m.d.Length != 3) return WireUtil.Err(p + ".d", "must have exactly 3 numbers");
            if (double.IsNaN(m.d[0]) || double.IsInfinity(m.d[0])) return WireUtil.Err(p + ".d" + "[0]", "must be a finite number");
            if (double.IsNaN(m.d[1]) || double.IsInfinity(m.d[1])) return WireUtil.Err(p + ".d" + "[1]", "must be a finite number");
            if (double.IsNaN(m.d[2]) || double.IsInfinity(m.d[2])) return WireUtil.Err(p + ".d" + "[2]", "must be a finite number");
            if (!(m.hits != null)) return WireUtil.Err(p + ".hits", "required");
            if (m.hits.Length > 1) return WireUtil.Err(p + ".hits", "must have <= 1 items");
            for (int i0 = 0; i0 < m.hits.Length; i0++)
            {
                if (m.hits[i0] == null) return WireUtil.Err(p + ".hits" + "[" + i0 + "]", "required");
                { var e1 = Check_VehicleGunMessage_HitsItem(m.hits[i0], p + ".hits" + "[" + i0 + "]"); if (e1 != null) return e1; }
            }
            return null;
        }

        private static string Check_VehicleGunMessage_HitsItem(VehicleGunMessage.HitsItem m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.target != null)) return WireUtil.Err(p + ".target", "required");
            if (WireUtil.CpLength(m.target) > 64) return WireUtil.Err(p + ".target", "length must be <= 64");
            if (!(m.part != null)) return WireUtil.Err(p + ".part", "required");
            if (System.Array.IndexOf(VehicleGunMessage.HitsItem.PartValues.All, m.part) < 0) return WireUtil.Err(p + ".part", "not one of the allowed values");
            if (double.IsNaN(m.d) || double.IsInfinity(m.d)) return WireUtil.Err(p + ".d", "must be a finite number");
            if (m.d < 0) return WireUtil.Err(p + ".d", "must be >= 0");
            if (m.d > 1000) return WireUtil.Err(p + ".d", "must be <= 1000");
            if (m.ray < 0) return WireUtil.Err(p + ".ray", "must be >= 0");
            if (m.ray > 0) return WireUtil.Err(p + ".ray", "must be <= 0");
            return null;
        }

        private static string Check_VehicleMoveMessage(VehicleMoveMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.y) || double.IsInfinity(m.y)) return WireUtil.Err(p + ".y", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            if (double.IsNaN(m.rotY) || double.IsInfinity(m.rotY)) return WireUtil.Err(p + ".rotY", "must be a finite number");
            if (double.IsNaN(m.turret) || double.IsInfinity(m.turret)) return WireUtil.Err(p + ".turret", "must be a finite number");
            if (double.IsNaN(m.pitch) || double.IsInfinity(m.pitch)) return WireUtil.Err(p + ".pitch", "must be a finite number");
            if (m.pitch < (-1)) return WireUtil.Err(p + ".pitch", "must be >= -1");
            if (m.pitch > 1) return WireUtil.Err(p + ".pitch", "must be <= 1");
            if (m.tilt.HasValue)
            {
                if (double.IsNaN(m.tilt.Value) || double.IsInfinity(m.tilt.Value)) return WireUtil.Err(p + ".tilt", "must be a finite number");
                if (m.tilt.Value < (-1)) return WireUtil.Err(p + ".tilt", "must be >= -1");
                if (m.tilt.Value > 1) return WireUtil.Err(p + ".tilt", "must be <= 1");
            }
            if (m.roll.HasValue)
            {
                if (double.IsNaN(m.roll.Value) || double.IsInfinity(m.roll.Value)) return WireUtil.Err(p + ".roll", "must be a finite number");
                if (m.roll.Value < (-1.3)) return WireUtil.Err(p + ".roll", "must be >= -1.3");
                if (m.roll.Value > 1.3) return WireUtil.Err(p + ".roll", "must be <= 1.3");
            }
            if (m.impact.HasValue)
            {
                if (double.IsNaN(m.impact.Value) || double.IsInfinity(m.impact.Value)) return WireUtil.Err(p + ".impact", "must be a finite number");
                if (m.impact.Value < 0) return WireUtil.Err(p + ".impact", "must be >= 0");
                if (m.impact.Value > 200) return WireUtil.Err(p + ".impact", "must be <= 200");
            }
            return null;
        }

        private static string Check_VehicleSeatMessage(VehicleSeatMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.seat < 0) return WireUtil.Err(p + ".seat", "must be >= 0");
            if (m.seat > 4) return WireUtil.Err(p + ".seat", "must be <= 4");
            return null;
        }

        private static string Check_VoiceSignalMessage(VoiceSignalMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (m.kind == null) return WireUtil.Err(p + ".kind", "required");
            switch (m.kind)
            {
                case VoiceSignalMessage.KindValues.Offer:
                {
                    if (!(m.to != null)) return WireUtil.Err(p + ".to", "required");
                    if (WireUtil.CpLength(m.to) < 1) return WireUtil.Err(p + ".to", "length must be >= 1");
                    if (WireUtil.CpLength(m.to) > 64) return WireUtil.Err(p + ".to", "length must be <= 64");
                    if (!(m.sdp != null)) return WireUtil.Err(p + ".sdp", "required");
                    if (WireUtil.CpLength(m.sdp) < 1) return WireUtil.Err(p + ".sdp", "length must be >= 1");
                    if (WireUtil.CpLength(m.sdp) > 16000) return WireUtil.Err(p + ".sdp", "length must be <= 16000");
                    break;
                }
                case VoiceSignalMessage.KindValues.Answer:
                {
                    if (!(m.to != null)) return WireUtil.Err(p + ".to", "required");
                    if (WireUtil.CpLength(m.to) < 1) return WireUtil.Err(p + ".to", "length must be >= 1");
                    if (WireUtil.CpLength(m.to) > 64) return WireUtil.Err(p + ".to", "length must be <= 64");
                    if (!(m.sdp != null)) return WireUtil.Err(p + ".sdp", "required");
                    if (WireUtil.CpLength(m.sdp) < 1) return WireUtil.Err(p + ".sdp", "length must be >= 1");
                    if (WireUtil.CpLength(m.sdp) > 16000) return WireUtil.Err(p + ".sdp", "length must be <= 16000");
                    break;
                }
                case VoiceSignalMessage.KindValues.Ice:
                {
                    if (!(m.to != null)) return WireUtil.Err(p + ".to", "required");
                    if (WireUtil.CpLength(m.to) < 1) return WireUtil.Err(p + ".to", "length must be >= 1");
                    if (WireUtil.CpLength(m.to) > 64) return WireUtil.Err(p + ".to", "length must be <= 64");
                    if (!(m.candidate != null)) return WireUtil.Err(p + ".candidate", "required");
                    if (WireUtil.CpLength(m.candidate) > 1024) return WireUtil.Err(p + ".candidate", "length must be <= 1024");
                    if (m.sdpMid != null)
                    {
                        if (WireUtil.CpLength(m.sdpMid) > 64) return WireUtil.Err(p + ".sdpMid", "length must be <= 64");
                    }
                    if (m.sdpMLineIndex.HasValue)
                    {
                        if (m.sdpMLineIndex.Value < 0) return WireUtil.Err(p + ".sdpMLineIndex", "must be >= 0");
                        if (m.sdpMLineIndex.Value > 64) return WireUtil.Err(p + ".sdpMLineIndex", "must be <= 64");
                    }
                    break;
                }
                case VoiceSignalMessage.KindValues.Hello:
                {
                    if (!(m.to != null)) return WireUtil.Err(p + ".to", "required");
                    if (WireUtil.CpLength(m.to) < 1) return WireUtil.Err(p + ".to", "length must be >= 1");
                    if (WireUtil.CpLength(m.to) > 64) return WireUtil.Err(p + ".to", "length must be <= 64");
                    break;
                }
                case VoiceSignalMessage.KindValues.Bye:
                {
                    if (!(m.to != null)) return WireUtil.Err(p + ".to", "required");
                    if (WireUtil.CpLength(m.to) < 1) return WireUtil.Err(p + ".to", "length must be >= 1");
                    if (WireUtil.CpLength(m.to) > 64) return WireUtil.Err(p + ".to", "length must be <= 64");
                    break;
                }
                default: return WireUtil.Err(p + ".kind", "not one of the allowed values");
            }
            return null;
        }

        private static string Check_VoiceTalkMessage(VoiceTalkMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            return null;
        }

        private static string Check_WarCommandMessage(WarCommandMessage m, string p)
        {
            if (m == null) return WireUtil.Err(p, "payload missing");
            if (!(m.ids != null)) return WireUtil.Err(p + ".ids", "required");
            if (m.ids.Length > 60) return WireUtil.Err(p + ".ids", "must have <= 60 items");
            for (int i0 = 0; i0 < m.ids.Length; i0++)
            {
                if (m.ids[i0] == null) return WireUtil.Err(p + ".ids" + "[" + i0 + "]", "required");
                if (WireUtil.CpLength(m.ids[i0]) > 64) return WireUtil.Err(p + ".ids" + "[" + i0 + "]", "length must be <= 64");
            }
            if (!(m.kind != null)) return WireUtil.Err(p + ".kind", "required");
            if (System.Array.IndexOf(WarCommandMessage.KindValues.All, m.kind) < 0) return WireUtil.Err(p + ".kind", "not one of the allowed values");
            if (double.IsNaN(m.x) || double.IsInfinity(m.x)) return WireUtil.Err(p + ".x", "must be a finite number");
            if (double.IsNaN(m.z) || double.IsInfinity(m.z)) return WireUtil.Err(p + ".z", "must be a finite number");
            if (m.r.HasValue)
            {
                if (double.IsNaN(m.r.Value) || double.IsInfinity(m.r.Value)) return WireUtil.Err(p + ".r", "must be a finite number");
            }
            return null;
        }
    }
}
