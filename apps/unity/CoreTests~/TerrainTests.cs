// Đối chiếu độ cao giải tích C# (WarMaps.TerrainOf, IslandMap.SiteHeight, NavalMap.Height) với heightAt của TS tại các
// điểm cố định trong Vectors/terrain.json (scripts/unity/vectors/mapgen.ts). Ngưỡng 1e-9 m: float64, chỉ sai khác libm.
using System;
using System.Collections.Generic;
using System.Text.Json;
using NUnit.Framework;
using TenTides.Core.MapGen;

namespace TenTides.Core.Tests
{
    public class TerrainTests
    {
        private const double Tol = 1e-9;

        private static readonly string[] MapIds =
        {
            "frontier", "dienbien", "normandy", "verdun", "stalingrad", "alamein", "phadin", "island", "naval",
        };

        private static JsonElement _maps;
        private static bool _loaded;

        private static JsonElement Maps()
        {
            if (!_loaded)
            {
                _maps = Vectors.Load("terrain.json").GetProperty("maps");
                _loaded = true;
            }
            return _maps;
        }

        /// <summary>Hàm độ cao C# của một bản đồ (giải tích, không đọc height.r16).</summary>
        private static Func<double, double, double> HeightOf(string mapId)
        {
            switch (mapId)
            {
                case "island": return IslandMap.SiteHeight;
                case "naval": return NavalMap.Height;
                default: return WarMaps.TerrainOf(mapId).HeightAt;
            }
        }

        public static IEnumerable<TestCaseData> MapCases()
        {
            foreach (var id in MapIds) yield return new TestCaseData(id).SetName($"Height({id})");
        }

        [TestCaseSource(nameof(MapCases))]
        public void Height_MatchesTs(string mapId)
        {
            var height = HeightOf(mapId);
            int count = 0;
            double worst = 0;
            string worstAt = "";
            foreach (var p in Maps().GetProperty(mapId).GetProperty("points").EnumerateArray())
            {
                double x = p[0].GetDouble(), z = p[1].GetDouble(), ts = p[2].GetDouble();
                double err = Math.Abs(height(x, z) - ts);
                if (err > worst)
                {
                    worst = err;
                    worstAt = $"({x:R}, {z:R}) TS {ts:R}";
                }
                count++;
            }
            TestContext.WriteLine($"{mapId}: {count} điểm, sai số lớn nhất {worst:E2} m tại {worstAt}");
            Assert.That(worst, Is.LessThanOrEqualTo(Tol), $"{mapId}: sai số {worst:E2} m > {Tol:E0} m tại {worstAt}");
        }
    }
}
