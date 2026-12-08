using NUnit.Framework;

namespace TenTides.Core.Tests
{
    public class CoreMathTests
    {
        [Test]
        public void V3_Arithmetic() => Assert.AreEqual(5.0, (new V3(3, 0, 4) - new V3(0, 0, 0)).Length, 1e-12);

        // Giá trị mong đợi lấy từ Math.round của Node.
        [TestCase(2.5, 3)]
        [TestCase(-2.5, -2)]
        [TestCase(0.49999999999999994, 0)]
        [TestCase(-0.5, 0)]
        [TestCase(1.4999, 1)]
        public void JsRound_MatchesJs(double x, double want) => Assert.AreEqual(want, JsMath.Round(x));
    }
}
