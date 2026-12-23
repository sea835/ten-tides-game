using NUnit.Framework;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Tests.EditMode.Hud
{
    /// <summary>B-GUN-6: bóng mép ống ngắm lệch theo mắt và hơi thở (nín thở / cạn hơi).</summary>
    public class ScopeShadowTests
    {
        private const float Radius = 380f;
        private const float Base = 43f;

        // ---------------------------------------------------------------- bóng mép

        [Test]
        public void ShadowOffset_Centered_IsZero_AndRingIsEven()
        {
            Vector2 o = ScopeMath.ShadowOffset(Vector2.zero, Vector2.zero, Radius);
            Assert.AreEqual(Vector2.zero, o);
            float right = ScopeMath.ShadowThickness(o, Base, Vector2.right);
            float left = ScopeMath.ShadowThickness(o, Base, Vector2.left);
            float up = ScopeMath.ShadowThickness(o, Base, Vector2.up);
            Assert.AreEqual(Base, right, 1e-4f);
            Assert.AreEqual(Base, left, 1e-4f);
            Assert.AreEqual(Base, up, 1e-4f);
        }

        [Test]
        public void ShadowOffset_EyeRight_RightEdgeThicker_LeftEdgeLighter()
        {
            Vector2 o = ScopeMath.ShadowOffset(new Vector2(20f, 0f), Vector2.zero, Radius);
            Assert.Greater(o.x, 0f);
            Assert.AreEqual(0f, o.y, 1e-4f);
            Assert.Greater(ScopeMath.ShadowThickness(o, Base, Vector2.right), Base, "mép phải tối dày hơn");
            Assert.Less(ScopeMath.ShadowThickness(o, Base, Vector2.left), Base, "mép trái sáng hơn");
        }

        [Test]
        public void ShadowOffset_Mirror_LeftEyeFlipsSides()
        {
            Vector2 r = ScopeMath.ShadowOffset(new Vector2(12f, -7f), Vector2.zero, Radius);
            Vector2 l = ScopeMath.ShadowOffset(new Vector2(-12f, 7f), Vector2.zero, Radius);
            Assert.AreEqual(-r.x, l.x, 1e-4f);
            Assert.AreEqual(-r.y, l.y, 1e-4f);
        }

        [Test]
        public void ShadowOffset_ClampedToThirtyFivePercentOfRadius()
        {
            Vector2 o = ScopeMath.ShadowOffset(new Vector2(5000f, 0f), new Vector2(0f, 900f), Radius);
            Assert.LessOrEqual(o.magnitude, Radius * ScopeMath.ShadowMaxFrac + 1e-3f);
            Assert.AreEqual(Radius * ScopeMath.ShadowMaxFrac, o.magnitude, 1e-2f, "lệch quá thì bão hoà đúng ngưỡng");
        }

        [Test]
        public void ShadowThickness_FarSide_NeverNegative_AndFullyLitWhenOffsetExceedsBand()
        {
            Vector2 o = new Vector2(Base * 2f, 0f);
            Assert.AreEqual(0f, ScopeMath.ShadowThickness(o, Base, Vector2.left), 1e-4f);
        }

        [Test]
        public void ShadowRingShift_InnermostRingMovesByFullOffset_OppositeDirection()
        {
            Vector2 o = new Vector2(30f, -10f);
            Vector2 inner = ScopeMath.ShadowRingShift(o, 13, 14);
            Assert.AreEqual(-o.x, inner.x, 1e-4f);
            Assert.AreEqual(-o.y, inner.y, 1e-4f);
            Assert.Less(ScopeMath.ShadowRingShift(o, 0, 14).magnitude, inner.magnitude, "vành ngoài dịch ít hơn vành trong");
            Assert.AreEqual(Vector2.zero, ScopeMath.ShadowRingShift(Vector2.zero, 7, 14));
        }

        // ---------------------------------------------------------------- hơi thở (đã bỏ 2026-12-23)

        [Test]
        public void Breath_Removed_HoldingTheKeyNeverSteadiesOrExhausts_RingAndShadowAreUntouched()
        {
            var b = new ScopeBreath();
            for (int i = 0; i < 60 * 8; i++) b.Step(1f / 60f, true, true);
            Assert.IsFalse(b.Holding);
            Assert.IsFalse(b.Exhausted);
            Assert.AreEqual(1f, b.SwayK, 1e-6f);
            Assert.AreEqual(1f, b.Level, 1e-6f);

            Vector2 p = new Vector2(7f, -3f);
            Assert.AreEqual(p, ScopeMath.RingOffset(p, b, 1080f), "vành kính chỉ còn thị sai");
            Assert.AreEqual(Vector2.zero, ScopeMath.ShadowDrift(b, Radius), "bóng mép không trôi theo hơi thở");
        }

        [Test]
        public void ScopeState_StepBreath_IgnoresTheKey()
        {
            var s = new ScopeState { Active = true, AdsT = 1f };
            s.StepBreath(0.5f, true);
            Assert.IsFalse(s.Breath.Holding);
            Assert.AreEqual(1f, s.Breath.SwayK);
            Assert.AreEqual(0f, s.Breath.HeldAmount);
        }

        // ---------------------------------------------------------------- phần tử ống

        [Test]
        public void ScopeElement_Centered_HasNoShadowOffset_ThenEyeRightShiftsRight()
        {
            var el = new ScopeElement();
            var s = new ScopeState { Active = true, AdsT = 1f, Zoom = 8f, Reticle = ScopeReticleKind.Mil, CameraFovDeg = 9f };
            el.Apply(s, true, Vector2.zero, 1920f, 1080f);
            Assert.AreEqual(Vector2.zero, el.ShadowOffsetPx);

            el.Apply(s, true, new Vector2(18f, 0f), 1920f, 1080f);
            Assert.Greater(el.ShadowOffsetPx.x, 10f);
            Assert.AreEqual(0f, el.ShadowOffsetPx.y, 1e-3f);

            float radius = ScopeMath.EyeRadiusVmin(8f) * 10.8f;
            el.Apply(s, true, new Vector2(900f, 0f), 1920f, 1080f);
            Assert.LessOrEqual(el.ShadowOffsetPx.magnitude, radius * ScopeMath.ShadowMaxFrac + 1e-2f);
        }

        [Test]
        public void ScopeElement_HoldingTheKeyLongNeverShiftsTheShadow()
        {
            var el = new ScopeElement();
            var s = new ScopeState { Active = true, AdsT = 1f, Zoom = 4f, Reticle = ScopeReticleKind.Cross, CameraFovDeg = 18f };
            for (int i = 0; i < 60 * 8; i++) s.StepBreath(1f / 60f, true);
            el.Apply(s, true, Vector2.zero, 1920f, 1080f);
            Assert.AreEqual(Vector2.zero, el.ShadowOffsetPx, "không còn cạn hơi làm bóng mép lệch");
        }
    }
}
