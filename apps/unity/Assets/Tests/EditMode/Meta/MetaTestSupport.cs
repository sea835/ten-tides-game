// Đồ dùng chung cho test meta: server tài khoản giả có trạng thái (FakeAccountServer của công cụ chụp ảnh), phiên đăng nhập sẵn, gốc UI.
using TenTides.Account;
using TenTides.Account.Meta;
using TenTides.Account.UiSound;
using TenTides.EditorTools.Shots;
using UnityEngine.UIElements;

namespace TenTides.Tests.Meta
{
    internal static class MetaTestSupport
    {
        /// <summary>Server giả với kho mẫu, bảo hiểm 4/17 và 1250 xu.</summary>
        public static FakeAccountServer Server()
        {
            UiSfx.Enabled = false;
            UiSfx.ResetState();
            return FakeAccountServer.Sample();
        }

        public static void Cleanup()
        {
            UiSfx.ResetState();
            UiSfx.Enabled = true;
            MetaText.Language = "vi";
        }

        public static VisualElement Host()
        {
            return new VisualElement { name = "test-host" };
        }
    }
}
