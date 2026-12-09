using TenTides.Net;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.Audio.Footsteps
{
    /// <summary>
    /// Phân biệt đồng đội và địch cho bước chân: so đội của người khác với đội của mình trong state phòng.
    /// Tách ra Audio vì cần ColyseusSDK (PlayerState) mà asmdef Character không tham chiếu.
    /// TS: RemotePlayers.tsx dòng 236 (<c>mate = !!myTeam &amp;&amp; myTeam === player.team</c>).
    /// </summary>
    public static class FootstepTeams
    {
        private const float RefreshInterval = 1f;

        private static NetClient _net;
        private static string _myTeam = string.Empty;
        private static float _nextRefresh;

        /// <summary>Đội của mình (rỗng nếu không có đội hay chưa vào phòng). Làm mới mỗi giây.</summary>
        public static string MyTeam
        {
            get
            {
                if (Time.unscaledTime >= _nextRefresh)
                {
                    _nextRefresh = Time.unscaledTime + RefreshInterval;
                    if (_net == null) _net = Object.FindFirstObjectByType<NetClient>();
                    _myTeam = _net != null && _net.TryGetMyServerPlayer(out PlayerState me) && me != null ? me.team ?? string.Empty : string.Empty;
                }

                return _myTeam;
            }
        }

        /// <summary>Địch hay đồng đội: cùng đội (đều không rỗng) là đồng đội, còn lại là địch.</summary>
        public static FootstepRelation RelationOf(string myTeam, string otherTeam)
        {
            return !string.IsNullOrEmpty(myTeam) && myTeam == otherTeam ? FootstepRelation.Ally : FootstepRelation.Enemy;
        }

        /// <summary>Quan hệ của người có đội <paramref name="otherTeam"/> với mình, theo state phòng hiện tại.</summary>
        public static FootstepRelation RelationOf(string otherTeam) => RelationOf(MyTeam, otherTeam);
    }
}
