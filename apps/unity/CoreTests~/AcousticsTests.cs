// Đối chiếu Core/Audio với vector do scripts/unity/vectors/acoustics.ts sinh từ acoustics.ts / environment.ts gốc
// (CoreTests~/Vectors/acoustics.json), cộng vài đáp số tính tay. Số so sánh với sai số 1e-9; Infinity ghi null trong JSON.
// Riêng khoảng cách vách trong lưới ô là float32 (TS dùng Float32Array) nên cho sai số 1e-5 phòng Math.Cos/Sin lệch 1 ulp
// so với V8 làm số float32 nhảy sang số kế bên.
// System.Text.Json chỉ dùng trong test (Unity không có).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Audio;
using TenTides.Core.Combat;

namespace TenTides.Core.Tests
{
    public class AcousticsTests
    {
        private const double Tol = 1e-9;
        private const double WallTol = 1e-5;

        private static JsonElement _root;

        [OneTimeSetUp]
        public void Load()
        {
            _root = Vectors.Load("acoustics.json");
        }

        private static double Num(JsonElement e) => e.ValueKind == JsonValueKind.Null ? double.PositiveInfinity : e.GetDouble();

        private static double[] Nums(JsonElement e) => e.EnumerateArray().Select(Num).ToArray();

        private static void Near(double expected, double actual, double tol, string what)
        {
            if (double.IsInfinity(expected) || double.IsInfinity(actual)) Assert.AreEqual(expected, actual, what);
            else Assert.AreEqual(expected, actual, tol, what);
        }

        private static Acoustic Kind(string s) => (Acoustic)Enum.Parse(typeof(Acoustic), s, true);

        private static FlybyZone Zone(string s) => (FlybyZone)Enum.Parse(typeof(FlybyZone), s, true);

        // ------------------------------------------------------------ hằng số và bảng

        [Test]
        public void Consts_MatchTs()
        {
            JsonElement c = _root.GetProperty("consts");
            Assert.AreEqual(Num(c.GetProperty("speedOfSound")), Acoustics.SpeedOfSound);
            Assert.AreEqual(Num(c.GetProperty("maxSoundDelay")), Acoustics.MaxSoundDelay);
            Assert.AreEqual(Num(c.GetProperty("crackRange")), Acoustics.CrackRange);
            Assert.AreEqual(Num(c.GetProperty("snapRange")), Acoustics.SnapRange);
            Assert.AreEqual(Num(c.GetProperty("whizRange")), Acoustics.WhizRange);
            Assert.AreEqual((int)Num(c.GetProperty("probeDirs")), Acoustics.ProbeDirs);
            Assert.AreEqual(Num(c.GetProperty("probeReach")), Acoustics.ProbeReach);
            JsonElement g = _root.GetProperty("grid");
            Assert.AreEqual(Num(g.GetProperty("cell")), AcousticGrid.Cell);
            Assert.AreEqual(Num(g.GetProperty("floor")), AcousticGrid.Floor);
            Assert.AreEqual(Num(g.GetProperty("ttl")), AcousticGrid.Ttl);
            Assert.AreEqual((int)Num(g.GetProperty("maxCells")), AcousticGrid.MaxCells);
        }

        [Test]
        public void EnvShape_MatchesTsTable()
        {
            JsonElement t = _root.GetProperty("envShape");
            var names = new[] { "open", "hilltop", "forest", "urban", "indoor" };
            Assert.AreEqual(Enum.GetValues(typeof(Acoustic)).Length, names.Length);
            foreach (string name in names)
            {
                JsonElement e = t.GetProperty(name);
                EnvShape s = Acoustics.EnvShapeOf(Kind(name));
                Assert.AreEqual(Num(e.GetProperty("tail")), s.Tail, name);
                Assert.AreEqual(Num(e.GetProperty("reverb")), s.Reverb, name);
                Assert.AreEqual(Num(e.GetProperty("hold")), s.Hold, name);
                Assert.AreEqual(Num(e.GetProperty("fade")), s.Fade, name);
                Assert.AreEqual(Num(e.GetProperty("cut")), s.Cut, name);
                Assert.AreEqual(Num(e.GetProperty("boom")), s.Boom, name);
                Assert.AreEqual(Num(e.GetProperty("slap")), s.Slap, name);
            }
            Assert.IsTrue(double.IsPositiveInfinity(Acoustics.EnvShapeOf(Acoustic.Open).Hold));
        }

        // ------------------------------------------------------------ hàm thuần

        [Test]
        public void ClosestApproach_MatchesVectors()
        {
            int n = 0;
            foreach (JsonElement c in _root.GetProperty("closestApproach").EnumerateArray())
            {
                double[] o = Nums(c.GetProperty("o")), e = Nums(c.GetProperty("e")), l = Nums(c.GetProperty("l"));
                JsonElement x = c.GetProperty("out");
                Approach a = Acoustics.ClosestApproach(o[0], o[1], o[2], e[0], e[1], e[2], l[0], l[1], l[2]);
                string w = "ca#" + n++;
                Near(Num(x.GetProperty("t")), a.T, Tol, w + " t");
                Near(Num(x.GetProperty("miss")), a.Miss, Tol, w + " miss");
                Near(Num(x.GetProperty("x")), a.X, Tol, w + " x");
                Near(Num(x.GetProperty("y")), a.Y, Tol, w + " y");
                Near(Num(x.GetProperty("z")), a.Z, Tol, w + " z");
                Near(Num(x.GetProperty("len")), a.Len, Tol, w + " len");
            }
            Assert.AreEqual(80, n);
        }

        [Test]
        public void ClosestApproach_WritesIntoGivenObject()
        {
            var reuse = new Approach();
            Approach r = Acoustics.ClosestApproach(0, 0, 0, 10, 0, 0, 4, 3, 0, reuse);
            Assert.AreSame(reuse, r);
            Assert.AreEqual(4, r.T, Tol);
            Assert.AreEqual(3, r.Miss, Tol);
            Assert.AreEqual(10, r.Len, Tol);
            // Đoạn dài 0: điểm gần nhất là đầu nòng.
            Approach z = Acoustics.ClosestApproach(1, 2, 3, 1, 2, 3, 4, 6, 3);
            Assert.AreEqual(0, z.T);
            Assert.AreEqual(5, z.Miss, Tol);
        }

        [Test]
        public void FlybyTiming_MatchesVectors()
        {
            int n = 0;
            foreach (JsonElement c in _root.GetProperty("flybyTiming").EnumerateArray())
            {
                JsonElement x = c.GetProperty("out");
                JsonElement min = c.GetProperty("minAlong");
                FlybyResult r = min.ValueKind == JsonValueKind.Null
                    ? Acoustics.FlybyTiming(Num(c.GetProperty("along")), Num(c.GetProperty("miss")), c.GetProperty("passes").GetBoolean(),
                        Num(c.GetProperty("shooterDist")), Num(c.GetProperty("velocity")), c.GetProperty("suppressed").GetBoolean())
                    : Acoustics.FlybyTiming(Num(c.GetProperty("along")), Num(c.GetProperty("miss")), c.GetProperty("passes").GetBoolean(),
                        Num(c.GetProperty("shooterDist")), Num(c.GetProperty("velocity")), c.GetProperty("suppressed").GetBoolean(), Num(min));
                string w = "fb#" + n++;
                Assert.AreEqual(x.GetProperty("supersonic").GetBoolean(), r.Supersonic, w);
                Near(Num(x.GetProperty("crackDelay")), r.CrackDelay, Tol, w + " crack");
                Near(Num(x.GetProperty("reportDelay")), r.ReportDelay, Tol, w + " report");
                Assert.AreEqual(Zone(x.GetProperty("zone").GetString()), r.Zone, w);
            }
            Assert.AreEqual(160, n);
        }

        [Test]
        public void FlybyTiming_ThresholdsByHand()
        {
            // Siêu thanh (700 m/s, không giảm thanh), đạn bay qua, đã bay 50 m: miss 0,5 snap; 2 whiz; 8 crack; 12 và 20 không có gì.
            Assert.AreEqual(FlybyZone.Snap, Acoustics.FlybyTiming(50, 0.5, true, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.Whiz, Acoustics.FlybyTiming(50, 2, true, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.Crack, Acoustics.FlybyTiming(50, 8, true, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.None, Acoustics.FlybyTiming(50, 12, true, 100, 700, false).Zone);
            // Ngưỡng là "<": miss đúng 1 → whiz, đúng 4 → crack.
            Assert.AreEqual(FlybyZone.Whiz, Acoustics.FlybyTiming(50, 1, true, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.Crack, Acoustics.FlybyTiming(50, 4, true, 100, 700, false).Zone);
            // Không nứt khi đạn không bay qua, đạn cận âm (343 chưa đủ), hay giảm thanh; nhưng vẫn rít khi sát.
            Assert.AreEqual(FlybyZone.None, Acoustics.FlybyTiming(50, 8, false, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.None, Acoustics.FlybyTiming(50, 8, true, 100, 343, false).Zone);
            Assert.AreEqual(FlybyZone.None, Acoustics.FlybyTiming(50, 8, true, 100, 700, true).Zone);
            Assert.AreEqual(FlybyZone.Whiz, Acoustics.FlybyTiming(50, 2, true, 100, 343, false).Zone);
            // along phải lớn hơn minAlong (mặc định 4).
            Assert.AreEqual(FlybyZone.None, Acoustics.FlybyTiming(4, 0.5, true, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.Snap, Acoustics.FlybyTiming(4.001, 0.5, true, 100, 700, false).Zone);
            Assert.AreEqual(FlybyZone.Snap, Acoustics.FlybyTiming(4, 0.5, true, 100, 700, false, 3).Zone);
            // Thời gian: người bắn cách 343 m → tiếng nổ sau 1 s; nứt = 100/700 + 6/343 (dưới trần reportDelay − 0,02).
            FlybyResult r = Acoustics.FlybyTiming(100, 6, true, 343, 700, false);
            Assert.AreEqual(1.0, r.ReportDelay, Tol);
            Assert.AreEqual(100.0 / 700 + 6.0 / 343, r.CrackDelay, Tol);
            // Người bắn rất gần: tiếng nứt bị chặn để tới trước tiếng nổ 0,02 s (ở đây reportDelay 0,01 nên chặn về 0).
            FlybyResult near = Acoustics.FlybyTiming(100, 6, true, 3.43, 700, false);
            Assert.AreEqual(0.01, near.ReportDelay, Tol);
            Assert.AreEqual(0, near.CrackDelay, Tol);
            // Trần độ trễ tiếng nổ 1,1 s.
            Assert.AreEqual(Acoustics.MaxSoundDelay, Acoustics.FlybyTiming(0, 0, true, 5000, 700, false).ReportDelay, Tol);
        }

        [Test]
        public void ClassifyEnvironment_MatchesVectors()
        {
            var seen = new HashSet<Acoustic>();
            int n = 0;
            foreach (JsonElement c in _root.GetProperty("classify").EnumerateArray())
            {
                var p = new EnvProbe { Walls = Nums(c.GetProperty("walls")), Roof = Num(c.GetProperty("roof")), Trees = Num(c.GetProperty("trees")), Rise = Num(c.GetProperty("rise")) };
                Acoustic expected = Kind(c.GetProperty("out").GetString());
                Assert.AreEqual(expected, Acoustics.ClassifyEnvironment(p), "classify#" + n++);
                seen.Add(expected);
            }
            Assert.AreEqual(200, n);
            Assert.AreEqual(5, seen.Count, "vector phải đủ 5 loại");
        }

        [Test]
        public void ClassifyEnvironment_ByHand()
        {
            double inf = double.PositiveInfinity;
            double[] closed = { 5, 5, 5, 5, 5, 5, 5, 5 };
            double[] none = { inf, inf, inf, inf, inf, inf, inf, inf };
            // Trong nhà: mái < 8 m và ≥ 5/8 hướng có vách dưới 12 m (ceil(8·0,6) = 5).
            Assert.AreEqual(Acoustic.Indoor, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = closed, Roof = 3, Trees = 0, Rise = 0 }));
            // Không mái: vách kín quanh vẫn là phố.
            Assert.AreEqual(Acoustic.Urban, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = closed, Roof = inf, Trees = 0, Rise = 0 }));
            // Có mái nhưng chỉ 4/8 hướng kín (thiếu 5): không phải trong nhà, thành phố.
            double[] four = { 5, 5, 5, 5, inf, inf, inf, inf };
            Assert.AreEqual(Acoustic.Urban, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = four, Roof = 3, Trees = 0, Rise = 0 }));
            // Phố: ≥ 3/8 hướng (ceil(8·0,375) = 3) có vách dưới 30 m.
            double[] three = { 29.9, 29.9, 29.9, inf, inf, inf, inf, inf };
            double[] two = { 29.9, 29.9, inf, inf, inf, inf, inf, inf };
            Assert.AreEqual(Acoustic.Urban, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = three, Roof = inf, Trees = 0, Rise = 0 }));
            Assert.AreEqual(Acoustic.Open, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = two, Roof = inf, Trees = 7, Rise = 6 }));
            Assert.AreEqual(Acoustic.Forest, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = none, Roof = inf, Trees = 8, Rise = 0 }));
            // Đồi trống: cao hơn xung quanh > 6 m và ≤ 1 hướng có vách; rừng được xét trước đồi.
            double[] one = { 29.9, inf, inf, inf, inf, inf, inf, inf };
            Assert.AreEqual(Acoustic.Hilltop, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = one, Roof = inf, Trees = 0, Rise = 6.5 }));
            Assert.AreEqual(Acoustic.Open, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = none, Roof = inf, Trees = 0, Rise = 6 }));
            Assert.AreEqual(Acoustic.Forest, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = none, Roof = inf, Trees = 9, Rise = 20 }));
            // Không có hướng nào: n coi như 1, không vách nào nên là bãi trống.
            Assert.AreEqual(Acoustic.Open, Acoustics.ClassifyEnvironment(new EnvProbe { Walls = new double[0], Roof = 1, Trees = 0, Rise = 0 }));
        }

        [Test]
        public void EchoTaps_MatchesVectors()
        {
            int n = 0;
            int nonEmpty = 0;
            foreach (JsonElement c in _root.GetProperty("echoTaps").EnumerateArray())
            {
                double[] walls = Nums(c.GetProperty("walls"));
                double yaw = Num(c.GetProperty("yaw")), strength = Num(c.GetProperty("strength"));
                JsonElement max = c.GetProperty("max"), minDist = c.GetProperty("minDist");
                int m = max.ValueKind == JsonValueKind.Null ? 3 : (int)Num(max);
                double md = minDist.ValueKind == JsonValueKind.Null ? 1.5 : Num(minDist);
                List<EchoTap> got = max.ValueKind == JsonValueKind.Null && minDist.ValueKind == JsonValueKind.Null
                    ? Acoustics.EchoTaps(walls, yaw, strength)
                    : Acoustics.EchoTaps(walls, yaw, strength, m, md);
                JsonElement[] want = c.GetProperty("out").EnumerateArray().ToArray();
                string w = "echo#" + n++;
                Assert.AreEqual(want.Length, got.Count, w);
                for (int i = 0; i < want.Length; i++)
                {
                    Near(Num(want[i].GetProperty("delay")), got[i].Delay, Tol, w + " delay");
                    Near(Num(want[i].GetProperty("gain")), got[i].Gain, Tol, w + " gain");
                    Near(Num(want[i].GetProperty("pan")), got[i].Pan, Tol, w + " pan");
                }
                if (want.Length > 0) nonEmpty++;
            }
            Assert.AreEqual(150, n);
            Assert.Greater(nonEmpty, 100);
        }

        [Test]
        public void EchoTaps_ByHand()
        {
            double inf = double.PositiveInfinity;
            // Không sức mạnh thì không dội.
            Assert.AreEqual(0, Acoustics.EchoTaps(new[] { 10.0 }, 0, 0).Count);
            // Một vách cách 34,3 m ở hướng 0 (cos 0 = 1): dội sau 2·34,3/343 = 0,2 s; nhìn yaw 0 → vách bên phải: pan 0,8.
            List<EchoTap> one = Acoustics.EchoTaps(new[] { 34.3, inf, inf, inf }, 0, 1);
            Assert.AreEqual(1, one.Count);
            Assert.AreEqual(0.2, one[0].Delay, Tol);
            Assert.AreEqual(0.6 / (1 + 34.3 / 12), one[0].Gain, Tol);
            Assert.AreEqual(0.8, one[0].Pan, Tol);
            // Vách gần hơn minDist (1,5) bị bỏ.
            Assert.AreEqual(0, Acoustics.EchoTaps(new[] { 1.4, inf }, 0, 1).Count);
            // Hai vách trễ cách nhau < 12 ms (cách nhau < 2,058 m) chỉ lấy vách gần hơn.
            Assert.AreEqual(1, Acoustics.EchoTaps(new[] { 10.0, 11.0, inf, inf }, 0, 1).Count);
            Assert.AreEqual(2, Acoustics.EchoTaps(new[] { 10.0, 13.0, inf, inf }, 0, 1).Count);
            // Tối đa `max` vách, theo thứ tự gần trước.
            List<EchoTap> many = Acoustics.EchoTaps(new[] { 30.0, 20.0, 10.0, 5.0 }, 0, 1, 2);
            Assert.AreEqual(2, many.Count);
            Assert.Less(many[0].Delay, many[1].Delay);
            Assert.AreEqual(2 * 5.0 / 343, many[0].Delay, Tol);
        }

        [Test]
        public void DuckAt_MatchesVectors()
        {
            int n = 0;
            foreach (JsonElement c in _root.GetProperty("duckAt").EnumerateArray())
            {
                JsonElement d = c.GetProperty("duck");
                var duck = new Duck { Start = Num(d.GetProperty("start")), Seconds = Num(d.GetProperty("seconds")), Depth = Num(d.GetProperty("depth")), Attack = Num(d.GetProperty("attack")) };
                Near(Num(c.GetProperty("out")), Acoustics.DuckAt(duck, Num(c.GetProperty("now"))), Tol, "duck#" + n++);
            }
            Assert.AreEqual(160, n);
        }

        [Test]
        public void DuckAt_ByHand()
        {
            var d = new Duck { Start = 10, Seconds = 4, Depth = 0.8, Attack = 0.5 };
            Assert.AreEqual(0, Acoustics.DuckAt(d, 9.99));
            Assert.AreEqual(0.4, Acoustics.DuckAt(d, 10.25), Tol);          // giảm xuống: nửa attack = nửa độ sâu
            Assert.AreEqual(0.8, Acoustics.DuckAt(d, 10.5), Tol);           // hết attack: đủ độ sâu
            Assert.AreEqual(0.8, Acoustics.DuckAt(d, 11.1), Tol);           // giữ tới 30% = 1,2 s
            Assert.AreEqual(0.4, Acoustics.DuckAt(d, 12.6), Tol);           // hồi dần: (12,6 − 11,2)/(4 − 1,2) = 0,5
            Assert.AreEqual(0, Acoustics.DuckAt(d, 14), "đúng hết thời gian là 0");
        }

        // ------------------------------------------------------------ lưới ô

        private sealed class MapSpec
        {
            public AcousticMap Map;
            public BoxIndex Index;
        }

        private static BattleBox ParseBox(JsonElement e) => new BattleBox
        {
            X = Num(e.GetProperty("x")), Y = Num(e.GetProperty("y")), Z = Num(e.GetProperty("z")),
            W = Num(e.GetProperty("w")), H = Num(e.GetProperty("h")), D = Num(e.GetProperty("d")),
            Rot = Num(e.GetProperty("rot")), Pitch = Num(e.GetProperty("pitch")),
            Mat = (BoxMat)Enum.Parse(typeof(BoxMat), e.GetProperty("mat").GetString(), true),
            Solid = e.GetProperty("solid").GetBoolean(),
        };

        private static MapSpec BuildMap(JsonElement m, JsonElement hill)
        {
            double cx = Num(hill.GetProperty("cx")), cz = Num(hill.GetProperty("cz")), r2 = Num(hill.GetProperty("r2"));
            double height = Num(hill.GetProperty("height")), slope = Num(hill.GetProperty("slope"));
            // Cùng công thức heightAt với script TS (dốc nhẹ theo x cộng một ngọn đồi tại (cx, cz)).
            Func<double, double, double> heightAt = (x, z) =>
            {
                double dx = x - cx;
                double dz = z - cz;
                double hh = Math.Max(0, 1 - (dx * dx + dz * dz) / r2);
                return slope * x + height * hh;
            };
            JsonElement[] trees = m.GetProperty("trees").EnumerateArray().ToArray();
            JsonElement dead = m.GetProperty("treeDead");
            var index = Boxes.BuildIndex(m.GetProperty("boxes").EnumerateArray().Select(ParseBox).ToList());
            AcousticMap map = AcousticMap.FromBoxes(
                index, heightAt,
                trees.Select(t => Num(t.GetProperty("x"))).ToArray(),
                trees.Select(t => Num(t.GetProperty("z"))).ToArray(),
                dead.ValueKind == JsonValueKind.Null ? null : dead.EnumerateArray().Select(v => v.GetInt32() != 0).ToArray());
            return new MapSpec { Map = map, Index = index };
        }

        [Test]
        public void Grid_ReplaysTsSequence()
        {
            JsonElement g = _root.GetProperty("grid");
            JsonElement hill = g.GetProperty("hill");
            MapSpec a = BuildMap(g.GetProperty("maps").GetProperty("A"), hill);
            MapSpec b = BuildMap(g.GetProperty("maps").GetProperty("B"), hill);
            AcousticMap current = a.Map;
            var grid = new AcousticGrid();
            grid.SetMap(() => current);
            var kinds = new HashSet<Acoustic>();
            int queries = 0, nulls = 0, n = 0;
            foreach (JsonElement s in g.GetProperty("steps").EnumerateArray())
            {
                string op = s.GetProperty("op").GetString();
                string w = "grid#" + n++ + " " + op;
                if (op == "kill")
                {
                    MapSpec m = s.GetProperty("map").GetString() == "A" ? a : b;
                    if (m.Index.Dead == null) m.Index.Dead = new bool[m.Index.Boxes.Count];
                    m.Index.Dead[s.GetProperty("box").GetInt32()] = true;
                }
                else if (op == "use")
                {
                    JsonElement which = s.GetProperty("map");
                    current = which.ValueKind == JsonValueKind.Null ? null : which.GetString() == "A" ? a.Map : b.Map;
                }
                else if (op == "sweep")
                {
                    double now = Num(s.GetProperty("now"));
                    int count = (int)Num(s.GetProperty("count"));
                    for (int i = 0; i < count; i++) grid.At(((i % 900) - 450) * 6 + 3, 1.5, (200 + i / 900) * 6 + 3, now);
                }
                else
                {
                    Assert.AreEqual("query", op);
                    AcousticCell got = grid.At(Num(s.GetProperty("x")), Num(s.GetProperty("y")), Num(s.GetProperty("z")), Num(s.GetProperty("now")));
                    JsonElement want = s.GetProperty("out");
                    queries++;
                    if (want.ValueKind == JsonValueKind.Null)
                    {
                        Assert.IsNull(got, w);
                        nulls++;
                        continue;
                    }
                    Assert.IsNotNull(got, w);
                    Assert.AreEqual(Kind(want.GetProperty("kind").GetString()), got.Kind, w);
                    kinds.Add(got.Kind);
                    double[] walls = Nums(want.GetProperty("walls"));
                    Assert.AreEqual(walls.Length, got.Walls.Length, w);
                    for (int i = 0; i < walls.Length; i++) Near(walls[i], got.Walls[i], WallTol, w + " wall" + i);
                }
            }
            Assert.AreEqual(171, queries);
            Assert.AreEqual(1, nulls);
            Assert.AreEqual(5, kinds.Count, "kịch bản phải đủ 5 loại môi trường");
        }

        [Test]
        public void Grid_CachesPerCellAndExpiresAtTtl()
        {
            double inf = double.PositiveInfinity;
            int calls = 0;
            var map = new AcousticMap { HeightAt = (x, z) => 0, Raycast = (o, d, max) => { calls++; return inf; } };
            var grid = new AcousticGrid();
            Assert.IsNull(grid.At(0, 0, 0, 0), "chưa gắn bản đồ");
            grid.SetMap(() => map);
            AcousticCell first = grid.At(0.5, 1.5, 0.5, 100);
            Assert.AreEqual(9, calls, "8 tia ngang + 1 tia lên mái");
            Assert.AreEqual(Acoustic.Open, first.Kind);
            // Cùng ô 6 m × 6 m × 4 m: không dò lại. Ô kế bên (x = 6) hay tầng khác (y = 4) thì dò.
            Assert.AreSame(first, grid.At(5.9, 3.9, 5.9, 110));
            Assert.AreEqual(9, calls);
            grid.At(6, 1.5, 0.5, 110);
            Assert.AreEqual(18, calls);
            grid.At(0.5, 4, 0.5, 110);
            Assert.AreEqual(27, calls);
            // Ô âm: dùng floor (−0,5 → ô −1), không cắt về 0.
            grid.At(-0.5, 1.5, -0.5, 110);
            Assert.AreEqual(36, calls);
            // TTL: còn 14,99 s thì dùng bộ nhớ; đúng 15 s thì dò lại.
            Assert.AreSame(first, grid.At(0.5, 1.5, 0.5, 114.99));
            int before = calls;
            AcousticCell again = grid.At(0.5, 1.5, 0.5, 115);
            Assert.AreEqual(before + 9, calls);
            Assert.AreNotSame(first, again);
            // Gỡ bản đồ rồi gắn lại đúng bản đó: bộ nhớ vẫn còn (như TS, cacheMap không bị xoá). Bản khác thì xoá.
            grid.SetMap(null);
            Assert.IsNull(grid.At(0.5, 1.5, 0.5, 116));
            grid.SetMap(() => map);
            Assert.AreSame(again, grid.At(0.5, 1.5, 0.5, 116));
            var other = new AcousticMap { HeightAt = map.HeightAt, Raycast = map.Raycast };
            grid.SetMap(() => other);
            Assert.AreNotSame(again, grid.At(0.5, 1.5, 0.5, 116));
        }

        [Test]
        public void Grid_ClearsWhenFull_AndReturnsNullOnException()
        {
            var map = new AcousticMap { HeightAt = (x, z) => 0, Raycast = (o, d, max) => double.PositiveInfinity };
            var grid = new AcousticGrid();
            grid.SetMap(() => map);
            for (int i = 0; i < AcousticGrid.MaxCells; i++) grid.At(i * 6 + 3, 1.5, 3, 0);
            Assert.AreEqual(AcousticGrid.MaxCells, grid.CachedCount);
            grid.At(-6 + 3, 1.5, 3, 0);
            Assert.AreEqual(1, grid.CachedCount, "đủ 2048 ô thì xoá hết rồi ghi ô mới");

            var bad = new AcousticGrid();
            bad.SetMap(() => new AcousticMap { HeightAt = (x, z) => throw new InvalidOperationException("hỏng"), Raycast = (o, d, max) => 0 });
            Assert.IsNull(bad.At(0, 0, 0, 0));
        }

        [Test]
        public void Probe_ByHand()
        {
            // Mặt đất phẳng ở độ cao 2; một vách ở hướng 0 cách 7 m, mái cao 5 m, cây: 1 trong 15 m, 1 đã đổ, 2 ngoài 15 m.
            var seen = new List<V3>();
            var map = new AcousticMap
            {
                HeightAt = (x, z) => 2,
                Raycast = (o, d, max) =>
                {
                    seen.Add(o);
                    if (d.Y == 1) return 5;
                    return d.X > 0.99 ? 7 : double.PositiveInfinity;
                },
                TreeX = new[] { 3.0, 4, 15, 0 },
                TreeZ = new[] { 0.0, 0, 0, 20 },
                TreeDead = new[] { false, true, false, false },
            };
            AcousticCell c = AcousticGrid.Probe(map, 0, 0, 0);
            Assert.AreEqual(7, c.Walls[0]);
            Assert.IsTrue(double.IsPositiveInfinity(c.Walls[1]));
            Assert.AreEqual(Acoustics.ProbeDirs, c.Walls.Length);
            // Tầm tai: y = max(0, 2 + 1,4) = 3,4.
            Assert.IsTrue(seen.All(o => o.Y == 3.4));
            Assert.AreEqual(Acoustic.Open, c.Kind);
            // Vách thành float32: 7,1 → 7,0999999046...
            var f = new AcousticMap { HeightAt = map.HeightAt, Raycast = (o, d, max) => 7.1 };
            Assert.AreEqual((double)(float)7.1, AcousticGrid.Probe(f, 0, 0, 0).Walls[3]);
        }
    }
}
