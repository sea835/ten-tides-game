using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Nguồn sự kiện cho phụ đề / chỉ báo hướng âm thanh (U4-ACCESS, web không có): tiếng súng người khác, đạn sượt, tiếng nổ
    /// (lựu đạn, mìn, đạn pháo, choáng) và đạn cối đang rơi. Mọi thứ đi qua <see cref="SoundCaptionBus.Report(SoundCaptionKind, Vector3)"/>
    /// và chỉ chạy khi một trong hai tính năng bật. Không đụng Audio/**.
    /// Hook trong WeaponController.cs: OnEnable gọi <see cref="BindCaptionFeed"/>, HandleRemoteShot gọi <see cref="ReportRemoteShotCaption"/>.
    /// </summary>
    public sealed partial class WeaponController
    {
        /// <summary>Khoảng cách tối đa (m) từ người nghe tới đường đạn để coi là "đạn sượt qua" trên phụ đề.</summary>
        private const float CaptionWhizMeters = 12f;

        private NetClient _captionNet;

        /// <summary>Loại phụ đề của tin nổ "boom" (khói không nổ nên không có); false nếu không có phụ đề.</summary>
        public static bool TryCaptionForBoom(string boomKind, out SoundCaptionKind kind)
        {
            switch (boomKind)
            {
                case BoomMessage.KindValues.Frag:
                case BoomMessage.KindValues.Mine:
                case BoomMessage.KindValues.Shell:
                    kind = SoundCaptionKind.Explosion;
                    return true;
                case BoomMessage.KindValues.Flash:
                    kind = SoundCaptionKind.Flashbang;
                    return true;
                default:
                    kind = SoundCaptionKind.Explosion;
                    return false;
            }
        }

        /// <summary>Loại phụ đề của tiếng súng người khác: có giảm thanh hay không (gần / xa do SoundCaptions quyết theo khoảng cách).</summary>
        public static SoundCaptionKind CaptionForShot(bool suppressed) => suppressed ? SoundCaptionKind.GunshotSuppressed : SoundCaptionKind.Gunshot;

        /// <summary>Hook trong OnEnable: nối tin nổ và đạn cối. Gọi lại an toàn (gỡ trước khi nối).</summary>
        private void BindCaptionFeed(NetClient net)
        {
            if (_captionNet != null)
            {
                _captionNet.OnBoomReceived -= HandleCaptionBoom;
                _captionNet.OnMortarFxReceived -= HandleCaptionMortar;
            }

            _captionNet = net;
            if (net == null) return;
            net.OnBoomReceived += HandleCaptionBoom;
            net.OnMortarFxReceived += HandleCaptionMortar;
        }

        private bool CaptionHandlerAlive()
        {
            // Hook gỡ không đặt ở OnDisable (giữ số dòng hook ít): đối tượng bị huỷ thì tự gỡ ở lần gọi kế.
            if (this != null) return isActiveAndEnabled;
            if (_captionNet != null)
            {
                _captionNet.OnBoomReceived -= HandleCaptionBoom;
                _captionNet.OnMortarFxReceived -= HandleCaptionMortar;
                _captionNet = null;
            }

            return false;
        }

        private void HandleCaptionBoom(BoomMessage msg)
        {
            if (msg == null || !CaptionHandlerAlive() || !SoundCaptionBus.AnyEnabled) return;
            if (!TryCaptionForBoom(msg.kind, out SoundCaptionKind kind)) return;
            SoundCaptionBus.Report(kind, NetClient.WebToUnityPosition(msg.x, msg.y, msg.z));
        }

        private void HandleCaptionMortar(MortarFxMessage msg)
        {
            if (msg == null || msg.kind != MortarFxMessage.KindValues.Whistle || !CaptionHandlerAlive() || !SoundCaptionBus.AnyEnabled) return;
            SoundCaptionBus.Report(SoundCaptionKind.MortarWhistle, NetClient.WebToUnityPosition(msg.x, msg.y, msg.z));
        }

        /// <summary>
        /// Hook cuối HandleRemoteShot: báo tiếng súng tại đầu nòng; nếu đã có tiếng đạn sượt (<paramref name="whizzed"/>) thì báo thêm
        /// "đạn sượt qua" tại điểm gần người nghe nhất của đường đạn đầu tiên bay trong <see cref="CaptionWhizMeters"/>.
        /// </summary>
        private void ReportRemoteShotCaption(ShotMessage m, Vector3 origin, Vector3 listenerPos, bool whizzed)
        {
            if (!SoundCaptionBus.AnyEnabled || m == null) return;
            SoundCaptionBus.Report(CaptionForShot(m.s != 0), origin);
            if (!whizzed || m.e == null) return;
            for (int i = 0; i < m.e.Length; i++)
            {
                double[] ep = m.e[i];
                if (ep == null || ep.Length < 3) continue;
                Vector3 end = new Vector3((float)-ep[0], (float)ep[1], (float)ep[2]);
                if (!ComputeBulletApproach(origin, end, listenerPos, out Vector3 closest, out _, out float miss, out _) || miss > CaptionWhizMeters) continue;
                SoundCaptionBus.Report(SoundCaptionKind.BulletWhiz, closest);
                return;
            }
        }
    }
}
