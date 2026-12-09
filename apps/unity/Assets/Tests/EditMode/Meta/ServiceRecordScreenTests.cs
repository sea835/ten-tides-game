// Hồ sơ quân nhân: bậc thang 30 quân hàm, thanh XP, chọn/khoá thẻ tên và huy hiệu, lưu vào tài khoản.
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Core.Meta;
using TenTides.EditorTools.Shots;
using UnityEngine.UIElements;

namespace TenTides.Tests.Meta
{
    public sealed class ServiceRecordScreenTests
    {
        private FakeAccountServer _server;
        private AccountSession _session;
        private ServiceRecordScreen _screen;

        [SetUp]
        public void SetUp()
        {
            _server = MetaTestSupport.Server();
            _session = _server.SignedInSession();
            _screen = new ServiceRecordScreen(MetaTestSupport.Host(), new MetaActions(_session), refreshOnOpen: false);
        }

        [TearDown]
        public void TearDown()
        {
            _screen.Dispose();
            MetaTestSupport.Cleanup();
        }

        private T Q<T>(string name) where T : VisualElement => _screen.Overlay.Q<T>(name);

        [Test]
        public void TabQuanHamCoBacThangBaMuoiHangVaDongHienTai()
        {
            _screen.Open();
            Assert.AreEqual(RecordTab.Ranks, _screen.Tab);
            var rows = Q<ScrollView>("record-ladder").Query<VisualElement>(className: "mt-ladder-row").ToList();
            Assert.AreEqual(30, rows.Count);
            int current = Ranks.RankOf(70000);
            Assert.AreEqual(current - 1, rows.FindIndex(r => r.ClassListContains("current")));
            Assert.AreEqual(current - 1, rows.Count(r => r.ClassListContains("done")));
            Assert.AreEqual(8, Q<VisualElement>("record-body").Query<VisualElement>(className: "mt-xp-rule").ToList().Count);
        }

        [Test]
        public void ThanhXpTheoTienDoLenCapKe()
        {
            _screen.Open();
            RankLineElement line = Q<RankLineElement>("record-rankline");
            RankProgress p = Ranks.RankProgressOf(70000);
            Assert.AreEqual((float)p.Ratio, line.FillRatio, 1e-5f);
            Assert.AreEqual(p.Rank, line.Rank);
            StringAssert.Contains("XP tới " + p.Next.Name, line.XpText);
            Assert.AreEqual(Ranks.RankDefOf(p.Rank).Name, line.NameText);

            _server.Xp = 5_000_000;
            _session.RefreshProfileAsync().Wait();
            line = Q<RankLineElement>("record-rankline");
            Assert.AreEqual(1f, line.FillRatio);
            Assert.AreEqual(30, line.Rank);
            Assert.AreEqual("Quân hàm cao nhất", line.XpText);
        }

        [Test]
        public void TheLonHienTenQuanHamVaHuyHieuDangLap()
        {
            _screen.Open();
            CallingCardElement c = _screen.Card;
            Assert.AreEqual("kiro_demo", c.PlayerName);
            Assert.AreEqual("officer", c.CardId);
            Assert.AreEqual("crosshair", c.EmblemId);
            Assert.AreEqual(Ranks.RankOf(70000), c.Rank);
            StringAssert.Contains("70.000 XP", c.Sub);
            Assert.AreEqual(CardSize.Large, c.Size);
        }

        [Test]
        public void TabTheCoMuoiMotTheVaMuoiMotOHuyHieuKhoaTheoQuanHamVaSkin()
        {
            _screen.Open();
            _screen.SelectTab(RecordTab.Cards);
            Assert.AreEqual(11, Q<VisualElement>("record-card-grid").childCount);
            Assert.AreEqual(11, Q<VisualElement>("record-emblem-grid").childCount, "10 huy hiệu + ô Không");
            int rank = Ranks.RankOf(70000);
            var owned = MetaActions.OwnedIds(_session.Profile);
            foreach (CallingCardDef c in CallingCards.List)
            {
                bool open = Unlock.IsUnlocked(c.Unlock, rank, owned);
                Assert.AreEqual(open, Q<Button>("record-card-" + c.Id).enabledSelf, c.Id);
                Assert.AreEqual(!open, Q<Button>("record-card-" + c.Id).ClassListContains("locked"), c.Id);
            }

            foreach (EmblemDef e in Emblems.List)
                Assert.AreEqual(Unlock.IsUnlocked(e.Unlock, rank, owned), Q<Button>("record-emblem-" + e.Id).enabledSelf, e.Id);
            Assert.IsFalse(Q<Button>("record-card-marshal").enabledSelf, "Thống soái cần quân hàm 27");
            Assert.IsTrue(Q<Button>("record-card-officer").ClassListContains("on"), "thẻ đang lắp được đánh dấu");
        }

        [Test]
        public void ChonTheKhoaBiBoQuaChonTheMoDanhDauChuaLuu()
        {
            _screen.Open();
            _screen.SelectTab(RecordTab.Cards);
            Assert.IsFalse(_screen.Dirty);
            Assert.IsFalse(Q<Button>("record-save").enabledSelf);
            _screen.PickCard("marshal");
            Assert.AreEqual("officer", _screen.PickedCard, "thẻ khoá không chọn được");
            _screen.PickEmblem("crown");
            Assert.AreEqual("crosshair", _screen.PickedEmblem);

            _screen.PickCard("tide");
            Assert.IsTrue(_screen.Dirty);
            Assert.IsTrue(Q<Button>("record-save").enabledSelf);
            Assert.AreEqual("tide", _screen.Card.CardId, "thẻ lớn xem trước ngay");
            _screen.PickCard("officer");
            Assert.IsFalse(_screen.Dirty, "chọn lại thẻ cũ thì hết chưa lưu");
        }

        [Test]
        public async Task LuuTheGuiServerVaHienThongBaoDaLuu()
        {
            _screen.Open();
            _screen.SelectTab(RecordTab.Cards);
            _screen.PickCard("epic-hunter");
            _screen.PickEmblem("skull");
            await _screen.SaveAsync();
            Assert.AreEqual("epic-hunter", _server.Card);
            Assert.AreEqual("skull", _server.Emblem);
            Assert.IsFalse(_screen.Dirty);
            Assert.IsNotNull(Q<Label>("record-saved"));
            Assert.AreEqual("epic-hunter", _session.Profile.progress.card);
            _screen.PickEmblem("");
            Assert.IsNull(Q<Label>("record-saved"), "sửa tiếp thì thông báo cũ mất");
            await _screen.SaveAsync();
            Assert.AreEqual("", _server.Emblem);
        }

        [Test]
        public async Task ServerTuChoiHienLoi()
        {
            _screen.Open();
            _screen.SelectTab(RecordTab.Cards);
            _screen.PickCard("tide");
            _server.Offline = true;
            await _screen.SaveAsync();
            StringAssert.Contains("Không kết nối", _screen.ErrorText);
            Assert.IsTrue(_screen.Dirty, "còn nháp để thử lại");
            Assert.IsFalse(_screen.IsBusy);
        }

        [Test]
        public void ChuaDangNhapHienLoiMoi()
        {
            var guest = new MetaActions(new FakeAccountServer().NewSession());
            using (var s = new ServiceRecordScreen(MetaTestSupport.Host(), guest, refreshOnOpen: false))
            {
                s.Open();
                StringAssert.Contains("Đăng nhập", s.Overlay.Q<Label>(className: "mt-empty").text);
            }
        }
    }

    public sealed class CallingCardElementTests
    {
        [Test]
        public void TheKhongBietIdDungTheMacDinhVaKhachKhongCoQuanHam()
        {
            var c = new CallingCardElement(CardSize.Medium);
            c.Set("khong-co", "", "Khách", 0, null, "Khách");
            Assert.AreEqual(CardArt.Resolve("").Id, CardArt.Resolve("khong-co").Id);
            Assert.AreEqual(0, c.Rank);
            Assert.IsTrue(c.ClassListContains("md"));
            c.Set("tide", "star", "Hải", 7, "BẠN BỊ HẠ BỞI", "AKM");
            Assert.AreEqual("star", c.EmblemId);
            Assert.AreEqual("BẠN BỊ HẠ BỞI", c.Kicker);
            Assert.AreEqual(7, c.Rank);
            c.SetSize(CardSize.Small);
            Assert.IsTrue(c.ClassListContains("sm"));
            Assert.IsFalse(c.ClassListContains("md"));
        }
    }
}
