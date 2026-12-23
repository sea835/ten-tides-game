// Mở rộng so với web (B-MOV-4): phân loại mặt đất dưới chân để chọn hạt khi chạy, và hạn mức hạt mỗi giây.
// Bề mặt dùng cùng quy tắc B-AUD-2: cảnh quan (biome) của map, nước quanh mặt biển, hộp nhà.
using System;

namespace TenTides.Core.Character
{
    /// <summary>Loại hạt dưới chân.</summary>
    public enum FootFxKind { None = 0, Dust = 1, Splash = 2, Snow = 3, Mud = 4 }

    public static class FootSurface
    {
        /// <summary>Nước nông: đáy sâu dưới mặt biển tối đa chừng này (m). Sâu hơn thì lính bơi, không có bước chân.</summary>
        public const double ShallowMax = 1.1;
        /// <summary>Nước nông phải sâu ít nhất chừng này mới bắn bọt (m): không bắn bọt ở mép ướt.</summary>
        public const double ShallowMin = 0.03;
        /// <summary>Hạt tối đa mỗi giây trên toàn cảnh.</summary>
        public const int MaxPerSecond = 40;

        /// <summary>
        /// Loại hạt cho chỗ chân đặt xuống. groundY: độ cao mặt đất, seaLevel: mặt biển, onBox: đứng trên hộp (sàn, mái, bao cát…),
        /// snowCover: độ phủ tuyết 0–1 (thời tiết). Hộp thì không bắn hạt.
        /// </summary>
        public static FootFxKind Classify(string biome, double groundY, double seaLevel, bool onBox, double snowCover)
        {
            double depth = seaLevel - groundY;
            if (depth >= ShallowMin && depth <= ShallowMax) return FootFxKind.Splash;
            if (depth > ShallowMax || onBox) return FootFxKind.None;
            // So sánh trực tiếp không phân biệt hoa thường để tránh cấp phát chuỗi mới mỗi bước chân.
            if (string.Equals(biome, "snow", StringComparison.OrdinalIgnoreCase) || snowCover > 0.5) return FootFxKind.Snow;
            if (string.Equals(biome, "desert", StringComparison.OrdinalIgnoreCase)) return FootFxKind.Dust;
            if (string.Equals(biome, "mud", StringComparison.OrdinalIgnoreCase)) return FootFxKind.Mud;
            return FootFxKind.None;
        }

        /// <summary>
        /// Số hạt một bước chân: đi chậm không có, chạy bắn nhiều hơn. Lội nước nông luôn có bọt (ít nhất 2 khi đi).
        /// speed: tốc độ ngang m/s.
        /// </summary>
        public static int BurstCount(FootFxKind kind, double speed)
        {
            if (kind == FootFxKind.None) return 0;
            if (kind == FootFxKind.Splash) return speed < 0.8 ? 0 : speed < 4.5 ? 2 : speed < 7 ? 3 : 4;
            if (speed < 1.8) return 0;
            if (speed < 4.5) return 1;
            if (speed < 7) return 2;
            return 3;
        }
    }

    /// <summary>
    /// Hạn mức hạt: trong BẤT KỲ cửa sổ 1 giây nào cấp tối đa MaxPerSecond hạt. Lưu thời điểm cấp của từng hạt trong vòng
    /// tròn, hạt mới chỉ cấp khi hạt cũ nhất đã quá 1 giây. Không cấp phát bộ nhớ sau khi dựng.
    /// </summary>
    public sealed class ParticleBudget
    {
        readonly double[] _stamps;
        int _head;
        int _count;

        public int Limit => _stamps.Length;

        public ParticleBudget(int perSecond = FootSurface.MaxPerSecond)
        {
            _stamps = new double[Math.Max(1, perSecond)];
        }

        /// <summary>Xin n hạt tại thời điểm now (giây, không giảm). Trả số hạt được cấp (0..n).</summary>
        public int Take(int n, double now)
        {
            int given = 0;
            while (given < n)
            {
                if (_count == _stamps.Length)
                {
                    // Đầy: chỉ cấp tiếp khi hạt cũ nhất (đầu vòng) đã quá 1 giây.
                    if (now - _stamps[_head] < 1.0) break;
                    _stamps[_head] = now;
                    _head = (_head + 1) % _stamps.Length;
                }
                else
                {
                    _stamps[(_head + _count) % _stamps.Length] = now;
                    _count++;
                }
                given++;
            }
            return given;
        }

        public void Reset()
        {
            _head = 0;
            _count = 0;
        }
    }
}
