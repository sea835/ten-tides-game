using NUnit.Framework;
using TenTides.Net;

namespace TenTides.Tests.EditMode
{
    /// <summary>Lính nghe tiếng súng không trúng mình thì liếc: mạnh khi gần, tắt ngoài tầm, súng giảm thanh nghe gần hơn.</summary>
    public class HeardShotTests
    {
        [Test]
        public void HeardStrength_FallsWithDistance_AndStopsAtRadius()
        {
            Assert.AreEqual(1f, RemotePlayers.HeardStrength(0, false), 1e-6f);
            Assert.AreEqual(0.5f, RemotePlayers.HeardStrength(30 * 30, false), 1e-6f);
            Assert.AreEqual(0f, RemotePlayers.HeardStrength(60 * 60, false));
            Assert.AreEqual(0f, RemotePlayers.HeardStrength(100 * 100, false));
        }

        [Test]
        public void HeardStrength_SuppressedHeardOnlyClose()
        {
            Assert.Greater(RemotePlayers.HeardStrength(10 * 10, true), 0f);
            Assert.AreEqual(0f, RemotePlayers.HeardStrength(20 * 20, true));
            Assert.Greater(RemotePlayers.HeardStrength(20 * 20, false), 0f);
        }
    }
}
