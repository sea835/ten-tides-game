using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.Meta;

namespace TenTides.Core.Tests
{
    /// <summary>
    /// Đối chiếu Core/Meta với vector do scripts/unity/vectors/meta.ts sinh ra
    /// (CoreTests~/Vectors/meta.json). Số so sánh với sai số 1e-9, chỉ số / bool /
    /// chuỗi so sánh đúng từng giá trị.
    /// </summary>
    public class MetaTests
    {
        private const double Tol = 1e-9;

        private static JsonElement _root;
        private static List<JsonElement> _cases;

        [OneTimeSetUp]
        public void Load()
        {
            _root = Vectors.Load("meta.json");
            _cases = _root.GetProperty("cases").EnumerateArray().ToList();
        }

        // ------------------------------------------------------------ các nhóm kiểm tra

        [Test]
        public void Constants()
        {
            var k = _root.GetProperty("constants");
            var xa = k.GetProperty("xpAward");
            Assert.That(Xp.Of(XpKind.Kill), Is.EqualTo(Num(xa.GetProperty("kill"))));
            Assert.That(Xp.Of(XpKind.Headshot), Is.EqualTo(Num(xa.GetProperty("headshot"))));
            Assert.That(Xp.Of(XpKind.Capture), Is.EqualTo(Num(xa.GetProperty("capture"))));
            Assert.That(Xp.Of(XpKind.Resupply), Is.EqualTo(Num(xa.GetProperty("resupply"))));
            Assert.That(Xp.Of(XpKind.Repair), Is.EqualTo(Num(xa.GetProperty("repair"))));
            Assert.That(Xp.Of(XpKind.Revive), Is.EqualTo(Num(xa.GetProperty("revive"))));
            Assert.That(Xp.Of(XpKind.ShipDamage), Is.EqualTo(Num(xa.GetProperty("shipDamage"))));
            Assert.That(Xp.Of(XpKind.Sink), Is.EqualTo(Num(xa.GetProperty("sink"))));
            Assert.That(Xp.ShipDamageXpStep, Is.EqualTo(Num(k.GetProperty("shipDamageXpStep"))));
            Assert.That(Ranks.MaxRank, Is.EqualTo(Num(k.GetProperty("maxRank"))));
            var g = k.GetProperty("gacha");
            Assert.That(Gacha.Cost1, Is.EqualTo(Num(g.GetProperty("cost1"))));
            Assert.That(Gacha.Cost10, Is.EqualTo(Num(g.GetProperty("cost10"))));
            Assert.That(Gacha.EpicPity, Is.EqualTo(Num(g.GetProperty("epicPity"))));
            Assert.That(Gacha.LegendaryPity, Is.EqualTo(Num(g.GetProperty("legendaryPity"))));
            var r = k.GetProperty("rarity");
            Assert.That(Rarity.Value[SkinRarity.Common].Weight, Is.EqualTo(Num(r.GetProperty("common").GetProperty("weight"))).Within(Tol));
            Assert.That(Rarity.Value[SkinRarity.Rare].Weight, Is.EqualTo(Num(r.GetProperty("rare").GetProperty("weight"))).Within(Tol));
            Assert.That(Rarity.Value[SkinRarity.Epic].Weight, Is.EqualTo(Num(r.GetProperty("epic").GetProperty("weight"))).Within(Tol));
            Assert.That(Rarity.Value[SkinRarity.Legendary].Weight, Is.EqualTo(Num(r.GetProperty("legendary").GetProperty("weight"))).Within(Tol));
        }

        [Test]
        public void RankOfGroup() => RunGroup("rankOf");
        [Test]
        public void RankProgressGroup() => RunGroup("rankProgress");
        [Test]
        public void RankDefGroup() => RunGroup("rankDef");
        [Test]
        public void XpAwardGroup() => RunGroup("xpAward", "isXpKind");
        [Test]
        public void SkinsGroup() => RunGroup("skinFitsWeapon", "rarityRank", "gachaCost");
        [Test]
        public void UnlockGroup() => RunGroup("isUnlocked", "unlockText");
        [Test]
        public void CardEmblemGroup() => RunGroup("canUseCard", "canUseEmblem");

        [Test]
        public void GachaGroup()
        {
            var draws = _root.GetProperty("draws").EnumerateArray().Select(e => Num(e)).ToList();
            var calls = _root.GetProperty("rollCalls").EnumerateArray().ToList();
            var idx = new int[1];
            int n = 0;
            var failures = new List<string>();
            for (int ci = 0; ci < calls.Count; ci++)
            {
                var c = calls[ci];
                n++;
                string err;
                try
                {
                    err = CheckRollCall(c, draws, idx);
                }
                catch (Exception e)
                {
                    err = "exception " + e.GetType().Name + ": " + e.Message;
                }
                if (err != null) failures.Add($"#{ci}: {err}");
            }
            Assert.That(n, Is.GreaterThan(0), "không có lượt quay nào");
            Assert.That(idx[0], Is.EqualTo(calls.Sum(c => Num(c.GetProperty("count")) * 2)), "số lượt ngẫu nhiên tiêu thụ không khớp");
            Assert.That(failures, Is.Empty, $"{failures.Count}/{n} lượt quay lệch:\n" + string.Join("\n", failures.Take(25)));
            TestContext.WriteLine($"{n} lượt quay khớp (tiêu thụ {idx[0]} giá trị ngẫu nhiên)");
        }

        /// <summary>Mọi case trong file đều thuộc một nhóm trên, không case nào bị bỏ sót.</summary>
        [Test]
        public void EveryCaseIsCovered()
        {
            var known = new HashSet<string>
            {
                "rankOf", "rankProgress", "rankDef", "xpAward", "isXpKind",
                "skinFitsWeapon", "rarityRank", "gachaCost",
                "isUnlocked", "unlockText", "canUseCard", "canUseEmblem",
            };
            var unknown = _cases.Select(c => c.GetProperty("fn").GetString()).Where(f => !known.Contains(f)).Distinct().ToList();
            Assert.That(unknown, Is.Empty);
            Assert.That(_cases.Count, Is.GreaterThan(100));
        }

        // ------------------------------------------------------------ chạy từng case

        private static void RunGroup(params string[] fns)
        {
            var failures = new List<string>();
            int n = 0;
            for (int idx = 0; idx < _cases.Count; idx++)
            {
                var c = _cases[idx];
                string fn = c.GetProperty("fn").GetString();
                if (!fns.Contains(fn)) continue;
                n++;
                string err;
                try
                {
                    err = Check(fn, c);
                }
                catch (Exception e)
                {
                    err = "exception " + e.GetType().Name + ": " + e.Message;
                }
                if (err != null) failures.Add($"#{idx} {fn}: {err}");
            }
            Assert.That(n, Is.GreaterThan(0), "không có case nào cho nhóm này");
            Assert.That(failures, Is.Empty, $"{failures.Count}/{n} case lệch:\n" + string.Join("\n", failures.Take(25)));
            TestContext.WriteLine($"{n} case khớp: {string.Join(", ", fns)}");
        }

        /// <summary>Trả null nếu khớp, ngược lại mô tả chỗ lệch.</summary>
        private static string Check(string fn, JsonElement c)
        {
            var input = c.GetProperty("input");
            var exp = c.GetProperty("expect");
            switch (fn)
            {
                case "rankOf":
                    return IntErr(Ranks.RankOf(Num(input.GetProperty("xp"))), exp.GetProperty("rank"));
                case "rankProgress":
                {
                    var p = Ranks.RankProgressOf(Num(input.GetProperty("xp")));
                    return IntErr(p.Rank, exp.GetProperty("rank"))
                        ?? NumOrNullErr(p.Into, exp.GetProperty("into"))
                        ?? NumOrNullErr(p.Span, exp.GetProperty("span"))
                        ?? NumOrNullErr(p.Ratio, exp.GetProperty("ratio"))
                        ?? IntOrNullErr(p.Next?.Rank, exp.GetProperty("nextRank"));
                }
                case "rankDef":
                {
                    var d = Ranks.RankDefOf(Int(input.GetProperty("rank")));
                    if (exp.ValueKind == JsonValueKind.Null) return d != null ? "mong đợi null nhưng có quân hàm" : null;
                    if (d == null) return "mong đợi quân hàm nhưng trả null";
                    return IntErr(d.Rank, exp.GetProperty("rank"))
                        ?? StrErr(d.Name, exp.GetProperty("name"))
                        ?? StrErr(d.En, exp.GetProperty("en"))
                        ?? StrErr(d.Group.ToString().ToLowerInvariant(), exp.GetProperty("group"))
                        ?? IntErr(d.Stars, exp.GetProperty("stars"))
                        ?? IntErr(d.Chevrons, exp.GetProperty("chevrons"))
                        ?? IntErr(d.Grade, exp.GetProperty("grade"))
                        ?? IntErr(d.Xp, exp.GetProperty("xp"));
                }
                case "xpAward":
                {
                    string kindName = input.GetProperty("kind").GetString();
                    if (!Enum.TryParse<XpKind>(kindName, true, out var kind))
                    {
                        return exp.ValueKind == JsonValueKind.Null ? null : "mong đợi null nhưng có XP";
                    }
                    if (exp.ValueKind == JsonValueKind.Null) return "mong đợi null nhưng có XP";
                    return IntErr(Xp.Of(kind), exp);
                }
                case "isXpKind":
                    return BoolErr(Xp.IsXpKind(input.GetProperty("name").GetString()), exp);
                case "skinFitsWeapon":
                    return BoolErr(Skins.SkinFitsWeapon(input.GetProperty("skinId").GetString(), input.GetProperty("weapon").GetString()), exp);
                case "rarityRank":
                    return IntErr(Rarity.Rank(ParseRarity(input.GetProperty("rarity").GetString())), exp);
                case "gachaCost":
                    return IntErr(Gacha.Cost(Int(input.GetProperty("count"))), exp);
                case "isUnlocked":
                    return BoolErr(Unlock.IsUnlocked(RuleOf(input.GetProperty("rule")), Int(input.GetProperty("rank")), Owned(input.GetProperty("owned"))), exp);
                case "unlockText":
                    return StrErr(Unlock.UnlockText(RuleOf(input.GetProperty("rule"))), exp);
                case "canUseCard":
                    return BoolErr(Unlock.CanUseCard(input.GetProperty("cardId").GetString(), Int(input.GetProperty("rank")), Owned(input.GetProperty("owned"))), exp);
                case "canUseEmblem":
                    return BoolErr(Unlock.CanUseEmblem(input.GetProperty("emblemId").GetString(), Int(input.GetProperty("rank")), Owned(input.GetProperty("owned"))), exp);
                default:
                    return "fn không rõ: " + fn;
            }
        }

        private static string CheckRollCall(JsonElement c, IReadOnlyList<double> draws, int[] idx)
        {
            int count = Int(c.GetProperty("count"));
            var pityIn = PityOf(c.GetProperty("pityIn"));
            var rng = new Func<double>(() => draws[idx[0]++]);
            var out_ = GachaRoll.RollSkins(count, pityIn, rng);
            var expResults = c.GetProperty("results").EnumerateArray().ToList();
            if (out_.Results.Count != expResults.Count) return $"số kết quả {out_.Results.Count} / {expResults.Count}";
            for (int i = 0; i < expResults.Count; i++)
            {
                var e = expResults[i];
                var got = out_.Results[i];
                string err = StrErr(got.SkinId, e.GetProperty("skinId"))
                    ?? StrErr(got.Rarity.ToString().ToLowerInvariant(), e.GetProperty("rarity"));
                if (err != null) return $"kết quả {i}: {err}";
            }
            return PityErr(out_.Pity, c.GetProperty("pityOut"));
        }

        // ------------------------------------------------------------ so sánh

        private static string IntErr(int got, JsonElement exp) =>
            got == exp.GetInt32() ? null : $"got {got} want {exp.GetInt32()}";

        private static string IntOrNullErr(int? got, JsonElement exp)
        {
            if (exp.ValueKind == JsonValueKind.Null) return got.HasValue ? $"got {got} want null" : null;
            return got.HasValue && got.Value == exp.GetInt32() ? null : $"got {got ?? -1} want {exp.GetInt32()}";
        }

        private static string BoolErr(bool got, JsonElement exp) =>
            got == exp.GetBoolean() ? null : $"got {got} want {exp.GetBoolean()}";

        private static string StrErr(string got, JsonElement exp) =>
            got == exp.GetString() ? null : $"got {got} want {exp.GetString()}";

        private static string NumErr(double got, JsonElement exp)
        {
            double want = Num(exp);
            if (double.IsInfinity(want) || double.IsInfinity(got)) return got == want ? null : $"got {got} want {want}";
            return Math.Abs(got - want) <= Tol ? null : $"got {got:R} want {want:R}";
        }

        private static string NumOrNullErr(double got, JsonElement exp)
        {
            if (exp.ValueKind == JsonValueKind.Null) return double.IsNaN(got) ? null : $"got {got} want null";
            return NumErr(got, exp);
        }

        private static string PityErr(PityState got, JsonElement exp) =>
            IntErr(got.SinceEpic, exp.GetProperty("sinceEpic"))
            ?? IntErr(got.SinceLegendary, exp.GetProperty("sinceLegendary"));

        // ------------------------------------------------------------ đọc JSON

        private static double Num(JsonElement e)
        {
            if (e.ValueKind != JsonValueKind.String) return e.GetDouble();
            switch (e.GetString())
            {
                case "Infinity": return double.PositiveInfinity;
                case "-Infinity": return double.NegativeInfinity;
                default: throw new FormatException("số không hợp lệ: " + e.GetString());
            }
        }

        private static int Int(JsonElement e) => e.GetInt32();

        private static SkinRarity ParseRarity(string name)
        {
            try { return (SkinRarity)Enum.Parse(typeof(SkinRarity), name, true); }
            catch { throw new FormatException("SkinRarity không rõ: " + name); }
        }

        private static UnlockRule RuleOf(JsonElement e)
        {
            var kind = e.GetProperty("kind").GetString();
            var rule = new UnlockRule { Kind = kind == "free" ? UnlockKind.Free : kind == "rank" ? UnlockKind.Rank : UnlockKind.Skins };
            if (e.TryGetProperty("rank", out var re)) rule.Rank = re.GetInt32();
            if (e.TryGetProperty("rarity", out var rare)) rule.Rarity = ParseRarity(rare.GetString());
            if (e.TryGetProperty("count", out var ce)) rule.Count = ce.GetInt32();
            return rule;
        }

        private static IReadOnlyList<string> Owned(JsonElement e) =>
            e.EnumerateArray().Select(x => x.GetString()).ToList();

        private static PityState PityOf(JsonElement e) =>
            new PityState { SinceEpic = e.GetProperty("sinceEpic").GetInt32(), SinceLegendary = e.GetProperty("sinceLegendary").GetInt32() };
    }
}
