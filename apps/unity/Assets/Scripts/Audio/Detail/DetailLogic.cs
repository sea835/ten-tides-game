using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.Audio.Detail
{
    /// <summary>
    /// Phát hiện lựu đạn nảy từ vị trí do server gửi (state.projectiles): đang rơi rồi bật lên là một cú nảy.
    /// Một đối tượng giữ vết mọi quả đang bay; quả biến mất khỏi state thì vết được dọn ở <see cref="EndPass"/>.
    /// TS: apps/client/src/game/battle/Effects.tsx dòng 986–990 (p.y > lastY + 0.01 && falling → playGrenadeBounce)
    /// </summary>
    public sealed class GrenadeBounceTracker
    {
        /// <summary>Độ cao đổi tối thiểu (m) để tính là đang rơi / bật lên (web: 0,01).</summary>
        public const float Epsilon = 0.01f;

        private sealed class Track
        {
            public float LastY;
            public double LastT;
            public float FallSpeed;
            public bool Falling;
            public int Stamp;
        }

        private readonly Dictionary<string, Track> _tracks = new Dictionary<string, Track>(16);
        private readonly List<string> _dead = new List<string>(8);
        private int _pass;

        public int TrackedCount => _tracks.Count;

        /// <summary>Bắt đầu một lượt duyệt state (mỗi quả sẽ gọi <see cref="Observe"/>, rồi <see cref="EndPass"/>).</summary>
        public void BeginPass()
        {
            _pass++;
        }

        /// <summary>
        /// Ghi vị trí mới của quả `id` lúc `now` (giây). Trả về true nếu vừa nảy; `impactSpeed` (m/s) là tốc độ va ước lượng,
        /// lớn hơn trong tốc độ rơi trước đó và tốc độ bật lên.
        /// </summary>
        public bool Observe(string id, float y, double now, out float impactSpeed)
        {
            impactSpeed = 0f;
            if (!_tracks.TryGetValue(id, out Track t))
            {
                _tracks[id] = new Track { LastY = y, LastT = now, Falling = false, Stamp = _pass };
                return false;
            }

            t.Stamp = _pass;
            double dt = now - t.LastT;
            bool bounced = false;
            if (y > t.LastY + Epsilon && t.Falling)
            {
                float up = dt > 1e-4 ? (float)((y - t.LastY) / dt) : 0f;
                impactSpeed = Mathf.Max(up, t.FallSpeed);
                bounced = true;
            }

            bool falling = y < t.LastY - Epsilon;
            if (falling && dt > 1e-4)
            {
                t.FallSpeed = (float)((t.LastY - y) / dt);
            }

            t.Falling = falling;
            t.LastY = y;
            t.LastT = now;
            return bounced;
        }

        /// <summary>Dọn vết của quả không còn xuất hiện trong lượt vừa rồi.</summary>
        public void EndPass()
        {
            _dead.Clear();
            foreach (KeyValuePair<string, Track> kv in _tracks)
            {
                if (kv.Value.Stamp != _pass) _dead.Add(kv.Key);
            }

            for (int i = 0; i < _dead.Count; i++) _tracks.Remove(_dead[i]);
        }

        public void Clear()
        {
            _tracks.Clear();
            _dead.Clear();
        }
    }

    /// <summary>
    /// Đếm ngược pha chuẩn bị: mỗi giây trong 5 giây cuối kêu một tiếng, về 0 kêu tiếng "BẮT ĐẦU".
    /// TS: apps/client/src/game/battle/BattleHud.tsx dòng 637–644
    /// </summary>
    public sealed class CountdownGate
    {
        public const int FromSeconds = 5;
        private int _last = -1;

        /// <summary>Gọi mỗi khi state đổi. Trả sự kiện cần phát hoặc null.</summary>
        public DetailEvent? Next(string phase, int timeLeft)
        {
            if (phase != "prep")
            {
                _last = -1;
                return null;
            }

            if (timeLeft > FromSeconds || timeLeft < 0 || timeLeft == _last)
            {
                return null;
            }

            _last = timeLeft;
            return timeLeft == 0 ? DetailEvent.CountdownGo : DetailEvent.CountdownTick;
        }

        public void Reset()
        {
            _last = -1;
        }
    }

    /// <summary>
    /// Tiếng cảnh báo khi đứng ngoài vùng an toàn và bị trừ máu: một tiếng mỗi giây (server trừ máu mỗi giây).
    /// TS: apps/client/src/game/battle/BattleHud.tsx dòng 674–682 (out && z.dps > 0 → playZoneTick)
    /// </summary>
    public sealed class ZoneTickGate
    {
        public const double IntervalSeconds = 1.0;
        private double _next = double.NegativeInfinity;

        /// <param name="battle">Pha trận đang đánh (state.phase == "battle").</param>
        /// <param name="war">Chế độ chiến trường: không có vùng bo.</param>
        /// <param name="alive">Mình còn sống.</param>
        /// <param name="dps">Sát thương mỗi giây của vùng (0 = vùng chưa gây sát thương).</param>
        /// <param name="outside">Mình đang ngoài vòng.</param>
        /// <param name="now">Đồng hồ (giây).</param>
        public bool Tick(bool battle, bool war, bool alive, double dps, bool outside, double now)
        {
            bool active = battle && !war && alive && outside && dps > 0.0;
            if (!active)
            {
                _next = double.NegativeInfinity;
                return false;
            }

            if (now < _next) return false;
            _next = now + IntervalSeconds;
            return true;
        }
    }

    /// <summary>
    /// Xếp lịch tiếng kêu cọt kẹt của xác xe: cách nhau ngẫu nhiên 3,5–9 s, chọn một xác trong tầm nghe.
    /// Đồng hồ và ngẫu nhiên truyền vào để test cố định được.
    /// </summary>
    public sealed class WreckAudioPlanner
    {
        public const double MinGap = 3.5;
        public const double MaxGap = 9.0;

        private readonly System.Random _rng;
        private double _nextAt = double.NegativeInfinity;

        public WreckAudioPlanner(System.Random rng = null)
        {
            _rng = rng ?? new System.Random();
        }

        /// <summary>
        /// Tới giờ và có xác trong `range` mét quanh người nghe thì trả true kèm vị trí, biến thể, rồi hẹn lần sau.
        /// Không có xác nào trong tầm thì không hẹn: lúc đi tới gần một xác, kêu ngay khi đã tới giờ.
        /// </summary>
        public bool TryCreak(double now, Vector3 listener, IReadOnlyList<Vector3> wrecks, float range, out Vector3 pos, out int variant)
        {
            pos = default;
            variant = 0;
            if (wrecks == null || wrecks.Count == 0) return false;

            if (_nextAt == double.NegativeInfinity)
            {
                // Lần đầu có xác gần: chờ một nhịp ngắn rồi mới kêu.
                _nextAt = now + 0.5 + _rng.NextDouble() * 1.5;
            }

            if (now < _nextAt) return false;

            int count = 0;
            for (int i = 0; i < wrecks.Count; i++)
            {
                if ((wrecks[i] - listener).sqrMagnitude <= range * range) count++;
            }

            if (count == 0) return false;

            int pick = _rng.Next(count);
            for (int i = 0; i < wrecks.Count; i++)
            {
                if ((wrecks[i] - listener).sqrMagnitude > range * range) continue;
                if (pick-- == 0)
                {
                    pos = wrecks[i];
                    break;
                }
            }

            variant = _rng.Next(DetailSynth.WreckCreakVariants);
            _nextAt = now + MinGap + _rng.NextDouble() * (MaxGap - MinGap);
            return true;
        }

        /// <summary>Chỉ số xác gần người nghe nhất trong tầm `range` (-1 nếu không có), kèm khoảng cách.</summary>
        public static int Nearest(Vector3 listener, IReadOnlyList<Vector3> wrecks, float range, out float distance)
        {
            distance = float.PositiveInfinity;
            int best = -1;
            if (wrecks == null) return best;
            for (int i = 0; i < wrecks.Count; i++)
            {
                float d = (wrecks[i] - listener).magnitude;
                if (d <= range && d < distance)
                {
                    distance = d;
                    best = i;
                }
            }

            return best;
        }

        public void Reset()
        {
            _nextAt = double.NegativeInfinity;
        }
    }

    /// <summary>Giới hạn số tiếng tường vỡ lẻ mỗi khung hình (web: tối đa 2 mỗi đợt state).</summary>
    public sealed class CrumbleThrottle
    {
        public const int MaxPerFrame = 2;
        private int _frame = -1;
        private int _count;

        public bool Allow(int frame)
        {
            if (frame != _frame)
            {
                _frame = frame;
                _count = 0;
            }

            if (_count >= MaxPerFrame) return false;
            _count++;
            return true;
        }
    }

    /// <summary>Quy tắc chọn sự kiện từ dữ liệu thô của game (thuần, test được).</summary>
    public static class DetailRules
    {
        /// <summary>
        /// Khối vỡ có phát tiếng tường vỡ lẻ không: bộ phận sàn / mái là cả nhà sập, tiếng đó do tin "collapse" lo
        /// (to hơn nhiều). TS: Wreckage.tsx dòng 258–263 (collapse = part floor|roof; chỉ phát khi !collapse)
        /// </summary>
        public static bool IsSingleWallBreak(string part)
        {
            return !string.Equals(part, "floor", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(part, "roof", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Bề mặt của khối vỡ theo vật liệu. TS: Wreckage.tsx dòng 263 (wood → wood, sandbag → dirt, còn lại bê tông)</summary>
        public static DetailSurface SurfaceOfBoxMat(string mat)
        {
            if (string.Equals(mat, "wood", StringComparison.OrdinalIgnoreCase)) return DetailSurface.Wood;
            if (string.Equals(mat, "sandbag", StringComparison.OrdinalIgnoreCase)) return DetailSurface.Dirt;
            return DetailSurface.Concrete;
        }

        /// <summary>Loại sự kiện đặt đồ từ tên khí tài gửi lên server.</summary>
        public static DetailEvent? PlaceEventOf(string gadget)
        {
            switch (gadget)
            {
                case "ammobox": return DetailEvent.PlaceBox;
                case "sandbag": return DetailEvent.PlaceSandbag;
                case "atmine":
                case "mine": return DetailEvent.PlaceMine;
                default: return null;
            }
        }

        /// <summary>Vỏ đạn: shotgun hay đồng, theo kích cỡ vỏ (SpawnCasing: size lớn hơn 1,1 là vỏ shotgun).</summary>
        public static bool IsShotgunShell(float size)
        {
            return size > 1.1f;
        }

        /// <summary>Quả ném của server có phải loại đáng nghe nảy không (mọi quả trừ tên lửa TOW, như web).</summary>
        public static bool IsGrenadeProjectile(string itemId)
        {
            return itemId != "tow";
        }
    }
}
