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
        }

        private void OnGUI()
        {
            if (_netSim == null || _netSim.Profile.IsOff)
            {
                return;
            }

            GUI.Label(new Rect(8f, 8f, 900f, 22f), _netSim.StatusLine());
        }
#else
        private void NetSimAttach(Room<IslandState> room) { }

        private void NetSimPump() { }
#endif
    }
}
