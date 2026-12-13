using UnityEngine;

namespace TenTides.UI
{
    /// <summary>
    /// Một nguồn sự thật cho bảng điểm Tab (UI-GAME-META): trước đây MatchFlow (<see cref="ScoreboardView"/>) và Comms (CommsHud) cùng vẽ bảng khi giữ Tab nên chồng lên nhau.
    /// Giờ MatchFlow là bảng CHÍNH (đăng ký ở đây khi đã dựng xong) và gộp số liệu K/D/Điểm/Ping/giọng nói từ dữ liệu Comms; bảng Comms chỉ còn là nguồn dữ liệu,
    /// không hiện khi có bảng chính. Không có MatchFlow (cảnh thử, test riêng) thì bảng Comms vẫn hiện như cũ.
    /// </summary>
    public static class ScoreboardGate
    {
        private static int _primary;

        /// <summary>Đã có bảng chính (MatchFlow) đang hoạt động.</summary>
        public static bool PrimaryActive => _primary > 0;

        /// <summary>Bảng phụ (Comms) có được phép hiện không.</summary>
        public static bool SecondaryAllowed => _primary == 0;

        public static void RegisterPrimary() => _primary++;

        public static void UnregisterPrimary()
        {
            if (_primary > 0) _primary--;
        }

        /// <summary>Số bảng điểm đang thấy trên màn: chính hiện thì 1 (bảng phụ bị chặn), không thì 1 nếu phụ muốn hiện và được phép.</summary>
        public static int VisibleBoards(bool primaryShown, bool secondaryWantsShown)
        {
            if (primaryShown) return 1;
            return secondaryWantsShown && SecondaryAllowed ? 1 : 0;
        }

        /// <summary>Bảng phụ thực sự được hiện không (dùng ở nơi vẽ bảng phụ).</summary>
        public static bool SecondaryVisible(bool secondaryWantsShown) => secondaryWantsShown && SecondaryAllowed;

        /// <summary>Đặt lại (test, tải lại cảnh không reload domain).</summary>
        public static void Reset() => _primary = 0;

#if UNITY_2019_3_OR_NEWER
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => _primary = 0;
#endif
    }
}
