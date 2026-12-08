// Port apps/server/src/movement.ts (isPlausibleMove): server không chạy vật lý, chỉ nhận vị trí client nếu hợp lý.
// Client Unity dùng cùng hàm để tự đoán server có nhận bước đi không.
using System;

namespace TenTides.Core.Movement
{
    public static class PlausibleMove
    {
        /// <summary>Sai số cho phép: độ trễ mạng làm các gói đến dồn cục (movement.ts dòng 11).</summary>
        public const double SPEED_TOLERANCE = 1.5;
        /// <summary>Khoảng thời gian tối thiểu tính vận tốc (ms) (movement.ts dòng 12).</summary>
        public const double MIN_WINDOW_MS = 100;
        /// <summary>Nửa cạnh map (packages/content/src/island.ts dòng 10).</summary>
        public const double MAP_HALF_SIZE = 240;

        /// <summary>
        /// Bước đi có được server nhận không. `ground` là độ cao địa hình của thế giới đang chơi (world.heightAt).
        /// `boost` là hệ số thêm (Adrenaline 1,25), `carry` là tốc độ tàu/xe đang chở người (hải chiến).
        /// </summary>
        public static bool IsPlausible(V3 from, V3 to, double elapsedMs, Func<double, double, double> ground, double half, double boost, double carry)
        {
            // Ra ngoài map hoặc chui xuống dưới mặt đất quá 2 m (movement.ts dòng 31-32).
            if (Math.Abs(to.X) > half || Math.Abs(to.Z) > half) return false;
            if (to.Y < ground(to.X, to.Z) - 2) return false;

            double seconds = Math.Max(elapsedMs, MIN_WINDOW_MS) / 1000;
            double dx = to.X - from.X;
            double dz = to.Z - from.Z;
            double horizontal = JsMath.Hypot(dx, dz);
            return horizontal <= (MoveProtocol.MAX_RUN_SPEED * MoveProtocol.MAX_SPEED_BOOST * SPEED_TOLERANCE * Math.Max(1, boost) + carry * 1.5) * seconds + (carry > 0 ? 1.5 : 0);
        }
    }
}
