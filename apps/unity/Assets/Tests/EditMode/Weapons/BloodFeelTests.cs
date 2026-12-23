using NUnit.Framework;
using TenTides.Weapons;

namespace TenTides.Tests.EditMode.Weapons
{
    /// <summary>W23 hitfx: lượng máu phụ khi bắn trúng người theo sát thương / đầu / đồng đội.</summary>
    public sealed class BloodFeelTests
    {
        [Test]
        public void BloodSpray_HeadAndDamageGiveMore_FriendlyGivesNone_AndCapped()
        {
            Assert.AreEqual(0, WeaponFxPool.BloodSprayCount(true, 100, friendly: true));
            Assert.Greater(WeaponFxPool.BloodSprayCount(true, 40, false), WeaponFxPool.BloodSprayCount(false, 40, false));
            Assert.Greater(WeaponFxPool.BloodSprayCount(false, 90, false), WeaponFxPool.BloodSprayCount(false, 10, false));
            Assert.AreEqual(WeaponFxPool.BloodSprayMax, WeaponFxPool.BloodSprayCount(true, 5000, false));
            Assert.Greater(WeaponFxPool.BloodSprayCount(false, 0, false), 0, "luôn có chút máu khi trúng thân");
        }
    }
}
