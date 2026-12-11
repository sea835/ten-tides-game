using System.Collections.Generic;
using NUnit.Framework;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>Hiệu chuẩn bộ đếm GC: phải thấy cấp phát thật và không báo oan khi không cấp phát (nếu không, mọi test "0 cấp phát" khác vô nghĩa).</summary>
    public sealed class GcMeterTests
    {
        [Test]
        public void Meter_SeesRealAllocations()
        {
            object sink = null;
            int n = GcMeter.Count(() => { sink = new byte[4096]; });
            Assert.That(sink, Is.Not.Null);
            Assert.That(n, Is.GreaterThanOrEqualTo(1), "bộ đếm không thấy một mảng 4 KB: test 0-cấp-phát sẽ luôn qua");
        }

        [Test]
        public void Meter_SeesClosureAndBoxedEnumerator()
        {
            var list = new List<int> { 1, 2, 3 };
            int now = 5;
            int sum = 0;
            int closure = GcMeter.Count(() => { list.RemoveAll(e => e > now); });
            int boxed = GcMeter.Count(() =>
            {
                IReadOnlyList<int> ro = list;
                foreach (int v in ro) sum += v;
            });
            Assert.That(closure, Is.GreaterThanOrEqualTo(1), "RemoveAll(lambda bắt biến) phải bị thấy");
            Assert.That(boxed, Is.GreaterThanOrEqualTo(1), "foreach trên IReadOnlyList đóng hộp enumerator phải bị thấy");
            Assert.That(sum, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void Meter_ReportsZero_ForNonAllocatingWork()
        {
            int x = 0;
            Assert.AreEqual(0, GcMeter.Total(() => { x += 3; }), "đoạn mã không cấp phát bị báo oan");
            Assert.That(x, Is.GreaterThan(0));
        }
    }
}
