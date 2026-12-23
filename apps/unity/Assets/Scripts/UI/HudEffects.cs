using System;
using System.Collections.Generic;
using UnityEngine;

namespace TenTides.UI
{
    /// <summary>
    /// Áp chế: đạn sượt sát đầu thì mép màn tối lại một thoáng rồi tan dần.
    /// // TS: apps/client/src/game/battle/Suppression.tsx dòng 14–30 (amount *= exp(-dt·3.2), làm tròn 1/50, opacity = min(1, a·1.2)).
    /// // TS: apps/client/src/game/battle/Effects.tsx dòng 930–936 (vùng "snap" dưới 1 m: amount = min(1, amount + 0.55)).
    /// </summary>
    public sealed class SuppressionState
    {
        /// <summary>Hệ số tan: amount nhân exp(−dt·DecayRate) mỗi khung.</summary>
        public const float DecayRate = 3.2f;
        /// <summary>Mỗi lần đạn sượt sát cộng chừng này.</summary>
        public const float SnapAmount = 0.55f;
        /// <summary>Đạn sượt trong khoảng này (m) mới gây áp chế (vùng "snap" của sound/acoustics.ts).</summary>
        public const float SnapMeters = 1f;
        /// <summary>Dưới ngưỡng này thì coi như hết.</summary>
        public const float Floor = 0.01f;
        /// <summary>Khung dài hơn mức này bị cắt (web: min(0.1, dt)).</summary>
        public const float MaxStep = 0.1f;

        private struct Pending
        {
            public float Delay;
            public float Amount;
        }

        private readonly List<Pending> _pending = new List<Pending>(4);

        /// <summary>Mức áp chế hiện tại 0–1.</summary>
        public float Amount;

        public bool HasPending => _pending.Count > 0;

        public void Add(float amount)
        {
            Amount = Mathf.Min(1f, Amount + Mathf.Max(0f, amount));
        }

        /// <summary>Cộng sau <paramref name="delaySec"/> giây (tiếng nứt siêu thanh tới trễ hơn viên đạn).</summary>
        public void AddDelayed(float amount, float delaySec)
        {
            if (delaySec <= 0.03f)
            {
                Add(amount);
                return;
            }

            _pending.Add(new Pending { Delay = delaySec, Amount = amount });
        }

        public void Tick(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            float step = Mathf.Min(MaxStep, dt);
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                Pending p = _pending[i];
                p.Delay -= step;
                if (p.Delay <= 0f)
                {
                    Add(p.Amount);
                    _pending.RemoveAt(i);
                }
                else
                {
                    _pending[i] = p;
                }
            }

            Amount = Amount > Floor ? Amount * Mathf.Exp(-step * DecayRate) : 0f;
        }

        public void Reset()
        {
            Amount = 0f;
            _pending.Clear();
        }

        /// <summary>Làm tròn 1/50 như web (Math.round của JS: nửa lên, không phải làm tròn chẵn của Mathf.Round).</summary>
        public static float Quantize(float amount) => Mathf.Floor(amount * 50f + 0.5f) / 50f;

        /// <summary>Độ đậm lớp tối mép (web: min(1, a·1.2)).</summary>
        public float Opacity => Mathf.Min(1f, Quantize(Amount) * 1.2f);

        /// <summary>Có hiện lớp áp chế hay không (a &gt; 0 sau khi làm tròn).</summary>
        public bool Visible => Quantize(Amount) > 0f;
    }

    /// <summary>
    /// Cổng công khai cho hệ khác (WeaponController, AudioDirector…) báo "đạn vừa sượt qua".
    /// Gọi <see cref="NotifyWhiz"/> ngay chỗ tính tiếng rít đạn; HudView lấy hàng đợi này mỗi khung.
    /// </summary>
    public static class SuppressionBus
    {
        private struct Entry
        {
            public float Delay;
            public float Amount;
        }

        private static readonly List<Entry> Queue = new List<Entry>(8);

        /// <summary>
        /// Đạn bay ngang cách đầu <paramref name="missMeters"/> m. Dưới <see cref="SuppressionState.SnapMeters"/> thì gây áp chế;
        /// <paramref name="crackDelaySec"/> là độ trễ tiếng nứt (0 nếu không có).
        /// </summary>
        public static void NotifyWhiz(float missMeters, float crackDelaySec = 0f)
        {
            if (missMeters < 0f || missMeters >= SuppressionState.SnapMeters)
            {
                return;
            }

            Push(SuppressionState.SnapAmount, crackDelaySec);
        }

        /// <summary>Cộng thẳng một lượng áp chế (sau độ trễ nếu có).</summary>
        public static void Push(float amount, float delaySec = 0f)
        {
            if (amount <= 0f)
            {
                return;
            }

            if (Queue.Count >= 16)
            {
                Queue.RemoveAt(0);
            }

            Queue.Add(new Entry { Delay = Mathf.Max(0f, delaySec), Amount = amount });
        }

        /// <summary>Chuyển mọi mục đang chờ vào trạng thái của HUD (gọi một lần mỗi khung).</summary>
        public static void Drain(SuppressionState target)
        {
            if (target == null || Queue.Count == 0)
            {
                return;
            }

            for (int i = 0; i < Queue.Count; i++)
            {
                target.AddDelayed(Queue[i].Amount, Queue[i].Delay);
            }

            Queue.Clear();
        }

        public static void Clear() => Queue.Clear();

        public static int PendingCount => Queue.Count;
    }

    /// <summary>Một lần bị bắn: hướng (rad, hệ web: atan2(dx, dz)) và tuổi (giây).</summary>
    public struct HurtMark
    {
        public float Angle;
        public float Amount;
        public float Age;
        /// <summary>Cờ trúng đầu từ server (null = chưa biết, đoán theo sát thương).</summary>
        public bool? Head;
    }

    /// <summary>
    /// Mũi tên hướng bị bắn quanh tâm màn hình + quầng đỏ 160 ms.
    /// // TS: apps/client/src/game/battle/Shooter.tsx dòng 419–421 (angle = atan2(h.x − x, h.z − z); giữ tối đa 1,5 s)
    /// // TS: apps/client/src/game/battle/BattleHud.tsx dòng 244–253, 262–268, 300–307, 314–320
    /// // TS: apps/client/src/game/battle/battle.css dòng 126–150 (b-flash 160 ms, b-hurt 1400 ms tuyến tính)
    /// </summary>
    public sealed class HurtTracker
    {
        public const float ArrowSeconds = 1.4f;
        public const float FlashSeconds = 0.16f;
        public const int MaxMarks = 8;

        private readonly List<HurtMark> _marks = new List<HurtMark>(MaxMarks);

        public IReadOnlyList<HurtMark> Marks => _marks;

        /// <summary>Hướng của nguồn gây thương tích so với chỗ mình đứng (hệ toạ độ web).</summary>
        public static float AngleOf(double sourceX, double sourceZ, double myX, double myZ)
        {
            return (float)Math.Atan2(sourceX - myX, sourceZ - myZ);
        }

        /// <summary>
        /// Góc xoay của mũi tên trên màn hình (độ, chiều kim đồng hồ dương, 0 = thẳng phía trước).
        /// <paramref name="lookYawRad"/> là HudModel.CompassYawRad = −yaw Unity: 0 nhìn về +z web, nên hướng nhìn có góc đúng bằng nó
        /// (khác look.yaw của web, 0 nhìn về −z, nên web cộng π).
        /// </summary>
        public static float ScreenRotationDeg(float angleRad, float lookYawRad)
        {
            float rel = angleRad - lookYawRad;
            return -rel * Mathf.Rad2Deg;
        }

        public void Add(float angleRad, float amount, bool? head = null)
        {
            if (_marks.Count >= MaxMarks)
            {
                _marks.RemoveAt(0);
            }

            _marks.Add(new HurtMark { Angle = angleRad, Amount = amount, Age = 0f, Head = head });
        }

        public void Tick(float dt)
        {
            if (dt <= 0f)
            {
                return;
            }

            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                HurtMark m = _marks[i];
                m.Age += dt;
                if (m.Age >= ArrowSeconds)
                {
                    _marks.RemoveAt(i);
                }
                else
                {
                    _marks[i] = m;
                }
            }
        }

        public void Reset() => _marks.Clear();

        /// <summary>Độ đậm mũi tên theo tuổi (mờ tuyến tính trong 1,4 s).</summary>
        public static float ArrowOpacity(float age) => Mathf.Clamp01(1f - age / ArrowSeconds);

        /// <summary>Quầng đỏ toàn màn hình: chỉ trong 160 ms đầu của cú trúng mới nhất.</summary>
        public float FlashOpacity
        {
            get
            {
                float best = 0f;
                for (int i = 0; i < _marks.Count; i++)
                {
                    if (_marks[i].Age < FlashSeconds)
                    {
                        best = Mathf.Max(best, 1f - _marks[i].Age / FlashSeconds);
                    }
                }

                return best;
            }
        }
    }

    /// <summary>Một đầu lâu trong dãy: trúng đầu hay không và tuổi (để chạy hoạt ảnh nảy).</summary>
    public struct SkullMark
    {
        public int Id;
        public bool Head;
        public float Age;
    }

    /// <summary>
    /// Dãy đầu lâu dưới tâm ngắm mỗi lần hạ gục (viền vàng khi trúng đầu, đỏ khi trúng thân).
    /// // TS: apps/client/src/game/battle/killConfirm.ts dòng 12–19, 76–103 (SKULL_MS 1600, tối đa 5, hạ tiếp khi dãy cũ còn thì xếp thêm)
    /// // TS: apps/client/src/game/battle/kills.css dòng 11–97 (nảy 260 ms, mờ dần 78%→100% của 1,6 s)
    /// </summary>
    public sealed class KillSkullTracker
    {
        public const float SkullSeconds = 1.6f;
        public const int MaxSkulls = 5;
        public const float PopSeconds = 0.26f;

        private readonly List<SkullMark> _skulls = new List<SkullMark>(MaxSkulls);
        private int _nextId = 1;

        public IReadOnlyList<SkullMark> Skulls => _skulls;
        /// <summary>Giây kể từ lần hạ cuối.</summary>
        public float SinceLast { get; private set; } = float.MaxValue;

        /// <summary>
        /// Server xác nhận hạ gục. <paramref name="crew"/> là số người chết theo khi phá nổ xe (null = 1; ≤ 0 thì không tính mạng).
        /// </summary>
        public void Register(bool head, int? crew = null)
        {
            int n = crew ?? 1;
            if (n <= 0)
            {
                return;
            }

            if (SinceLast >= SkullSeconds)
            {
                _skulls.Clear();
            }

            int add = Mathf.Min(n, MaxSkulls);
            for (int i = 0; i < add; i++)
            {
                _skulls.Add(new SkullMark { Id = _nextId++, Head = head, Age = 0f });
            }

            while (_skulls.Count > MaxSkulls)
            {
                _skulls.RemoveAt(0);
            }

            SinceLast = 0f;
        }

        public void Tick(float dt)
        {
            if (dt <= 0f || _skulls.Count == 0)
            {
                return;
            }

            SinceLast += dt;
            if (SinceLast >= SkullSeconds)
            {
                _skulls.Clear();
                return;
            }

            for (int i = 0; i < _skulls.Count; i++)
            {
                SkullMark s = _skulls[i];
                s.Age += dt;
                _skulls[i] = s;
            }
        }

        public void Reset()
        {
            _skulls.Clear();
            SinceLast = float.MaxValue;
        }

        /// <summary>Độ đậm cả dãy: đầy đến 78% rồi mờ về 0 ở 1,6 s.</summary>
        public float GroupOpacity
        {
            get
            {
                if (_skulls.Count == 0)
                {
                    return 0f;
                }

                float t = SinceLast / SkullSeconds;
                return t <= 0.78f ? 1f : Mathf.Clamp01(1f - (t - 0.78f) / 0.22f);
            }
        }

        /// <summary>Hoạt ảnh nảy của từng đầu lâu: (độ đậm, dịch dọc theo px, tỉ lệ). 0%: 0/+6/0,3; 60%: 1/−2/1,22; 100%: 1/0/1.</summary>
        public static void PopFrame(float age, out float opacity, out float offsetY, out float scale)
        {
            float t = Mathf.Clamp01(age / PopSeconds);
            if (t < 0.6f)
            {
                // cubic-bezier(0.2, 1.6, 0.4, 1) xấp xỉ bằng easeOut để không cần giải Bezier.
                float k = 1f - Mathf.Pow(1f - t / 0.6f, 2f);
                opacity = k;
                offsetY = Mathf.Lerp(6f, -2f, k);
                scale = Mathf.Lerp(0.3f, 1.22f, k);
            }
            else
            {
                float k = (t - 0.6f) / 0.4f;
                opacity = 1f;
                offsetY = Mathf.Lerp(-2f, 0f, k);
                scale = Mathf.Lerp(1.22f, 1f, k);
            }
        }

        /// <summary>Lóe sáng của đầu lâu trúng đầu trong 700 ms đầu (1 → 0).</summary>
        public static float GlintOf(float age) => Mathf.Clamp01(1f - age / 0.7f);
    }
}
