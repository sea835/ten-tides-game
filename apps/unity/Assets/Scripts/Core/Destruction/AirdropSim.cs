// Thùng thính trong trận: port apps/server/src/battle/airdrops.ts (class Airdrops: tick 40–58, drop 61–76, dropAt 82–94,
// land 97–119). Đếm lượt thả, thùng rơi theo dù, chạm đất thì đồ đổ ra thành hai vòng quanh thùng. Phòng (server) gọi
// Tick mỗi khung; kết quả nằm trong Crates và các lần PutItem.
using System;
using System.Collections.Generic;
using TenTides.Core.Gadgets;

namespace TenTides.Core.Destruction
{
    /// <summary>Một thùng đang rơi hay đã nằm đất (TS: AirdropState các trường dùng đến).</summary>
    public sealed class Crate
    {
        public double X, Z, Ground, Y, FallLeft, Smoke;
        public bool Landed;
        /// <summary>Đồ định sẵn (thùng chi viện điểm chiến thuật); null với thùng thính thường.</summary>
        public List<string> Preset;
    }

    /// <summary>Vùng an toàn hiện tại và vùng kế tiếp (nr > 0 khi đã định vòng kế tiếp).</summary>
    public sealed class AirdropZone
    {
        public double X, Z, R, NX, NZ, NR;
    }

    /// <summary>Một món đổ ra đất: id đồ, và vị trí.</summary>
    public readonly struct PlacedItem
    {
        public readonly string Item;
        public readonly double X, Y, Z;
        public PlacedItem(string item, double x, double y, double z) { Item = item; X = x; Y = y; Z = z; }
    }

    public sealed class AirdropSim
    {
        private readonly Airdrop.Map _map;
        private readonly Func<double> _random;
        private readonly Func<string, string> _ammoOf;
        private readonly double _scale;
        private int _seq;

        /// <summary>Còn bao nhiêu giây tới lượt thả kế tiếp (chỉ đếm trong pha battle, TS: next).</summary>
        public double Next { get; private set; }
        /// <summary>Đã thả bao nhiêu thùng trong trận này (TS: count).</summary>
        public int Count { get; private set; }
        /// <summary>Thùng trong trận theo id (TS: state.airdrops), giữ thứ tự thêm vào.</summary>
        public readonly Dictionary<string, Crate> Crates = new Dictionary<string, Crate>();
        /// <summary>Đồ đổ ra khi thùng chạm đất (TS: host.putItem).</summary>
        public readonly List<PlacedItem> Placed = new List<PlacedItem>();

        public AirdropSim(Airdrop.Map map, Func<double> random, Func<string, string> ammoOf, double scale = 1)
        {
            _map = map;
            _random = random;
            _ammoOf = ammoOf;
            _scale = scale;
            Next = Sec(Airdrop.First);
        }

        /// <summary>Co giãn thời gian như phòng (TS: sec, BATTLE_SCALE), tối thiểu 1 giây.</summary>
        private double Sec(double s) => Math.Max(1, s * _scale);

        /// <summary>Trận mới: dọn thùng cũ, đếm lại từ đầu (TS: clear).</summary>
        public void Clear()
        {
            Crates.Clear();
            Placed.Clear();
            Next = Sec(Airdrop.First);
            Count = 0;
        }

        /// <summary>Một khung (TS: tick). `battleMode` "war" và "naval" không thả định kỳ.</summary>
        public void Tick(double dt, string phase, string battleMode, AirdropZone zone)
        {
            if (phase != "battle") return;
            if (battleMode != "war" && battleMode != "naval") Next -= dt;
            if (Next <= 0)
            {
                Next = Sec(Airdrop.EveryLo + _random() * (Airdrop.EveryHi - Airdrop.EveryLo));
                // Vùng đã co quá nhỏ (vòng cuối) thì thôi thả: vào đó là chết vì vùng độc.
                if (Count < Airdrop.Max && zone.R > 25) Drop(zone);
            }
            foreach (var a in Crates.Values)
            {
                if (!a.Landed)
                {
                    a.FallLeft = Math.Max(0, a.FallLeft - dt);
                    a.Y = a.Ground + Airdrop.Altitude(1 - a.FallLeft / Sec(Airdrop.Fall));
                    if (a.FallLeft <= 0) Land(a);
                }
                else if (a.Smoke > 0) a.Smoke = Math.Max(0, a.Smoke - dt);
            }
        }

        /// <summary>
        /// Thả một thùng: chỗ trống trong vùng an toàn (ưu tiên vòng kế tiếp nếu đã định, để thùng không nằm ngoài vùng khi
        /// chạm đất). Trả về null nếu không có chỗ (TS: drop).
        /// </summary>
        public Crate Drop(AirdropZone z)
        {
            var spot = z.NR > 0
                ? Airdrop.Spot(_map, z.NX, z.NZ, z.NR, _random) ?? Airdrop.Spot(_map, z.X, z.Z, z.R, _random)
                : Airdrop.Spot(_map, z.X, z.Z, z.R, _random);
            if (spot == null) return null;
            var s = spot.Value;
            var a = new Crate { X = s.X, Z = s.Z, Ground = s.Y, Y = s.Y + Airdrop.Height, FallLeft = Sec(Airdrop.Fall) };
            Crates[$"d{++_seq}"] = a;
            Count += 1;
            return a;
        }

        /// <summary>
        /// Thùng chi viện (điểm chiến thuật): thả dù đúng chỗ (x, z) mặt đất y, chứa đúng các món items, bung dù thấp hơn và
        /// chạm đất sau 60% thời gian (TS: dropAt). Null nếu không ở pha battle hoặc không có món.
        /// </summary>
        public Crate DropAt(string phase, double x, double y, double z, List<string> items)
        {
            if (phase != "battle" || items.Count == 0) return null;
            var a = new Crate { X = x, Z = z, Ground = y };
            a.FallLeft = Sec(Airdrop.Fall * 0.6);
            a.Y = y + Airdrop.Altitude(1 - a.FallLeft / Sec(Airdrop.Fall));
            a.Preset = items;
            Crates[$"d{++_seq}"] = a;
            return a;
        }

        /// <summary>Chạm đất: đổ đồ ra thành hai vòng quanh thùng (vòng trong, vòng ngoài lệch nửa bước), bung khói (TS: land).</summary>
        private void Land(Crate a)
        {
            a.Landed = true;
            a.Y = a.Ground;
            a.FallLeft = 0;
            a.Smoke = Sec(Airdrop.Smoke);
            var items = a.Preset ?? Airdrop.Loot(_random, _ammoOf);
            a.Preset = null;
            int inner = (int)Math.Ceiling(items.Count / 2.0);
            int outer = items.Count - inner;
            for (int i = 0; i < items.Count; i++)
            {
                bool isInner = i < inner;
                int k = isInner ? i : i - inner;
                int n = isInner ? inner : outer;
                double ang = (k + (isInner ? 0 : 0.5)) / n * Math.PI * 2;
                double r = isInner ? Airdrop.Ring : Airdrop.Ring + 0.95;
                double x = a.X + Math.Cos(ang) * r;
                double z = a.Z + Math.Sin(ang) * r;
                Placed.Add(new PlacedItem(items[i], x, Floor.Below(_map.Index, _map.World.HeightAt, x, a.Ground + 1.5, z), z));
            }
        }
    }
}
