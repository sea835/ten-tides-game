using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Game;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Tests.EditMode.Hud
{
    /// <summary>Áp chế, mũi tên hướng bị bắn, đầu lâu hạ gục: phần thuần (không cần cảnh).</summary>
    public class HudEffectsTests
    {
        [SetUp]
        public void SetUp() => SuppressionBus.Clear();

        // ---------------------------------------------------------------- áp chế

        [Test]
        public void Suppression_DecaysAsExpMinus3Point2T_LikeWeb()
        {
            var s = new SuppressionState();
            s.Add(0.55f);
            Assert.AreEqual(0.55f, s.Amount, 1e-6f);
            // Web: amount *= exp(−dt·3.2) mỗi khung; ghép 10 khung 0,1 s ra cùng kết quả exp(−3,2·t).
            for (int i = 0; i < 10; i++) s.Tick(0.1f);
            Assert.AreEqual(0.55f * Mathf.Exp(-3.2f), s.Amount, 1e-4f);
        }

        [Test]
        public void Suppression_StepIsCappedAtTenthOfASecond()
        {
            var a = new SuppressionState();
            var b = new SuppressionState();
            a.Add(0.8f);
            b.Add(0.8f);
            a.Tick(5f); // khung treo 5 s chỉ tính 0,1 s như web: Math.min(0.1, dt)
            b.Tick(0.1f);
            Assert.AreEqual(b.Amount, a.Amount, 1e-6f);
        }

        [Test]
        public void Suppression_ClampsToOne_AndSnapsToZeroBelowFloor()
        {
            var s = new SuppressionState();
            s.Add(0.8f);
            s.Add(0.8f);
            Assert.AreEqual(1f, s.Amount, 1e-6f);
            s.Amount = 0.009f;
            s.Tick(0.016f);
            Assert.AreEqual(0f, s.Amount);
            Assert.IsFalse(s.Visible);
        }

        [Test]
        public void Suppression_OpacityIsQuantizedAndCappedLikeWeb()
        {
            var s = new SuppressionState { Amount = 0.55f };
            // round(0,55·50)/50 = 0,56; opacity = min(1, 0,56·1,2)
            Assert.AreEqual(0.56f * 1.2f, s.Opacity, 1e-5f);
            s.Amount = 1f;
            Assert.AreEqual(1f, s.Opacity, 1e-6f);
            s.Amount = 0.004f;
            Assert.IsFalse(s.Visible);
        }

        [Test]
        public void Suppression_DelayedAddWaitsForTheCrack()
        {
            var s = new SuppressionState();
            s.AddDelayed(0.55f, 0.2f);
            Assert.AreEqual(0f, s.Amount);
            s.Tick(0.1f);
            Assert.AreEqual(0f, s.Amount, 1e-6f);
            s.Tick(0.1f);
            Assert.Greater(s.Amount, 0.3f);
            Assert.IsFalse(s.HasPending);
        }

        [Test]
        public void SuppressionBus_OnlyUnderOneMeterSuppresses()
        {
            SuppressionBus.NotifyWhiz(2.5f);
            SuppressionBus.NotifyWhiz(1.0f);
            Assert.AreEqual(0, SuppressionBus.PendingCount, "sượt từ 1 m trở ra chỉ rít, không áp chế (vùng 'whiz')");
            SuppressionBus.NotifyWhiz(0.4f);
            Assert.AreEqual(1, SuppressionBus.PendingCount);

            var s = new SuppressionState();
            SuppressionBus.Drain(s);
            Assert.AreEqual(SuppressionState.SnapAmount, s.Amount, 1e-6f);
            Assert.AreEqual(0, SuppressionBus.PendingCount);
        }

        [Test]
        public void SuppressionBus_CrackDelayIsHonoured()
        {
            SuppressionBus.NotifyWhiz(0.2f, crackDelaySec: 0.25f);
            var s = new SuppressionState();
            SuppressionBus.Drain(s);
            Assert.AreEqual(0f, s.Amount, 1e-6f);
            Assert.IsTrue(s.HasPending);
        }

        [Test]
        public void HudModel_TickTimersTicksSuppressionHurtsAndSkulls()
        {
            var m = new HudModel();
            m.Suppression.Add(0.55f);
            m.Hurts.Add(0f, 10f);
            m.Skulls.Register(head: true);
            m.TickTimers(0.1f);
            Assert.Less(m.Suppression.Amount, 0.55f);
            Assert.AreEqual(0.1f, m.Hurts.Marks[0].Age, 1e-6f);
            Assert.AreEqual(0.1f, m.Skulls.Skulls[0].Age, 1e-6f);
        }

        [Test]
        public void HurtMark_CarriesServerHeadFlag_AndExplicitFlagBeatsTheDamageGuess()
        {
            var m = new HudModel();
            m.Hurts.Add(0f, 90f); // server không gửi cờ
            m.Hurts.Add(0f, 90f, false); // server nói thân dù sát thương lớn
            m.Hurts.Add(0f, 10f, true); // server nói đầu dù sát thương nhỏ (mũ đỡ)
            Assert.IsNull(m.Hurts.Marks[0].Head);
            Assert.IsTrue(TenTides.Core.Combat.HurtFeel.IsHeadHit(90f, false, m.Hurts.Marks[0].Head));
            Assert.IsFalse(TenTides.Core.Combat.HurtFeel.IsHeadHit(90f, false, m.Hurts.Marks[1].Head));
            Assert.IsTrue(TenTides.Core.Combat.HurtFeel.IsHeadHit(10f, true, m.Hurts.Marks[2].Head));
        }

        // ---------------------------------------------------------------- hướng bị bắn

        [Test]
        public void Hurt_AngleOfMatchesWebAtan2()
        {
            // atan2(h.x − x, h.z − z)
            Assert.AreEqual(Mathf.PI * 0.5f, HurtTracker.AngleOf(10, 0, 0, 0), 1e-5f);
            Assert.AreEqual(0f, HurtTracker.AngleOf(0, 5, 0, 0), 1e-5f);
            Assert.AreEqual(Mathf.PI, Mathf.Abs(HurtTracker.AngleOf(0, -5, 0, 0)), 1e-5f);
        }

        [Test]
        public void Hurt_ArrowPointsAtShooterRelativeToLook()
        {
            // Yaw Unity 0 (CompassYawRad 0) nhìn về +z web; bên phải Unity (+x Unity) là −x web.
            float ahead = HurtTracker.AngleOf(0, 10, 0, 0);
            float right = HurtTracker.AngleOf(-10, 0, 0, 0);
            float behind = HurtTracker.AngleOf(0, -10, 0, 0);
            float left = HurtTracker.AngleOf(10, 0, 0, 0);
            Assert.AreEqual(0f, Wrap(HurtTracker.ScreenRotationDeg(ahead, 0f)), 0.01f);
            Assert.AreEqual(90f, Wrap(HurtTracker.ScreenRotationDeg(right, 0f)), 0.01f);
            Assert.AreEqual(180f, Mathf.Abs(Wrap(HurtTracker.ScreenRotationDeg(behind, 0f))), 0.01f);
            Assert.AreEqual(-90f, Wrap(HurtTracker.ScreenRotationDeg(left, 0f)), 0.01f);
        }

        [Test]
        public void Hurt_ArrowFollowsMouseTurn()
        {
            // Quay phải 90° (yaw Unity +90°, CompassYawRad = −π/2, nhìn về −x web): kẻ bắn cũ ở +z giờ nằm bên trái.
            float ahead = HurtTracker.AngleOf(0, 10, 0, 0);
            float rot = Wrap(HurtTracker.ScreenRotationDeg(ahead, HudBinder.CompassYawRad(90f)));
            Assert.AreEqual(-90f, rot, 0.01f);
        }

        [Test]
        public void Minimap_ArrowTipPointsWhereThePlayerLooks()
        {
            // Bản đồ: x màn hình = x web, y màn hình (hướng xuống) = z web; đỉnh mũi tên vẽ ở (0, −1) rồi xoay.
            foreach (float yawDeg in new[] { 0f, 90f, -45f, 180f })
            {
                float c = HudBinder.CompassYawRad(yawDeg);
                float a = MinimapElement.ArrowAngleRad(c);
                var tip = new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                Vector3 fwd = Quaternion.Euler(0f, yawDeg, 0f) * Vector3.forward; // Unity
                var fwdWeb = new Vector2(-fwd.x, fwd.z);
                Assert.AreEqual(fwdWeb.x, tip.x, 1e-4f, $"yaw {yawDeg}");
                Assert.AreEqual(fwdWeb.y, tip.y, 1e-4f, $"yaw {yawDeg}");
            }
        }

        [Test]
        public void Hurt_MarksFadeLinearlyAndExpireAt1Point4Seconds()
        {
            var t = new HurtTracker();
            t.Add(0f, 12f);
            Assert.AreEqual(1f, HurtTracker.ArrowOpacity(0f), 1e-6f);
            Assert.AreEqual(0.5f, HurtTracker.ArrowOpacity(0.7f), 1e-5f);
            t.Tick(1.0f);
            Assert.AreEqual(1, t.Marks.Count);
            t.Tick(0.45f);
            Assert.AreEqual(0, t.Marks.Count);
        }

        [Test]
        public void Hurt_FlashLasts160msOnly()
        {
            var t = new HurtTracker();
            t.Add(0f, 5f);
            Assert.AreEqual(1f, t.FlashOpacity, 1e-6f);
            t.Tick(0.08f);
            Assert.AreEqual(0.5f, t.FlashOpacity, 1e-4f);
            t.Tick(0.1f);
            Assert.AreEqual(0f, t.FlashOpacity, 1e-6f);
            Assert.AreEqual(1, t.Marks.Count, "mũi tên còn, chỉ quầng đỏ tắt");
        }

        [Test]
        public void Hurt_KeepsAtMostEightMarks()
        {
            var t = new HurtTracker();
            for (int i = 0; i < 20; i++) t.Add(i, 1f);
            Assert.AreEqual(HurtTracker.MaxMarks, t.Marks.Count);
            Assert.AreEqual(12f, t.Marks[0].Angle, 1e-6f, "mục cũ nhất bị bỏ trước");
        }

        private static float Wrap(float deg)
        {
            deg %= 360f;
            if (deg > 180f) deg -= 360f;
            if (deg < -180f) deg += 360f;
            return deg;
        }

        // ---------------------------------------------------------------- đầu lâu hạ gục

        [Test]
        public void Skulls_ThreeKillsInARowStackUpAndKeepHeadFlag()
        {
            var k = new KillSkullTracker();
            k.Register(head: false);
            k.Tick(0.5f);
            k.Register(head: true);
            k.Tick(0.5f);
            k.Register(head: false);
            Assert.AreEqual(3, k.Skulls.Count);
            Assert.IsFalse(k.Skulls[0].Head);
            Assert.IsTrue(k.Skulls[1].Head);
            Assert.IsFalse(k.Skulls[2].Head);
            Assert.AreEqual(0f, k.SinceLast, 1e-6f, "hạ tiếp thì dãy ở lại thêm 1,6 s");
        }

        [Test]
        public void Skulls_StartFreshAfterTheSequenceExpired()
        {
            var k = new KillSkullTracker();
            k.Register(head: true);
            k.Register(head: true);
            k.Tick(KillSkullTracker.SkullSeconds + 0.01f);
            Assert.AreEqual(0, k.Skulls.Count);
            k.Register(head: false);
            Assert.AreEqual(1, k.Skulls.Count);
        }

        [Test]
        public void Skulls_CapAtFive_AndCrewCountsLives()
        {
            var k = new KillSkullTracker();
            for (int i = 0; i < 9; i++) k.Register(false);
            Assert.AreEqual(KillSkullTracker.MaxSkulls, k.Skulls.Count);

            var v = new KillSkullTracker();
            v.Register(false, crew: 3);
            Assert.AreEqual(3, v.Skulls.Count, "xe nổ chết 3 người = 3 đầu lâu");
            v.Register(false, crew: 0);
            Assert.AreEqual(3, v.Skulls.Count, "xe trống (crew 0) không tính mạng");
        }

        [Test]
        public void Skulls_GroupFadesOutBetween78And100PercentOfDuration()
        {
            var k = new KillSkullTracker();
            k.Register(true);
            k.Tick(KillSkullTracker.SkullSeconds * 0.5f);
            Assert.AreEqual(1f, k.GroupOpacity, 1e-6f);
            k.Tick(KillSkullTracker.SkullSeconds * 0.39f); // 89%
            Assert.AreEqual(0.5f, k.GroupOpacity, 0.02f);
        }

        [Test]
        public void Skulls_PopAnimationOvershootsThenSettles()
        {
            KillSkullTracker.PopFrame(0f, out float o0, out float y0, out float s0);
            Assert.AreEqual(0f, o0, 1e-5f);
            Assert.AreEqual(6f, y0, 1e-4f);
            Assert.AreEqual(0.3f, s0, 1e-4f);
            KillSkullTracker.PopFrame(0.26f * 0.6f, out float o1, out _, out float s1);
            Assert.AreEqual(1f, o1, 1e-4f);
            Assert.AreEqual(1.22f, s1, 1e-3f);
            KillSkullTracker.PopFrame(0.5f, out float o2, out float y2, out float s2);
            Assert.AreEqual(1f, o2, 1e-5f);
            Assert.AreEqual(0f, y2, 1e-4f);
            Assert.AreEqual(1f, s2, 1e-4f);
        }

        // ---------------------------------------------------------------- phần tử vẽ

        [Test]
        public void Overlays_ReactToModelState()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            var overlays = new HudOverlays();
            overlays.Attach(root);
            var m = new HudModel();

            overlays.Update(m, 0.016f, 1920f, 1080f);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, overlays.Suppression.style.display.value);
            Assert.IsFalse(overlays.Scope.IsShown);
            Assert.AreEqual(0, overlays.Skulls.VisibleCount);

            m.Suppression.Add(0.55f);
            m.Hurts.Add(0f, 20f);
            m.Skulls.Register(true);
            overlays.Update(m, 0.016f, 1920f, 1080f);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, overlays.Suppression.style.display.value);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, overlays.HurtFlash.style.display.value);
            Assert.AreEqual(1, overlays.HurtArrows.MarkCount);
            Assert.AreEqual(1, overlays.Skulls.VisibleCount);

            // Gục: mọi lớp tắt.
            m.IsAlive = false;
            overlays.Update(m, 0.016f, 1920f, 1080f);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, overlays.Suppression.style.display.value);
            Assert.AreEqual(0, overlays.HurtArrows.MarkCount);
        }

        [Test]
        public void Overlays_AreInsertedBelowTheExistingHudAndBuyMenuOnTop()
        {
            var root = new UnityEngine.UIElements.VisualElement();
            var existing = new UnityEngine.UIElements.VisualElement { name = "compass" };
            root.Add(existing);
            var overlays = new HudOverlays();
            overlays.Attach(root);
            Assert.AreSame(overlays.Scope, root.hierarchy[0], "ống ngắm dưới cùng để không che bản đồ nhỏ, đạn");
            Assert.AreSame(existing, root.hierarchy[root.hierarchy.childCount - 2]);
            Assert.AreSame(overlays.Buy, root.hierarchy[root.hierarchy.childCount - 1], "cửa hàng trên cùng");
        }
    }
}
