// Hằng số giao thức chuyển động (packages/protocol/src/index.ts) và bản port sanitizeGait (apps/server/src/movement.ts:43-48).
namespace TenTides.Core.Movement
{
    public static class MoveProtocol
    {
        /// <summary>Tốc độ chạy tối đa (m/s), protocol dòng 20.</summary>
        public const double MAX_RUN_SPEED = 16;
        /// <summary>Trượt và nhảy thỏ đẩy tốc độ vượt mức chạy, tối đa gấp chừng này lần (protocol dòng 22).</summary>
        public const double MAX_SPEED_BOOST = 1.5;

        // GAIT (protocol dòng 837): 2 bit thấp là kiểu di chuyển, bit 4 là đang trên không.
        public const int GAIT_SLIDE = 1;
        public const int GAIT_DIVE = 2;
        public const int GAIT_KIND = 3;
        public const int GAIT_AIR = 4;

        /// <summary>Bit đèn đang bật (chỉ server đặt; SanitizeGait bỏ bit này).</summary>
        public const int GAIT_LIGHT = 8;

        /// <summary>
        /// Bỏ bit lạ; lao người mà không nằm sấp thì không tính (lao người luôn kết thúc ở tư thế nằm).
        /// </summary>
        public static int SanitizeGait(int gait, bool prone)
        {
            int g = gait & (GAIT_KIND | GAIT_AIR);
            int kind = g & GAIT_KIND;
            if (kind == GAIT_KIND || (kind == GAIT_DIVE && !prone)) return g & GAIT_AIR;
            return g;
        }
    }
}
