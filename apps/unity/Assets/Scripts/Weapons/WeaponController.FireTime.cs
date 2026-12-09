using UnityEngine;
using ProtoFireMessage = TenTides.Core.Protocol.FireMessage;

namespace TenTides.Weapons
{
    /// <summary>
    /// Giờ bắn trong tin <c>fire</c> (trường tuỳ chọn <c>t</c>, packages/protocol FireMessage): giờ server mà máy này ước lượng lúc bóp cò
    /// (NetClient.TryEstimateServerTime, từ gói rtt). Server tua lại theo <c>t − LAG_INTERP</c> nên phát bắn bị nghẽn chiều đi 150–250 ms
    /// vẫn dò đúng chỗ người bắn đã nhắm; server tự kẹp giờ khai (lagComp.ts <c>rewindTime</c>), chưa đo được giờ thì bỏ trường như bản web.
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Gắn <c>t</c> vào tin fire sắp gửi; xoá <c>t</c> cũ vì tin được dùng lại giữa các phát bắn.</summary>
        private void StampFireTime(ProtoFireMessage msg)
        {
            msg.t = netClient != null && netClient.TryEstimateServerTime(Time.realtimeSinceStartupAsDouble, out double serverSec)
                ? serverSec
                : (double?)null;
        }
    }
}
