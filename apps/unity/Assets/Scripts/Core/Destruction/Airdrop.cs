// Thùng thính (airdrop): port packages/content/src/airdrop.ts (AIRDROP 9–23, airdropClear 26–46, airdropSpot 52–62,
// CRATE_GUNS 65–68, airdropLoot 75–83, airdropAltitude 86–90). Chọn chỗ, chọn đồ, độ cao rơi; thứ tự gọi `rand` như TS.
using System;
using System.Collections.Generic;
using System.Linq;
using TenTides.Core.Combat;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;

namespace TenTides.Core.Destruction
{
    public static class Airdrop
    {
        /// <summary>Thùng đầu tiên rơi sau chừng này giây (AIRDROP.first).</summary>
        public const double First = 60;
        /// <summary>Các thùng sau cách nhau từ EveryLo tới EveryHi giây (AIRDROP.every).</summary>
        public const double EveryLo = 90, EveryHi = 120;
        /// <summary>Tối đa bao nhiêu thùng mỗi trận (AIRDROP.max).</summary>
        public const int Max = 4;
        /// <summary>Độ cao lúc bung dù (m) và thời gian rơi tới đất (s) (AIRDROP.height, fall).</summary>
        public const double Height = 110, Fall = 22;
        /// <summary>Khói đỏ bốc lên bao lâu sau khi chạm đất (s) (AIRDROP.smoke).</summary>
        public const double Smoke = 90;
        /// <summary>Đồ đổ ra quanh thùng, cách tâm chừng này mét (AIRDROP.ring).</summary>
        public const double Ring = 1.4;

        /// <summary>Bản đồ mà thùng thính cần: địa hình, chỉ mục khối, cây, nửa cạnh, khu bãi mìn (nếu có).</summary>
        public sealed class Map
        {
            public ITerrain World;
            public BoxIndex Index;
            public IReadOnlyList<MapTree> Trees;
            public double Half = 240;
            /// <summary>Khu bãi mìn (TS: sites.find(kind === "minefield")); null nếu bản đồ không có.</summary>
            public Site Minefield;
        }

        /// <summary>Chỗ thùng rơi có đủ trống không: trên cạn, trong bản đồ, không trong nhà, không dưới mái, không trúng cây, đất phẳng (TS: airdropClear).</summary>
        public static bool Clear(Map map, double x, double z)
        {
            double h = map.World.HeightAt(x, z);
            if (h < 1.2) return false;
            if (Math.Abs(x) > map.Half - 8 || Math.Abs(z) > map.Half - 8) return false;
            if (map.Minefield != null && SiteMath.Outside(map.Minefield, x, z, 6) == 0) return false;
            double pad = Ring + 0.8;
            foreach (double dy in new[] { 0.4, 1.2, 2.5 })
                if (Boxes.InsideBox(map.Index, x, h + dy, z, pad)) return false;
            if (Boxes.RaycastBoxes(map.Index, new V3(x, h + 0.5, z), new V3(0, 1, 0), Height + 20) < double.PositiveInfinity) return false;
            if (map.Trees.Any(t => JsMath.Hypot(t.X - x, t.Z - z) < 3.5)) return false;
            for (int k = 0; k < 6; k++)
            {
                double a = (k / 6.0) * Math.PI * 2;
                if (Math.Abs(map.World.HeightAt(x + Math.Cos(a) * pad, z + Math.Sin(a) * pad) - h) > 1.2) return false;
            }
            return true;
        }

        /// <summary>
        /// Chọn chỗ thùng rơi: điểm ngẫu nhiên trong vùng an toàn (tâm zx, zz, bán kính zr), ưu tiên phía trong vòng.
        /// 120 lần thử; không có chỗ thì null (TS: airdropSpot). Thứ tự rand: góc, rồi bán kính.
        /// </summary>
        public static (double X, double Y, double Z)? Spot(Map map, double zx, double zz, double zr, Func<double> rand)
        {
            double r = Math.Max(0, zr * 0.8);
            for (int tries = 0; tries < 120; tries++)
            {
                double a = rand() * Math.PI * 2;
                double d = Math.Sqrt(rand()) * r;
                double x = zx + Math.Cos(a) * d;
                double z = zz + Math.Sin(a) * d;
                if (Clear(map, x, z)) return (x, map.World.HeightAt(x, z), z);
            }
            return null;
        }

        /// <summary>Súng hàng hiếm trong thùng thính, kèm ống ngắm và phụ kiện (TS: CRATE_GUNS 65–68).</summary>
        public static readonly (string Gun, string Sight, string[] Atts)[] CrateGuns =
        {
            ("awm", "x15", new[] { "suppressor", "cheekpad", "extquick" }),
            ("m249", "x4", new[] { "tacstock" }),
        };

        /// <summary>
        /// Đồ trong một thùng thính (id đồ dưới đất, TS: airdropLoot 75–83). Luôn có súng hàng hiếm với hai hộp đạn (đạn
        /// tra từ `ammoOf`, như WEAPON.get(gun).ammo), ống ngắm, phụ kiện; giáp và mũ cấp 3; cứu thương, băng gạc. Thêm
        /// ngẫu nhiên: phụ kiện hiếm, lựu đạn.
        /// </summary>
        public static List<string> Loot(Func<double> rand, Func<string, string> ammoOf)
        {
            var pick = CrateGuns[(int)Math.Floor(rand() * CrateGuns.Length)];
            string ammo = "ammo:" + ammoOf(pick.Gun);
            var items = new List<string> { pick.Gun, ammo, ammo, "sight:" + pick.Sight };
            foreach (var a in pick.Atts) items.Add("att:" + a);
            items.Add("armor:3");
            items.Add("helmet:3");
            items.Add("medkit");
            items.Add("bandage");
            items.Add("bandage");
            if (rand() < 0.5) items.Add(rand() < 0.5 ? "att:comp" : "att:vgrip");
            if (rand() < 0.5) items.Add("frag");
            return items;
        }

        /// <summary>
        /// Độ cao thùng khi đã rơi phần k (0 lúc bung dù, 1 lúc chạm đất): 110·(1 − t^0.85) (TS: airdropAltitude).
        /// </summary>
        public static double Altitude(double k)
        {
            double t = Math.Min(1, Math.Max(0, k));
            return Height * (1 - Math.Pow(t, 0.85));
        }
    }
}
