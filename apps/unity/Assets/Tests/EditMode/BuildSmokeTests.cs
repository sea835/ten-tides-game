using NUnit.Framework;
using TenTides.Game;

namespace TenTides.Tests.EditMode
{
    /// <summary>Phân tích tham số dòng lệnh của bài kiểm bản build.</summary>
    public sealed class BuildSmokeTests
    {
        [Test]
        public void KhongCoCoThiTat()
        {
            Assert.IsFalse(SmokeOptions.Parse(new[] { "app", "-screen-width", "1280" }).Enabled);
            Assert.IsFalse(SmokeOptions.Parse(null).Enabled);
        }

        [Test]
        public void MacDinh()
        {
            SmokeOptions o = SmokeOptions.Parse(new[] { "-tt-smoke" });
            Assert.IsTrue(o.Enabled);
            Assert.AreEqual("war", o.Mode);
            Assert.AreEqual("frontier", o.Map);
            Assert.AreEqual("cloudy", o.Weather);
            Assert.AreEqual("day", o.Time);
            Assert.AreEqual(20, o.Bots);
            Assert.IsTrue(o.Vehicles);
        }

        [Test]
        public void DocKhoaFps()
        {
            Assert.AreEqual(0, SmokeOptions.Parse(new[] { "-tt-smoke" }).FpsCap);
            Assert.AreEqual(60, SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-fpscap", "60" }).FpsCap);
        }

        [Test]
        public void DocDayDuThamSo()
        {
            SmokeOptions o = SmokeOptions.Parse(new[]
            {
                "-tt-smoke", "-tt-weather", "rain", "-tt-time", "night", "-tt-map", "harbor", "-tt-bots", "40",
                "-tt-novehicles", "-tt-measure", "12.5", "-tt-shot", "/tmp/x/a",
            });
            Assert.AreEqual("rain", o.Weather);
            Assert.AreEqual("night", o.Time);
            Assert.AreEqual("harbor", o.Map);
            Assert.AreEqual(40, o.Bots);
            Assert.IsFalse(o.Vehicles);
            Assert.AreEqual(12.5f, o.MeasureSeconds, 1e-4f);
            Assert.AreEqual("/tmp/x/a", o.ShotPrefix);
        }

        [Test]
        public void GiaTriSaiGiuMacDinhVaKhongNuotThamSoSau()
        {
            SmokeOptions o = SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-weather", "hail", "-tt-bots", "abc", "-tt-time", "dusk" });
            Assert.AreEqual("cloudy", o.Weather);
            Assert.AreEqual(20, o.Bots);
            Assert.AreEqual("dusk", o.Time);
        }

        [Test]
        public void CoSungVaTuTheSung()
        {
            SmokeOptions o = SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-gun", "AWM", "-tt-gunpose", "reload" });
            Assert.AreEqual("awm", o.Gun);
            Assert.AreEqual("reload", o.GunPose);
            o = SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-gunpose", "xyz", "-tt-bots", "3" });
            Assert.AreEqual("", o.Gun);
            Assert.AreEqual("hip", o.GunPose);
            Assert.AreEqual(3, o.Bots);
        }

        [Test]
        public void BotVaThoiGianDoBiKep()
        {
            SmokeOptions o = SmokeOptions.Parse(new[] { "-tt-smoke", "-tt-bots", "9999", "-tt-measure", "0" });
            Assert.AreEqual(255, o.Bots);
            Assert.AreEqual(5f, o.MeasureSeconds, 1e-4f);
        }
    }
}
