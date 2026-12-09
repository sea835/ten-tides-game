using System;

namespace TenTides.Net
{
    /// <summary>
    /// Ước lượng "giờ server" (giây, cùng đồng hồ <c>Date.now()/1000</c> của server) từ gói <c>rtt</c> server gửi mỗi giây
    /// (<c>{ t: Date.now() }</c>, BattleRoom.ts dòng ~1169). Gói tới máy mình lúc <c>R</c> (đồng hồ máy) mang giờ gửi <c>S</c>, nên
    /// <c>R − S</c> = độ lệch đồng hồ + độ trễ chiều về của gói đó. Gói bị nghẽn chỉ làm số này LỚN lên, nên lấy MIN trên vài mẫu gần nhất
    /// (độ trễ chiều về thấp nhất vừa thấy). Gói trạng thái (patch) đi cùng đường nên cũng tới muộn chừng đó: giờ-server-của-khung-đang-xem
    /// = giờ đồng hồ máy − MIN(R − S). Đó là <c>t</c> gửi trong tin <c>fire</c>; server tua lại <c>t − LAG_INTERP</c> và tự kẹp
    /// (apps/server/src/battle/lagComp.ts <c>rewindTime</c>).
    /// </summary>
    public sealed class ServerClock
    {
        /// <summary>Số mẫu <c>R − S</c> giữ lại (mỗi giây một mẫu: cửa sổ ~8 s).</summary>
        public const int Samples = 8;

        private readonly double[] _offsets = new double[Samples];
        private int _count;
        private int _next;

        public int Count => _count;

        public void Reset()
        {
            _count = 0;
            _next = 0;
        }

        /// <summary>Ghi một gói rtt: serverMs = trường <c>t</c> (mili giây), localSec = giờ đồng hồ máy lúc nhận.</summary>
        public void Note(double serverMs, double localSec)
        {
            if (!double.IsFinite(serverMs) || !double.IsFinite(localSec)) return;
            _offsets[_next] = localSec - serverMs / 1000.0;
            _next = (_next + 1) % Samples;
            if (_count < Samples) _count++;
        }

        /// <summary>
        /// Giờ server (giây) ứng với giờ đồng hồ máy <paramref name="localSec"/>, trừ độ trễ chiều về nhỏ nhất vừa thấy
        /// (tức giờ của khung server mới nhất máy có thể đang thấy). false = chưa có mẫu nào: đừng gửi <c>t</c>.
        /// </summary>
        public bool TryServerTime(double localSec, out double serverSec)
        {
            serverSec = 0;
            if (_count == 0 || !double.IsFinite(localSec)) return false;
            double min = double.PositiveInfinity;
            for (int i = 0; i < _count; i++) min = Math.Min(min, _offsets[i]);
            serverSec = localSec - min;
            return true;
        }
    }
}
