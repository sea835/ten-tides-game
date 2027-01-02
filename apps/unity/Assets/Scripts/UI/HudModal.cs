namespace TenTides.UI
{
    /// <summary>
    /// Cờ "đang có bảng nổi che điều khiển" (cửa hàng B). Bộ điều khiển nào đọc phím bằng bộ Input riêng
    /// (GadgetController…) kiểm cờ này để khỏi bắn / ném khi người chơi đang bấm chuột vào bảng.
    /// // TS: apps/client/src/game/battle/runtime.ts dòng 306–309 (menuOpen).
    /// </summary>
    public static class HudModal
    {
        public static bool BuyMenuOpen { get; set; }

        public static bool BagOpen { get; set; }

        /// <summary>Có bảng nổi nào đang chặn điều khiển nhân vật không.</summary>
        public static bool BlocksGameplayInput => BuyMenuOpen || BagOpen;
    }
}
