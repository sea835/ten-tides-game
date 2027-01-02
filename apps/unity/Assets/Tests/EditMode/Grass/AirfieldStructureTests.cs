using System.Linq;
using NUnit.Framework;
using TenTides.Map;
using TenTides.Map.Airfield;
using UnityEngine;

namespace TenTides.Tests.EditMode.Grass
{
    public sealed class AirfieldStructureTests
    {
        private static AirfieldStructure Find(LoadedMap map, string name) =>
            map.Root.GetComponentsInChildren<AirfieldStructure>(true).First(s => s.name.Contains(name));

        [Test]
        public void Buildings_ReplacePlainBoxes_AndDropBrokenParts()
        {
            using (LoadedMap map = MapLoader.Load("dienbien"))
            {
                Assert.AreEqual(7, map.Root.GetComponentsInChildren<AirfieldStructure>(true).Length);
                AirfieldStructure hangar = Find(map, "Hangar");
                Assert.AreEqual(25, hangar.OwnedBoxes.Count);
                int whole = hangar.VisibleTriangles;
                int[] half = hangar.OwnedBoxes.Take(12).ToArray();

                foreach (int i in half) map.SetPropVisible(i, false);
                hangar.Flush();
                Assert.Less(hangar.VisibleTriangles, whole);

                foreach (int i in half) map.SetPropVisible(i, true);
                hangar.Flush();
                Assert.AreEqual(whole, hangar.VisibleTriangles);
            }
        }

        [Test]
        public void FuelTank_TurnsIntoWreck_WhenTopBreaks_AndBack()
        {
            using (LoadedMap map = MapLoader.Load("dienbien"))
            {
                AirfieldStructure tank = Find(map, "FuelTank");
                int top = tank.TankTopBoxes.First();
                Assert.IsFalse(tank.ShowsWreck);
                map.SetPropVisible(top, false);
                tank.Flush();
                Assert.IsTrue(tank.ShowsWreck);
                map.SetPropVisible(top, true);
                tank.Flush();
                Assert.IsFalse(tank.ShowsWreck);
            }
        }
    }
}
