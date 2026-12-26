using NUnit.Framework;
using TenTides.Game;
using TenTides.Map;
using TenTides.Net.Schema;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    public class FrontFlagTests
    {
        [Test]
        public void LockedFlag_IsMarkedOnHud_AndShowsNoCaptureBar()
        {
            var state = new IslandState();
            state.flags.Add("A", new TenTides.Net.Schema.FlagState { name = "A", r = 15, open = false, opensIn = 5 });
            var model = new HudModel();

            HudBinder.FillFlags(model, state, new PlayerState { alive = true });

            Assert.IsTrue(model.Flags[0].Locked);
            Assert.AreEqual(5, model.Flags[0].OpensIn);
            Assert.IsFalse(model.Capture.Active);
        }

        [Test]
        public void SetFlagOpen_LowersBannerAndHidesMarker()
        {
            var flag = new GameObject("A");
            var banner = new GameObject("Banner");
            var marker = new GameObject("OpenMarker");
            banner.transform.SetParent(flag.transform, false);
            marker.transform.SetParent(flag.transform, false);
            try
            {
                MapLoader.SetFlagOpen(flag.transform, false);
                Assert.Less(banner.transform.localPosition.y, 3f);
                Assert.IsFalse(marker.activeSelf);

                MapLoader.SetFlagOpen(flag.transform, true);
                Assert.Greater(banner.transform.localPosition.y, 5f);
                Assert.IsTrue(marker.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(flag);
            }
        }
    }
}
