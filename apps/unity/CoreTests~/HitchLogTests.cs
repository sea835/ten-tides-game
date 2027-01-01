using TenTides.Core;
using NUnit.Framework;

namespace TenTides.Core.Tests
{
    public class HitchLogTests
    {
        [Test]
        public void DrainGopTheoTenRoiXoa_TatThiKhongGhi()
        {
            HitchLog.Enabled = false;
            HitchLog.Mark("bỏ");
            using (HitchLog.Scope("bỏ")) { }
            Assert.AreEqual(string.Empty, HitchLog.Drain());

            HitchLog.Enabled = true;
            HitchLog.Mark("a");
            HitchLog.Mark("b");
            HitchLog.Mark("a");
            Assert.AreEqual("a×2, b", HitchLog.Drain());
            Assert.AreEqual(string.Empty, HitchLog.Drain());
            HitchLog.Enabled = false;
        }
    }
}
