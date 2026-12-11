using System;
using System.Collections.Generic;

namespace TenTides.UI
{
    /// <summary>Một dòng trên bảng XP giữa màn hình: "+100 XP · Hạ gục" hoặc dòng "Lên quân hàm …!" (RankUp &gt; 0).</summary>
    public sealed class XpFeedLine
    {
        /// <summary>Số thứ tự tăng dần, không trùng giữa các dòng của một bảng.</summary>
        public int Id;
        /// <summary>Loại XP do server gửi ("kill", "shipDamage", …); rỗng ở dòng lên quân hàm.</summary>
        public string Kind;
        public int Amount;
        /// <summary>Quân hàm mới nếu đây là dòng lên quân hàm, ngược lại 0.</summary>
        public int RankUp;
        /// <summary>Lúc dòng xuất hiện (giây, theo đồng hồ do người gọi truyền vào).</summary>
        public double BornAt;
        /// <summary>Lúc dòng hết hạn (giây).</summary>
        public double ExpireAt;
    }

    /// <summary>
    /// Trạng thái thuần của dòng XP giữa màn hình (không dính UI Toolkit, không đọc đồng hồ): message <c>xp</c> vào qua <see cref="Add"/>,
    /// dòng hết hạn qua <see cref="Expire"/> theo thời gian người gọi truyền vào. Khi rảnh (không dòng nào) các hàm không cấp phát.
    /// TS: apps/client/src/progress/BattleProgress.tsx dòng 61–105 (XpFeed).
    /// </summary>
    public sealed class XpFeedState
    {
        /// <summary>Dòng XP thường hiện 1,8 s (TS: setTimeout 1800).</summary>
        public const double LineSeconds = 1.8;
        /// <summary>Dòng lên quân hàm hiện 3,2 s (TS: setTimeout 3200).</summary>
        public const double RankUpSeconds = 3.2;
        /// <summary>Tối đa bốn dòng cùng lúc: giữ ba dòng cũ nhất còn lại (slice(-3)) rồi thêm dòng mới, dư thì bỏ dòng cũ.</summary>
        public const int MaxLines = 4;

        private readonly List<XpFeedLine> _lines = new List<XpFeedLine>(MaxLines + 2);
        private int _seq;
        private int _lastRank;
        private bool _rankKnown;

        /// <summary>Các dòng đang hiện, cũ → mới.</summary>
        public IReadOnlyList<XpFeedLine> Lines => _lines;

        /// <summary>Tăng mỗi khi tập dòng đổi (thêm hoặc hết hạn); view so với bản đã vẽ để biết có cần dựng lại chữ.</summary>
        public int Version { get; private set; }

        /// <summary>Quân hàm đã biết gần nhất (0 = chưa biết hoặc khách).</summary>
        public int LastRank => _lastRank;

        /// <summary>Đã có mốc quân hàm (từ state người chơi hoặc từ message xp trước) hay chưa.</summary>
        public bool RankKnown => _rankKnown;

        /// <summary>
        /// Nhận một message xp. <paramref name="seedRank"/> (quân hàm trong state của người chơi mình, 0 nếu không có) chỉ dùng
        /// ở message đầu tiên để làm mốc so sánh. Quân hàm mới &gt; mốc &gt; 0 thì thêm dòng "Lên quân hàm".
        /// </summary>
        public void Add(string kind, double amount, double rank, double nowSec, int seedRank = 0)
        {
            if (!_rankKnown)
            {
                _lastRank = seedRank;
                _rankKnown = true;
            }

            int newRank = ToInt(rank);
            // Bỏ các dòng cũ quá ba (slice(-3)) trước khi thêm.
            if (_lines.Count > MaxLines - 1) _lines.RemoveRange(0, _lines.Count - (MaxLines - 1));
            _lines.Add(new XpFeedLine
            {
                Id = ++_seq,
                Kind = kind ?? string.Empty,
                Amount = ToInt(amount),
                BornAt = nowSec,
                ExpireAt = nowSec + LineSeconds,
            });
            if (_lastRank > 0 && newRank > _lastRank)
            {
                _lines.Add(new XpFeedLine
                {
                    Id = ++_seq,
                    Kind = string.Empty,
                    RankUp = newRank,
                    BornAt = nowSec,
                    ExpireAt = nowSec + RankUpSeconds,
                });
            }

            // Thêm tối đa hai dòng thì có thể thành 5: giữ bốn dòng mới nhất.
            if (_lines.Count > MaxLines) _lines.RemoveRange(0, _lines.Count - MaxLines);
            _lastRank = newRank;
            Version++;
        }

        /// <summary>Gỡ các dòng đã hết hạn tại <paramref name="nowSec"/>; trả true nếu có dòng bị gỡ. Rảnh thì không làm gì.</summary>
        public bool Expire(double nowSec)
        {
            if (_lines.Count == 0) return false;
            bool changed = false;
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                if (nowSec < _lines[i].ExpireAt) continue;
                _lines.RemoveAt(i);
                changed = true;
            }

            if (changed) Version++;
            return changed;
        }

        /// <summary>Xoá hết dòng và mốc quân hàm (về sảnh, vào trận mới).</summary>
        public void Reset()
        {
            if (_lines.Count > 0) Version++;
            _lines.Clear();
            _lastRank = 0;
            _rankKnown = false;
        }

        /// <summary>
        /// Độ mờ và độ trượt của một dòng theo tuổi (0…1 của vòng đời): bản sao keyframes <c>xp-pop</c> của web
        /// (0% mờ, 12% hiện, 80% còn hiện, 100% tắt, trượt từ +8 px lên −14 px).
        /// </summary>
        public static void Pose(double age, double life, out float opacity, out float offsetY)
        {
            float t = life <= 0 ? 1f : (float)Math.Min(1.0, Math.Max(0.0, age / life));
            if (t < 0.12f)
            {
                opacity = t / 0.12f;
                offsetY = 8f * (1f - t / 0.12f);
            }
            else if (t < 0.8f)
            {
                opacity = 1f;
                offsetY = 0f;
            }
            else
            {
                float k = (t - 0.8f) / 0.2f;
                opacity = 1f - k;
                offsetY = -14f * k;
            }
        }

        private static int ToInt(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 0;
            if (v > int.MaxValue) return int.MaxValue;
            if (v < int.MinValue) return int.MinValue;
            return (int)Math.Round(v);
        }
    }
}
