#if UNITY_EDITOR || DEVELOPMENT_BUILD || TT_NETSIM
using UnityEngine;

namespace TenTides.Net.Sim
{
    /// <summary>
    /// Vẽ một dòng "NETSIM ..." ở góc trên trái khi giả lập mạng đang bật. Trước đây là OnGUI của chính NetClient; Unity gọi OnGUI
    /// (IMGUI Layout + Repaint, có cấp phát) mỗi khung cho mọi MonoBehaviour có hàm này, kể cả khi hàm thoát ngay. Tách ra component
    /// riêng, NetClient chỉ bật nó khi hồ sơ mạng khác Off (NetClient.UpdateNetSimLabel).
    /// </summary>
    public sealed class NetSimLabel : MonoBehaviour
    {
        public NetSimTransport Source;

        private void OnGUI()
        {
            if (Source == null || Source.Profile.IsOff)
            {
                return;
            }

            GUI.Label(new Rect(8f, 8f, 900f, 22f), Source.StatusLine());
        }
    }
}
#endif
