// Chi viện trên không: UAV trinh sát (đếm ngược, một UAV mỗi phe) và tên lửa TOW dẫn đường bằng dây (bẻ lái về đường
// ngắm, còn dây hay không). TS: packages/content/src/streaks.ts towSteer 112-140 (TOW 110, UAV 61);
// apps/server/src/battle/streaks.ts uav 201-218, tick 268-281 (đếm ngược, hp = ceil), guided 364-371 (không port: chỉ
// phần phóng), steer 380-398, wired 400-407. Vòng bay của TOW (tickMissiles 409-455, cần raycast người và xe) chưa port.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Air
{
    public static class AirStreaks
    {
        /// <summary>UAV còn lại sau dt giây (streaks.ts tick: u.left -= dt).</summary>
        public static double UavLeft(double left, double dt) => left - dt;

        /// <summary>UAV còn bay: chưa hết giờ và còn trong danh sách (streaks.ts tick: left &lt;= 0 thì xoá).</summary>
        public static bool UavAlive(double left) => left > 0;

        /// <summary>Số máu hiển thị của UAV (làm tròn lên, streaks.ts tick: t.hp = ceil(left)).</summary>
        public static double UavShown(double left) => Math.Ceiling(left);

        /// <summary>
        /// Phe `side` gọi được UAV không: không còn UAV của phe đó đang bay (streaks.ts uav, 202-206). `activeTeams` là phe
        /// của các UAV đang bay.
        /// </summary>
        public static bool CanCallUav(IEnumerable<string> activeTeams, string side)
        {
            foreach (var t in activeTeams) if (t == side) return false;
            return true;
        }

        /// <summary>
        /// Bẻ hướng bay dir (đơn vị) của TOW ở pos về đường ngắm (mắt eye, hướng aim đơn vị), tối đa maxTurn rad. Điểm đích
        /// cách mắt người bắn thêm TowSpec.Lead m. Trả hướng mới (đơn vị). TS: towSteer, streaks.ts 118-140.
        /// </summary>
        public static V3 TowSteer(V3 dir, V3 pos, V3 eye, V3 aim, double maxTurn)
        {
            double reach = JsMath.Hypot(pos.X - eye.X, pos.Y - eye.Y, pos.Z - eye.Z) + TowSpec.Lead;
            double wx = eye.X + aim.X * reach - pos.X;
            double wy = eye.Y + aim.Y * reach - pos.Y;
            double wz = eye.Z + aim.Z * reach - pos.Z;
            double wl = JsMath.Hypot(wx, wy, wz);
            if (wl == 0 || double.IsNaN(wl)) wl = 1;
            var want = new V3(wx / wl, wy / wl, wz / wl);
            double dot = Math.Max(-1, Math.Min(1, dir.X * want.X + dir.Y * want.Y + dir.Z * want.Z));
            double angle = Math.Acos(dot);
            if (angle <= maxTurn || angle < 1e-6) return want;
            // Quay dir trong mặt phẳng (dir, want) đúng maxTurn radian.
            double px = want.X - dir.X * dot;
            double py = want.Y - dir.Y * dot;
            double pz = want.Z - dir.Z * dot;
            double pl = JsMath.Hypot(px, py, pz);
            if (pl < 1e-9) return dir;
            px /= pl;
            py /= pl;
            pz /= pl;
            double c = Math.Cos(maxTurn);
            double s = Math.Sin(maxTurn);
            return new V3(dir.X * c + px * s, dir.Y * c + py * s, dir.Z * c + pz * s);
        }

        /// <summary>
        /// Còn dây dẫn (streaks.ts wired, 400-407): người bắn còn sống, không ở trong xe, đang cầm TOW (`heldItem` là món
        /// đang cầm ở ô chính / phụ / súng lục; ô khác thì rỗng), và lệnh lái mới đây (không quá TowSpec.Wire giây).
        /// </summary>
        public static bool TowWired(bool ownerAlive, bool ownerInVehicle, string heldItem, double clock, double wireAt) =>
            ownerAlive && !ownerInVehicle && heldItem == "tow" && clock - wireAt <= TowSpec.Wire;
    }
}
