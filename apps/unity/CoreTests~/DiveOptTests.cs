using NUnit.Framework;
using TenTides.Core.Combat;

namespace TenTides.Core.Tests
{
    public class DiveOptTests
    {
        [Test]
        public void Switch_TurnsOneOptimisationOffAndBackOn()
        {
            try
            {
                Assert.IsTrue(DiveOpt.Set("dive:flat", true));
                Assert.IsFalse(DiveOpt.FlatSurface);
                Assert.IsTrue(DiveOpt.UnderSide);
                Assert.IsFalse(DiveOpt.Set("dive:nothing", true));
            }
            finally
            {
                DiveOpt.Set("dive:flat", false);
            }
            Assert.IsTrue(DiveOpt.FlatSurface);
        }
    }
}
