// Đối chiếu Core/Destruction với (1) vector do scripts/unity/vectors/destruction.ts sinh từ server và packages/content
// (sai số 1e-9; độ bền và mức vỡ là float như Float32Array của TS, so khớp đúng từng số), (2) kịch bản: bê tông khó vỡ
// hơn gỗ, bỏ đủ 40% tường thì nhà sập và đè người, streak mở khoá đúng ngưỡng điểm, thùng thính rơi trong bản đồ,
// (3) vài con số tính tay từ TS (ghi dòng). Bản đồ thật: Frontier seed 1 (khối và cây nằm trong vector).
// System.Text.Json chỉ dùng trong test.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Core.Tests;

namespace TenTides.Core.Destruction.Tests
{
    public class DestructionTests
    {
        private const double Tol = 1e-9;

        // ------------------------------------------------------------------ nạp dữ liệu

        private static readonly Lazy<JsonElement> Vec = new Lazy<JsonElement>(() => Vectors.Load("destruction.json"));
        private static JsonElement V(string name) => Vec.Value.GetProperty(name);

        private static double D(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.String) return e.GetDouble();
            switch (e.GetString())
            {
                case "NaN": return double.NaN;
                case "Inf": return double.PositiveInfinity;
                case "-Inf": return double.NegativeInfinity;
                default: return double.Parse(e.GetString(), CultureInfo.InvariantCulture);
            }
        }
        private static int I(JsonElement e) => (int)D(e);
        private static string S(JsonElement e, string k) => e.GetProperty(k).GetString();
        private static double N(JsonElement e, string k) => D(e.GetProperty(k));

        /// <summary>Dãy số ngẫu nhiên ghi lại từ server (tape): C# đọc đúng thứ tự và phải dùng hết.</summary>
        private sealed class Tape
        {
            private readonly double[] _v;
            private int _pos;
            public Tape(JsonElement e) { _v = e.EnumerateArray().Select(D).ToArray(); }
            public Func<double> Rand => () => _v[_pos++];
            public bool Consumed => _pos == _v.Length;
        }

        /// <summary>Bản đồ Frontier: khối (đủ toà nhà, mái, sàn), cây, địa hình và nửa cạnh.</summary>
        private sealed class MapData
        {
            public List<BattleBox> Boxes;
            public int[] Building;
            public List<MapTree> Trees;
            public ITerrain Terrain;
            public double Half;
        }

        private static readonly Lazy<MapData> Map = new Lazy<MapData>(() =>
        {
            var m = new MapData { Boxes = new List<BattleBox>(), Trees = new List<MapTree>(), Terrain = WarMaps.TerrainOf("frontier") };
            var map = V("map");
            m.Half = N(map, "half");
            var bl = new List<int>();
            foreach (JsonElement b in map.GetProperty("boxes").EnumerateArray())
            {
                var a = b.EnumerateArray().ToArray();
                m.Boxes.Add(new BattleBox
                {
                    X = D(a[0]), Y = D(a[1]), Z = D(a[2]), W = D(a[3]), H = D(a[4]), D = D(a[5]), Rot = D(a[6]), Pitch = D(a[7]),
                    Mat = (BoxMat)Enum.Parse(typeof(BoxMat), a[8].GetString(), true),
                    Solid = a[9].GetBoolean(),
                    Part = PartOf(a[11].GetString()),
                    Deck = a[12].GetInt32() == 1,
                });
                bl.Add(a[10].GetInt32());
            }
            m.Building = bl.ToArray();
            foreach (JsonElement t in map.GetProperty("trees").EnumerateArray())
                m.Trees.Add(new MapTree { Id = S(t, "id"), Kind = S(t, "kind"), X = N(t, "x"), Z = N(t, "z"), Height = N(t, "height"), Lean = N(t, "lean") });
            return m;
        });

        private static BoxPart PartOf(string s)
        {
            switch (s)
            {
                case "base": return BoxPart.Base;
                case "wall": return BoxPart.Wall;
                case "floor": return BoxPart.Floor;
                case "roof": return BoxPart.Roof;
                case "prop": return BoxPart.Prop;
                default: return BoxPart.None;
            }
        }

        /// <summary>Chỉ mục khối của bản đồ Frontier (một lần, chỉ đọc).</summary>
        private static BoxIndex MapIndex() => Boxes.BuildIndex(Map.Value.Boxes);

        /// <summary>Phòng ghi lại mọi việc Destruction báo ra (người bị đè, nhà sập, cây đổ, công sự).</summary>
        private sealed class Recorder : IDestructionHost
        {
            public readonly List<DestroyPerson> Ppl = new List<DestroyPerson>();
            public readonly List<GroundItemAt> Items = new List<GroundItemAt>();
            public readonly List<(string Id, double Amount, string By)> Crushes = new List<(string, double, string)>();
            public readonly List<CollapseMessage> Collapses = new List<CollapseMessage>();
            public readonly List<FxMessage> Fells = new List<FxMessage>();
            public readonly List<(int I, double Left)> Dynamics = new List<(int, double)>();

            public IEnumerable<DestroyPerson> People() => Ppl;
            public IEnumerable<GroundItemAt> GroundItems() => Items;
            public void Crush(string id, double amount, string attacker) => Crushes.Add((id, amount, attacker));
            public void Collapse(CollapseMessage msg) => Collapses.Add(msg);
            public void Fell(FxMessage msg) => Fells.Add(msg);
            public void Dynamic(int i, double left) => Dynamics.Add((i, left));
        }

        /// <summary>Sim trên một bản đồ mới (dead mới, cây nguyên vẹn) và phòng ghi.</summary>
        private static (DestructionSim Sim, Recorder Rec, BoxIndex Index) NewSim(BoxIndex index = null, int? dynamicFrom = null)
        {
            var md = Map.Value;
            var idx = index ?? MapIndex();
            var rec = new Recorder();
            var sim = new DestructionSim(rec, idx, md.Building.Concat(Enumerable.Repeat(-1, idx.Boxes.Count - md.Building.Length)).ToArray(), md.Terrain, md.Trees, dynamicFrom);
            sim.Reset();
            return (sim, rec, idx);
        }

        /// <summary>Trạng thái sau một chuỗi việc so với vector (mức vỡ, khối chết, cây chết, gốc cây, độ bền đổi).</summary>
        private static void AssertState(DestructionSim sim, BoxIndex index, JsonElement snap, string where)
        {
            var broken = snap.GetProperty("broken");
            var expectBroken = new Dictionary<int, int>();
            foreach (var kv in broken.EnumerateObject()) expectBroken[int.Parse(kv.Name, CultureInfo.InvariantCulture)] = (int)D(kv.Value);
            Assert.AreEqual(expectBroken.Count, sim.BrokenLevels.Count, where + ": số khối vỡ");
            foreach (var kv in expectBroken) Assert.AreEqual(kv.Value, sim.BrokenLevels[kv.Key], where + ": mức vỡ khối " + kv.Key);

            var expectDead = snap.GetProperty("dead").EnumerateArray().Select(I).ToArray();
            var gotDead = Enumerable.Range(0, index.Boxes.Count).Where(sim.DeadOf).ToArray();
            CollectionAssert.AreEqual(expectDead, gotDead, where + ": khối chết");

            var expectHp = snap.GetProperty("hpChanged").EnumerateArray().ToList();
            var gotHp = Enumerable.Range(0, index.Boxes.Count).Where(i => sim.HpOf(i) != sim.FullOf(i)).ToArray();
            CollectionAssert.AreEqual(expectHp.Select(hc => I(hc[0])).ToArray(), gotHp, where + ": khối bị hư");
            foreach (JsonElement hc in expectHp)
                Assert.That(sim.HpOf(I(hc[0])), Is.EqualTo(D(hc[1])).Within(Tol), where + ": độ bền khối " + I(hc[0]));
            var expectTrees = snap.GetProperty("treeDead").EnumerateArray().Select(I).ToArray();
            var gotTrees = Enumerable.Range(0, sim.TreeDead.Length).Where(i => sim.TreeDead[i]).ToArray();
            CollectionAssert.AreEqual(expectTrees, gotTrees, where + ": cây gãy");
            CollectionAssert.AreEqual(snap.GetProperty("stumps").EnumerateArray().Select(e => e.GetString()).ToArray(), sim.Stumps, where + ": gốc cây");
        }

        // ================================================================== 1. vector (destruction.json)

        [Test]
        public void VectorBoxDurability()
        {
            var md = Map.Value;
            foreach (JsonElement c in V("durability").EnumerateArray())
            {
                int i = I(c.GetProperty("i"));
                Assert.AreEqual(D(c.GetProperty("hp")), Boxes.BoxDurability(md.Boxes[i]), 0, "durability " + i);
            }
        }

        [Test]
        public void VectorDistToBox()
        {
            var index = MapIndex();
            foreach (JsonElement c in V("distToBox").EnumerateArray())
            {
                double d = DestructionSim.DistToBox(index, I(c.GetProperty("i")), N(c, "x"), N(c, "y"), N(c, "z"));
                Assert.That(d, Is.EqualTo(N(c, "d")).Within(Tol), "distToBox " + I(c.GetProperty("i")));
            }
        }

        [Test]
        public void VectorTreeDurability()
        {
            var trees = Map.Value.Trees;
            foreach (JsonElement c in V("treeDurability").EnumerateArray())
            {
                var t = trees[I(c.GetProperty("i"))];
                Assert.AreEqual(D(c.GetProperty("hp")), DestructionSim.TreeDurability(t), 0, "treeDurability " + t.Id);
            }
        }

        [Test]
        public void VectorHitsUntilCollapse()
        {
            int collapsed = 0;
            foreach (JsonElement c in V("hitToCollapse").EnumerateArray())
            {
                var (sim, rec, index) = NewSim();
                foreach (JsonElement p in c.GetProperty("people").EnumerateArray())
                    rec.Ppl.Add(new DestroyPerson { Id = S(p, "id"), X = N(p, "x"), Y = N(p, "y"), Z = N(p, "z"), Alive = true });
                int collapseStep = -1;
                int s = 0;
                foreach (JsonElement st in c.GetProperty("steps").EnumerateArray())
                {
                    int i = I(st[0]);
                    sim.HitBox(i, D(st[1]), "shooter");
                    Assert.That(sim.HpOf(i), Is.EqualTo(D(st[2])).Within(Tol), "hp sau phát " + s);
                    Assert.AreEqual(I(st[3]) == 1, sim.DeadOf(i), "chết sau phát " + s);
                    if (rec.Collapses.Count > 0 && collapseStep < 0) collapseStep = s;
                    s++;
                }
                Assert.AreEqual(I(c.GetProperty("collapseStep")), collapseStep, "bước sập");
                if (collapseStep >= 0) collapsed++;
                AssertEvents(c.GetProperty("events"), rec);
                AssertState(sim, index, c.GetProperty("final"), "hitToCollapse");
            }
            Assert.That(collapsed, Is.GreaterThan(5), "vector phải có nhiều ca nhà sập");
        }

        [Test]
        public void VectorBlastShots()
        {
            int fells = 0;
            foreach (JsonElement c in V("blast").EnumerateArray())
            {
                var (sim, rec, index) = NewSim();
                foreach (JsonElement sh in c.GetProperty("shots").EnumerateArray())
                    sim.Blast(N(sh, "x"), N(sh, "y"), N(sh, "z"), N(sh, "radius"), N(sh, "power"), "shooter");
                fells += rec.Fells.Count;
                AssertEvents(c.GetProperty("events"), rec);
                AssertState(sim, index, c.GetProperty("final"), "blast");
            }
            Assert.That(fells, Is.GreaterThan(0), "vector phải có cây đổ");
        }

        /// <summary>So các việc báo ra với vector theo từng loại, giữ thứ tự trong loại (crush, collapse, fx).</summary>
        private static void AssertEvents(JsonElement events, Recorder rec)
        {
            var crush = events.EnumerateArray().Where(e => S(e, "t") == "crush").ToList();
            Assert.AreEqual(crush.Count, rec.Crushes.Count, "số lần đè người");
            for (int k = 0; k < crush.Count; k++)
            {
                Assert.AreEqual(S(crush[k], "id"), rec.Crushes[k].Id);
                Assert.That(rec.Crushes[k].Amount, Is.EqualTo(N(crush[k], "amount")).Within(Tol));
                Assert.AreEqual(S(crush[k], "by"), rec.Crushes[k].By);
            }
            var col = events.EnumerateArray().Where(e => S(e, "t") == "collapse").ToList();
            Assert.AreEqual(col.Count, rec.Collapses.Count, "số lần nhà sập");
            for (int k = 0; k < col.Count; k++)
            {
                var m = col[k].GetProperty("m");
                var got = rec.Collapses[k];
                Assert.That(got.building, Is.EqualTo(N(m, "building")).Within(Tol));
                Assert.That(got.x, Is.EqualTo(N(m, "x")).Within(Tol), "x nhà sập");
                Assert.That(got.y, Is.EqualTo(N(m, "y")).Within(Tol), "y nhà sập");
                Assert.That(got.z, Is.EqualTo(N(m, "z")).Within(Tol), "z nhà sập");
                Assert.That(got.r, Is.EqualTo(N(m, "r")).Within(Tol), "bán kính nhà sập");
                Assert.That(got.h, Is.EqualTo(N(m, "h")).Within(Tol), "cao nhà sập");
            }
            var fx = events.EnumerateArray().Where(e => S(e, "t") == "fx").ToList();
            Assert.AreEqual(fx.Count, rec.Fells.Count, "số cây đổ");
            for (int k = 0; k < fx.Count; k++)
            {
                var m = fx[k].GetProperty("m");
                Assert.AreEqual(S(m, "treeId"), rec.Fells[k].treeId);
                Assert.That(rec.Fells[k].dir.Value, Is.EqualTo(N(m, "dir")).Within(Tol), "hướng đổ");
                Assert.That(rec.Fells[k].y, Is.EqualTo(N(m, "y")).Within(Tol), "độ cao gốc cây");
            }
        }

        [Test]
        public void VectorDynamicSlots()
        {
            foreach (JsonElement c in V("dynamicSlots").EnumerateArray())
            {
                int from = I(c.GetProperty("from"));
                int slot = I(c.GetProperty("slot"));
                var baseIndex = MapIndex();
                var index = DynamicSlots.With(baseIndex, 4, out int gotFrom);
                Assert.AreEqual(from, gotFrom, "chỉ số chỗ trống đầu tiên");
                var (sim, rec, _) = NewSim(index, gotFrom);
                var bj = c.GetProperty("box");
                var box = new BattleBox
                {
                    X = N(bj, "x"), Y = N(bj, "y"), Z = N(bj, "z"), W = N(bj, "w"), H = N(bj, "h"), D = N(bj, "d"), Rot = N(bj, "rot"), Pitch = N(bj, "pitch"),
                    Mat = BoxMat.Sandbag, Solid = true, Part = BoxPart.None,
                };
                Assert.IsTrue(DynamicSlots.Set(index, gotFrom, slot, box));
                sim.SetDurability(slot, N(c, "dur"));
                Assert.That(N(c, "dur"), Is.EqualTo(Boxes.BoxDurability(box)), "độ bền công sự");
                int s = 0;
                foreach (JsonElement st in c.GetProperty("steps").EnumerateArray())
                {
                    rec.Dynamics.Clear();
                    sim.HitBox(slot, D(st.GetProperty("amount")), "p");
                    Assert.That(sim.HpOf(slot), Is.EqualTo(D(st.GetProperty("hp"))).Within(Tol), "độ bền công sự sau phát " + s);
                    Assert.AreEqual(I(st.GetProperty("dead")) == 1, sim.DeadOf(slot), "chết sau phát " + s);
                    var evs = st.GetProperty("ev").EnumerateArray().Where(e => S(e, "t") == "dynamic").ToList();
                    Assert.AreEqual(evs.Count, rec.Dynamics.Count, "báo công sự sau phát " + s);
                    for (int k = 0; k < evs.Count; k++)
                    {
                        Assert.AreEqual(I(evs[k].GetProperty("i")), rec.Dynamics[k].I);
                        Assert.That(rec.Dynamics[k].Left, Is.EqualTo(N(evs[k], "left")).Within(Tol));
                    }
                    s++;
                }
                // Dỡ công sự: chỗ trống lại, không còn trong lưới.
                DynamicSlots.Set(index, gotFrom, slot, null);
                var ar = c.GetProperty("afterRemove");
                Assert.AreEqual(I(ar.GetProperty("dead")) == 1, index.Dead[slot]);
                Assert.AreEqual(I(ar.GetProperty("inside")) == 1, Boxes.InsideBox(index, box.X, box.Y, box.Z, 0));
            }
        }

        [Test]
        public void VectorDebrisSpawnAndFlight()
        {
            var terrain = Map.Value.Terrain;
            foreach (JsonElement c in V("debris").EnumerateArray())
            {
                var tape = new Tape(c.GetProperty("tape"));
                string quality = S(c, "quality");
                var chunks = DebrisFlight.Spawn(N(c, "x"), N(c, "y"), N(c, "z"), c.GetProperty("big").GetBoolean(), quality, tape.Rand, (x, z, top) => terrain.HeightAt(x, z));
                Assert.IsTrue(tape.Consumed, "spawn dùng đúng số ngẫu nhiên của server");
                var exp = c.GetProperty("chunks").EnumerateArray().ToList();
                Assert.AreEqual(exp.Count, chunks.Count, "số cục đất");
                for (int k = 0; k < exp.Count; k++)
                {
                    var e = exp[k];
                    var g = chunks[k];
                    var st = e.GetProperty("start");
                    var vel = e.GetProperty("vel");
                    var land = e.GetProperty("land");
                    var sh = e.GetProperty("shape");
                    Assert.That(g.X0, Is.EqualTo(D(st[0])).Within(Tol));
                    Assert.That(g.Y0, Is.EqualTo(D(st[1])).Within(Tol));
                    Assert.That(g.Z0, Is.EqualTo(D(st[2])).Within(Tol));
                    Assert.That(g.Vx, Is.EqualTo(D(vel[0])).Within(Tol));
                    Assert.That(g.Vy, Is.EqualTo(D(vel[1])).Within(Tol));
                    Assert.That(g.Vz, Is.EqualTo(D(vel[2])).Within(Tol));
                    Assert.That(g.Life, Is.EqualTo(D(vel[3])).Within(Tol));
                    Assert.That(g.TLand, Is.EqualTo(D(land[0])).Within(Tol), "thời điểm chạm đất " + k);
                    Assert.That(g.GroundTop, Is.EqualTo(D(land[1])).Within(Tol));
                    Assert.That(g.Bounce, Is.EqualTo(D(land[2])).Within(Tol));
                    Assert.That(g.Spin, Is.EqualTo(D(land[3])).Within(Tol));
                    Assert.That(g.Size, Is.EqualTo(D(sh[0])).Within(Tol));
                    Assert.That(g.Shade, Is.EqualTo(D(sh[1])).Within(Tol));
                    Assert.That(g.Rot1, Is.EqualTo(D(sh[2])).Within(Tol));
                    Assert.That(g.Rot2, Is.EqualTo(D(sh[3])).Within(Tol));
                }
                // Vị trí theo thời gian (shader debrisPosition): so từng mốc thời gian.
                var posAll = c.GetProperty("pos").EnumerateArray().ToList();
                for (int k = 0; k < chunks.Count; k++)
                {
                    var samples = posAll[k].EnumerateArray().ToList();
                    foreach (var sm in samples)
                    {
                        double age = D(sm[0]);
                        var p = DebrisFlight.PositionAt(chunks[k], age);
                        Assert.That(p.X, Is.EqualTo(D(sm[1])).Within(Tol), $"x cục {k} tại {age}");
                        Assert.That(p.Y, Is.EqualTo(D(sm[2])).Within(Tol), $"y cục {k} tại {age}");
                        Assert.That(p.Z, Is.EqualTo(D(sm[3])).Within(Tol), $"z cục {k} tại {age}");
                    }
                }
            }
        }

        [Test]
        public void VectorAirdropClear()
        {
            var map = AirdropMap();
            foreach (JsonElement c in V("airdropClear").EnumerateArray())
                Assert.AreEqual(I(c.GetProperty("ok")) == 1, Airdrop.Clear(map, N(c, "x"), N(c, "z")), $"clear({N(c, "x")}, {N(c, "z")})");
        }

        [Test]
        public void VectorAirdropSpot()
        {
            var map = AirdropMap();
            foreach (JsonElement c in V("airdropSpot").EnumerateArray())
            {
                var zone = c.GetProperty("zone");
                var tape = new Tape(c.GetProperty("tape"));
                var got = Airdrop.Spot(map, N(zone, "x"), N(zone, "z"), N(zone, "r"), tape.Rand);
                Assert.IsTrue(tape.Consumed, "spot dùng đúng số ngẫu nhiên của server");
                var res = c.GetProperty("res");
                if (res.ValueKind == JsonValueKind.Null)
                {
                    Assert.IsNull(got);
                    continue;
                }
                Assert.IsNotNull(got, "spot phải có chỗ");
                Assert.That(got.Value.X, Is.EqualTo(N(res, "x")).Within(Tol));
                Assert.That(got.Value.Y, Is.EqualTo(N(res, "y")).Within(Tol));
                Assert.That(got.Value.Z, Is.EqualTo(N(res, "z")).Within(Tol));
            }
        }

        [Test]
        public void VectorAirdropLoot()
        {
            var ammo = V("airdropLoot").GetProperty("ammo");
            var ammoOf = new Dictionary<string, string> { ["awm"] = S(ammo, "awm"), ["m249"] = S(ammo, "m249") };
            foreach (JsonElement c in V("airdropLoot").GetProperty("cases").EnumerateArray())
            {
                var tape = new Tape(c.GetProperty("tape"));
                var got = Airdrop.Loot(tape.Rand, g => ammoOf[g]);
                Assert.IsTrue(tape.Consumed);
                CollectionAssert.AreEqual(c.GetProperty("items").EnumerateArray().Select(e => e.GetString()).ToArray(), got);
            }
        }

        [Test]
        public void VectorAirdropAltitude()
        {
            foreach (JsonElement c in V("airdropAltitude").EnumerateArray())
                Assert.That(Airdrop.Altitude(N(c, "k")), Is.EqualTo(N(c, "alt")).Within(Tol), "altitude " + N(c, "k"));
        }

        [Test]
        public void VectorAirdropSim()
        {
            foreach (JsonElement c in V("airdropSim").EnumerateArray())
            {
                var tape = new Tape(c.GetProperty("tape"));
                var z = c.GetProperty("zone");
                var zone = new AirdropZone { X = N(z, "x"), Z = N(z, "z"), R = N(z, "r"), NX = N(z, "nx"), NZ = N(z, "nz"), NR = N(z, "nr") };
                var sim = new AirdropSim(AirdropMap(), tape.Rand, AmmoOf);
                string mode = S(c, "battleMode");
                var drops = c.GetProperty("drops").EnumerateArray().ToList();
                var lands = c.GetProperty("lands").EnumerateArray().ToList();
                int dropK = 0, landK = 0;
                int landedSeen = 0;
                for (int k = 0; k < 800; k++)
                {
                    int before = sim.Count;
                    sim.Tick(0.5, "battle", mode, zone);
                    if (sim.Count > before)
                    {
                        var last = sim.Crates.Values.Last();
                        Assert.That(last.X, Is.EqualTo(N(drops[dropK], "x")).Within(Tol), "x thùng thứ " + dropK);
                        Assert.That(last.Z, Is.EqualTo(N(drops[dropK], "z")).Within(Tol), "z thùng thứ " + dropK);
                        Assert.AreEqual(I(drops[dropK].GetProperty("k")), k);
                        dropK++;
                    }
                    int nl = sim.Crates.Values.Count(a => a.Landed);
                    if (nl > landedSeen)
                    {
                        Assert.AreEqual(I(lands[landK].GetProperty("k")), k, "lúc chạm đất");
                        var placed = lands[landK].GetProperty("placed").EnumerateArray().ToList();
                        Assert.AreEqual(placed.Count, sim.Placed.Count, "số đồ đã đổ");
                        for (int p = 0; p < placed.Count; p++)
                        {
                            Assert.AreEqual(S(placed[p], "id"), sim.Placed[p].Item);
                            Assert.That(sim.Placed[p].X, Is.EqualTo(N(placed[p], "x")).Within(Tol));
                            Assert.That(sim.Placed[p].Y, Is.EqualTo(N(placed[p], "y")).Within(Tol));
                            Assert.That(sim.Placed[p].Z, Is.EqualTo(N(placed[p], "z")).Within(Tol));
                        }
                        landK++;
                        landedSeen = nl;
                    }
                }
                Assert.AreEqual(drops.Count, dropK, "số lần thả");
                Assert.AreEqual(lands.Count, landK, "số lần chạm đất");
                Assert.AreEqual(c.GetProperty("specialOk").GetBoolean(), true, "thùng chi viện nhận đồ");
                Assert.IsNotNull(sim.DropAt("battle", 10, 3, -12, new List<string> { "jugg" }));
                for (int k = 0; k < 140; k++) sim.Tick(0.5, "battle", mode, zone);
                Assert.AreEqual(I(c.GetProperty("placedCount")), sim.Placed.Count, "số đồ đã đổ ra");
                foreach (JsonElement cr in c.GetProperty("crates").EnumerateArray())
                {
                    var got = sim.Crates[S(cr, "id")];
                    Assert.That(got.X, Is.EqualTo(N(cr, "x")).Within(Tol));
                    Assert.That(got.Z, Is.EqualTo(N(cr, "z")).Within(Tol));
                    Assert.That(got.Ground, Is.EqualTo(N(cr, "ground")).Within(Tol));
                    Assert.That(got.Y, Is.EqualTo(N(cr, "y")).Within(Tol));
                    Assert.That(got.FallLeft, Is.EqualTo(N(cr, "fallLeft")).Within(Tol));
                    Assert.AreEqual(cr.GetProperty("landed").GetBoolean(), got.Landed);
                    Assert.That(got.Smoke, Is.EqualTo(N(cr, "smoke")).Within(Tol));
                }
                Assert.IsTrue(tape.Consumed, "sim dùng đúng số ngẫu nhiên của server");
            }
        }

        [Test]
        public void VectorStreakConstants()
        {
            var k = V("constants");
            var streaks = k.GetProperty("STREAKS");
            Assert.AreEqual(N(streaks.GetProperty("uav"), "cost"), StreakTable.Cost(StreakKind.Uav));
            Assert.AreEqual(N(streaks.GetProperty("artillery"), "cost"), StreakTable.Cost(StreakKind.Artillery));
            Assert.AreEqual(N(streaks.GetProperty("airdrop"), "cost"), StreakTable.Cost(StreakKind.Airdrop));
            Assert.AreEqual(N(streaks.GetProperty("uav"), "cooldown"), StreakTable.Cooldown(StreakKind.Uav));
            Assert.AreEqual(N(streaks.GetProperty("artillery"), "cooldown"), StreakTable.Cooldown(StreakKind.Artillery));
            Assert.AreEqual(N(streaks.GetProperty("airdrop"), "cooldown"), StreakTable.Cooldown(StreakKind.Airdrop));
            var tp = k.GetProperty("TACTICAL_POINTS");
            Assert.AreEqual(N(tp, "kill"), StreakTable.PointsOf(PointKind.Kill));
            Assert.AreEqual(N(tp, "headshot"), StreakTable.PointsOf(PointKind.Headshot));
            Assert.AreEqual(N(tp, "capture"), StreakTable.PointsOf(PointKind.Capture));
            Assert.AreEqual(N(tp, "resupply"), StreakTable.PointsOf(PointKind.Resupply));
            Assert.AreEqual(N(tp, "repair"), StreakTable.PointsOf(PointKind.Repair));
            Assert.AreEqual(N(tp, "revive"), StreakTable.PointsOf(PointKind.Revive));
            Assert.AreEqual(N(tp, "vehicle"), StreakTable.PointsOf(PointKind.Vehicle));
            Assert.AreEqual(N(k, "MAX_POINTS"), StreakTable.MaxPoints);
            var art = k.GetProperty("ARTILLERY");
            Assert.AreEqual(N(art, "warn"), ArtilleryFire.Warn);
            Assert.AreEqual(N(art, "salvos"), ArtilleryFire.Salvos);
            Assert.AreEqual(N(art, "every"), ArtilleryFire.Every);
            Assert.AreEqual(N(art, "shells"), ArtilleryFire.Shells);
            Assert.AreEqual(N(art, "spread"), ArtilleryFire.Spread);
            Assert.AreEqual(N(art, "radius"), ArtilleryFire.Radius);
            Assert.AreEqual(N(art, "damage"), ArtilleryFire.Damage);
            Assert.AreEqual(N(art, "whistle"), ArtilleryFire.Whistle);
            Assert.AreEqual(N(art, "minRange"), ArtilleryFire.MinRange);
            Assert.AreEqual(N(art, "siren"), ArtilleryFire.Siren);
            var sd = k.GetProperty("SPECIAL_DROP");
            Assert.AreEqual(N(sd, "range"), StreakDirector.SpecialDropRange);
            Assert.AreEqual(N(sd, "search"), StreakDirector.SpecialDropSearch);
            var jg = k.GetProperty("JUGGERNAUT");
            Assert.AreEqual(N(jg, "soak"), StreakTable.JuggSoak);
            var uav = k.GetProperty("UAV");
            Assert.AreEqual(N(uav, "seconds"), UavSpec.Seconds);
            Assert.AreEqual(N(uav, "height"), UavSpec.Height);
            var ad = k.GetProperty("AIRDROP");
            Assert.AreEqual(N(ad, "first"), Airdrop.First);
            Assert.AreEqual(N(ad, "height"), Airdrop.Height);
            Assert.AreEqual(N(ad, "fall"), Airdrop.Fall);
            Assert.AreEqual(N(ad, "smoke"), Airdrop.Smoke);
            Assert.AreEqual(N(ad, "ring"), Airdrop.Ring);
            Assert.AreEqual(N(ad, "max"), Airdrop.Max);
            Assert.AreEqual(N(k, "CHAIN_WINDOW"), KillStreak.ChainWindow);
            var loot = k.GetProperty("SPECIAL_LOOT");
            CollectionAssert.AreEqual(loot.GetProperty("jugg").EnumerateArray().Select(e => e.GetString()), StreakTable.SpecialLoot(SpecialPick.Jugg));
            CollectionAssert.AreEqual(loot.GetProperty("tow").EnumerateArray().Select(e => e.GetString()), StreakTable.SpecialLoot(SpecialPick.Tow));
        }

        [Test]
        public void VectorEarn()
        {
            foreach (JsonElement c in V("earn").EnumerateArray())
            {
                double tp = N(c, "start");
                foreach (JsonElement st in c.GetProperty("steps").EnumerateArray())
                {
                    var kind = ParseKind(S(st, "kind"));
                    var (after, amount) = StreakTable.Earn(tp, kind, N(st, "times"));
                    Assert.That(amount, Is.EqualTo(N(st, "amount")).Within(Tol), "điểm cộng " + S(st, "kind"));
                    Assert.That(after, Is.EqualTo(N(st, "tp")).Within(Tol), "điểm sau");
                    tp = after;
                }
            }
        }

        [Test]
        public void VectorStreakGate()
        {
            var md = Map.Value;
            foreach (JsonElement c in V("streakGate").EnumerateArray())
            {
                var tape = new Tape(c.GetProperty("tape"));
                string mode = S(c, "mode");
                var (sim, rec, index) = NewSim();
                var air = new AirdropSim(AirdropMap(), tape.Rand, AmmoOf);
                var dir = new StreakDirector(AirdropMap(), tape.Rand, air);
                var ctx = new StreakContext { Phase = "battle", BattleMode = mode, Half = md.Half };
                var pl = c.GetProperty("player");
                var p = new StreakPlayer { Id = "a", Name = "Na", Team = S(c, "team"), X = D(pl[0]), Z = D(pl[1]), Tp = N(c, "tp0"), Alive = c.GetProperty("alive").GetBoolean(), Bot = false };
                var pre = c.GetProperty("preReady");
                if (pre.ValueKind != JsonValueKind.Null) dir.Ready[S(pre, "key")] = N(pre, "value");
                if (c.GetProperty("preUav").ValueKind != JsonValueKind.Null)
                {
                    dir.Uavs.Add(("pre", S(c, "preUav"), UavSpec.Seconds));
                    dir.Traps["pre"] = new Trap { DefId = "uav", Team = S(c, "preUav"), Hp = UavSpec.Seconds };
                }
                var kindId = S(c, "kind");
                StreakKind kind = kindId == "uav" ? StreakKind.Uav : kindId == "artillery" ? StreakKind.Artillery : StreakKind.Airdrop;
                double? x = c.GetProperty("x").ValueKind == JsonValueKind.Null ? (double?)null : D(c.GetProperty("x"));
                double? z = c.GetProperty("z").ValueKind == JsonValueKind.Null ? (double?)null : D(c.GetProperty("z"));
                SpecialPick pick = S(c, "pick") == "tow" ? SpecialPick.Tow : SpecialPick.Jugg;
                bool ok = dir.Call(p, ctx, kind, N(c, "now"), x, z, pick);
                Assert.AreEqual(c.GetProperty("ok").GetInt32() == 1, ok, "gọi được?");
                Assert.That(p.Tp, Is.EqualTo(N(c, "tpAfter")).Within(Tol), "điểm sau khi gọi");
                CollectionAssert.AreEqual(c.GetProperty("rejects").EnumerateArray().Select(e => e.GetString()).ToArray(), dir.Rejected, "lý do từ chối");
                var ann = c.GetProperty("announced").EnumerateArray().ToList();
                Assert.AreEqual(ann.Count, dir.Announced.Count, "số thông báo");
                for (int k = 0; k < ann.Count; k++)
                {
                    Assert.AreEqual(S(ann[k], "kind"), dir.Announced[k].kind);
                    Assert.AreEqual(S(ann[k], "team"), dir.Announced[k].team);
                    Assert.AreEqual(S(ann[k], "name"), dir.Announced[k].name);
                    Assert.That(dir.Announced[k].x, Is.EqualTo(N(ann[k], "x")).Within(Tol));
                    Assert.That(dir.Announced[k].y, Is.EqualTo(N(ann[k], "y")).Within(Tol));
                    Assert.That(dir.Announced[k].z, Is.EqualTo(N(ann[k], "z")).Within(Tol));
                    Assert.That(dir.Announced[k].t, Is.EqualTo(N(ann[k], "t")).Within(Tol));
                }
                var traps = c.GetProperty("traps").EnumerateArray().ToList();
                Assert.AreEqual(traps.Count, dir.Traps.Count, "số thực thể trên bản đồ");
                int tk = 0;
                foreach (var t in dir.Traps.Values)
                {
                    Assert.AreEqual(S(traps[tk], "defId"), t.DefId);
                    Assert.AreEqual(S(traps[tk], "team"), t.Team);
                    Assert.That(t.Hp, Is.EqualTo(N(traps[tk], "hp")).Within(Tol));
                    tk++;
                }
                Assert.IsTrue(tape.Consumed, "gọi dùng đúng số ngẫu nhiên của server");
            }
        }

        [Test]
        public void VectorArtillery()
        {
            var md = Map.Value;
            foreach (JsonElement c in V("artillery").EnumerateArray())
            {
                var tape = new Tape(c.GetProperty("callTape"));
                var air = new AirdropSim(AirdropMap(), tape.Rand, g => "300");
                var dir = new StreakDirector(AirdropMap(), tape.Rand, air);
                var ctx = new StreakContext { Phase = "battle", BattleMode = "war", Half = md.Half };
                var p = new StreakPlayer { Id = "a", Name = "Na", Team = "red", X = 0, Z = 0, Tp = 5000, Alive = true };
                var tg = c.GetProperty("target");
                bool ok = dir.Call(p, ctx, StreakKind.Artillery, 0, D(tg[0]), D(tg[1]));
                Assert.AreEqual(c.GetProperty("ok").GetInt32() == 1, ok);
                Assert.That(p.Tp, Is.EqualTo(N(c, "tpAfter")).Within(Tol));
                Assert.IsTrue(tape.Consumed, "chọn điểm rơi dùng đúng số ngẫu nhiên");
                var fx = c.GetProperty("fx").EnumerateArray().ToList();
                var expExplode = fx.Where(e => S(e, "t") == "explode").ToList();
                var expFx = fx.Where(e => S(e, "t") == "bcast").ToList();
                // Nổ và báo: chạy đúng các khung (dt 0,1 s), so từng quả và từng thông báo.
                var explosions = new List<Explosion>();
                for (int k = 0; k < 120; k++)
                {
                    dir.Tick(0.1);
                    explosions.AddRange(dir.Explosions);
                    dir.Explosions.Clear();
                }
                Assert.AreEqual(expExplode.Count, explosions.Count, "số quả nổ");
                for (int k = 0; k < explosions.Count; k++)
                {
                    var e = expExplode[k];
                    Assert.That(explosions[k].X, Is.EqualTo(N(e, "x")).Within(Tol));
                    Assert.That(explosions[k].Y, Is.EqualTo(N(e, "y")).Within(Tol));
                    Assert.That(explosions[k].Z, Is.EqualTo(N(e, "z")).Within(Tol));
                    Assert.AreEqual(S(e, "owner"), explosions[k].Owner);
                    Assert.That(explosions[k].Radius, Is.EqualTo(N(e, "radius")).Within(Tol));
                    Assert.That(explosions[k].Damage, Is.EqualTo(N(e, "damage")).Within(Tol));
                    Assert.AreEqual(S(e, "weapon"), explosions[k].Weapon);
                }
                Assert.AreEqual(expFx.Count, dir.Announced.Count - 1, "số thông báo pháo (không kể lần gọi)");
                for (int k = 0; k < dir.Announced.Count - 1; k++)
                {
                    var m = expFx[k].GetProperty("m");
                    var got = dir.Announced[k + 1];
                    Assert.AreEqual(S(m, "kind"), got.kind);
                    Assert.That(got.t, Is.EqualTo(N(m, "t")).Within(Tol));
                    if (got.pts != null)
                    {
                        var pts = m.GetProperty("pts").EnumerateArray().ToList();
                        Assert.AreEqual(pts.Count, got.pts.Length);
                        for (int q = 0; q < pts.Count; q++)
                            for (int j = 0; j < 3; j++) Assert.That(got.pts[q][j], Is.EqualTo(D(pts[q][j])).Within(Tol));
                    }
                }
                Assert.AreEqual(c.GetProperty("trapsLeft").GetInt32(), dir.Traps.Count, "thực thể còn lại sau 12 giây");
            }
        }

        [Test]
        public void VectorUav()
        {
            var md = Map.Value;
            foreach (JsonElement c in V("uav").EnumerateArray())
            {
                var air = new AirdropSim(AirdropMap(), () => 0.5, g => "300");
                var dir = new StreakDirector(AirdropMap(), () => 0.5, air);
                var ctx = new StreakContext { Phase = "battle", BattleMode = "war", Half = md.Half };
                var pa = new StreakPlayer { Id = "a", Name = "Na", Team = "red", Tp = 3000, Alive = true };
                var pb = new StreakPlayer { Id = "b", Name = "Nb", Team = c.GetProperty("first").GetInt32() == 1 && c.GetProperty("second").GetInt32() == 0 ? "red" : "blue", Tp = 3000, Alive = true };
                int first = dir.Call(pa, ctx, StreakKind.Uav, 0) ? 1 : 0;
                int second = dir.Call(pb, ctx, StreakKind.Uav, 100) ? 1 : 0;
                Assert.AreEqual(c.GetProperty("first").GetInt32(), first);
                Assert.AreEqual(c.GetProperty("second").GetInt32(), second);
                var hp = c.GetProperty("hp").EnumerateArray().ToList();
                for (int k = 0; k < 230; k++)
                {
                    dir.Tick(0.1);
                    if (k % 25 == 24)
                    {
                        var exp = hp[k / 25].EnumerateArray().Select(D).ToArray();
                        var got = dir.Traps.Values.Select(t => t.Hp).ToArray();
                        CollectionAssert.AreEqual(exp, got, "hp UAV tại " + k);
                    }
                }
                Assert.AreEqual(c.GetProperty("left").GetInt32(), dir.Traps.Count);
            }
        }

        [Test]
        public void VectorJuggSoak()
        {
            foreach (JsonElement c in V("juggSoak").EnumerateArray())
                Assert.That(StreakTable.Soak(c.GetProperty("jugg").GetBoolean(), N(c, "amount")), Is.EqualTo(N(c, "out")).Within(Tol));
        }

        [Test]
        public void VectorKillStreak()
        {
            foreach (JsonElement seq in V("killStreak").EnumerateArray())
            {
                var st = KillStreak.NewStreak();
                foreach (JsonElement step in seq.EnumerateArray())
                {
                    if (step.TryGetProperty("reset", out _))
                        st = KillStreak.ResetLife(st);
                    else
                    {
                        var (ns, callout) = KillStreak.RegisterKill(st, N(step, "at"), I(step.GetProperty("n")));
                        st = ns;
                        AssertCallout(step.GetProperty("callout"), callout);
                    }
                    var sv = step.GetProperty("state");
                    Assert.That(st.Last, Is.EqualTo(N(sv, "last")).Within(Tol));
                    Assert.AreEqual(I(sv.GetProperty("chain")), st.Chain);
                    Assert.AreEqual(I(sv.GetProperty("life")), st.Life);
                }
            }
            foreach (JsonElement c in V("chainCallout").EnumerateArray())
                AssertCallout(c.GetProperty("callout"), KillStreak.ChainCalloutOf(I(c.GetProperty("n"))));
            foreach (JsonElement c in V("lifeCallout").EnumerateArray())
                AssertCallout(c.GetProperty("callout"), KillStreak.LifeCalloutOf(I(c.GetProperty("n"))));
        }

        private static void AssertCallout(JsonElement exp, KillStreak.Callout got)
        {
            if (exp.ValueKind == JsonValueKind.Null)
            {
                Assert.IsNull(got);
                return;
            }
            Assert.IsNotNull(got, "phải có thông báo");
            Assert.AreEqual(S(exp, "title"), got.Title);
            Assert.AreEqual(S(exp, "sub"), got.Sub);
            Assert.AreEqual(I(exp.GetProperty("tier")), got.Tier);
        }

        /// <summary>Đạn của khẩu hàng hiếm trong thùng thính, như WEAPON.get(gun).ammo của TS (vector airdropLoot.ammo).</summary>
        private static string AmmoOf(string gun)
        {
            var ammo = V("airdropLoot").GetProperty("ammo");
            return S(ammo, gun);
        }

        private static PointKind ParseKind(string s) => (PointKind)Enum.Parse(typeof(PointKind), s, true);

        /// <summary>Bản đồ thả thùng: địa hình, chỉ mục khối và cây của Frontier, nửa cạnh 336, không có bãi mìn.</summary>
        private static Airdrop.Map AirdropMap()
        {
            var md = Map.Value;
            return new Airdrop.Map { World = md.Terrain, Index = MapIndex(), Trees = md.Trees, Half = md.Half, Minefield = null };
        }

        // ================================================================== 2. kịch bản

        /// <summary>Bê tông khó vỡ hơn gỗ cùng kích cỡ: 784 so với 196 điểm (cùng cỡ, 2 × 2,5 × 0,2 m, cỡ 1,4).</summary>
        [Test]
        public void Scenario_ConcreteNeedsMoreHitsThanWood()
        {
            int Hits(BoxMat mat)
            {
                var box = new BattleBox { X = 0, Y = 1.25, Z = 0, W = 2, H = 2.5, D = 0.2, Rot = 0, Pitch = 0, Mat = mat, Solid = true, Part = BoxPart.Wall };
                var index = Boxes.BuildIndex(new[] { box });
                var rec = new Recorder();
                var sim = new DestructionSim(rec, index, new[] { -1 }, WarMaps.TerrainOf("frontier"), new List<MapTree>(), null);
                sim.Reset();
                int hits = 0;
                while (!sim.DeadOf(0) && hits < 100)
                {
                    sim.HitBox(0, 60, "p");
                    hits++;
                }
                return hits;
            }
            int wood = Hits(BoxMat.Wood);
            int concrete = Hits(BoxMat.Concrete);
            Assert.AreEqual(4, wood, "gỗ: 196 điểm / 60 = 4 phát");
            Assert.AreEqual(14, concrete, "bê tông: 784 điểm / 60 = 14 phát");
            Assert.Greater(concrete, wood);
        }

        /// <summary>Bỏ đủ 40% diện tích tường thì nhà sập: bỏ một trong bốn tường (25%) chưa sập, bỏ hai (50%) thì sập, mái đổ theo, người trong nhà bị đè 70, đồ dưới sàn rơi xuống mặt đất.</summary>
        [Test]
        public void Scenario_RemovingWallsPastFortyPercentCollapsesBuilding()
        {
            const int bid = 7;
            var boxes = new List<BattleBox>();
            // Bốn tường cùng cỡ (4 × 3 m, 0,2 m dày) quanh một mái và móng.
            for (int k = 0; k < 4; k++)
                boxes.Add(new BattleBox { X = k * 4, Y = 1.5, Z = 0, W = 4, H = 3, D = 0.2, Mat = BoxMat.Wood, Solid = true, Part = BoxPart.Wall });
            boxes.Add(new BattleBox { X = 0, Y = 0.3, Z = 0, W = 16, H = 0.6, D = 4, Mat = BoxMat.Concrete, Solid = true, Part = BoxPart.Base });
            boxes.Add(new BattleBox { X = 0, Y = 3.3, Z = 0, W = 16, H = 0.4, D = 4, Mat = BoxMat.Roof, Solid = true, Part = BoxPart.Roof });
            var building = new[] { bid, bid, bid, bid, bid, bid };
            var index = Boxes.BuildIndex(boxes);
            var rec = new Recorder();
            rec.Ppl.Add(new DestroyPerson { Id = "inside", X = 6, Y = 0.7, Z = 0, Alive = true });
            rec.Ppl.Add(new DestroyPerson { Id = "outside", X = 60, Y = 0.7, Z = 0, Alive = true });
            rec.Items.Add(new GroundItemAt { X = 6, Y = 1.5, Z = 0 });
            // Mặt đất phẳng để kiểm đồ rơi xuống mặt sàn còn lại (sàn móng cao 0,6 m).
            var flat = new WarTerrain((x, z) => 0);
            var sim = new DestructionSim(rec, index, building, flat, new List<MapTree>(), null);
            sim.Reset();

            sim.HitBox(0, 999, "p");
            Assert.AreEqual(0, rec.Collapses.Count, "một tường (25%) chưa sập");
            Assert.IsFalse(sim.DeadOf(5), "mái còn");
            Assert.AreEqual(0, rec.Crushes.Count);

            sim.HitBox(1, 999, "p");
            Assert.AreEqual(1, rec.Collapses.Count, "hai tường (50%) thì sập");
            Assert.IsTrue(sim.DeadOf(5), "mái đổ theo");
            Assert.IsTrue(sim.DeadOf(2) && sim.DeadOf(3), "các tường còn lại đổ theo");
            Assert.IsFalse(sim.DeadOf(4), "móng không đổ");
            CollectionAssert.AreEqual(new[] { "inside" }, rec.Crushes.Select(c => c.Id).ToArray(), "chỉ người trong nhà bị đè");
            Assert.AreEqual(DestructionSim.CollapseDamage, rec.Crushes[0].Amount, 0);
            Assert.That(rec.Items[0].Y, Is.LessThan(1.5), "đồ trên sàn rơi xuống");
            Assert.That(rec.Collapses[0].building, Is.EqualTo(bid));
        }

        /// <summary>Mở khoá đúng ngưỡng: thiếu 1 điểm thì bị từ chối (không trừ điểm, không đặt chờ); đủ thì gọi được, trừ giá và bắt đầu chờ.</summary>
        [Test]
        public void Scenario_StreakUnlocksAtServerThreshold()
        {
            var md = Map.Value;
            var ctx = new StreakContext { Phase = "battle", BattleMode = "war", Half = md.Half };
            var map = AirdropMap();
            // Điểm gọi: chỗ trống cách mình 60 m (thùng thính cũng tìm được chỗ), trong bản đồ.
            (double X, double Z) spot = (0, 0);
            for (double r = 60; r < 200; r += 5)
            {
                bool found = false;
                for (double a = 0; a < Math.PI * 2 && !found; a += 0.2)
                {
                    double x = Math.Cos(a) * r, z = Math.Sin(a) * r;
                    if (Airdrop.Clear(map, x, z)) { spot = (x, z); found = true; }
                }
                if (found) break;
            }
            Assert.That(spot.X * spot.X + spot.Z * spot.Z, Is.GreaterThan(0), "tìm được chỗ trống để gọi");
            foreach (var kind in new[] { StreakKind.Uav, StreakKind.Artillery, StreakKind.Airdrop })
            {
                double cost = StreakTable.Cost(kind);
                var air = new AirdropSim(map, () => 0.5, g => "300");
                var dir = new StreakDirector(map, () => 0.5, air);
                var p = new StreakPlayer { Id = "a", Name = "Na", Team = "red", X = 0, Z = 0, Tp = cost - 1, Alive = true };
                bool locked = dir.Call(p, ctx, kind, 0, spot.X, spot.Z);
                Assert.IsFalse(locked, kind + " chưa đủ điểm");
                Assert.AreEqual(cost - 1, p.Tp, 0, "không trừ điểm");
                Assert.AreEqual(1, dir.Rejected.Count);
                Assert.AreEqual($"Chưa đủ điểm chiến thuật (cần {cost}).", dir.Rejected[0]);
                Assert.AreEqual(0, dir.Ready.Count, "không đặt chờ");

                p.Tp = cost;
                bool ok = dir.Call(p, ctx, kind, 0, spot.X, spot.Z);
                Assert.IsTrue(ok, kind + " đủ điểm thì gọi được");
                Assert.AreEqual(0, p.Tp, 0, "trừ đúng giá");
                string id = kind == StreakKind.Uav ? "uav" : kind == StreakKind.Artillery ? "artillery" : "airdrop";
                Assert.AreEqual(StreakTable.Cooldown(kind) * 1000, dir.Ready["a|" + id], 0, "bắt đầu chờ đúng thời gian");
            }
        }

        /// <summary>Điểm đủ mở UAV: 5 lần hạ gục (5 × 100) đúng bằng giá 500; không phải 4 lần.</summary>
        [Test]
        public void Scenario_FiveKillsUnlockUav()
        {
            var md = Map.Value;
            var ctx = new StreakContext { Phase = "battle", BattleMode = "war", Half = md.Half };
            var air = new AirdropSim(AirdropMap(), () => 0.5, g => "300");
            var dir = new StreakDirector(AirdropMap(), () => 0.5, air);
            var p = new StreakPlayer { Id = "a", Name = "Na", Team = "red", Tp = 0, Alive = true };
            for (int k = 0; k < 4; k++) dir.Earn(p, ctx, PointKind.Kill);
            Assert.IsFalse(dir.Call(p, ctx, StreakKind.Uav, 0), "400 điểm chưa đủ");
            dir.Earn(p, ctx, PointKind.Kill);
            Assert.AreEqual(500, p.Tp, 0);
            Assert.IsTrue(dir.Call(p, ctx, StreakKind.Uav, 0), "500 điểm mở được UAV");
        }

        /// <summary>Thùng thính: mọi thùng nằm trong bản đồ, trên chỗ trống, và thùng chạm đất có đồ đổ ra.</summary>
        [Test]
        public void Scenario_AirdropLandsInsideMap()
        {
            var md = Map.Value;
            var map = AirdropMap();
            var zone = new AirdropZone { X = 0, Z = 0, R = 200, NX = 0, NZ = 0, NR = 120 };
            var rnd = new Random(12345);
            var sim = new AirdropSim(map, () => rnd.NextDouble(), g => "300");
            for (int k = 0; k < 1200; k++) sim.Tick(0.5, "battle", "squad", zone);
            int landed = 0;
            foreach (var c in sim.Crates.Values)
            {
                Assert.That(Math.Abs(c.X), Is.LessThan(md.Half - 8), "thùng trong bản đồ (x)");
                Assert.That(Math.Abs(c.Z), Is.LessThan(md.Half - 8), "thùng trong bản đồ (z)");
                Assert.IsTrue(Airdrop.Clear(map, c.X, c.Z), "chỗ thả là chỗ trống");
                if (c.Landed) landed++;
            }
            Assert.That(sim.Crates.Count, Is.GreaterThan(0), "có thùng được thả");
            Assert.That(landed, Is.GreaterThan(0), "có thùng chạm đất");
            Assert.That(sim.Placed.Count, Is.GreaterThanOrEqualTo(landed * 5), "mỗi thùng chạm đất đổ ra nhiều món");
        }

        // ================================================================== 3. tính tay từ TS

        /// <summary>Công thức độ bền (battle.ts 914–923): gỗ 140, bê tông 560, cỡ 1,4 khi 2 × 2,5 × 0,2 m; khối móng thì 0.</summary>
        [Test]
        public void HandChecked_DurabilityFormula()
        {
            var wood = new BattleBox { W = 2, H = 2.5, D = 0.2, Mat = BoxMat.Wood, Solid = true, Part = BoxPart.Wall };
            Assert.AreEqual(196, Boxes.BoxDurability(wood), "140 × 1,4");
            var concrete = new BattleBox { W = 2, H = 2.5, D = 0.2, Mat = BoxMat.Concrete, Solid = true, Part = BoxPart.Wall };
            Assert.AreEqual(784, Boxes.BoxDurability(concrete), "560 × 1,4");
            var floor = new BattleBox { W = 2, H = 2.5, D = 0.2, Mat = BoxMat.Wood, Solid = true, Part = BoxPart.Floor };
            Assert.AreEqual(0, Boxes.BoxDurability(floor), "sàn không phá được");
            var thick = new BattleBox { W = 2, H = 2.5, D = 1.0, Mat = BoxMat.Wood, Solid = true, Part = BoxPart.Wall };
            Assert.AreEqual(0, Boxes.BoxDurability(thick), "dày quá 0,9 m không phá được");
        }

        /// <summary>Cây (battle.ts 1293–1295): dừa 160 cố định; cây rừng round(200 × lean).</summary>
        [Test]
        public void HandChecked_TreeDurability()
        {
            Assert.AreEqual(160, DestructionSim.TreeDurability(new MapTree { Kind = "palm", Lean = 0.5 }));
            Assert.AreEqual(180, DestructionSim.TreeDurability(new MapTree { Kind = "broadleaf", Lean = 0.9 }));
            Assert.AreEqual(163, DestructionSim.TreeDurability(new MapTree { Kind = "broadleaf", Lean = 0.8125 }), "200 × 0,8125 = 162,5, Math.round lên 163");
        }

        /// <summary>Mức vỡ gửi đi theo bậc (destruction.ts:97, bậc LEVEL_STEP 16 ở dòng 10): gỗ 196 điểm mất 60 (còn 136) thì mức = round((1 − 136/196) × 254) = 78.</summary>
        [Test]
        public void HandChecked_BrokenLevelStep()
        {
            var box = new BattleBox { X = 0, Y = 1.25, Z = 0, W = 2, H = 2.5, D = 0.2, Mat = BoxMat.Wood, Solid = true, Part = BoxPart.Wall };
            var index = Boxes.BuildIndex(new[] { box });
            var sim = new DestructionSim(new Recorder(), index, new[] { -1 }, WarMaps.TerrainOf("frontier"), new List<MapTree>(), null);
            sim.Reset();
            sim.HitBox(0, 60, "p");
            Assert.AreEqual(78, sim.BrokenLevels[0]);
            sim.HitBox(0, 10, "p");
            Assert.AreEqual(78, sim.BrokenLevels[0], "126 điểm → (1 − 126/196) × 254 = 90,7 → 91, chỉ tăng 13 bậc (< 16) nên giữ 78");
        }

        /// <summary>Pháo báo: 5 loạt ở 5, 6,6, 8,2, 9,8, 11,4 giây; tổng 11,4 (artillery 84–90).</summary>
        [Test]
        public void HandChecked_ArtilleryTiming()
        {
            CollectionAssert.AreEqual(new[] { 5.0, 6.6, 8.2, 9.8, 11.4 }, ArtilleryFire.Impacts().Select(v => Math.Round(v, 9)).ToArray());
            Assert.That(ArtilleryFire.Duration(), Is.EqualTo(11.4).Within(Tol));
        }

        /// <summary>Thùng thính (airdrop.ts 9–23): đầu tiên sau 60 giây, sau đó 90–120; tối đa 4; rơi 22 giây từ 110 m.</summary>
        [Test]
        public void HandChecked_AirdropConstants()
        {
            Assert.AreEqual(60, Airdrop.First);
            Assert.AreEqual(90, Airdrop.EveryLo);
            Assert.AreEqual(120, Airdrop.EveryHi);
            Assert.AreEqual(4, Airdrop.Max);
            Assert.AreEqual(110, Airdrop.Height);
            Assert.AreEqual(22, Airdrop.Fall);
            Assert.AreEqual(110, Airdrop.Altitude(0), 0);
            Assert.AreEqual(0, Airdrop.Altitude(1), Tol);
        }

        /// <summary>Thông báo chuỗi (killStreak.ts registerKill 53–71): hạ liên tiếp cách nhau không quá 4 giây là DOUBLE, TRIPLE; quá 4 giây thì chuỗi đứt.</summary>
        [Test]
        public void HandChecked_KillStreakCallouts()
        {
            var st = KillStreak.NewStreak();
            KillStreak.Callout c = null;
            (st, c) = KillStreak.RegisterKill(st, 1000, 1);
            Assert.IsNull(c);
            (st, c) = KillStreak.RegisterKill(st, 2000, 1);
            Assert.AreEqual("DOUBLE KILL", c.Title);
            (st, c) = KillStreak.RegisterKill(st, 5000, 1);
            Assert.AreEqual("TRIPLE KILL", c.Title, "cách 3 giây thì vẫn là chuỗi");
            (st, c) = KillStreak.RegisterKill(st, 20000, 1);
            Assert.IsNull(c, "cách quá 4 giây thì chuỗi liên hoàn đứt, mới 4 mạng trong mạng, chưa có mốc");
        }
    }
}
