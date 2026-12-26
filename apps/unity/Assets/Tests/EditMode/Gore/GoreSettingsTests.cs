using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.Settings;
using TenTides.Weapons.Impacts;
using UnityEngine;

namespace TenTides.Tests.EditMode.Gore
{
    public sealed class GoreSettingsTests
    {
        [Test]
        public void BloodReduced_DefaultsOff_AndRoundTripsThroughPrefs()
        {
            const string key = "tt.test.gore";
            GameSettingsData before = GameSettings.Current;
            try
            {
                GameSettingsData d = GameSettingsData.CreateDefault();
                Assert.IsFalse(d.bloodReduced);
                d.bloodReduced = true;
                Assert.AreNotEqual(GameSettingsData.CreateDefault(), d);
                PlayerPrefs.SetString(key, JsonUtility.ToJson(d));
                Assert.IsTrue(GameSettings.LoadFromPrefs(key).bloodReduced);
            }
            finally
            {
                PlayerPrefs.DeleteKey(key);
                GameSettings.Set(before, save: false, applyToEngine: false);
            }
        }

        [Test]
        public void Atlas_HasTransparentBorderAndOpaquePixels()
        {
            Color32[] px = GoreAssets.BuildPixels(GoreShape.Puddle, dry: false);
            int tile = GoreAssets.TileOf(GoreShape.Puddle), n = GoreAssets.Grid * tile;
            Assert.AreEqual(n * n, px.Length);
            Assert.AreEqual(0, px[0].a);
            Assert.Greater(px[(tile / 2) * n + tile / 2].a, 200);
        }
    }
}
