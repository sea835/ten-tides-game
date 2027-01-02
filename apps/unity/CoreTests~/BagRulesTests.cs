// Luật máy khách của túi đồ (W30): đọc mã món, thay ô phụ kiện, số so sánh, con trỏ bàn phím / tay cầm.
using NUnit.Framework;
using TenTides.Core.Weapons;

namespace TenTides.Core.Tests
{
    public class BagRulesTests
    {
        private static WeaponCatalog Catalog()
        {
            var c = new WeaponCatalog();
            c.Attachments["comp"] = new AttachmentDef { Id = "comp", Slot = "muzzle", RecoilV = 0.8 };
            c.Attachments["suppressor"] = new AttachmentDef { Id = "suppressor", Slot = "muzzle", Suppressed = true };
            c.Attachments["vgrip"] = new AttachmentDef { Id = "vgrip", Slot = "grip" };
            c.Sights["x4"] = new SightDef { Id = "x4", Zoom = 4, Scope = true };
            c.Weapons["ar"] = new WeaponDef { Id = "ar", Class = "ar", Mag = 30, Recoil = 0.02, Reload = 2.5 };
            c.Weapons["pistol"] = new WeaponDef { Id = "pistol", Class = "pistol", Mag = 15 };
            return c;
        }

        [Test]
        public void ParsesShopCodesAndChecksFit()
        {
            WeaponCatalog c = Catalog();
            Assert.That(BagRules.TryParse("sight:x4", c, out string part, out string id), Is.True);
            Assert.That(part + "/" + id, Is.EqualTo("sight/x4"));
            Assert.That(BagRules.TryParse("att:nope", c, out _, out _), Is.False);
            Assert.That(BagRules.Fits("sight:x4", c.Weapons["pistol"], c), Is.False);
            Assert.That(BagRules.Fits("att:comp", c.Weapons["ar"], c), Is.True);
            Assert.That(BagRules.ClassesFor("att:vgrip", c), Is.EqualTo(new[] { "ar" }));
        }

        [Test]
        public void ReplacesOnlyThePartAndComparesRealNumbers()
        {
            WeaponCatalog c = Catalog();
            Assert.That(BagRules.With("suppressor,vgrip", "muzzle", "comp", c), Is.EqualTo("vgrip,comp"));
            Assert.That(BagRules.With("comp", "muzzle", "", c), Is.EqualTo(""));
            Assert.That(BagRules.Fitted("vgrip,comp", "muzzle", c), Is.EqualTo("comp"));
            GunNumbers before = BagRules.Numbers(c.Weapons["ar"], "", c), after = BagRules.Numbers(c.Weapons["ar"], "comp", c);
            Assert.That(after.RecoilV, Is.EqualTo(before.RecoilV * 0.8).Within(1e-9));
            Assert.That(after.Mag, Is.EqualTo(30));
        }

        [Test]
        public void OnlyPartsTheGunCanTakeAreOffered()
        {
            WeaponCatalog c = Catalog();
            Assert.That(BagRules.HasPart(c.Weapons["ar"], "grip", c), Is.True);
            Assert.That(BagRules.HasPart(c.Weapons["pistol"], "grip", c), Is.False);
            Assert.That(BagRules.HasPart(c.Weapons["pistol"], "muzzle", c), Is.True);
            Assert.That(BagRules.HasPart(c.Weapons["ar"], "stock", c), Is.False);
        }

        [Test]
        public void CursorStaysInsidePartsAndGrid()
        {
            Assert.That(BagRules.Move(0, 0, -1), Is.EqualTo(5));
            Assert.That(BagRules.Move(5, 1, 0), Is.EqualTo(6 + 3 * 3));
            Assert.That(BagRules.Move(6, -1, 0), Is.EqualTo(0));
            Assert.That(BagRules.Move(17, 1, 1), Is.EqualTo(17));
        }
    }
}
