using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// Khoá lựa chọn đồng hồ gói (docs/NET-REAL.md §5): người chơi (NetClient), xe (VehicleWorld) và máy bay (AirWorld) đều dùng
    /// <c>new PatchClock(true)</c> (kéo 50% khi gói tới sớm hơn dự đoán), không quay về bản web. AirWorld nằm trong assembly test không tham chiếu được,
    /// nên khoá bằng đọc mã nguồn; bản web <c>new PatchClock()</c> vẫn còn nguyên cho vector netInterp.json (NetInterpTests).
    /// </summary>
    public class NetClockChoiceTests
    {
        private static string Source(string rel)
        {
            string path = Path.Combine(Application.dataPath, "Scripts", rel);
            Assert.IsTrue(File.Exists(path), $"Thiếu {path}");
            return File.ReadAllText(path);
        }

        [TestCase("Net/NetClient.cs")]
        [TestCase("Air/AirWorld.cs")]
        [TestCase("Vehicles/VehicleWorld.cs")]
        public void WorldClocks_UseFastCatchUp(string file)
        {
            string src = Source(file);
            StringAssert.Contains("PatchClock _clock = new PatchClock(true);", src, $"{file} phải dùng PatchClock chế độ nhanh");
            StringAssert.DoesNotContain("PatchClock _clock = new PatchClock();", src, $"{file} không dùng PatchClock bản web");
        }

        [Test]
        public void FireMessage_CarriesServerTime()
        {
            // Chỗ dựng tin fire gắn giờ bắn t (WeaponController.FireTime.cs) và chỉ gọi một hook từ tệp gốc.
            StringAssert.Contains("StampFireTime(msg);", Source("Weapons/WeaponController.cs"));
            StringAssert.Contains("TryEstimateServerTime", Source("Weapons/WeaponController.FireTime.cs"));
            StringAssert.Contains("_serverClock.Note(", Source("Net/NetClient.cs"));
        }
    }
}
