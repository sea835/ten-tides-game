using NUnit.Framework;
using TenTides.Core.Combat;

namespace TenTides.Core.Tests
{
    public class WoundMarksTests
    {
        [Test]
        public void Entry_LandsOnFacingSurface_EvenWhenHitIsOff()
        {
            V3 a = new V3(0, 1, 0), b = new V3(0, 1.5, 0), dir = new V3(0, 0, -1); // bắn từ phía +z
            V3 p = WoundMarks.Entry(new V3(0.03, 1.2, 0.14), dir, a, b, 0.15);
            Assert.AreEqual(0.03, p.X, 1e-6);
            Assert.AreEqual(1.2, p.Y, 1e-6);
            Assert.Greater(p.Z, 0.14);
            V3 far = WoundMarks.Entry(new V3(0.6, 1.2, 0), dir, a, b, 0.15);
            Assert.LessOrEqual(WoundMarks.DistanceToSegment(far, a, b), 0.15 + 1e-6, "lệch 60 cm vẫn nằm trên thân");
        }

        [Test]
        public void SoakRadius_ArmSmallerThanLeg_HeadSmallest()
        {
            Assert.Less(WoundMarks.SoakRadius("arm", 1f), WoundMarks.SoakRadius("leg", 0f));
            Assert.Less(WoundMarks.SoakRadius("head", 1f), 0.02f);
        }

        [Test]
        public void UserValue_AndSides()
        {
            Assert.AreEqual(0u, WoundMarks.UserValue(5, 0));
            uint v = WoundMarks.UserValue(5, 3);
            Assert.AreEqual(3u, v & 15);
            Assert.AreEqual(5u * WoundMarks.MaxPerSoldier, v >> 4);
            Assert.AreEqual(10, WoundMarks.SegmentsFor("arm", -1)[0].A);
            Assert.AreEqual(13, WoundMarks.SegmentsFor("arm", 1)[0].A);
        }
    }
}
