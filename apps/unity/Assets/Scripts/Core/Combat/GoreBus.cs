// Cầu nối máu me (W24 gore) giữa Net (biết lính sống/chết/máu, tiếng nổ) và Weapons/UI (vẽ máu), vì Net không tham chiếu Weapons.
using System;

namespace TenTides.Core.Combat
{
    public static class GoreBus
    {
        /// <summary>Máu: Giảm (cài đặt <c>bloodReduced</c>). GoreDirector (Weapons) cập nhật từ GameSettings.</summary>
        public static bool Reduced;

        /// <summary>Mỗi khung với mỗi lính đang hiển thị: id, vị trí chân (toạ độ Unity), sống?, máu, máu tối đa, là mình?</summary>
        public static event Action<string, float, float, float, bool, float, float, bool> Soldier;

        /// <summary>Tiếng nổ (toạ độ WEB x,y,z như BoomMessage) và loại (frag/mine/shell/...).</summary>
        public static event Action<double, double, double, string> Blast;

        public static void Report(string id, float x, float y, float z, bool alive, float hp, float maxHp, bool isSelf)
            => Soldier?.Invoke(id, x, y, z, alive, hp, maxHp, isSelf);

        // W30: object là GameObject (Core không tham chiếu UnityEngine).
        /// <summary>Mỗi khung sau <see cref="Soldier"/>: id, thân lính, bit PlayerState.wounds, sống?, là mình?</summary>
        public static event Action<string, object, int, bool, bool> Body;

        /// <summary>Ảnh chụp bản build (-tt-wound): lính mẫu và chuỗi "vùng,bên,giây tuổi".</summary>
        public static event Action<object, string> Preview;

        public static void ReportBody(string id, object go, int wounds, bool alive, bool isSelf) => Body?.Invoke(id, go, wounds, alive, isSelf);

        public static void RaisePreview(object go, string spec) => Preview?.Invoke(go, spec);

        public static void RaiseBlast(double webX, double webY, double webZ, string kind) => Blast?.Invoke(webX, webY, webZ, kind);
    }
}
