using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Core.Rooms;
using TenTides.Lobby;

namespace TenTides.Tests.Lobby
{
    public class LobbyRulesTests
    {
        private static readonly string[] AllModes = { "solo", "squad", "war", "naval" };

        [Test]
        public void RoomCode_IsTrimmedUppercasedAndLengthChecked()
        {
            Assert.That(RoomCode.TryNormalize("  ab2c ", out string code), Is.True);
            Assert.That(code, Is.EqualTo("AB2C"));
            Assert.That(RoomCode.TryNormalize("AB2", out _), Is.False);
            Assert.That(RoomCode.TryNormalize("AB2CD", out _), Is.False);
            Assert.That(RoomCode.TryNormalize("", out _), Is.False);
            Assert.That(RoomCode.TryNormalize(null, out _), Is.False);
        }

        [Test]
        public void RoomCode_RejectsCharactersOutsideTheProtocolAlphabet()
        {
            // Bảng chữ bỏ O, 0, I, 1, L (packages/protocol ROOM_CODE_ALPHABET).
            Assert.That(RoomCode.TryNormalize("AB0C", out _), Is.False);
            Assert.That(RoomCode.TryNormalize("ABOC", out _), Is.False);
            Assert.That(RoomCode.TryNormalize("ABIC", out _), Is.False);
            Assert.That(RoomCode.TryNormalize("AB-C", out _), Is.False);
        }

        [Test]
        public void Name_TrimmedAndBetweenOneAndTwentyChars()
        {
            Assert.That(LobbyRules.TryNormalizeName("  Nam  ", out string name), Is.True);
            Assert.That(name, Is.EqualTo("Nam"));
            Assert.That(LobbyRules.TryNormalizeName("   ", out _), Is.False);
            Assert.That(LobbyRules.TryNormalizeName(null, out _), Is.False);
            Assert.That(LobbyRules.TryNormalizeName(new string('a', 20), out _), Is.True);
            Assert.That(LobbyRules.TryNormalizeName(new string('a', 21), out _), Is.False);
        }

        [Test]
        public void SettingsForEveryMode_PassMessageValidator()
        {
            foreach (string mode in AllModes)
            {
                Assert.That(MessageValidator.Validate(LobbyRules.ModeMessage(mode)), Is.Null, $"mode {mode}");
                Assert.That(MessageValidator.Validate(LobbyRules.BotsMessage(mode, LobbyRules.BotMin(mode))), Is.Null, $"bots min {mode}");
                Assert.That(MessageValidator.Validate(LobbyRules.BotsMessage(mode, LobbyRules.BotMax(mode))), Is.Null, $"bots max {mode}");
                Assert.That(MessageValidator.Validate(LobbyRules.TicketsMessage(LobbyRules.WarTicketsDefault)), Is.Null, $"tickets {mode}");
                Assert.That(MessageValidator.Validate(LobbyRules.WeatherMessage("storm")), Is.Null, $"weather {mode}");
                Assert.That(MessageValidator.Validate(LobbyRules.TimeMessage("night")), Is.Null, $"time {mode}");
                Assert.That(MessageValidator.Validate(LobbyRules.VehiclesMessage(false)), Is.Null, $"vehicles {mode}");
            }

            foreach (string map in LobbyRules.MapIds)
            {
                Assert.That(MessageValidator.Validate(LobbyRules.MapMessage(map)), Is.Null, $"map {map}");
            }

            Assert.That(MessageValidator.Validate(LobbyRules.SideMessage("blue")), Is.Null);
            Assert.That(MessageValidator.Validate(LobbyRules.SideMessage("red")), Is.Null);
            Assert.That(MessageValidator.Validate(LobbyRules.ClassMessage("assault")), Is.Null);
        }

        [Test]
        public void Validator_StillRejectsBadValues()
        {
            Assert.That(MessageValidator.Validate(LobbyRules.ModeMessage("island")), Is.Not.Null);
            Assert.That(MessageValidator.Validate(LobbyRules.SideMessage("green")), Is.Not.Null);
            Assert.That(MessageValidator.Validate(LobbyRules.ClassMessage("wizard")), Is.Not.Null);
        }

        [Test]
        public void Bots_UseWarPerSideRangeAndServerRangeOtherwise()
        {
            Assert.That(LobbyRules.BotMin("war"), Is.EqualTo(5));
            Assert.That(LobbyRules.BotMax("war"), Is.EqualTo(50));
            Assert.That(LobbyRules.BotMin("solo"), Is.EqualTo(10));
            Assert.That(LobbyRules.BotMax("naval"), Is.EqualTo(100));
            Assert.That(LobbyRules.ClampBots("war", 999), Is.EqualTo(50));
            Assert.That(LobbyRules.ClampBots("squad", -3), Is.EqualTo(10));
            Assert.That(LobbyRules.ClampTickets(0), Is.EqualTo(150));
            Assert.That(LobbyRules.ClampTickets(9999), Is.EqualTo(500));
        }

        [Test]
        public void Screen_EntryUntilInRoom_LobbyOnlyInLobbyPhase()
        {
            Assert.That(LobbyRules.ScreenFor(false, false, false, false, ""), Is.EqualTo(LobbyScreen.Entry));
            Assert.That(LobbyRules.ScreenFor(true, true, false, false, ""), Is.EqualTo(LobbyScreen.Entry), "dang vao phong");
            Assert.That(LobbyRules.ScreenFor(true, false, false, true, "lobby"), Is.EqualTo(LobbyScreen.Room));
            Assert.That(LobbyRules.ScreenFor(true, false, false, true, "prep"), Is.EqualTo(LobbyScreen.None));
            Assert.That(LobbyRules.ScreenFor(true, false, false, true, "battle"), Is.EqualTo(LobbyScreen.None));
            Assert.That(LobbyRules.ScreenFor(true, false, false, true, "ended"), Is.EqualTo(LobbyScreen.None));
            Assert.That(LobbyRules.ScreenFor(true, false, false, false, "lobby"), Is.EqualTo(LobbyScreen.None), "chua co state");
            Assert.That(LobbyRules.ScreenFor(false, false, true, false, ""), Is.EqualTo(LobbyScreen.None), "dang tu noi lai");
        }

        [Test]
        public void Start_OnlyHostInLobby()
        {
            Assert.That(LobbyRules.CanStart(true, "lobby"), Is.True);
            Assert.That(LobbyRules.CanStart(false, "lobby"), Is.False);
            Assert.That(LobbyRules.CanStart(true, "prep"), Is.False);
            Assert.That(LobbyRules.IsHost("abc", "abc"), Is.True);
            Assert.That(LobbyRules.IsHost("abc", ""), Is.False);
            Assert.That(LobbyRules.IsHost("", ""), Is.False);
        }

        [Test]
        public void ErrorText_MapsJoinErrorsToVietnamese()
        {
            Assert.That(LobbyRules.ErrorText("room \"AB2C\" not found"), Is.EqualTo("Không tìm thấy phòng với mã này."));
            Assert.That(LobbyRules.ErrorText("room is full"), Is.EqualTo("Phòng đã đủ người hoặc ván đã bắt đầu."));
            Assert.That(LobbyRules.ErrorText("connect ECONNREFUSED"), Is.EqualTo("Không kết nối được tới server. Server đã chạy chưa?"));
            Assert.That(LobbyRules.ErrorText("something else"), Is.EqualTo("something else"));
            Assert.That(LobbyRules.ErrorText(""), Is.EqualTo("Có lỗi, thử lại sau."));
        }

        [Test]
        public void Names_ExistForEveryModeAndMap()
        {
            foreach (string mode in AllModes)
            {
                Assert.That(LobbyRules.ModeTitle(mode), Is.Not.Empty, mode);
            }

            foreach (string map in LobbyRules.MapIds)
            {
                Assert.That(LobbyRules.MapName(map), Is.Not.Empty, map);
            }
        }
    }
}
