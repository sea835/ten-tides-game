// Thao tác meta qua server tài khoản giả: quay gacha (xu, bảo hiểm, kho), lắp skin, lắp thẻ tên, lưu Gunsmith, và lỗi.
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using TenTides.EditorTools.Shots;

namespace TenTides.Tests.Meta
{
    public sealed class MetaActionsTests
    {
        private FakeAccountServer _server;
        private AccountSession _session;
        private MetaActions _meta;
        private int _changed;

        [SetUp]
        public void SetUp()
        {
            _server = MetaTestSupport.Server();
            _session = _server.SignedInSession();
            _meta = new MetaActions(_session);
            _session.Changed += () => _changed++;
            _changed = 0;
        }

        [TearDown]
        public void TearDown() => MetaTestSupport.Cleanup();

        [Test]
        public void ChuaDangNhapThiBaoLoi401()
        {
            var guest = new MetaActions(new FakeAccountServer().NewSession());
            var e = Assert.ThrowsAsync<AccountException>(() => guest.RollAsync(1));
            Assert.AreEqual(AccountErrorCode.Unauthorized, e.Code);
        }

        [Test]
        public async Task QuayMuoiTruXuCapNhatBaoHiemVaKho()
        {
            int before = _meta.Profile.skins.Sum(s => s.count);
            RollResponse r = await _meta.RollAsync(10);
            Assert.AreEqual(10, r.results.Count);
            Assert.AreEqual(1250 - Gacha.Cost10, _meta.Coins);
            Assert.AreEqual(_server.Pity.SinceEpic, _meta.Profile.pity.sinceEpic);
            Assert.AreEqual(_server.Pity.SinceLegendary, _meta.Profile.pity.sinceLegendary);
            Assert.AreEqual(before + 10, _meta.Profile.skins.Sum(s => s.count), "kho cộng đúng 10 bản");
            foreach (RollResultDto res in r.results) Assert.AreEqual(r.results.Where(x => x.skinId == res.skinId).Max(x => x.count), MetaActions.CountOf(_meta.Profile, res.skinId), res.skinId + ": số bản là lần đếm cuối");
            Assert.AreEqual(1, _changed, "báo giao diện đúng một lần");
        }

        [Test]
        public async Task BaoHiemChacChanSuThiVaHuyenThoai()
        {
            _server.Pity = new PityState { SinceEpic = 9, SinceLegendary = 0 };
            RollResponse r = await _meta.RollAsync(1);
            Assert.GreaterOrEqual(Rarity.Rank(MetaColor.ParseRarity(r.results[0].rarity)), Rarity.Rank(SkinRarity.Epic));
            Assert.AreEqual(0, r.pity.sinceEpic);

            _server.Pity = new PityState { SinceEpic = 3, SinceLegendary = 59 };
            r = await _meta.RollAsync(1);
            Assert.AreEqual("legendary", r.results[0].rarity);
            Assert.AreEqual(0, _meta.Profile.pity.sinceLegendary);
        }

        [Test]
        public void KhongDuXuThiKhongGoiServer()
        {
            _server.Coins = 50;
            _session.RefreshProfileAsync().Wait();
            int sent = _server.Requests.Count;
            var e = Assert.ThrowsAsync<AccountException>(() => _meta.RollAsync(1));
            Assert.AreEqual(AccountErrorCode.NotEnoughCoins, e.Code);
            StringAssert.Contains("cần 100", e.Message);
            Assert.AreEqual(sent, _server.Requests.Count, "không gửi yêu cầu");
            Assert.ThrowsAsync<System.ArgumentOutOfRangeException>(() => _meta.RollAsync(5));
        }

        [Test]
        public async Task LapVaThaoSkin()
        {
            await _meta.EquipSkinAsync("akm", "akm-siberia");
            Assert.AreEqual("akm-siberia", MetaActions.EquippedOf(_meta.Profile, "akm"));
            await _meta.EquipSkinAsync("akm", "");
            Assert.AreEqual("", MetaActions.EquippedOf(_meta.Profile, "akm"));
            Assert.IsFalse(_meta.Profile.equipped.ContainsKey("akm"));
        }

        [Test]
        public void LapSkinChuaCoHoacSaiSungBiTuChoi()
        {
            var e = Assert.ThrowsAsync<AccountException>(() => _meta.EquipSkinAsync("awm", "awm-dragon"));
            Assert.AreEqual(AccountErrorCode.NotOwned, e.Code);
            e = Assert.ThrowsAsync<AccountException>(() => _meta.EquipSkinAsync("awm", "akm-inferno"));
            Assert.AreEqual(AccountErrorCode.SkinMismatch, e.Code);
            Assert.AreEqual("", MetaActions.EquippedOf(_meta.Profile, "awm"));
        }

        [Test]
        public async Task LapTheTenVaHuyHieu()
        {
            await _meta.EquipCardAsync("tide", "star");
            Assert.AreEqual("tide", _meta.Profile.progress.card);
            Assert.AreEqual("star", _meta.Profile.progress.emblem);
            var e = Assert.ThrowsAsync<AccountException>(() => _meta.EquipCardAsync("marshal", ""));
            Assert.AreEqual(AccountErrorCode.Locked, e.Code);
            Assert.AreEqual("tide", _meta.Profile.progress.card, "thẻ cũ giữ nguyên khi bị từ chối");
        }

        [Test]
        public async Task LuuGunsmithKhongDoiSkinKhongGuiKhoaSkinId()
        {
            await _meta.SaveLoadoutAsync("m416", new GunsmithLoadout { muzzle = "comp" }, null);
            string body = _server.Bodies.Last();
            StringAssert.DoesNotContain("skinId", body);
            StringAssert.Contains("\"weaponId\":\"m416\"", body);
            Assert.AreEqual("comp", MetaActions.LoadoutOf(_meta.Profile, "m416").muzzle);
            Assert.AreEqual("m416-glacier", MetaActions.EquippedOf(_meta.Profile, "m416"), "skin không đổi");

            await _meta.SaveLoadoutAsync("m416", new GunsmithLoadout(), "");
            StringAssert.Contains("\"skinId\":\"\"", _server.Bodies.Last());
            Assert.AreEqual("", MetaActions.EquippedOf(_meta.Profile, "m416"));
        }

        [Test]
        public void ServerTuChoiBoPhuKienThiHoSoKhongDoi()
        {
            _server.RejectLoadoutReason = "Đầu nòng: \"x\" không lắp được lên khẩu này.";
            var e = Assert.ThrowsAsync<AccountException>(() => _meta.SaveLoadoutAsync("m416", new GunsmithLoadout { muzzle = "x" }, null));
            Assert.AreEqual(AccountErrorCode.Invalid, e.Code);
            Assert.AreEqual("comp", MetaActions.LoadoutOf(_meta.Profile, "m416").muzzle);
        }

        [Test]
        public void DocHoSoCoGiaTriMacDinhAnToan()
        {
            Assert.AreEqual(0, MetaActions.CountOf(null, "x"));
            Assert.AreEqual("", MetaActions.EquippedOf(null, "m416"));
            Assert.AreEqual("", MetaActions.LoadoutOf(null, "m416").muzzle);
            Assert.AreEqual(1, MetaActions.RankOf(null));
            Assert.AreEqual(Ranks.RankOf(70000), MetaActions.RankOf(new ProgressDto { xp = 70000, rank = 0 }));
            Assert.AreEqual(14, MetaActions.RankOf(new ProgressDto { xp = 70000, rank = 14 }));
            Assert.AreEqual(Ranks.MaxRank, MetaActions.RankOf(new ProgressDto { xp = 99999999, rank = 999 }));
        }
    }
}
