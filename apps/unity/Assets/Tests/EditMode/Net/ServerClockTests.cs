using NUnit.Framework;
using TenTides.Net;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// ServerClock: giờ server ước lượng từ gói rtt, đưa vào trường <c>t</c> của tin fire (WeaponController.FireTime.cs).
    /// Số đo: gói tới lúc R mang giờ gửi S ⇒ R − S = lệch đồng hồ + trễ chiều về; lấy MIN các mẫu gần nhất.
    /// </summary>
    public class ServerClockTests
    {
        [Test]
        public void NoSamples_NoEstimate_SoFireOmitsT()
        {
            var c = new ServerClock();
            Assert.That(c.TryServerTime(100.0, out _), Is.False);
        }

        [Test]
        public void SingleSample_MapsLocalToServerTime()
        {
            var c = new ServerClock();
            // Máy lệch +50 s so với server, trễ chiều về 40 ms: server gửi 1_000_000 ms, máy nhận ở 1000 + 50 + 0,04.
            c.Note(1_000_000, 1050.04);
            Assert.That(c.TryServerTime(1060.04, out double s), Is.True);
            Assert.That(s, Is.EqualTo(1010.0).Within(1e-9), "giờ server của khung mới nhất thấy được = giờ máy − (lệch + trễ về)");
        }

        [Test]
        public void MinOfRecentSamples_IgnoresCongestedLateMessages()
        {
            var c = new ServerClock();
            c.Note(1_000_000, 1050.04);
            c.Note(1_001_000, 1051.30); // nghẽn: tới muộn 0,26 s so với nhịp
            c.Note(1_002_000, 1052.05);
            c.TryServerTime(1052.05, out double s);
            Assert.That(s, Is.EqualTo(1002.01).Within(1e-9), "mẫu nghẽn (50,30) không kéo giờ ước lượng; lấy mẫu nhỏ nhất 50,04");
        }

        [Test]
        public void OldSamplesDropOut_WindowIsBounded()
        {
            var c = new ServerClock();
            c.Note(0, 0.01); // mẫu rất nhỏ, sẽ bị đẩy ra khỏi cửa sổ
            for (int i = 1; i <= ServerClock.Samples; i++) c.Note(i * 1000.0, i + 0.2);
            Assert.That(c.Count, Is.EqualTo(ServerClock.Samples));
            c.TryServerTime(10.0, out double s);
            Assert.That(s, Is.EqualTo(10.0 - 0.2).Within(1e-9));
        }

        [Test]
        public void NonFiniteSamples_AreIgnored_AndResetClears()
        {
            var c = new ServerClock();
            c.Note(double.NaN, 1);
            c.Note(1000, double.PositiveInfinity);
            Assert.That(c.Count, Is.EqualTo(0));
            c.Note(1000, 1.1);
            Assert.That(c.TryServerTime(double.NaN, out _), Is.False);
            c.Reset();
            Assert.That(c.TryServerTime(2.0, out _), Is.False);
        }
    }
}
