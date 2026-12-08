// Xe đứng được ở đâu: mặt đất / mặt cầu, dốc, nước, tường và khối chắn (TS: squad.ts tankGround, tankFits dòng 322-410;
// vehicles.ts jeepFits, boatFits, vehicleFits, vehicleY dòng 280-333, 410-414). Dùng ITerrain (heightAt giải tích) và
// BoxIndex (khối đặc, cầu tàu) thay cho BattleMap.
using System;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;

namespace TenTides.Core.Vehicles
{
    /// <summary>Bản đồ chiến trường cho xe: địa hình giải tích, chỉ mục khối, nửa cạnh (TS: BattleMap.world/index/half).</summary>
    public sealed class VehicleMap
    {
        public readonly ITerrain World;
        public readonly BoxIndex Index;
        /// <summary>Nửa cạnh bản đồ (m), mặc định 240 như TS.</summary>
        public readonly double Half;

        public VehicleMap(ITerrain world, BoxIndex index, double half = 240)
        {
            World = world;
            Index = index;
            Half = half;
        }
    }

    public static class VehicleFit
    {
        /// <summary>Mặt xe tăng đứng ở (x, z): địa hình, hay mặt cầu / cầu tàu nếu cao hơn (TS: tankGround).</summary>
        public static double TankGround(VehicleMap map, double x, double z) =>
            Math.Max(map.World.HeightAt(x, z), Boxes.DeckTop(map.Index, x, z));

        /// <summary>Chồng nhau hai hình chữ nhật xoay trên mặt bằng, định lý trục phân tách (TS: rectsOverlap).</summary>
        public static bool RectsOverlap(double ax, double az, double ar, double ahu, double ahv, double bx, double bz, double br, double bhu, double bhv)
        {
            // Bốn trục: hai cạnh của A, hai cạnh của B (cùng quy ước TS: u = (cos r, −sin r), v = (sin r, cos r)).
            double[,] axes =
            {
                { Math.Cos(ar), -Math.Sin(ar) },
                { Math.Sin(ar), Math.Cos(ar) },
                { Math.Cos(br), -Math.Sin(br) },
                { Math.Sin(br), Math.Cos(br) },
            };
            double dx = bx - ax;
            double dz = bz - az;
            for (int k = 0; k < 4; k++)
            {
                double nx = axes[k, 0];
                double nz = axes[k, 1];
                double ra = ahu * Math.Abs(axes[0, 0] * nx + axes[0, 1] * nz) + ahv * Math.Abs(axes[1, 0] * nx + axes[1, 1] * nz);
                double rb = bhu * Math.Abs(axes[2, 0] * nx + axes[2, 1] * nz) + bhv * Math.Abs(axes[3, 0] * nx + axes[3, 1] * nz);
                if (Math.Abs(dx * nx + dz * nz) > ra + rb) return false;
            }
            return true;
        }

        /// <summary>Trong mép bản đồ không (chừa pad mét) (TS: inBounds).</summary>
        public static bool InBounds(VehicleMap map, double x, double z, double pad) =>
            Math.Abs(x) < map.Half - pad && Math.Abs(z) < map.Half - pad;

        /// <summary>
        /// Chỗ đặt xe tăng: không dưới nước sâu quá TankSpec.Ford, dốc không quá 3,2 m giữa tâm và mẫu, không đâm vào
        /// tường / nhà (khối cao quá gầm). TS: tankFits, squad.ts 377-410.
        /// </summary>
        public static bool TankFits(VehicleMap map, double x, double z, double rotY)
        {
            double h = TankGround(map, x, z);
            double floor = WaterLevel.Level - TankSpec.Ford;
            if (h < floor) return false;
            double s = Math.Sin(rotY);
            double c = Math.Cos(rotY);
            double hw = TankSpec.Half[0];
            double hl = TankSpec.Half[2];
            foreach (var (u, v) in Samples8Of(hw, hl))
            {
                double px = x + c * u + s * v;
                double pz = z - s * u + c * v;
                double ph = TankGround(map, px, pz);
                if (ph < floor || Math.Abs(ph - h) > 3.2) return false;
                // Rào thép gai, biển báo, bao cát thấp thì xe cán qua; tường, nhà, container thì chặn.
                int box = Boxes.BoxAt(map.Index, px, ph + 0.9, pz, 0.15);
                if (box < 0) box = Boxes.BoxAt(map.Index, px, ph + 1.6, pz, 0.15);
                if (box >= 0)
                {
                    BattleBox b = map.Index.Boxes[box];
                    if (b.Mat != BoxMat.Fence && b.Mat != BoxMat.Sign && b.Mat != BoxMat.Sandbag && b.H > 1.3) return false;
                }
            }
            foreach (int i in Boxes.BoxesNear(map.Index, x, z, JsMath.Hypot(hw, hl) + 1))
            {
                BattleBox b = map.Index.Boxes[i];
                if (b.Deck || b.Mat == BoxMat.Fence || b.Mat == BoxMat.Sign || b.Mat == BoxMat.Sandbag || b.H <= 1.3 || Math.Abs(b.Pitch) > 0.2) continue;
                if (b.Y - b.H / 2 > h + 2.4 || b.Y + b.H / 2 < h + 0.5) continue;
                if (RectsOverlap(x, z, rotY, hw, hl, b.X, b.Z, b.Rot, b.W / 2, b.D / 2)) return false;
            }
            return true;
        }

        /// <summary>Tám mẫu (TS: samples): bốn góc, mũi, đuôi, hai hông.</summary>
        private static (double, double)[] Samples8Of(double hw, double hl) => new[]
        {
            (hw, hl), (-hw, hl), (hw, -hl), (-hw, -hl), (0, hl + 0.3), (0, -hl - 0.3), (hw, 0), (-hw, 0),
        };

        /// <summary>
        /// Xe trinh sát đứng được không: đất hay nước nông (không sâu quá JeepSpec.Ford), dốc và đâm tường như xe tăng,
        /// nhưng khối thấp (≤ 0,75 m) hay biển báo thì lướt qua. TS: jeepFits, vehicles.ts 280-301.
        /// </summary>
        public static bool JeepFits(VehicleMap map, double x, double z, double rotY)
        {
            if (!InBounds(map, x, z, 3)) return false;
            double h = TankGround(map, x, z);
            if (h < JeepSpec.Ford) return false;
            double s = Math.Sin(rotY);
            double c = Math.Cos(rotY);
            double hw = JeepSpec.Half[0];
            double hl = JeepSpec.Half[2];
            foreach (var (u, v) in Samples8Of(hw, hl))
            {
                double px = x + c * u + s * v;
                double pz = z - s * u + c * v;
                double ph = TankGround(map, px, pz);
                if (ph < JeepSpec.Ford - 0.15 || Math.Abs(ph - h) > 2.4) return false;
                int box = Boxes.BoxAt(map.Index, px, ph + 0.6, pz, 0.1);
                if (box < 0) box = Boxes.BoxAt(map.Index, px, ph + 1.3, pz, 0.1);
                if (box >= 0)
                {
                    BattleBox b = map.Index.Boxes[box];
                    if (b.Mat != BoxMat.Sign && b.H > 0.75) return false;
                }
            }
            foreach (int i in Boxes.BoxesNear(map.Index, x, z, JsMath.Hypot(hw, hl) + 1))
            {
                BattleBox b = map.Index.Boxes[i];
                if (b.Mat == BoxMat.Sign || b.H <= 0.75 || Math.Abs(b.Pitch) > 0.2) continue;
                if (b.Y - b.H / 2 > h + 2 || b.Y + b.H / 2 < h + 0.35) continue;
                if (RectsOverlap(x, z, rotY, hw, hl, b.X, b.Z, b.Rot, b.W / 2, b.D / 2)) return false;
            }
            return true;
        }

        /// <summary>
        /// Thuyền nằm được không: tâm đủ sâu (dưới Draft), mọi mẫu quanh mạn dưới HullDraft, không đâm cầu cảng / công
        /// trình ven biển. TS: boatFits, vehicles.ts 307-324.
        /// </summary>
        public static bool BoatFits(VehicleMap map, double x, double z, double rotY, BoatParams spec)
        {
            if (!InBounds(map, x, z, 5)) return false;
            if (map.World.HeightAt(x, z) > spec.Draft) return false;
            double s = Math.Sin(rotY);
            double c = Math.Cos(rotY);
            double hw = spec.Half[0];
            double hl = spec.Half[2];
            foreach (var (u, v) in Samples8Of(hw, hl))
            {
                double px = x + c * u + s * v;
                double pz = z - s * u + c * v;
                if (map.World.HeightAt(px, pz) > spec.HullDraft) return false;
                if (Boxes.BoxAt(map.Index, px, 0.6, pz, 0.1) >= 0) return false;
            }
            foreach (int i in Boxes.BoxesNear(map.Index, x, z, JsMath.Hypot(hw, hl) + 1))
            {
                BattleBox b = map.Index.Boxes[i];
                if (b.Y + b.H / 2 < 0.1 || b.Y - b.H / 2 > 2.2) continue;
                if (RectsOverlap(x, z, rotY, hw, hl, b.X, b.Z, b.Rot, b.W / 2, b.D / 2)) return false;
            }
            return true;
        }

        /// <summary>Thuyền tuần tra (BOAT) và xuồng (RHIB) đều đi qua đây với thông số riêng.</summary>
        public static bool FitsOf(string kind, VehicleMap map, double x, double z, double rotY)
        {
            switch (kind)
            {
                case "jeep": return JeepFits(map, x, z, rotY);
                case "boat": return BoatFits(map, x, z, rotY, BoatSpec.Boat);
                case "rhib": return BoatFits(map, x, z, rotY, RhibSpec.Rhib);
                case "heli": return TenTides.Core.Air.HeliFlight.Fits(map, x, z, rotY); // Air: aircraft.ts heliFits
                default: return TankFits(map, x, z, rotY);
            }
        }

        /// <summary>Độ cao đặt xe ở (x, z): thuyền nổi trên mực nước 0, xe chạy bám đất (TS: vehicleY).</summary>
        public static double VehicleY(string kind, VehicleMap map, double x, double z)
        {
            if (kind == "heli") return TenTides.Core.Air.HeliFlight.Ground(map, x, z); // Air: vehicles.ts vehicleY, heliGround
            return kind == "boat" || kind == "rhib" ? 0 : TankGround(map, x, z);
        }
    }
}
