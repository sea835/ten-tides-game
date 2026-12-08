// Người trên boong tàu hải chiến (TS: apps/server/src/battle/naval.ts deckOf 1419, correctOf 1431, deckMove 1442,
// carrySpeed 1455, carry 1380-1417, sweepDeck 1336; và client apps/client/src/game/naval/navalRuntime.ts walkDeck 139,
// carryAt 195, shipUnder 229). Tư thế tàu đi theo trạng thái mạng; toạ độ riêng của tàu giữ người đứng yên trên boong.
using System;
using System.Collections.Generic;

namespace TenTides.Core.Naval
{
    /// <summary>Khung tàu của client: lớp, tư thế khung trước (prev) và khung này (now) (TS: navalRuntime cur/prev).</summary>
    public sealed class ClientShip
    {
        public string Id;
        public ShipClass Cls;
        public ShipPose Prev, Now;
        public bool HasPrev;
    }

    /// <summary>Kết quả đặt lại vị trí người chơi (TS: CorrectMessage server 1431): toạ độ thế giới, và chỗ đứng nếu trên boong.</summary>
    public sealed class CorrectResult
    {
        public V3 Pos;
        public int DeckShip = -1;
        public V3 Local;
    }

    public static class NavalDeck
    {
        /// <summary>Tàu có boong ngay dưới chân người này: chỉ số tàu và toạ độ riêng (TS: deckOf server 1419-1429).</summary>
        public static (int ship, V3 local)? DeckOf(IList<ShipSim> ships, V3 p)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                var sh = ships[i];
                var cls = sh.Cls;
                var local = NavalGeometry.WorldToShip(sh.Pose, p.X, p.Y, p.Z);
                if (Math.Abs(local.X) > cls.Beam / 2 + 0.6 || Math.Abs(local.Z) > cls.Length / 2 + 0.6) continue;
                double floor = NavalGeometry.DeckBelow(cls, local.X, local.Y + 0.4, local.Z);
                if (double.IsFinite(floor) && local.Y - floor < 3) return (i, local);
            }
            return null;
        }

        /// <summary>Gói đặt lại vị trí: đứng trên boong thì kèm toạ độ riêng của tàu (TS: correctOf server 1431-1440).</summary>
        public static CorrectResult CorrectOf(IList<ShipSim> ships, V3 p)
        {
            var res = new CorrectResult { Pos = p };
            var d = DeckOf(ships, p);
            if (d.HasValue)
            {
                res.DeckShip = d.Value.ship;
                res.Local = d.Value.local;
            }
            return res;
        }

        /// <summary>
        /// Người chơi báo vị trí theo toạ độ riêng của tàu (TS: deckMove server 1442-1453): đổi sang thế giới theo tàu của
        /// server. Null nếu không đổi (tàu chìm, toạ độ ngoài thân tàu).
        /// </summary>
        public static V3? DeckMove(ShipSim ship, V3 local)
        {
            if (ship == null || ship.Sunk) return null;
            var cls = ship.Cls;
            if (Math.Abs(local.X) > cls.Beam / 2 + 1 || Math.Abs(local.Z) > cls.Length / 2 + 1 || local.Y < -cls.Draft - 2 || local.Y > cls.Deck + 30) return null;
            return NavalGeometry.ShipToWorld(ship.Pose, local.X, local.Y, local.Z);
        }

        /// <summary>Tốc độ tàu dưới chân người này (m/s) cộng đệm lái (TS: carrySpeed server 1455-1462); 0 nếu không ở trên tàu.</summary>
        public static double CarrySpeed(IList<ShipSim> ships, V3 p)
        {
            foreach (var sh in ships)
            {
                var cls = sh.Cls;
                var l = NavalGeometry.WorldToShip(sh.Pose, p.X, p.Y, p.Z);
                if (Math.Abs(l.X) < cls.Beam / 2 + 4 && Math.Abs(l.Z) < cls.Length / 2 + 4) return Math.Abs(sh.Speed) + cls.Turn * cls.Length * 0.5;
            }
            return 0;
        }

        /// <summary>
        /// Mang người đi bộ trên boong theo tàu (TS: carry server 1380-1417, nhánh người thường không ngồi vị trí, không bơi):
        /// tàu nào có sàn dưới chân (theo khung trước), toạ độ riêng giữ nguyên, rồi đặt theo khung mới; góc người quay
        /// theo tàu. Trả về (vị trí mới, góc mới) hoặc null nếu không ở trên tàu nào. prev[i] null = tàu chưa có khung trước.
        /// </summary>
        public static (V3 pos, double rotY)? CarryOnDeck(IList<ShipSim> ships, IList<ShipPose?> prev, V3 p, double rotY)
        {
            for (int i = 0; i < ships.Count; i++)
            {
                var pv = prev[i];
                if (!pv.HasValue) continue;
                var sh = ships[i];
                var cls = sh.Cls;
                var l = NavalGeometry.WorldToShip(pv.Value, p.X, p.Y, p.Z);
                if (Math.Abs(l.X) > cls.Beam / 2 + 0.5 || Math.Abs(l.Z) > cls.Length / 2 + 0.5) continue;
                double floor = NavalGeometry.DeckBelow(cls, l.X, l.Y + 0.3, l.Z);
                if (!double.IsFinite(floor) || l.Y - floor > 1.5) continue;
                var w = NavalGeometry.ShipToWorld(sh.Pose, l.X, l.Y, l.Z);
                return (w, rotY + (sh.RotY - pv.Value.RotY));
            }
            return null;
        }

        /// <summary>
        /// Người đứng trên boong khi tàu lặn (TS: sweepDeck server 1336-1347): sống, cùng phe, không ngồi vị trí, không bơi, trong
        /// vùng boong (nới 1 m, cao không quá boong + 8 m). Trả về true nếu thuộc vùng đó; người gọi đưa họ vào FreeStation nếu
        /// còn chỗ. Lưu ý: TS chú thích "không thì bị nước cuốn" nhưng code không làm gì khi kín chỗ; port giữ đúng code.
        /// </summary>
        public static bool SweptByDive(ShipSim ship, DeckPlayer p)
        {
            if (!p.Alive || p.Team != ship.Team || p.Seated) return false;
            var cls = ship.Cls;
            var l = NavalGeometry.WorldToShip(ship.Pose, p.X, p.Y, p.Z);
            if (Math.Abs(l.X) > cls.Beam / 2 + 1 || Math.Abs(l.Z) > cls.Length / 2 + 1 || l.Y > cls.Deck + 8 || p.Swimming) return false;
            return true;
        }

        /// <summary>Vị trí điều khiển trống đầu tiên (0…2), hay −1 nếu kín (TS: sweepDeck [0,1,2].find).</summary>
        public static int FreeStation(ShipSim ship)
        {
            for (int k = 0; k < 3; k++) if (!ship.Crew.Contains(k)) return k;
            return -1;
        }

        // ------------------------------------------------------------------ client (navalRuntime.ts)

        /// <summary>Bước lên bậc (m), thân người (bán kính, cao), gối (TS: navalRuntime.ts 127-130).</summary>
        public const double StepH = 0.5, BodyR = 0.38, BodyH = 1.75, Knee = 1;

        /// <summary>
        /// Người đi trên boong ở khung client (TS: walkDeck navalRuntime.ts 139-180): bước (mx, mz) và rơi (dy) trong toạ độ riêng
        /// của tàu, đẩy khỏi khối tường, rồi bám mặt sàn cao nhất không quá một bậc. Trả về vị trí thế giới và có đứng trên sàn không.
        /// </summary>
        public static (V3 pos, bool grounded) WalkDeck(ClientShip sh, V3 p, double mx, double dy, double mz)
        {
            var cls = sh.Cls;
            var l = NavalGeometry.WorldToShip(sh.Prev, p.X, p.Y, p.Z);
            double c = Math.Cos(sh.Prev.RotY);
            double sn = Math.Sin(sh.Prev.RotY);
            double nx = l.X + c * mx - sn * mz;
            double nz = l.Z + sn * mx + c * mz;
            // Tường: khối đứng cao hơn bậc bước, chạm thân người thì đẩy ra theo cạnh gần nhất.
            double ahead = NavalGeometry.DeckBelow(cls, nx, l.Y + StepH - 0.6, nz);
            double footY = double.IsFinite(ahead) ? Math.Max(l.Y, ahead) : l.Y;
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (var b in cls.Boxes)
                {
                    if (!b.Solid || NavalGeometry.Truthy(b.Pitch)) continue;
                    double top = b.Y + b.H / 2;
                    double bottom = b.Y - b.H / 2;
                    if (top <= footY + StepH || bottom >= footY + BodyH) continue;
                    // Mép thấp (bậc, mép sàn trên đầu cầu thang) chỉ chặn khi bàn chân bước hẳn vào; cao quá gối thì chặn cả thân.
                    double r = top - footY > Knee ? BodyR : 0.05;
                    double ex = b.W / 2 + r;
                    double ez = b.D / 2 + r;
                    double ox = nx - b.X;
                    double oz = nz - b.Z;
                    if (Math.Abs(ox) >= ex || Math.Abs(oz) >= ez) continue;
                    if (ex - Math.Abs(ox) < ez - Math.Abs(oz)) nx = b.X + (ox < 0 ? -ex : ex);
                    else nz = b.Z + (oz < 0 ? -ez : ez);
                }
            }
            // Sàn: mặt trên cao nhất không quá một bậc trên chân; rơi tới đó thì đứng, bậc nhỏ đi xuống thì bám sàn.
            double ny = l.Y + dy;
            double floor = NavalGeometry.DeckBelow(cls, nx, l.Y + StepH - 0.6, nz);
            bool grounded = false;
            if (double.IsFinite(floor) && (ny <= floor || (dy <= 0 && ny - floor < 0.35)))
            {
                ny = floor;
                grounded = true;
            }
            return (NavalGeometry.ShipToWorld(sh.Now, nx, ny, nz), grounded);
        }

        /// <summary>
        /// Mang người đứng trên boong theo tàu ở khung client (TS: carryAt navalRuntime.ts 195-212): chân ở p có nằm trên sàn
        /// tàu nào (theo khung trước) không; nếu có, trả về độ dời thế giới và góc quay tàu trong khung này.
        /// </summary>
        public static (string ship, V3 delta, double dyaw)? CarryAt(IList<ClientShip> ships, V3 p)
        {
            foreach (var sh in ships)
            {
                if (!sh.HasPrev) continue;
                var cls = sh.Cls;
                var l = NavalGeometry.WorldToShip(sh.Prev, p.X, p.Y, p.Z);
                if (Math.Abs(l.X) > cls.Beam / 2 + 0.6 || Math.Abs(l.Z) > cls.Length / 2 + 0.6) continue;
                double floor = NavalGeometry.DeckBelow(cls, l.X, l.Y + 0.4, l.Z);
                if (!double.IsFinite(floor) || l.Y - floor > 3) continue;
                var n = NavalGeometry.ShipToWorld(sh.Now, l.X, l.Y, l.Z);
                double dyaw = Math.Atan2(Math.Sin(sh.Now.RotY - sh.Prev.RotY), Math.Cos(sh.Now.RotY - sh.Prev.RotY));
                return (sh.Id, new V3(n.X - p.X, n.Y - p.Y, n.Z - p.Z), dyaw);
            }
            return null;
        }

        /// <summary>Tàu có boong ngay dưới điểm này, để vẽ người cùng nhịp với tàu (TS: shipUnder navalRuntime.ts 229-237); "" nếu không.</summary>
        public static string ShipUnder(IList<ClientShip> ships, V3 p)
        {
            foreach (var sh in ships)
            {
                var cls = sh.Cls;
                var l = NavalGeometry.WorldToShip(sh.Now, p.X, p.Y, p.Z);
                if (Math.Abs(l.X) > cls.Beam / 2 + 1 || Math.Abs(l.Z) > cls.Length / 2 + 1) continue;
                if (l.Y > -1 && l.Y < cls.Deck + 25) return sh.Id;
            }
            return "";
        }

        /// <summary>Định dạng HUD (TS: NavalHud.tsx mmss 33-35, knots 37-39).</summary>
        public static string Mmss(double s) => $"{(int)Math.Floor(s / 60)}:{((int)Math.Floor(s % 60)).ToString().PadLeft(2, '0')}";

        public static string Knots(double ms) => $"{JsMath.Round(Math.Abs(ms) * 1.944)} hl/g";
    }
}
