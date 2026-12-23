using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Hud
{
    /// <summary>W23 hitfx: dấu trúng nảy, dấu hạ gục, banner hạ, chớp/màn mờ khi bị bắn, trúng đồng đội.</summary>
    public class HitFeelHudTests
    {
        [Test]
        public void Hitmarker_PopsThenSettles_KillSpinsAndOvershoots()
        {
            HitmarkerElement.PoseAt(HitmarkerKind.Normal, -1f, out float s0, out _);
            Assert.AreEqual(1f, s0, "chưa biết tuổi: không nảy");
            HitmarkerElement.PoseAt(HitmarkerKind.Headshot, HitFeel.PopPeakAt, out float peak, out float rot);
            Assert.AreEqual(HitFeel.PopPeakScale, peak, 1e-4f);
            Assert.AreEqual(0f, rot, "dấu thường không xoay");
            HitmarkerElement.PoseAt(HitmarkerKind.Normal, 0.2f, out float after, out _);
            Assert.AreEqual(1f, after, 1e-5f);

            HitmarkerElement.PoseAt(HitmarkerKind.Kill, 0.06f, out float kPeak, out _);
            Assert.Greater(kPeak, 1.3f, "hạ gục vọt mạnh hơn dấu thường");
            HitmarkerElement.PoseAt(HitmarkerKind.Kill, 0.01f, out _, out float kRot);
            Assert.Greater(kRot, 20f, "đầu nhịp còn xoay");
        }

        [Test]
        public void Hitmarker_FriendlyIsABlueRing_NotARewardGlyph()
        {
            HitmarkerGlyph f = HitmarkerElement.GlyphFor(HitmarkerKind.Normal, false, friendly: true);
            HitmarkerGlyph n = HitmarkerElement.GlyphFor(HitmarkerKind.Normal, false);
            Assert.IsTrue(f.Ring, "hình khác (vòng) để người mù màu vẫn phân biệt");
            Assert.Less(f.LineWidth, n.LineWidth);
            PaletteColors pal = ColorblindPalette.Current;
            Assert.AreEqual(HitmarkerElement.FriendlyColor, HitmarkerElement.ColorFor(HitmarkerKind.Kill, false, in pal, friendly: true));
            Assert.AreNotEqual(HitmarkerElement.FriendlyColor, HitmarkerElement.ColorFor(HitmarkerKind.Normal, false, in pal, friendly: false));
        }

        private static (GameObject go, HudView view, HudModel model) NewHud(System.Func<double> clock)
        {
            var go = new GameObject("HitFeelHudTest");
            var view = go.AddComponent<HudView>();
            view.KillFeelClock = clock;
            var model = new HudModel();
            view.BindRoot(new VisualElement { name = "hud-root" }, model);
            return (go, view, model);
        }

        [Test]
        public void KillBanner_ShowsVictimAndHeadshotStrip_ChainsAndExpires()
        {
            double now = 10.0;
            var (go, view, model) = NewHud(() => now);
            try
            {
                view.Refresh(); // nạp trạng thái đầu
                Assert.IsFalse(view.KillBannerVisible);

                model.PushKill(new KillfeedEntry { SequenceId = 1, KillerName = "Tôi", VictimName = "Địch A", WeaponLabel = "AWM", IsHeadshot = true, IsLocalInvolved = true });
                model.TriggerHitmarker(HitmarkerKind.Kill, 0);
                model.Skulls.Register(true);
                view.Refresh();
                Assert.IsTrue(view.KillBannerVisible);
                Assert.AreEqual("Địch A", view.KillBannerName);
                Assert.IsTrue(view.KillBannerHeadshot, "dải headshot riêng");
                Assert.AreEqual(1, view.KillBannerChain);

                // Mạng thứ hai trong 4 s: chuỗi ×2, banner làm lại.
                now += 1.0;
                model.TickTimers(1.0f);
                view.Refresh(); // dấu trúng cũ đã tắt: lần trúng sau là "nhảy lên" thật
                model.PushKill(new KillfeedEntry { SequenceId = 2, KillerName = "Tôi", VictimName = "Địch B", WeaponLabel = "AK", IsHeadshot = false, IsLocalInvolved = true });
                model.TriggerHitmarker(HitmarkerKind.Kill, 0);
                model.Skulls.Register(false);
                view.Refresh();
                Assert.AreEqual(2, view.KillBannerChain);
                Assert.AreEqual("Địch B", view.KillBannerName);
                Assert.IsFalse(view.KillBannerHeadshot);

                for (int i = 0; i < 13; i++)
                {
                    now += 0.1;
                    model.TickTimers(0.1f);
                    view.Refresh();
                }

                Assert.IsFalse(view.KillBannerVisible, "banner ngắn: hết sau ~1,15 s");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void KillBanner_NotShownForFriendlyHitOrOrdinaryHit()
        {
            double now = 5.0;
            var (go, view, model) = NewHud(() => now);
            try
            {
                view.Refresh();
                model.TriggerHitmarker(HitmarkerKind.Normal, 30);
                view.Refresh();
                Assert.IsFalse(view.KillBannerVisible);

                now += 0.1;
                model.TickTimers(0.1f);
                view.Refresh();
                view.HitFriendly = true;
                model.TriggerHitmarker(HitmarkerKind.Kill, 0);
                view.Refresh();
                Assert.IsFalse(view.KillBannerVisible, "bắn chết đồng đội không có banner thưởng");
                model.TickTimers(0.5f);
                now += 0.5;
                view.Refresh();
                Assert.IsFalse(view.HitFriendly, "cờ đồng đội tự về false khi dấu trúng tắt");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HurtShock_HeadFlashesWhite80msThenVeilFadesOver1To2s_BodyIsSmaller_AndRepeatsAreLimited()
        {
            double now = 10.0;
            var (go, view, model) = NewHud(() => now);
            try
            {
                view.Refresh();
                model.Hurts.Add(0f, 70f); // sát thương cỡ đầu
                view.Refresh();
                Assert.Greater(view.HurtFlashLevel, 0.4f, "chớp đầu mạnh");
                Assert.Greater(view.HurtVeilLevel, 0.2f, "màn mờ bắt đầu");

                now += 0.1;
                model.TickTimers(0.1f);
                view.Refresh();
                Assert.AreEqual(0f, view.HurtFlashLevel, "80 ms là hết chớp");
                Assert.Greater(view.HurtVeilLevel, 0f);

                // 0,3 s sau: cú đầu thứ hai bị chặn nhịp → chỉ còn cú thân nhỏ.
                now += 0.2;
                model.TickTimers(0.2f);
                model.Hurts.Add(1f, 70f);
                view.Refresh();
                Assert.Greater(view.HurtFlashLevel, 0f);
                Assert.Less(view.HurtFlashLevel, 0.2f, "không giật đầu liên tục");

                for (int i = 0; i < 25; i++)
                {
                    now += 0.1;
                    model.TickTimers(0.1f);
                    view.Refresh();
                }

                Assert.AreEqual(0f, view.HurtVeilLevel, "màn mờ phai hết sau ≤ 2 s");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HurtShock_LightBodyHit_NoVeil()
        {
            double now = 3.0;
            var (go, view, model) = NewHud(() => now);
            try
            {
                view.Refresh();
                model.Hurts.Add(0f, 12f);
                view.Refresh();
                Assert.Greater(view.HurtFlashLevel, 0f);
                Assert.AreEqual(0f, view.HurtVeilLevel, "đạn nhẹ không làm mờ màn hình");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
