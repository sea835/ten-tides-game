using System.Diagnostics;
using Colyseus;
using TenTides.Net.Schema;
using TenTides.Net.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Net
{
    /// <summary>
    /// Phần giả lập mạng xấu của NetClient (Net/Sim). Chỉ có trong Editor và Development Build; bản phát hành chỉ còn hai hàm rỗng.
    /// NetClient.cs gọi NetSimAttach (trong AttachRoom) và NetSimPump (đầu Update).
    /// </summary>
    public partial class NetClient
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || TT_NETSIM
        private static readonly long NetSimStart = Stopwatch.GetTimestamp();
        private NetSimTransport _netSim;
        private NetSimProfile _netSimApplied;

        /// <summary>Đồng hồ an toàn luồng (giây) cho bộ giả lập: gói có thể tới từ luồng khác.</summary>
        private static double NetSimNow() => (Stopwatch.GetTimestamp() - NetSimStart) / (double)Stopwatch.Frequency;

        /// <summary>Gói trạng thái/tin đang bay trong bộ giả lập (0 khi tắt).</summary>
        public int NetSimPending => _netSim != null ? _netSim.Pending : 0;

        private void NetSimAttach(Room<IslandState> room)
        {
            if (!NetSimSettings.Available || room?.Connection == null)
            {
                return;
            }

            _netSim ??= new NetSimTransport(NetSimNow, NetSimSettings.Seed);
            _netSim.Attach(room.Connection);
            ApplyNetSimProfile(NetSimSettings.Current);
        }

        private void NetSimPump()
        {
            if (!NetSimSettings.Available)
            {
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f10Key.wasPressedThisFrame)
            {
                bool back = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                NetSimSettings.Cycle(back ? -1 : 1);
            }

            if (_netSim == null)
            {
                return;
            }

            // Mạng mới (đổi bằng phím hay cờ) hoặc phòng mới sau khi nối lại: bọc lại cho khớp.
            if (!ReferenceEquals(_netSimApplied, NetSimSettings.Current))
            {
                ApplyNetSimProfile(NetSimSettings.Current);
            }

            Room<IslandState> room = _room;
            if (room?.Connection == null)
            {
                _netSim.Detach();
                return;
            }

            if (!ReferenceEquals(_netSim.Attached, room.Connection))
            {
                _netSim.Attach(room.Connection);
            }

            _netSim.Pump();
        }

        private void ApplyNetSimProfile(NetSimProfile profile)
        {
            _netSimApplied = profile;
            _netSim?.SetProfile(profile, NetSimSettings.Seed);
            UnityEngine.Debug.Log($"[NetSim] {profile}");
            UpdateNetSimLabel();
        }

        private NetSimLabel _netSimLabel;

        /// <summary>
        /// Nhãn trạng thái ở góc màn hình nằm trong component riêng, chỉ bật khi giả lập mạng đang chạy: NetClient trước đây có OnGUI,
        /// mà Unity gọi OnGUI (IMGUI Layout + Repaint, có cấp phát) mỗi khung cho mọi MonoBehaviour có hàm này, kể cả khi hàm thoát ngay.
        /// </summary>
        private void UpdateNetSimLabel()
        {
            bool want = _netSim != null && !_netSim.Profile.IsOff;
            if (_netSimLabel == null)
            {
                if (!want) return;
                _netSimLabel = gameObject.AddComponent<NetSimLabel>();
            }

            _netSimLabel.Source = _netSim;
            _netSimLabel.enabled = want;
        }
#else
        private void NetSimAttach(Room<IslandState> room) { }

        private void NetSimPump() { }
#endif
    }
}
