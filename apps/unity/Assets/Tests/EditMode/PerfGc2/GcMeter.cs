using System;
using UnityEngine.Profiling;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>
    /// Đếm số lần cấp phát GC của luồng chính quanh một đoạn mã bằng Recorder "GC.Alloc" (đúng cách của Is.Not.AllocatingGCMemory).
    /// <c>GC.GetAllocatedBytesForCurrentThread()</c> luôn trả 0 trên Mono của Unity (đã kiểm ở wave L), nên không dùng được ở đây;
    /// test hiệu chuẩn <c>GcMeterTests</c> chứng minh bộ đếm thấy cấp phát thật.
    /// </summary>
    public static class GcMeter
    {
        private static Recorder _rec;

        /// <summary>Số lần cấp phát khi chạy <paramref name="a"/> một lần.</summary>
        public static int Count(Action a)
        {
            if (_rec == null) _rec = Recorder.Get("GC.Alloc");
            _rec.enabled = false;
            _rec.FilterToCurrentThread();
            _rec.enabled = true;
            a();
            _rec.enabled = false;
            _rec.CollectFromAllThreads();
            return _rec.sampleBlockCount;
        }

        /// <summary>Tổng số lần cấp phát của <paramref name="frames"/> lần gọi sau <paramref name="warm"/> lần làm nóng (mỗi lần gọi đo riêng).</summary>
        public static int Total(Action a, int frames = 60, int warm = 20)
        {
            for (int i = 0; i < warm; i++) a();
            int total = 0;
            for (int i = 0; i < frames; i++) total += Count(a);
            return total;
        }
    }
}
