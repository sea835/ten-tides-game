// Đối chiếu Core/MapGen (C#) với bản TS: RNG/subSeed khớp từng bit; rải cây/cỏ/mìn/đồ vặt của 7 bản đồ chiến trường và
// đảo bằng độ cao giải tích (TS heightAt, xem TerrainTests), so với vector mapgen.json (scripts/unity/vectors/mapgen.ts).
// Test yêu cầu ≥ 99% phần tử khớp trong 0,05 m và số lượng lệch ≤ 1%, báo tỉ lệ khớp thực tế qua TestContext.WriteLine.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;

namespace TenTides.Core.Tests
{
    public class MapGenTests
    {
        /// <summary>Ngưỡng: tỉ lệ phần tử khớp tối thiểu, và tỉ lệ lệch số lượng tối đa.</summary>
        private const double MinMatch = 0.99;
        private const double MaxCountDiff = 0.01;
        /// <summary>Khoảng cách coi là khớp (m).</summary>
        private const double Tol = 0.05;

        private static JsonElement _vectors;
        private static bool _loaded;

        private static JsonElement Vec()
        {
            if (!_loaded)
            {
                _vectors = Vectors.Load("mapgen.json");
                _loaded = true;
            }
            return _vectors;
        }

        private static string MapsDir([CallerFilePath] string self = "")
        {
            var candidates = new List<string> { Path.Combine(Path.GetDirectoryName(self)!, "..", "Assets", "StreamingAssets", "Maps") };
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
                candidates.Add(Path.Combine(d.FullName, "apps", "unity", "Assets", "StreamingAssets", "Maps"));
            foreach (var c in candidates)
                if (Directory.Exists(c)) return Path.GetFullPath(c);
            throw new DirectoryNotFoundException("Không thấy Assets/StreamingAssets/Maps");
        }

        // ---------------------------------------------------------------- RNG

        [Test]
        public void NextFloat_MatchesTs()
        {
            int n = 0;
            foreach (var c in Vec().GetProperty("rng").GetProperty("next").EnumerateArray())
            {
                uint state = c.GetProperty("seed").GetUInt32();
                int k = 0;
                foreach (var v in c.GetProperty("next").EnumerateArray())
                {
                    double got = MapRand.NextFloat(state, out uint next);
                    Assert.AreEqual(v.GetDouble(), got, 0.0, $"seed {state}, lần {k}");
                    state = next;
                    k++;
                }
                n++;
            }
            Assert.That(n, Is.GreaterThanOrEqualTo(40));
            TestContext.WriteLine($"nextFloat: {n} seed × 8 giá trị khớp.");
        }

        [Test]
        public void Rand_IntAndShuffle_MatchTs()
        {
            int n = 0;
            foreach (var c in Vec().GetProperty("rng").GetProperty("rand").EnumerateArray())
            {
                uint seed = c.GetProperty("seed").GetUInt32();
                var ints = new Rand(seed);
                int[] want = { 0, 0, 0, 0 };
                int i = 0;
                foreach (var v in c.GetProperty("ints").EnumerateArray()) want[i++] = v.GetInt32();
                Assert.AreEqual(want[0], ints.Int(2, 5), $"seed {seed}");
                Assert.AreEqual(want[1], ints.Int(2, 5), $"seed {seed}");
                Assert.AreEqual(want[2], ints.Int(0, 100), $"seed {seed}");
                Assert.AreEqual(want[3], ints.Int(-3, 3), $"seed {seed}");

                // TS: sau bốn lần gọi int, cùng luồng đó mới xáo.
                var shuffled = ints.Shuffle(new[] { 0, 1, 2, 3, 4, 5, 6, 7 });
                int j = 0;
                foreach (var v in c.GetProperty("shuffle").EnumerateArray())
                {
                    Assert.AreEqual(v.GetInt32(), shuffled[j], $"seed {seed}, shuffle vị trí {j}");
                    j++;
                }
                n++;
            }
            TestContext.WriteLine($"makeRand int/shuffle: {n} seed khớp.");
        }

        [Test]
        public void SubSeed_MatchesTs()
        {
            int n = 0;
            foreach (var c in Vec().GetProperty("rng").GetProperty("subSeed").EnumerateArray())
            {
                uint seed = c.GetProperty("seed").GetUInt32();
                string label = c.GetProperty("label").GetString()!;
                Assert.AreEqual(c.GetProperty("value").GetUInt32(), MapRand.SubSeed(seed, label), $"subSeed({seed}, \"{label}\")");
                n++;
            }
            Assert.That(n, Is.GreaterThanOrEqualTo(100));
            TestContext.WriteLine($"subSeed: {n} trường hợp khớp.");
        }

        // ---------------------------------------------------------------- hình học cố định

        [Test]
        public void SitesAndEmplacements_MatchTs()
        {
            foreach (var m in Vec().GetProperty("maps").EnumerateObject())
            {
                var sites = m.Value.GetProperty("sites");
                Site[] csSites = m.Name == "island" ? IslandMap.Sites : WarMaps.SitesOf(m.Name);
                int i = 0;
                foreach (var s in sites.EnumerateArray())
                {
                    Assert.AreEqual(s[0].GetString(), csSites[i].Id, $"{m.Name} khu {i}: id");
                    Assert.AreEqual(s[1].GetDouble(), csSites[i].X, 0.0, $"{m.Name} {csSites[i].Id}: x");
                    Assert.AreEqual(s[2].GetDouble(), csSites[i].Z, 0.0, $"{m.Name} {csSites[i].Id}: z");
                    Assert.AreEqual(s[3].GetDouble(), csSites[i].Rx, 0.0, $"{m.Name} {csSites[i].Id}: rx");
                    Assert.AreEqual(s[4].GetDouble(), csSites[i].Rz, 0.0, $"{m.Name} {csSites[i].Id}: rz");
                    Assert.AreEqual(s[5].GetDouble(), csSites[i].Rot, 0.0, $"{m.Name} {csSites[i].Id}: rot");
                    i++;
                }
                Assert.AreEqual(sites.GetArrayLength(), csSites.Length, $"{m.Name}: số khu");

                if (m.Name == "island") continue;
                var emp = WarMaps.EmplacementsOf(m.Name);
                var tsEmp = m.Value.GetProperty("emplacements").EnumerateArray();
                int k = 0;
                foreach (var e in tsEmp)
                {
                    Assert.AreEqual(e[0].GetString(), emp[k].Kind, $"{m.Name} ổ {k}: loại");
                    Assert.AreEqual(e[1].GetDouble(), emp[k].X, 0.0, $"{m.Name} ổ {k}: x");
                    Assert.AreEqual(e[2].GetDouble(), emp[k].Z, 0.0, $"{m.Name} ổ {k}: z");
                    Assert.AreEqual(e[3].GetDouble(), emp[k].RotY, 0.0, $"{m.Name} ổ {k}: rotY");
                    k++;
                }
                Assert.AreEqual(emp.Length, k, $"{m.Name}: số ổ súng");
            }
        }

        // ---------------------------------------------------------------- rải

        public static IEnumerable<TestCaseData> ScatterCases()
        {
            var v = Vec();
            foreach (var m in v.GetProperty("maps").EnumerateObject())
                foreach (var s in v.GetProperty("seeds").EnumerateArray())
                    yield return new TestCaseData(m.Name, s.GetUInt32()).SetName($"Scatter({m.Name}, {s.GetUInt32()})");
        }

        [TestCaseSource(nameof(ScatterCases))]
        public void Scatter_MatchesTs(string mapId, uint seed)
        {
            var tsSeed = Vec().GetProperty("maps").GetProperty(mapId).GetProperty("seeds").GetProperty(seed.ToString());
            ScatterResult cs;
            if (mapId == "island")
            {
                cs = IslandMap.Scatter(seed, LoadIslandLayout(Vec().GetProperty("maps").GetProperty("island")));
            }
            else
            {
                cs = WarMaps.Scatter(mapId, seed, LoadPlacements(mapId));
            }

            var report = new List<string>();
            bool ok = true;
            ok &= CheckTrees(mapId, seed, tsSeed.GetProperty("trees"), tsSeed.GetProperty("palms").GetInt32(), cs, report);
            ok &= CheckGrass(mapId, seed, tsSeed.GetProperty("tallGrass"), cs, report);
            ok &= CheckClutter(mapId, seed, tsSeed.GetProperty("clutter"), cs, report);
            ok &= CheckMines(mapId, seed, tsSeed.GetProperty("mines"), cs, report);
            foreach (var line in report) TestContext.WriteLine(line);
            Assert.That(ok, Is.True, string.Join("\n", report.FindAll(r => r.StartsWith("FAIL"))));
        }

        // ---------------------------------------------------------------- nạp dữ liệu

        private static MapLayout LoadPlacements(string mapId)
        {
            var dir = Path.Combine(MapsDir(), mapId + "_1");
            var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "placements.json"))).RootElement;
            var layout = new MapLayout();
            foreach (var e in doc.GetProperty("boxes").EnumerateArray())
            {
                var b = new BattleBox
                {
                    X = e.GetProperty("x").GetDouble(), Y = e.GetProperty("y").GetDouble(), Z = e.GetProperty("z").GetDouble(),
                    W = e.GetProperty("w").GetDouble(), H = e.GetProperty("h").GetDouble(), D = e.GetProperty("d").GetDouble(),
                    Rot = e.GetProperty("rot").GetDouble(), Pitch = e.GetProperty("pitch").GetDouble(),
                    Mat = Enum.Parse<BoxMat>(e.GetProperty("mat").GetString()!, true),
                    Solid = e.GetProperty("solid").GetBoolean(),
                };
                string prop = e.TryGetProperty("prop", out var p) ? p.GetString() : null;
                layout.Boxes.Add(new LayoutBox { Box = b, Prop = prop });
            }
            foreach (var e in doc.GetProperty("flags").EnumerateArray()) layout.Flags.Add(new Pt(e.GetProperty("x").GetDouble(), e.GetProperty("z").GetDouble()));
            foreach (var e in doc.GetProperty("loot").EnumerateArray()) layout.Loot.Add(new Pt(e.GetProperty("x").GetDouble(), e.GetProperty("z").GetDouble()));
            foreach (var e in doc.GetProperty("supplies").EnumerateArray()) layout.Supplies.Add(new Pt(e.GetProperty("x").GetDouble(), e.GetProperty("z").GetDouble()));
            return layout;
        }

        private static MapLayout LoadIslandLayout(JsonElement tsMap)
        {
            var layout = new MapLayout();
            foreach (var e in tsMap.GetProperty("boxes").EnumerateArray())
            {
                var b = new BattleBox
                {
                    X = e[0].GetDouble(), Y = e[1].GetDouble(), Z = e[2].GetDouble(), W = e[3].GetDouble(), H = e[4].GetDouble(), D = e[5].GetDouble(),
                    Rot = e[6].GetDouble(), Pitch = e[7].GetDouble(), Mat = Enum.Parse<BoxMat>(e[8].GetString()!, true), Solid = e[9].GetInt32() == 1,
                };
                layout.Boxes.Add(new LayoutBox { Box = b, Prop = e[10].ValueKind == JsonValueKind.String ? e[10].GetString() : null });
            }
            foreach (var e in tsMap.GetProperty("loot").EnumerateArray()) layout.Loot.Add(new Pt(e[0].GetDouble(), e[1].GetDouble()));
            return layout;
        }

        // ---------------------------------------------------------------- so khớp

        /// <summary>
        /// Ghép một-một tham lam: mỗi phần tử TS lấy phần tử C# chưa dùng gần nhất trong Tol (cùng loại nếu có).
        /// aligned: đếm theo thứ tự chỉ số (chẩn đoán: nếu một phần tử lệch làm dịch cả dãy sau nó thì con số này tụt).
        /// </summary>
        private static int MatchCount(IReadOnlyList<Pt> ts, IReadOnlyList<Pt> cs, IReadOnlyList<string> tsKind, IReadOnlyList<string> csKind, out int aligned)
        {
            var used = new bool[cs.Count];
            int matched = 0;
            for (int i = 0; i < ts.Count; i++)
            {
                int best = -1;
                double bestD = Tol;
                for (int j = 0; j < cs.Count; j++)
                {
                    if (used[j] || (tsKind != null && tsKind[i] != csKind[j])) continue;
                    double d = Math.Sqrt(Sqr(ts[i].X - cs[j].X) + Sqr(ts[i].Z - cs[j].Z));
                    if (d <= bestD) { bestD = d; best = j; }
                }
                if (best >= 0)
                {
                    used[best] = true;
                    matched++;
                }
            }
            aligned = 0;
            for (int i = 0; i < Math.Min(ts.Count, cs.Count); i++)
                if (Math.Sqrt(Sqr(ts[i].X - cs[i].X) + Sqr(ts[i].Z - cs[i].Z)) <= Tol && (tsKind == null || tsKind[i] == csKind[i])) aligned++;
            return matched;
        }

        private static double Sqr(double v) => v * v;

        private static bool Verdict(string mapId, uint seed, string name, int tsCount, int csCount, int matched, int aligned, List<string> report)
        {
            double rate = tsCount == 0 ? 1 : (double)matched / tsCount;
            double countDiff = tsCount == 0 ? csCount : Math.Abs(csCount - tsCount) / (double)tsCount;
            bool pass = rate >= MinMatch && countDiff <= MaxCountDiff;
            report.Add($"{(pass ? "ok  " : "FAIL")} {mapId} seed {seed} {name}: khớp {matched}/{tsCount} ({rate:P2}), C# {csCount}, lệch số {countDiff:P2}, căn theo thứ tự {aligned}/{tsCount}");
            return pass;
        }

        private static bool CheckTrees(string mapId, uint seed, JsonElement ts, int tsPalms, ScatterResult cs, List<string> report)
        {
            var tsPts = new List<Pt>();
            var tsKinds = new List<string>();
            foreach (var t in ts.EnumerateArray())
            {
                tsPts.Add(new Pt(t[2].GetDouble(), t[3].GetDouble()));
                tsKinds.Add(t[1].GetString());
            }
            var csPts = cs.Trees.ConvertAll(t => new Pt(t.X, t.Z));
            var csKinds = cs.Trees.ConvertAll(t => t.Kind);
            int matched = MatchCount(tsPts, csPts, tsKinds, csKinds, out int aligned);
            bool pass = Verdict(mapId, seed, "trees", tsPts.Count, csPts.Count, matched, aligned, report);
            int palms = cs.Palms.Count;
            bool palmOk = Math.Abs(palms - tsPalms) <= MaxCountDiff * tsPalms;
            report.Add($"{(palmOk ? "ok  " : "FAIL")} {mapId} seed {seed} palms: C# {palms}, TS {tsPalms}");
            return pass && palmOk;
        }

        private static bool CheckGrass(string mapId, uint seed, JsonElement ts, ScatterResult cs, List<string> report)
        {
            var tsPts = new List<Pt>();
            foreach (var g in ts.EnumerateArray()) tsPts.Add(new Pt(g[0].GetDouble(), g[1].GetDouble()));
            var csPts = cs.TallGrass.ConvertAll(g => new Pt(g.X, g.Z));
            int matched = MatchCount(tsPts, csPts, null, null, out int aligned);
            return Verdict(mapId, seed, "tallGrass", tsPts.Count, csPts.Count, matched, aligned, report);
        }

        private static bool CheckClutter(string mapId, uint seed, JsonElement ts, ScatterResult cs, List<string> report)
        {
            // TS: [prop, x, y, z, yaw, tilt, scale].
            var tsPts = new List<Pt>();
            var tsKinds = new List<string>();
            foreach (var c in ts.EnumerateArray())
            {
                tsPts.Add(new Pt(c[1].GetDouble(), c[3].GetDouble()));
                tsKinds.Add(c[0].GetString());
            }
            var csPts = cs.Clutter.ConvertAll(c => new Pt(c.X, c.Z));
            var csKinds = cs.Clutter.ConvertAll(c => c.Prop);
            int matched = MatchCount(tsPts, csPts, tsKinds, csKinds, out int aligned);
            return Verdict(mapId, seed, "clutter", tsPts.Count, csPts.Count, matched, aligned, report);
        }

        private static bool CheckMines(string mapId, uint seed, JsonElement ts, ScatterResult cs, List<string> report)
        {
            var tsPts = new List<Pt>();
            foreach (var m in ts.EnumerateArray()) tsPts.Add(new Pt(m[0].GetDouble(), m[1].GetDouble()));
            int matched = MatchCount(tsPts, cs.Mines, null, null, out int aligned);
            return Verdict(mapId, seed, "mines", tsPts.Count, cs.Mines.Count, matched, aligned, report);
        }
    }
}
