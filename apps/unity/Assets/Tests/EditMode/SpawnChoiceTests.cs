using NUnit.Framework;
using TenTides.Core.Protocol;
using TenTides.Game;

namespace TenTides.Tests.EditMode
{
    public sealed class SpawnChoiceTests
    {
        private static SpawnOptionsMessage.OptionsItem Item(string at, string why = "") =>
            new SpawnOptionsMessage.OptionsItem { at = at, why = why };

        private static SpawnOptionsMessage Options() => new SpawnOptionsMessage
        {
            pick = "C",
            options = new[] { Item("hq"), Item("mate", "fire"), Item("B", "contested"), Item("C") },
        };

        [Test]
        public void DefaultsToServerPick_KeepsChoiceOnlyWhileOpen()
        {
            Assert.AreEqual("C", MatchRules.EffectiveSpawn(Options(), ""));
            Assert.AreEqual("hq", MatchRules.EffectiveSpawn(Options(), "hq"));
            Assert.AreEqual("C", MatchRules.EffectiveSpawn(Options(), "B"));
            Assert.AreEqual("hq", MatchRules.EffectiveSpawn(null, "B"));
        }

        [Test]
        public void ArrowKeysSkipClosedSpawns_AndWrap()
        {
            Assert.AreEqual("C", MatchRules.CycleSpawn(Options(), "hq", 1));
            Assert.AreEqual("hq", MatchRules.CycleSpawn(Options(), "C", 1));
            Assert.AreEqual("C", MatchRules.CycleSpawn(Options(), "hq", -1));
        }

        [Test]
        public void EveryServerReasonHasText()
        {
            foreach (string why in new[] { "owner", "contested", "enemy", "fire", "none", "blocked" })
                Assert.IsNotEmpty(MatchRules.SpawnWhyText(why), why);
            Assert.IsEmpty(MatchRules.SpawnWhyText(""));
        }
    }
}
