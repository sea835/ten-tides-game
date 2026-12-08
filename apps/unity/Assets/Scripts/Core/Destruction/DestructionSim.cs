// Port apps/server/src/battle/destruction.ts: tường, vách, bao cát vỡ dần theo đạn và nổ; toà nhà mất đủ tường thì sập,
// người trong nhà bị đè, đồ dưới đất rơi xuống sàn còn lại; cây trúng đủ thì gãy đổ. Khối đặc và vật liệu dùng
// Boxes.BoxDurability (battle.ts 914–923), tia / lưới dùng Boxes; khác TS: toà nhà (`building`) và phần (`part`) đưa vào
// mảng riêng (BattleBox C# chưa có trường đó), độ bền lưu float như Float32Array của TS.
using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;

namespace TenTides.Core.Destruction
{
    /// <summary>Người trên bản đồ (TS: PlayerState các trường dùng đến).</summary>
    public sealed class DestroyPerson
    {
        public string Id;
        public double X, Y, Z;
        public bool Alive, InVehicle;
    }

    /// <summary>Đồ nhặt dưới đất (TS: state.groundItems). Y được sửa tại chỗ khi sàn đổ.</summary>
    public sealed class GroundItemAt
    {
        public double X, Y, Z;
    }

    /// <summary>Những gì phòng cung cấp và nhận lại (TS: DestructionHost + state + broadcast).</summary>
    public interface IDestructionHost
    {
        /// <summary>Người trên bản đồ theo thứ tự vào trận (TS: state.players).</summary>
        IEnumerable<DestroyPerson> People();
        /// <summary>Đồ dưới đất (TS: state.groundItems).</summary>
        IEnumerable<GroundItemAt> GroundItems();
        /// <summary>Sập nhà đè người (TS: host.crush).</summary>
        void Crush(string id, double amount, string attacker);
        /// <summary>Toà nhà sập, báo mọi người (TS: broadcast collapse).</summary>
        void Collapse(CollapseMessage msg);
        /// <summary>Cây gãy đổ (TS: broadcast fx kind fell).</summary>
        void Fell(FxMessage msg);
        /// <summary>Công sự dựng giữa trận còn `left` (0–1), 0 là vỡ (TS: host.dynamic).</summary>
        void Dynamic(int i, double left);
    }

    public sealed class DestructionSim
    {
        /// <summary>Mức hư gửi đi theo bậc 1/16 (destruction.ts:10).</summary>
        public const int LevelStep = 16;
        /// <summary>Tỉ lệ tường (diện tích) đã vỡ để toà nhà sập (destruction.ts:12).</summary>
        public const double CollapseRatio = 0.4;
        /// <summary>Người đứng trong nhà khi sập mất chừng này máu (destruction.ts:14).</summary>
        public const double CollapseDamage = 70;
        /// <summary>Mức hư của khối đã vỡ hẳn (destruction.ts:15).</summary>
        public const int BrokenMark = 255;

        private sealed class Building
        {
            public readonly List<int> Boxes = new List<int>();
            public double WallArea;
            public double Broken;
            public bool Collapsed;
        }

        private readonly IDestructionHost _host;
        private readonly BoxIndex _index;
        /// <summary>Toà nhà của từng khối (TS: BattleBox.building), -1 nếu không thuộc nhà nào.</summary>
        private readonly int[] _building;
        private readonly ITerrain _world;
        private readonly IReadOnlyList<MapTree> _trees;
        /// <summary>Chỉ số khối từ đây trở đi là chỗ trống công sự (TS: index.dynamicFrom); null nếu không có.</summary>
        private readonly int? _dynamicFrom;

        private float[] _hp = new float[0];
        private float[] _full = new float[0];
        private float[] _treeHp = new float[0];
        private readonly Dictionary<int, Building> _buildings = new Dictionary<int, Building>();

        /// <summary>state.broken: khối (chỉ số) → mức hư 1..255. Gửi cho client.</summary>
        public readonly Dictionary<int, int> BrokenLevels = new Dictionary<int, int>();
        /// <summary>state.stumps: id cây đã gãy.</summary>
        public readonly List<string> Stumps = new List<string>();
        /// <summary>Cây đã gãy (TS: map.treeDead).</summary>
        public bool[] TreeDead = new bool[0];

        public DestructionSim(IDestructionHost host, BoxIndex index, int[] building, ITerrain world, IReadOnlyList<MapTree> trees, int? dynamicFrom)
        {
            _host = host;
            _index = index;
            _building = building;
            _world = world;
            _trees = trees;
            _dynamicFrom = dynamicFrom;
        }

        /// <summary>Dựng lại độ bền cho bản đồ (đầu trận, đổi bản đồ): mọi thứ nguyên vẹn (destruction.ts:43–67).</summary>
        public void Reset()
        {
            int n = _index.Boxes.Count;
            _hp = new float[n];
            _full = new float[n];
            _index.Dead = new bool[n];
            _buildings.Clear();
            for (int i = 0; i < n; i++)
            {
                var b = _index.Boxes[i];
                double hp = Boxes.BoxDurability(b);
                _hp[i] = (float)hp;
                _full[i] = (float)hp;
                int bid = _building[i];
                if (bid < 0) continue;
                if (!_buildings.TryGetValue(bid, out var g)) _buildings[bid] = g = new Building();
                g.Boxes.Add(i);
                if (b.Part == BoxPart.Wall && hp > 0) g.WallArea += WallArea(b);
            }
            TreeDead = new bool[_trees.Count];
            _treeHp = new float[_trees.Count];
            for (int i = 0; i < _trees.Count; i++) _treeHp[i] = (float)TreeDurability(_trees[i]);
            BrokenLevels.Clear();
            Stumps.Clear();
        }

        /// <summary>Độ bền hiện còn của khối i (đọc từ mảng float, như TS).</summary>
        public double HpOf(int i) => _hp[i];

        /// <summary>Độ bền đầy của khối i lúc dựng (0 nếu không phá được).</summary>
        public double FullOf(int i) => Full(i);

        /// <summary>Khối i đã vỡ / sập chưa.</summary>
        public bool DeadOf(int i) => _index.Dead[i];

        /// <summary>Công sự vừa dựng ở chỗ trống i: độ bền mới, đầy (destruction.ts:70–74).</summary>
        public void SetDurability(int i, double hp)
        {
            if (i < 0 || i >= _hp.Length) return;
            _hp[i] = (float)hp;
            _full[i] = (float)hp;
        }

        /// <summary>Khối i chịu amount sát thương (đạn, nổ). `by`: người gây ra, để tính công khi nhà sập đè người (destruction.ts:82–101).</summary>
        public void HitBox(int i, double amount, string by = "")
        {
            double full = Full(i);
            if (full <= 0 || amount <= 0 || _index.Dead[i]) return;
            double before = _hp[i];
            double hp = Math.Max(0, before - amount);
            _hp[i] = (float)hp;
            if (hp <= 0)
            {
                BreakBox(i, by);
                return;
            }
            // Công sự dựng giữa trận: không nằm trong bản đồ của client, báo riêng (bao cát nứt dần).
            if (IsDynamic(i))
            {
                _host.Dynamic(i, hp / full);
                return;
            }
            double level = Math.Max(1, Math.Min(254, JsMath.Round((1 - hp / full) * 254)));
            int old = BrokenLevels.TryGetValue(i, out var o) ? o : 0;
            if (level - old >= LevelStep) BrokenLevels[i] = (int)level;
        }

        /// <summary>Vỡ hẳn khối i, rồi xem toà nhà của nó còn đứng nổi không (destruction.ts:104–120).</summary>
        public void BreakBox(int i, string by = "")
        {
            var dead = _index.Dead;
            if (dead[i]) return;
            dead[i] = true;
            _hp[i] = 0;
            if (IsDynamic(i))
            {
                _host.Dynamic(i, 0);
                return;
            }
            BrokenLevels[i] = BrokenMark;
            int bid = _building[i];
            if (bid < 0) return;
            if (!_buildings.TryGetValue(bid, out var g) || g.Collapsed) return;
            var b = _index.Boxes[i];
            if (b.Part == BoxPart.Wall && Full(i) > 0) g.Broken += WallArea(b);
            if (g.WallArea > 0 && g.Broken / g.WallArea >= CollapseRatio) Collapse(bid, by);
        }

        /// <summary>Toà nhà sập: mọi khối trừ móng vỡ hết; ai đứng trong nhà bị đè; đồ dưới sàn rơi xuống (destruction.ts:123–161).</summary>
        public void Collapse(int building, string by = "")
        {
            if (!_buildings.TryGetValue(building, out var g) || g.Collapsed) return;
            g.Collapsed = true;
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
            double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
            double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            foreach (int i in g.Boxes)
            {
                var b = _index.Boxes[i];
                if (b.Part == BoxPart.Base) continue;
                double r = JsMath.Hypot(b.W, b.D) / 2;
                minX = Math.Min(minX, b.X - r);
                maxX = Math.Max(maxX, b.X + r);
                minZ = Math.Min(minZ, b.Z - r);
                maxZ = Math.Max(maxZ, b.Z + r);
                minY = Math.Min(minY, b.Y - b.H / 2);
                maxY = Math.Max(maxY, b.Y + b.H / 2);
                if (_index.Dead[i]) continue;
                _index.Dead[i] = true;
                _hp[i] = 0;
                BrokenLevels[i] = BrokenMark;
            }
            foreach (var p in _host.People())
            {
                if (!p.Alive || p.InVehicle) continue;
                if (Outside(p.X, p.Y, p.Z, minX, maxX, minY - 0.5, maxY, minZ, maxZ)) continue;
                _host.Crush(p.Id, CollapseDamage, by);
            }
            // Sàn đã vỡ thì đồ nằm trên đó rơi xuống mặt sàn còn lại / mặt đất bên dưới (không lơ lửng giữa trời).
            foreach (var item in _host.GroundItems())
            {
                if (Outside(item.X, item.Y, item.Z, minX, maxX, minY - 0.5, maxY, minZ, maxZ)) continue;
                item.Y = Math.Min(item.Y, Floor.Below(_index, _world.HeightAt, item.X, item.Y + 0.3, item.Z));
            }
            _host.Collapse(new CollapseMessage
            {
                building = building,
                x = (minX + maxX) / 2,
                y = minY,
                z = (minZ + maxZ) / 2,
                r = Math.Max(maxX - minX, maxZ - minZ) / 2,
                h = maxY - minY,
            });
        }

        /// <summary>Thân cây i chịu sát thương; gãy thì đổ theo hướng dir (radian) (destruction.ts:164–173).</summary>
        public void HitTree(int i, double amount, double dir)
        {
            if (i < 0 || i >= TreeDead.Length || TreeDead[i] || amount <= 0) return;
            _treeHp[i] = (float)(_treeHp[i] - amount);
            if (_treeHp[i] > 0) return;
            TreeDead[i] = true;
            var t = _trees[i];
            Stumps.Add(t.Id);
            _host.Fell(new FxMessage { kind = "fell", x = t.X, y = _world.HeightAt(t.X, t.Z), z = t.Z, dir = dir, treeId = t.Id });
        }

        /// <summary>Sức nổ tại (x, y, z): khối và cây trong bán kính mất độ bền theo khoảng cách (destruction.ts:176–201).</summary>
        public void Blast(double x, double y, double z, double radius, double power, string by = "")
        {
            double reach = radius * 1.2;
            // Chép danh sách trước: vỡ khối trong vòng lặp có thể làm sập nhà.
            var near = Boxes.BoxesNear(_index, x, z, reach + 8);
            foreach (int i in near)
            {
                if (_index.Dead[i] || Full(i) <= 0) continue;
                double d = DistToBox(_index, i, x, y, z);
                if (d > reach) continue;
                HitBox(i, power * 4.5 * Math.Pow(1 - d / reach, 1.1), by);
            }
            for (int i = 0; i < _trees.Count; i++)
            {
                var t = _trees[i];
                double d = Math.Max(0, JsMath.Hypot(t.X - x, t.Z - z) - WarKit.TrunkRadius(t));
                if (d > reach) continue;
                HitTree(i, power * 2 * (1 - d / reach), Math.Atan2(t.X - x, t.Z - z));
            }
        }

        private bool IsDynamic(int i) => _dynamicFrom.HasValue && i >= _dynamicFrom.Value;

        private double Full(int i) => i >= 0 && i < _full.Length ? _full[i] : 0;

        private static bool Outside(double x, double y, double z, double minX, double maxX, double minY, double maxY, double minZ, double maxZ) =>
            x < minX || x > maxX || z < minZ || z > maxZ || y < minY || y > maxY;

        /// <summary>Độ bền thân cây trước khi gãy đổ: dừa mảnh yếu hơn cây rừng to (battle.ts:1293).</summary>
        public static double TreeDurability(MapTree t) => t.Kind == "palm" ? 160 : JsMath.Round(200 * t.Lean);

        /// <summary>Diện tích mặt tường: hai cạnh lớn nhất của khối (destruction.ts:205).</summary>
        public static double WallArea(BattleBox b)
        {
            double[] s = { b.W, b.H, b.D };
            Array.Sort(s);
            return s[2] * s[1];
        }

        /// <summary>Khoảng cách từ điểm tới khối i (0 nếu trong), theo trục riêng của khối (destruction.ts:211).</summary>
        public static double DistToBox(BoxIndex index, int i, double x, double y, double z)
        {
            var b = index.Boxes[i];
            var a = index.Axes;
            int k = i * 9;
            double rx = x - b.X;
            double ry = y - b.Y;
            double rz = z - b.Z;
            double du = Math.Max(0, Math.Abs(rx * a[k] + ry * a[k + 1] + rz * a[k + 2]) - b.W / 2);
            double dv = Math.Max(0, Math.Abs(rx * a[k + 3] + ry * a[k + 4] + rz * a[k + 5]) - b.H / 2);
            double dw = Math.Max(0, Math.Abs(rx * a[k + 6] + ry * a[k + 7] + rz * a[k + 8]) - b.D / 2);
            return JsMath.Hypot(du, dv, dw);
        }
    }
}
