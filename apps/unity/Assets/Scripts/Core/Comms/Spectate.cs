// Xem trận sau khi gục (Đồng đội, đấu đơn): đổi người xem theo vòng, camera tự do. TS: apps/client/src/game/battle/Spectator.tsx
// dòng 49–66 (cycleSpectate, watching), 68–111 (camera tự do: bay, giới hạn bản đồ, độ cao).
using System;
using System.Collections.Generic;

namespace TenTides.Core.Comms
{
    public static class Spectate
    {
        /// <summary>Tốc độ bay (m/s), bội số khi giữ Shift, và trần độ cao (Spectator.tsx dòng 68–70).</summary>
        public const double FlySpeed = 14;
        public const double FlyFast = 3;
        public const double FlyTop = 160;

        /// <summary>
        /// Đang xem trận được không (watching, Spectator.tsx dòng 62–66): đã gục, không phải chiến trường hay hải chiến,
        /// trận đang đánh (prep hoặc battle).
        /// </summary>
        public static bool Watching(bool exists, bool alive, string battleMode, string phase) =>
            exists && !alive && battleMode != "war" && battleMode != "naval" && (phase == "battle" || phase == "prep");

        /// <summary>
        /// Đổi người xem (cycleSpectate, Spectator.tsx dòng 50–59). Chỉ người còn sống; nếu mình có đội và đội còn người sống
        /// thì chỉ xem đội mình, không thì xem tất cả. `dir` 1 là người kế tiếp, −1 là người trước; chưa xem ai thì vào đầu
        /// (dir > 0) hoặc cuối. Trả về id người mới, hay null nếu không còn ai sống.
        /// </summary>
        public static string Cycle(List<CommsPlayer> players, string me, string current, int dir)
        {
            string team = players.Find(p => p.Id == me)?.Team ?? "";
            var all = new List<CommsPlayer>();
            foreach (var p in players) if (p.Alive) all.Add(p);
            var mates = new List<CommsPlayer>();
            if (team != "") foreach (var p in all) if (p.Team == team) mates.Add(p);
            var alive = mates.Count > 0 ? mates : all;
            if (alive.Count == 0) return null;
            int i = alive.FindIndex(p => p.Id == current);
            int next = i < 0 ? (dir > 0 ? 0 : alive.Count - 1) : (i + dir + alive.Count) % alive.Count;
            return alive[next].Id;
        }

        /// <summary>Điểm bắt đầu bay: nhấc camera lên 2 m (Spectator.tsx dòng 90–92).</summary>
        public static V3 FlyStart(V3 camera) => new V3(camera.X, camera.Y + 2, camera.Z);

        /// <summary>
        /// Một khung bay (Spectator.tsx dòng 94–111). Hướng nhìn theo chuột (yaw, pitch); W/S tiến lùi, A/D sang ngang
        /// (D là phải), Shift nhanh. Hạ dt xuống tối đa 0,1 s. Vị trí kẹp trong bản đồ (±half) và trên mặt đất 1,2 m, dưới
        /// FlyTop. Trả về vị trí và điểm nhìn (vị trí + hướng).
        /// </summary>
        public static (V3 Pos, V3 Look) FreeCamStep(V3 pos, double yaw, double pitch, bool fwd, bool back, bool right, bool left, bool shift, double dt, double half, Func<double, double, double> heightAt)
        {
            double cp = Math.Cos(pitch);
            var dir = new V3(-Math.Sin(yaw) * cp, -Math.Sin(pitch), -Math.Cos(yaw) * cp);
            double f = (fwd ? 1 : 0) - (back ? 1 : 0);
            double r = (right ? 1 : 0) - (left ? 1 : 0);
            double speed = FlySpeed * (shift ? FlyFast : 1) * Math.Min(dt, 0.1);
            double x = pos.X + dir.X * (f * speed);
            double y = pos.Y + dir.Y * (f * speed);
            double z = pos.Z + dir.Z * (f * speed);
            x += Math.Cos(yaw) * r * speed;
            z -= Math.Sin(yaw) * r * speed;
            x = Math.Max(-half, Math.Min(half, x));
            z = Math.Max(-half, Math.Min(half, z));
            double ground = Math.Max(0, heightAt(x, z));
            y = Math.Max(ground + 1.2, Math.Min(FlyTop, y));
            var newPos = new V3(x, y, z);
            var look = new V3(dir.X + x, dir.Y + y, dir.Z + z);
            return (newPos, look);
        }
    }
}
