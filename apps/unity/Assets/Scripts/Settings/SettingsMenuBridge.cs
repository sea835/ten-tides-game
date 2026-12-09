using System;

namespace TenTides.Settings
{
    /// <summary>
    /// Cầu nối nhẹ trong TenTides.Settings để MatchFlow (TenTides.Game) và sảnh/UI khác
    /// có thể mở, đóng và kiểm tra trạng thái màn Cài đặt mà không tạo phụ thuộc vòng.
    /// </summary>
    public static class SettingsMenuBridge
    {
        public static bool IsOpen { get; set; }
        public static bool IsRebinding { get; set; }

        public static event Action OpenRequested;
        public static event Action CloseRequested;

        public static void RequestOpen()
        {
            OpenRequested?.Invoke();
        }

        public static void RequestClose()
        {
            CloseRequested?.Invoke();
        }
    }
}
