// UnityJsonCodec đọc/ghi đúng JSON camelCase của từng DTO tài khoản. Mẫu phản hồi lấy theo hình dạng server;
// danh mục gacha là bản thật xuất từ catalog() của api.ts (Fixtures/catalog.json) và được đối chiếu với bảng skin của Core.
using System.IO;
using NUnit.Framework;
using TenTides.Account;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using UnityEngine;

namespace TenTides.Tests.Account
{
    public sealed class UnityJsonCodecTests
    {
        private readonly UnityJsonCodec _codec = new UnityJsonCodec();

        // ---------------------------------------------------------------- đọc

        [Test]
        public void Read_RegisterVaLogin_DocDuocUserLongNhau()
        {
            RegisterResponse r = _codec.Deserialize<RegisterResponse>(Samples.Register);
            Assert.AreEqual("tok-register", r.token);
            Assert.AreEqual(7, r.user.id);
            Assert.AreEqual("hero", r.user.username);
            Assert.AreEqual(1000, r.user.coins);

            LoginResponse l = _codec.Deserialize<LoginResponse>(Samples.Login);
            Assert.AreEqual("tok-login", l.token);
            Assert.AreEqual(250, l.user.coins);
        }

        [Test]
        public void Read_StatusLogoutError()
        {
            Assert.IsTrue(_codec.Deserialize<StatusResponse>(Samples.Status).accounts);
            Assert.IsFalse(_codec.Deserialize<StatusResponse>(Samples.StatusOff).accounts);
            Assert.IsTrue(_codec.Deserialize<LogoutResponse>(Samples.Logout).ok);
            ErrorDto e = _codec.Deserialize<ErrorDto>(Samples.RateLimited);
            Assert.AreEqual("rate_limited", e.error);
            Assert.AreEqual("Thử quá nhiều lần, đợi một phút rồi thử lại.", e.message);
        }

        [Test]
        public void Read_Profile_DayDuMoiTruong()
        {
            ProfileResponse p = _codec.Deserialize<ProfileResponse>(Samples.Profile);
            Assert.AreEqual(1, p.user.id);
            Assert.AreEqual("hero", p.user.username);
            Assert.AreEqual(9, p.user.coins);
            Assert.AreEqual(2, p.skins.Count);
            Assert.AreEqual("desert-sand", p.skins[0].skinId);
            Assert.AreEqual(3, p.skins[0].count);
            Assert.AreEqual("tiger-stripe", p.skins[1].skinId);
            Assert.AreEqual(1, p.equipped.Count);
            Assert.AreEqual("desert-sand", p.equipped["m416"]);
            Assert.AreEqual(4, p.pity.sinceEpic);
            Assert.AreEqual(17, p.pity.sinceLegendary);
            Assert.AreEqual(1234, p.progress.xp);
            Assert.AreEqual(5, p.progress.rank);
            Assert.AreEqual("card-a", p.progress.card);
            Assert.AreEqual("emb-b", p.progress.emblem);
            GunsmithLoadout g = p.loadouts["m416"];
            Assert.AreEqual("comp", g.muzzle);
            Assert.AreEqual("", g.grip);
            Assert.AreEqual("extmag", g.mag);
            Assert.AreEqual("red-dot", g.sight);
        }

        [Test]
        public void Read_ProfileServerCu_ThieuProgressVaLoadouts_GiuMacDinh()
        {
            // Server cũ chưa có progress/loadouts (web: "progress?" "loadouts?"), hoặc gửi null.
            ProfileResponse a = _codec.Deserialize<ProfileResponse>("{\"user\":{\"id\":1,\"username\":\"a\",\"coins\":5},\"skins\":[],\"equipped\":{},\"pity\":{\"sinceEpic\":0,\"sinceLegendary\":0}}");
            Assert.IsNotNull(a.progress);
            Assert.IsNotNull(a.loadouts);
            Assert.AreEqual(0, a.progress.xp);
            ProfileResponse b = _codec.Deserialize<ProfileResponse>("{\"user\":{\"id\":1,\"username\":\"a\",\"coins\":5},\"progress\":null,\"loadouts\":null,\"equipped\":null}");
            Assert.IsNotNull(b.progress);
            Assert.IsNotNull(b.loadouts);
            Assert.IsNotNull(b.equipped);
        }

        [Test]
        public void Read_RollEquipCardGunsmith()
        {
            RollResponse roll = _codec.Deserialize<RollResponse>(Samples.Roll);
            Assert.AreEqual(2, roll.results.Count);
            Assert.AreEqual("desert-sand", roll.results[0].skinId);
            Assert.AreEqual("common", roll.results[0].rarity);
            Assert.AreEqual(3, roll.results[0].count);
            Assert.IsFalse(roll.results[0].isNew);
            Assert.IsTrue(roll.results[1].isNew);
            Assert.AreEqual(800, roll.coins);
            Assert.AreEqual(11, roll.pity.sinceLegendary);

            EquipSkinResponse eq = _codec.Deserialize<EquipSkinResponse>("{\"equipped\":{\"m416\":\"desert-sand\",\"akm\":\"gunmetal\"}}");
            Assert.AreEqual("gunmetal", eq.equipped["akm"]);

            CardResponse card = _codec.Deserialize<CardResponse>("{\"progress\":{\"xp\":10,\"rank\":2,\"card\":\"card-a\",\"emblem\":\"\"}}");
            Assert.AreEqual(10, card.progress.xp);
            Assert.AreEqual("card-a", card.progress.card);

            GunsmithResponse gs = _codec.Deserialize<GunsmithResponse>(Samples.Gunsmith);
            Assert.AreEqual("vgrip", gs.loadouts["m416"].grip);
            Assert.AreEqual("desert-sand", gs.equipped["m416"]);
        }

        [Test]
        public void Read_BodyRong_TraDtoMacDinhKhongNull()
        {
            Assert.IsNotNull(_codec.Deserialize<ProfileResponse>(""));
            Assert.IsNotNull(_codec.Deserialize<LoginResponse>("   "));
            Assert.IsNotNull(_codec.Deserialize<ErrorDto>("null"));
        }

        [Test]
        public void Read_KhoaLaDuocBoQua()
        {
            StatusResponse s = _codec.Deserialize<StatusResponse>("{\"accounts\":true,\"version\":\"9\",\"extra\":{\"a\":[1,2]}}");
            Assert.IsTrue(s.accounts);
        }

        // ---------------------------------------------------------------- danh mục thật của server

        private static string CatalogJson()
        {
            string path = Path.Combine(Application.dataPath, "Tests/EditMode/Account/Fixtures/catalog.json");
            return File.ReadAllText(path);
        }

        [Test]
        public void Read_CatalogThat_KhopBangCuaCore()
        {
            CatalogResponse c = _codec.Deserialize<CatalogResponse>(CatalogJson());

            Assert.AreEqual(4, c.rarities.Count);
            Assert.AreEqual("common", c.rarities[0].id);
            Assert.AreEqual("Thường", c.rarities[0].name);
            Assert.AreEqual("#9aa0a6", c.rarities[0].color);
            Assert.AreEqual(60.0, c.rarities[0].weight, 1e-9);
            Assert.AreEqual(9.5, c.rarities[2].weight, 1e-9);

            // "costs" là đối tượng khoá "1" và "10".
            Assert.AreEqual(Gacha.Cost1, c.costs["1"]);
            Assert.AreEqual(Gacha.Cost10, c.costs["10"]);
            Assert.AreEqual(Gacha.EpicPity, c.pity.epic);
            Assert.AreEqual(Gacha.LegendaryPity, c.pity.legendary);
            CollectionAssert.AreEqual(SkinWeaponIds.List, c.weapons);

            Assert.AreEqual(Skins.List.Length, c.skins.Count);
            for (int i = 0; i < Skins.List.Length; i++)
            {
                SkinDef want = Skins.List[i];
                SkinDto got = c.skins[i];
                Assert.AreEqual(want.Id, got.id, "skin[" + i + "].id");
                Assert.AreEqual(want.Name, got.name, "skin[" + i + "].name");
                Assert.AreEqual(want.Rarity.ToString().ToLowerInvariant(), got.rarity, "skin[" + i + "].rarity");
                Assert.AreEqual(want.Weapon ?? "", got.weapon, "skin[" + i + "].weapon");
            }
        }

        // ---------------------------------------------------------------- ghi (thân yêu cầu)

        [Test]
        public void Write_Credentials()
        {
            Assert.AreEqual("{\"username\":\"hero\",\"password\":\"abc123\"}", _codec.Serialize(new CredentialsDto { username = "hero", password = "abc123" }));
        }

        [Test]
        public void Write_KyTuDacBietDuocThoat()
        {
            string json = _codec.Serialize(new CredentialsDto { username = "a\"b", password = "p\\q\n\u00e9" });
            CredentialsDto back = _codec.Deserialize<CredentialsDto>(json);
            Assert.AreEqual("a\"b", back.username);
            Assert.AreEqual("p\\q\n\u00e9", back.password);
        }

        [Test]
        public void Write_RollEquipCard()
        {
            Assert.AreEqual("{\"count\":10}", _codec.Serialize(new RollRequest { count = 10 }));
            Assert.AreEqual("{\"weaponId\":\"m416\",\"skinId\":\"desert-sand\"}", _codec.Serialize(new EquipSkinRequest { weaponId = "m416", skinId = "desert-sand" }));
            Assert.AreEqual("{\"cardId\":\"card-a\",\"emblemId\":\"\"}", _codec.Serialize(new CardRequest { cardId = "card-a", emblemId = "" }));
        }

        [Test]
        public void Write_Gunsmith_CoSkin_ThanLongNhauDayDu()
        {
            var req = new GunsmithRequest
            {
                weaponId = "m416",
                loadout = new GunsmithLoadout { muzzle = "comp", grip = "vgrip", mag = "extmag", stock = "", sight = "red-dot" },
                skinId = "desert-sand",
            };
            Assert.AreEqual(
                "{\"weaponId\":\"m416\",\"loadout\":{\"muzzle\":\"comp\",\"grip\":\"vgrip\",\"mag\":\"extmag\",\"stock\":\"\",\"sight\":\"red-dot\"},\"skinId\":\"desert-sand\"}",
                _codec.Serialize(req));
        }

        [Test]
        public void Write_Gunsmith_KhongDoiSkin_KhongCoKhoaSkinId()
        {
            string json = _codec.Serialize(new GunsmithNoSkinRequest { weaponId = "m416", loadout = new GunsmithLoadout { sight = "red-dot" } });
            Assert.AreEqual("{\"weaponId\":\"m416\",\"loadout\":{\"muzzle\":\"\",\"grip\":\"\",\"mag\":\"\",\"stock\":\"\",\"sight\":\"red-dot\"}}", json);
            StringAssert.DoesNotContain("skinId", json);
        }

        [Test]
        public void RoundTrip_Profile_GiuNguyenDuLieu()
        {
            ProfileResponse p = _codec.Deserialize<ProfileResponse>(Samples.Profile);
            ProfileResponse again = _codec.Deserialize<ProfileResponse>(_codec.Serialize(p));
            Assert.AreEqual(p.user.coins, again.user.coins);
            Assert.AreEqual(p.skins.Count, again.skins.Count);
            Assert.AreEqual(p.equipped["m416"], again.equipped["m416"]);
            Assert.AreEqual(p.loadouts["m416"].sight, again.loadouts["m416"].sight);
            Assert.AreEqual(p.progress.xp, again.progress.xp);
        }
    }
}
