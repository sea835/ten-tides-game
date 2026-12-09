using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.EditorTools.Localization;
using TenTides.Localization;
using TenTides.NavalView;
using TenTides.Net;
using TenTides.Weapons;

namespace TenTides.Tests.EditMode.Localization
{
    /// <summary>
    /// LOC-3: chuỗi còn sót ở en (gợi ý trực thăng, tên ghế, chữ nổi tàu, tên phụ kiện) và đường dịch mã lỗi server
    /// (<see cref="RejectedText"/>). Bảng nạp = strings.csv + pending/*.csv. Không có TS tương ứng (bản web không dịch).
    /// </summary>
    public class Loc3Tests
    {
        private string _lang;

        [SetUp]
        public void SetUp()
        {
            _lang = Loc.Language;
            Loc.UseTable(LocalizationTable.Create(LocalizationTableBuilder.ReadAll(out _)));
            Loc.SetLanguage(Loc.En, persist: false);
        }

        [TearDown]
        public void TearDown()
        {
            Loc.SetLanguage(_lang, persist: false);
            Loc.UseTable(null);
        }

        private static void NotVi(string s, string what)
        {
            Assert.IsFalse(Loc.LooksVietnamese(s), what + " còn tiếng Việt ở en: \"" + s + "\"");
        }

        // ---------------------------------------------------------------- trực thăng

        [Test]
        public void Heli_SeatNamesAndBoardPrompt_AreEnglish()
        {
            for (int i = 0; i < AirGeometry.HeliSeatNames.Length; i++)
            {
                NotVi(AirGeometry.HeliSeatName(i), "tên ghế " + i);
                NotVi(HeliController.BoardPromptText(i), "gợi ý lên ghế " + i);
            }

            Assert.AreEqual("Pilot", AirGeometry.HeliSeatName(0));
            Assert.AreEqual("[E / F] Board helicopter · Left door gun", HeliController.BoardPromptText(1));
            // Chỉ số ngoài khoảng được kẹp, không ném lỗi.
            Assert.AreEqual(AirGeometry.HeliSeatName(3), AirGeometry.HeliSeatName(99));
            Assert.AreEqual(AirGeometry.HeliSeatName(0), AirGeometry.HeliSeatName(-1));
        }

        [Test]
        public void Heli_HintTexts_AreEnglish()
        {
            MethodInfo m = typeof(HeliController).GetMethod("BuildHintText", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(m, "HeliController.BuildHintText");
            foreach (bool cockpit in new[] { false, true })
            {
                NotVi((string)m.Invoke(null, new object[] { 0, false, cockpit }), "gợi ý phi công, cockpit=" + cockpit);
            }

            NotVi((string)m.Invoke(null, new object[] { 1, true, false }), "gợi ý xạ thủ");
            NotVi((string)m.Invoke(null, new object[] { 3, false, false }), "gợi ý ghế phụ");
            StringAssert.Contains("rear camera", (string)m.Invoke(null, new object[] { 0, false, true }));
            StringAssert.Contains("cockpit camera", (string)m.Invoke(null, new object[] { 0, false, false }));
        }

        [Test]
        public void Heli_Texts_StayVietnameseInVi()
        {
            Loc.SetLanguage(Loc.Vi, persist: false);
            Assert.AreEqual("Phi công", AirGeometry.HeliSeatName(0));
            Assert.AreEqual("[E / F] Lên trực thăng · Ghế phụ", HeliController.BoardPromptText(3));
        }

        // ---------------------------------------------------------------- tàu

        [Test]
        public void Naval_FloatingTexts_AreEnglish()
        {
            NotVi(NavalFxPool.FireLabel(), "CHÁY!");
            NotVi(NavalFxPool.WreckLabel(null), "PHÁ HỦY");
            Assert.AreEqual("FIRE!", NavalFxPool.FireLabel());
            Assert.AreEqual("DESTROYED", NavalFxPool.WreckLabel(null));
            foreach (string id in new[] { "battleship", "destroyer", "cruiser", "carrier", "submarine" })
            {
                foreach (ShipPart part in NavalShips.Get(id).Parts) NotVi(NavalFxPool.WreckLabel(part), "PHÁ HỦY " + id + "/" + part.Id);
            }
        }

        // ---------------------------------------------------------------- tên trong bảng JSON

        [Test]
        public void Tables_AttachmentAndSightNames_AreEnglish()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            Assert.Greater(tables.Catalog.Attachments.Count, 10);
            foreach (KeyValuePair<string, AttachmentDef> kv in tables.Catalog.Attachments) NotVi(Loc.Tr(kv.Value.Name), "tên phụ kiện " + kv.Key);
            foreach (KeyValuePair<string, SightDef> kv in tables.Catalog.Sights) NotVi(Loc.Tr(kv.Value.Name), "tên ống ngắm " + kv.Key);
            foreach (KeyValuePair<string, WeaponDef> kv in tables.Catalog.Weapons) NotVi(Loc.Tr(kv.Value.Name), "tên súng " + kv.Key);
        }

        // ---------------------------------------------------------------- mã lỗi server

        /// <summary>Mọi mã lỗi trận (khớp apps/server/src/battle/rejects.ts), reason tiếng Việt như server gửi và đối số.</summary>
        private static readonly object[][] ServerCases =
        {
            new object[] { "room.hostOnly", "Chỉ chủ phòng mới làm được việc này.", new string[0], "Only the room host can do this." },
            new object[] { "buy.soloNoLauncher", "Chế độ sinh tồn không có xe tăng, không bán súng chống tăng.", new string[0], "Survival mode has no tanks, so anti-tank weapons are not sold." },
            new object[] { "buy.notForSale", "Món này không bán.", new string[0], "This item is not for sale." },
            new object[] { "buy.noMoney", "Không đủ tiền.", new string[0], "Not enough money." },
            new object[] { "buy.noGunForSight", "Chưa có súng nào lắp được ống ngắm này.", new string[0], "None of your guns can take this sight." },
            new object[] { "buy.cannotCarry", "Không mang thêm được.", new string[0], "You cannot carry any more." },
            new object[] { "streak.noPoints", "Chưa đủ điểm chiến thuật (cần 500).", new[] { "500" }, "Not enough tactical points (500 needed)." },
            new object[] { "streak.cooldown", "UAV Trinh Sát: chờ thêm 12 giây.", new[] { "UAV Trinh Sát", "12" }, "Recon UAV: wait 12 more seconds." },
            new object[] { "streak.outOfMap", "Toạ độ nằm ngoài bản đồ.", new string[0], "Coordinates are outside the map." },
            new object[] { "streak.uavActive", "UAV của phe mình đang bay.", new string[0], "Your team already has a UAV flying." },
            new object[] { "streak.tooClose", "Quá gần vị trí của mình (tối thiểu 40 m).", new[] { "40" }, "Too close to your own position (minimum 40 m)." },
            new object[] { "streak.dropTooFar", "Chỗ thả quá xa (tối đa 60 m).", new[] { "60" }, "Drop point is too far (maximum 60 m)." },
            new object[] { "streak.noDropSpace", "Không có chỗ trống để thả dù ở đó.", new string[0], "No clear space to parachute a drop there." },
        };

        [Test]
        public void ServerCodes_ResolveToEnglish_ByKey()
        {
            foreach (object[] c in ServerCases)
            {
                var m = new RejectedMessage { reason = (string)c[1], code = (string)c[0], args = (string[])c[2] };
                string shown = RejectedText.Resolve(m);
                NotVi(shown, "mã " + c[0]);
                Assert.AreEqual((string)c[3], shown, "mã " + c[0]);
                Assert.IsTrue(Loc.Has(RejectedText.KeyOf((string)c[0])), "thiếu khoá bảng cho mã " + c[0]);
            }
        }

        [Test]
        public void ServerCodes_InVietnamese_ShowTheOriginalReason()
        {
            Loc.SetLanguage(Loc.Vi, persist: false);
            foreach (object[] c in ServerCases)
            {
                var m = new RejectedMessage { reason = (string)c[1], code = (string)c[0], args = (string[])c[2] };
                Assert.AreEqual((string)c[1], RejectedText.Resolve(m), "mã " + c[0]);
            }
        }

        [Test]
        public void ServerCodes_MissingCodeOrKey_FallBackToTranslatedReason()
        {
            // Không có code (server cũ, tin của phòng khác): dịch reason qua bảng vi→en.
            Assert.AreEqual("Not enough money.", RejectedText.Resolve(new RejectedMessage { reason = "Không đủ tiền." }));
            // Có code nhưng bảng chưa có khoá: vẫn dịch reason.
            Assert.AreEqual("Not enough money.", RejectedText.Resolve(new RejectedMessage { reason = "Không đủ tiền.", code = "buy.chuaCoKhoa" }));
            // Reason lạ, không có trong bảng: giữ nguyên.
            Assert.AreEqual("Lỗi lạ chưa từng thấy.", RejectedText.Resolve(new RejectedMessage { reason = "Lỗi lạ chưa từng thấy." }));
            Assert.IsNull(RejectedText.Resolve(null));
        }

        [Test]
        public void ServerCodes_ExtraArgsAreIgnoredAndMissingArgsDoNotThrow()
        {
            var many = new RejectedMessage { reason = "x", code = "buy.noMoney", args = new[] { "1", "2" } };
            Assert.AreEqual("Not enough money.", RejectedText.Resolve(many));
            var none = new RejectedMessage { reason = "Chỗ thả quá xa (tối đa 60 m).", code = "streak.dropTooFar" };
            Assert.DoesNotThrow(() => RejectedText.Resolve(none));
        }
    }
}
