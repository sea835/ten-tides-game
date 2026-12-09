using System;
using Colyseus;
using NUnit.Framework;
using TenTides.EditorTools.Localization;
using TenTides.Lobby;
using TenTides.Localization;
using TenTides.Net;

namespace TenTides.Tests.Lobby
{
    /// <summary>
    /// JOIN-ERR (§E-3): lỗi vào phòng từ server có mã số ổn định (<c>MatchMakeException.Code</c>); sảnh hiện đúng ngôn ngữ, kể cả khi chỉ có
    /// message tiếng Việt. Bảng nạp = strings.csv + pending/*.csv như người gộp sẽ dựng. Không có TS tương ứng (bản web không dịch).
    /// </summary>
    public class JoinErrTests
    {
        private const string KickedVi = "Chủ phòng đã mời bạn ra khỏi phòng này.";
        private const string FullVi = "Phòng đã đủ người.";
        private const string NoCodeVi = "Không tạo được mã phòng mới";

        private string _lang;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            Loc.UseTable(LocalizationTable.Create(LocalizationTableBuilder.ReadAll(out _)));
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
        }

        private static readonly object[][] Cases =
        {
            new object[] { JoinErrorText.Kicked, "room.kicked", KickedVi, "The host has removed you from this room." },
            new object[] { JoinErrorText.Full, "room.full", FullVi, "The room is full." },
            new object[] { JoinErrorText.NoCode, "room.noCode", NoCodeVi, "Could not create a new room code." },
        };

        [TestCaseSource(nameof(Cases))]
        public void Code_FromMatchMakeException_MapsToStableString(int num, string code, string vi, string en)
        {
            Assert.That(JoinErrorText.CodeOf(num), Is.EqualTo(code));
            Assert.That(JoinErrorText.CodeOf(new MatchMakeException(num, vi)), Is.EqualTo(code));
            // Bị bọc (await trong Task có thể trả AggregateException / InnerException): vẫn lấy được mã.
            Assert.That(JoinErrorText.CodeOf(new InvalidOperationException("x", new MatchMakeException(num, vi))), Is.EqualTo(code));
            Assert.That(JoinErrorText.CodeOf(new AggregateException(new MatchMakeException(num, vi))), Is.EqualTo(code));
        }

        [Test]
        public void Code_UnknownOrMissing_IsNull()
        {
            Assert.That(JoinErrorText.CodeOf(525), Is.Null, "AUTH_FAILED của Colyseus không phải lỗi đã đánh mã");
            Assert.That(JoinErrorText.CodeOf(new MatchMakeException(523, "x")), Is.Null);
            Assert.That(JoinErrorText.CodeOf(new Exception("room is full")), Is.Null);
            Assert.That(JoinErrorText.CodeOf((Exception)null), Is.Null);
            Assert.That(JoinErrorText.Resolve(null), Is.Null);
            Assert.That(JoinErrorText.Resolve("room.chuaCo"), Is.Null);
        }

        [TestCaseSource(nameof(Cases))]
        public void English_CodedAndMessageOnly_HaveNoVietnamese(int num, string code, string vi, string en)
        {
            Loc.SetLanguage(Loc.En, persist: false);
            string coded = LobbyRules.ErrorText(JoinErrorText.CodeOf(new MatchMakeException(num, vi)), vi);
            string messageOnly = LobbyRules.ErrorText(vi);
            Assert.That(coded, Is.EqualTo(en));
            Assert.That(messageOnly, Is.EqualTo(en), "không có mã thì message vi vẫn được dịch qua bảng vi→en");
            Assert.That(Loc.LooksVietnamese(coded), Is.False);
            Assert.That(Loc.LooksVietnamese(messageOnly), Is.False);
        }

        [TestCaseSource(nameof(Cases))]
        public void Vietnamese_CodedAndMessageOnly_ReturnTheVietnameseSentence(int num, string code, string vi, string en)
        {
            Loc.SetLanguage(Loc.Vi, persist: false);
            Assert.That(LobbyRules.ErrorText(JoinErrorText.CodeOf(new MatchMakeException(num, vi)), vi), Is.EqualTo(vi));
            Assert.That(LobbyRules.ErrorText(vi), Is.EqualTo(vi));
        }

        [Test]
        public void Coded_WinsOverMessageKeywords()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            // message tiếng Anh của Colyseus ("full") không đè lên mã: phòng đủ người báo đúng câu của mã.
            Assert.That(LobbyRules.ErrorText("room.full", "room is full"), Is.EqualTo("The room is full."));
            // Mã lạ rơi về xét message như cũ.
            Assert.That(LobbyRules.ErrorText("room.chuaCo", "room is full"), Is.EqualTo("Room is full or the match has started."));
        }

        [Test]
        public void Unknown_MessageIsKeptWhenNotInTable()
        {
            Loc.SetLanguage(Loc.En, persist: false);
            Assert.That(LobbyRules.ErrorText("something else"), Is.EqualTo("something else"));
            Assert.That(LobbyRules.ErrorText(""), Is.EqualTo("Something went wrong. Try again later."));
        }
    }
}
