using NUnit.Framework;
using TenTides.Net;

namespace TenTides.Tests.EditMode
{
    /// <summary>Bản build chọn server: -server > TENTIDES_SERVER_URL > StreamingAssets/server.txt > giá trị serialize.</summary>
    public class ServerAddressTests
    {
        private const string Fallback = "ws://localhost:2567";

        [Test]
        public void Pick_ArgBeatsEnvAndFile()
        {
            string[] args = { "TenTides", "-server", "wss://a.onrender.com" };
            Assert.AreEqual("wss://a.onrender.com", ServerAddress.Pick(args, "wss://env", "wss://file", Fallback));
        }

        [Test]
        public void Pick_EnvBeatsFile_FileSkipsCommentsAndBlankLines()
        {
            Assert.AreEqual("wss://env", ServerAddress.Pick(new[] { "TenTides" }, " wss://env ", "wss://file", Fallback));
            Assert.AreEqual("wss://file", ServerAddress.Pick(null, null, "# máy chủ thử\n\n  wss://file  \nwss://second", Fallback));
        }

        [Test]
        public void Pick_NothingSet_KeepsFallback_AndDanglingArgIsIgnored()
        {
            Assert.AreEqual(Fallback, ServerAddress.Pick(new[] { "TenTides", "-server" }, "", "# chỉ có chú thích\n", Fallback));
        }
    }
}
