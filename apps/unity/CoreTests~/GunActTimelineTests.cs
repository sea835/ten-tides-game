// Bảng mốc nạp đạn (Core/Combat/GunActTimeline.cs) và lượt hộp đạn kép theo ô súng.
using NUnit.Framework;
using TenTides.Core.Fire;
using TenTides.Core.Weapons;

namespace TenTides.Core.Combat.Tests
{
    public class GunActTimelineTests
    {
        [TestCase("ar")]
        [TestCase("smg")]
        [TestCase("dmr")]
        [TestCase("sniper")]
        [TestCase("pistol")]
        public void Marks_AreOrdered_AndOnlyEmptyReloadRacks(string cls)
        {
            foreach (bool flip in new[] { false, true })
            {
                ReloadMarks m = GunActTimeline.Reload(cls, true, flip);
                Assert.IsTrue(0 < m.Grab && m.Grab <= m.Out && m.Out < m.Gone && m.Gone <= m.Fresh && m.Fresh < m.Seat);
                Assert.IsTrue(m.Seat < m.RackGrab && m.RackGrab < m.Rack && m.Rack < m.RackEnd && m.RackEnd < m.Close && m.Close < 1);
                Assert.AreNotEqual(GunRack.None, m.Style);
                Assert.AreEqual(GunRack.None, GunActTimeline.Reload(cls, false, flip).Style);
            }
        }

        [Test]
        public void DualMag_TwoSlots_KeepSeparateTurns()
        {
            var turns = new DualMagTurns();
            var g = new FireGun();
            double Load(string key)
            {
                g.DualPending = key;
                turns.Begin(g, 2.0, 0);
                double dur = g.ReloadDur;
                g.DualFlip = g.DualFlip == key ? "" : key; // FireTrigger khi nạp xong
                g.DualPending = "";
                turns.Sync(g);
                return dur;
            }

            Assert.AreEqual(2.0, Load("primary1|m416"));
            Assert.AreEqual(2.0, Load("primary2|akm"));
            Assert.AreEqual(2.0 * WeaponRules.DualMagReload, Load("primary1|m416"));
            Assert.AreEqual(2.0 * WeaponRules.DualMagReload, Load("primary2|akm"));
            Assert.AreEqual(2.0, Load("primary1|m416"));
        }
    }
}
