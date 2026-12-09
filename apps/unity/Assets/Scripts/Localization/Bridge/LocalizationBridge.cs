using TenTides.Account.Meta;
using TenTides.Voice;
using UnityEngine;

namespace TenTides.Localization.Bridge
{
    /// <summary>
    /// Nối MetaText và VoiceText (đã có Language/Resolver riêng) vào bảng chung của <see cref="Loc"/>: chung nguồn chuỗi và chung ngôn ngữ.
    /// Tách thành assembly riêng để Localization không phụ thuộc Account/Voice (HUD, Lobby, Settings gọi Loc mà không kéo thêm gì).
    /// </summary>
    public static class LocalizationBridge
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => Hook();

        /// <summary>Gắn resolver và đồng bộ ngôn ngữ; gọi lại nhiều lần vẫn an toàn (test và công cụ chụp ảnh gọi tay trong Edit mode).</summary>
        public static void Hook()
        {
            MetaText.Resolver = ResolveMeta;
            VoiceText.Resolver = ResolveVoice;
            Loc.Changed -= Sync;
            Loc.Changed += Sync;
            Sync();
        }

        /// <summary>Gỡ nối (test): MetaText/VoiceText về bảng khai báo riêng.</summary>
        public static void Unhook()
        {
            Loc.Changed -= Sync;
            if (MetaText.Resolver == (System.Func<string, string, string>)ResolveMeta) MetaText.Resolver = null;
            if (VoiceText.Resolver == (System.Func<string, string>)ResolveVoice) VoiceText.Resolver = null;
        }

        private static void Sync()
        {
            MetaText.Language = Loc.Language;
            VoiceText.Language = Loc.Language;
        }

        private static string ResolveMeta(string key, string lang) => Loc.Get(key, lang);

        private static string ResolveVoice(string key) => Loc.Get(key, Loc.Language);
    }
}
