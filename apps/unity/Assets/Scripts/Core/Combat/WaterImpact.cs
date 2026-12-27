using System;
using TenTides.Core.Water;

namespace TenTides.Core.Combat
{
    public enum WaterBlastClass { None, Above, Shallow, Deep }
    public enum WaterBodyEvent { None, Entry, Wake }

    /// <summary>Trạng thái theo dõi một người với mặt nước (giữ ngay trong chủ sở hữu, không cấp phát).</summary>
    public struct WaterBodyState
    {
        public bool Init;
        public float X, Z, Depth;
        public double NextWake;
    }

    /// <summary>Luật hình ảnh khi đạn, bom, người chạm nước (thuần, không đụng sát thương). Mực nước lấy từ WaterEvents.</summary>
    public static class WaterImpact
    {
        /// <summary>sin 7°: xiên hơn thì toé dài và có viên nảy.</summary>
        public const float GrazingSin = 0.1219f;
        const int DedupeMs = 150;
        const float DedupeMeters = 1.2f;

        public static bool Submerged(float y) => WaterEvents.HasWater && y < WaterEvents.SurfaceY;

        /// <summary>depth = mặt nước − tâm nổ (dương là dưới nước).</summary>
        public static WaterBlastClass Classify(float depth, float radius)
        {
            if (depth < -radius) return WaterBlastClass.None;
            if (depth <= 0f) return WaterBlastClass.Above;
            return depth < radius ? WaterBlastClass.Shallow : WaterBlastClass.Deep;
        }

        public static float BlastRadius(string boomKind) => boomKind == "shell" ? 9f : boomKind == "mine" ? 6f : 5f;

        /// <summary>Cột nước (m): lựu đạn 5, đạn pháo ~16, bom tới 25; càng sâu càng thấp.</summary>
        public static float ColumnHeight(float radius, float depth)
        {
            float h = Math.Min(25f, Math.Max(3f, radius * radius * 0.2f));
            return h * (1f - 0.3f * Math.Min(1f, Math.Max(0f, depth / radius)));
        }

        public static float BlastStrength(float radius) => Math.Min(1f, radius / 10f);

        /// <summary>Cột nước của viên đạn theo lớp súng (null = súng gắn xe / không rõ: cỡ đại liên).</summary>
        public static float BulletColumn(string weaponClass)
        {
            switch (weaponClass)
            {
                case "pistol":
                case "smg": return 0.5f;
                case "shotgun": return 0.7f;
                case null:
                case "sniper":
                case "dmr":
                case "lmg": return 2.5f;
                default: return 1.3f;
            }
        }

        /// <summary>
        /// Đoạn đạn từ độ cao oy tới ey có chạm nước không; t (0–1) là chỗ bắt đầu ở trong nước
        /// (0 nếu bắn từ dưới nước).
        /// </summary>
        public static bool BulletPath(float oy, float ey, float surfaceY, out float t)
        {
            t = 0f;
            if (oy < surfaceY) return true;
            if (ey > surfaceY + 0.05f || oy - ey < 1e-4f) return false;
            t = Math.Min(1f, (oy - surfaceY) / (oy - ey));
            return true;
        }

        private struct Recent { public float X, Y, Z; public int Ms; public bool Used; }
        private static readonly Recent[] Blasts = new Recent[8];
        private static int _next;

        public static void Reset() => Array.Clear(Blasts, 0, Blasts.Length);

        /// <summary>
        /// Gọi ở mọi chỗ dựng hiệu ứng nổ. Phát WaterEvents một lần cho mỗi vụ (nhiều pool cùng nghe một BoomMessage).
        /// Trả true khi tâm nổ dưới nước: bên gọi bỏ lửa, bụi, tia lửa, vết cháy.
        /// </summary>
        public static bool TryBlast(float x, float y, float z, float radius)
        {
            if (!WaterEvents.HasWater) return false;
            WaterBlastClass c = Classify(WaterEvents.SurfaceY - y, radius);
            if (c == WaterBlastClass.None) return false;
            if (!Duplicate(x, y, z)) WaterEvents.Raise(new WaterHit(x, y, z, radius, BlastStrength(radius), WaterHitKind.Blast));
            return c != WaterBlastClass.Above;
        }

        private static bool Duplicate(float x, float y, float z)
        {
            int now = Environment.TickCount;
            for (int i = 0; i < Blasts.Length; i++)
            {
                Recent r = Blasts[i];
                if (!r.Used || unchecked(now - r.Ms) > DedupeMs) continue;
                float dx = r.X - x, dy = r.Y - y, dz = r.Z - z;
                if (dx * dx + dy * dy + dz * dz <= DedupeMeters * DedupeMeters) return true;
            }
            Blasts[_next] = new Recent { X = x, Y = y, Z = z, Ms = now, Used = true };
            _next = (_next + 1) % Blasts.Length;
            return false;
        }

        /// <summary>Vật rơi qua mặt nước trong khung này (lựu đạn, vỏ đạn) thì phát Body và trả true.</summary>
        public static bool RaiseEntry(float prevY, float x, float y, float z, float radius, float strength)
        {
            if (!WaterEvents.HasWater || prevY < WaterEvents.SurfaceY || y >= WaterEvents.SurfaceY) return false;
            WaterEvents.Raise(new WaterHit(x, WaterEvents.SurfaceY, z, radius, strength, WaterHitKind.Body));
            return true;
        }

        /// <summary>
        /// Người (feet = chân, hoặc hông khi là xác): rơi/nhảy xuống thì Entry (mạnh theo tốc độ rơi), lội hay bơi thì Wake
        /// 4 lần/giây. Phát luôn WaterEvents.
        /// </summary>
        public static WaterBodyEvent Body(ref WaterBodyState s, float x, float feetY, float z, float dt, bool swimming, double now)
        {
            if (!WaterEvents.HasWater) return WaterBodyEvent.None;
            float depth = WaterEvents.SurfaceY - feetY;
            float dx = x - s.X, dz = z - s.Z, dd = depth - s.Depth;
            float prev = s.Depth;
            bool jumped = !s.Init || dx * dx + dz * dz > 16f || Math.Abs(dd) > 3f; // hiện ra / dịch chuyển: không tính
            s.Init = true;
            s.X = x;
            s.Z = z;
            s.Depth = depth;
            if (jumped || dt <= 0f) return WaterBodyEvent.None;

            float fall = dd / dt;
            if (prev <= 0.05f && depth > 0.05f && fall > 1.5f)
            {
                float strength = Math.Min(0.8f, 0.15f + fall * 0.06f);
                WaterEvents.Raise(new WaterHit(x, WaterEvents.SurfaceY, z, 0.6f, strength, WaterHitKind.Body));
                return WaterBodyEvent.Entry;
            }

            float speed = (float)Math.Sqrt(dx * dx + dz * dz) / dt;
            if (depth <= 0.05f || (!swimming && depth > 2.2f) || speed < 0.6f || now < s.NextWake) return WaterBodyEvent.None;
            s.NextWake = now + 0.25;
            WaterEvents.Raise(new WaterHit(x, WaterEvents.SurfaceY, z, 0.45f, Math.Min(0.15f, 0.04f + speed * 0.02f), WaterHitKind.Wake));
            return WaterBodyEvent.Wake;
        }
    }
}
