using NUnit.Framework;
using TenTides.Localization;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Tests.EditMode.Access
{
    /// <summary>Phụ đề âm thanh, chỉ báo hướng và cổng SoundCaptionBus (U4-ACCESS).</summary>
    public class SoundCaptionsTests
    {
        private static readonly Vector3 Ahead = new Vector3(0f, 0f, 30f);

        [TearDown]
        public void TearDown()
        {
            SoundCaptionBus.CaptionsEnabled = false;
            SoundCaptionBus.DirectionEnabled = false;
            SoundCaptionBus.Reset();
        }

        [Test]
        public void Queue_KeepsAtMostFourLines_AndNewHigherPriorityReplacesTheLowest()
        {
            var c = new SoundCaptions();
            c.Report(SoundCaptionKind.Footsteps, Ahead, 30f, 0.0);
            c.Report(SoundCaptionKind.GunshotFar, Ahead, 90f, 0.1);
            c.Report(SoundCaptionKind.Vehicle, Ahead, 40f, 0.2);
            c.Report(SoundCaptionKind.Helicopter, Ahead, 80f, 0.3);
            Assert.AreEqual(SoundCaptions.MaxLines, c.Lines.Count);

            Assert.IsTrue(c.Report(SoundCaptionKind.BulletWhiz, Ahead, 3f, 0.4));
            Assert.AreEqual(SoundCaptions.MaxLines, c.Lines.Count, "không vượt 4 dòng");
            foreach (CaptionLine l in c.Lines) Assert.AreNotEqual(SoundCaptionKind.Footsteps, l.Kind, "bước chân (thấp nhất) bị thay");
        }

        [Test]
        public void Queue_SameKindWithinMergeWindow_BecomesCount()
        {
            var c = new SoundCaptions();
            c.Report(SoundCaptionKind.Explosion, Ahead, 30f, 10.0);
            c.Report(SoundCaptionKind.Explosion, Ahead, 28f, 11.0);
            c.Report(SoundCaptionKind.Explosion, Ahead, 25f, 12.4);
            Assert.AreEqual(1, c.Lines.Count);
            Assert.AreEqual(3, c.Lines[0].Count);
            Assert.AreEqual(25f, c.Lines[0].Distance, 1e-4f, "giữ vị trí lần báo cuối");
            StringAssert.Contains("×3", SoundCaptionText.Format(c.Lines[0]));
        }

        [Test]
        public void Queue_SameKindAfterMergeWindow_IsANewLine()
        {
            var c = new SoundCaptions();
            c.Report(SoundCaptionKind.Footsteps, Ahead, 10f, 0.0);
            c.Report(SoundCaptionKind.Footsteps, Ahead, 10f, SoundCaptions.MergeWindow + 0.1);
            Assert.AreEqual(2, c.Lines.Count);
            Assert.AreEqual(1, c.Lines[0].Count);
            Assert.AreEqual(1, c.Lines[1].Count);
        }

        [Test]
        public void Line_ExpiresAfterTwoAndAHalfSeconds_AndMergeRefreshesIt()
        {
            var c = new SoundCaptions();
            c.Report(SoundCaptionKind.GunshotNear, Ahead, 20f, 0.0);
            c.Update(2.4);
            Assert.AreEqual(1, c.Lines.Count, "chưa tới 2,5 s");
            c.Update(2.5);
            Assert.AreEqual(0, c.Lines.Count, "hết hạn đúng 2,5 s");

            c.Report(SoundCaptionKind.GunshotNear, Ahead, 20f, 10.0);
            c.Report(SoundCaptionKind.GunshotNear, Ahead, 20f, 11.4); // gộp: sống thêm 2,5 s kể từ lần báo cuối
            c.Update(13.5);
            Assert.AreEqual(1, c.Lines.Count);
            c.Update(13.9);
            Assert.AreEqual(0, c.Lines.Count);
        }

        [Test]
        public void Priority_ExplosionBeatsNearGunshotBeatsFootsteps()
        {
            Assert.Greater(SoundCaptions.Priority(SoundCaptionKind.Explosion), SoundCaptions.Priority(SoundCaptionKind.GunshotNear));
            Assert.Greater(SoundCaptions.Priority(SoundCaptionKind.GunshotNear), SoundCaptions.Priority(SoundCaptionKind.Footsteps));
            Assert.Greater(SoundCaptions.Priority(SoundCaptionKind.GunshotNear), SoundCaptions.Priority(SoundCaptionKind.GunshotFar));

            var c = new SoundCaptions();
            for (int i = 0; i < 4; i++) c.Report(SoundCaptionKind.Footsteps, Ahead, 5f + i, i * 2.0); // bốn dòng cách nhau 2 s: không gộp
            Assert.AreEqual(4, c.Lines.Count);
            Assert.IsTrue(c.Report(SoundCaptionKind.Explosion, Ahead, 40f, 7.0));
            Assert.AreEqual(SoundCaptionKind.Explosion, c.Lines[c.Lines.Count - 1].Kind);
            Assert.AreEqual(4, c.Lines.Count);
        }

        [Test]
        public void Priority_LowerThanEveryLine_IsDropped_WhenFull()
        {
            var c = new SoundCaptions();
            c.Report(SoundCaptionKind.Explosion, Ahead, 10f, 0.0);
            c.Report(SoundCaptionKind.GunshotNear, Ahead, 10f, 0.1);
            c.Report(SoundCaptionKind.Flashbang, Ahead, 10f, 0.2);
            c.Report(SoundCaptionKind.MortarWhistle, Ahead, 10f, 0.3);
            Assert.IsFalse(c.Report(SoundCaptionKind.Footsteps, Ahead, 10f, 0.4));
            Assert.AreEqual(4, c.Lines.Count);
            foreach (CaptionLine l in c.Lines) Assert.AreNotEqual(SoundCaptionKind.Footsteps, l.Kind);
        }

        [Test]
        public void Gunshot_IsNearUnderSixtyMeters_AndFarBeyond()
        {
            Assert.AreEqual(SoundCaptionKind.GunshotNear, SoundCaptions.Resolve(SoundCaptionKind.Gunshot, 59.9f));
            Assert.AreEqual(SoundCaptionKind.GunshotFar, SoundCaptions.Resolve(SoundCaptionKind.Gunshot, 60f));
            Assert.AreEqual(SoundCaptionKind.GunshotSuppressed, SoundCaptions.Resolve(SoundCaptionKind.GunshotSuppressed, 5f), "giảm thanh giữ nguyên");

            var c = new SoundCaptions();
            c.Report(SoundCaptionKind.Gunshot, Ahead, 20f, 0.0);
            c.Report(SoundCaptionKind.Gunshot, Ahead, 200f, 0.0);
            Assert.AreEqual(2, c.Lines.Count);
            Assert.AreEqual(SoundCaptionKind.GunshotNear, c.Lines[0].Kind);
            Assert.AreEqual(SoundCaptionKind.GunshotFar, c.Lines[1].Kind);
        }

        [Test]
        public void Disabled_ProducesNoLines_AndDisablingClearsExisting()
        {
            var c = new SoundCaptions { Enabled = false };
            Assert.IsFalse(c.Report(SoundCaptionKind.Explosion, Ahead, 10f, 0.0));
            Assert.AreEqual(0, c.Lines.Count);

            c.Enabled = true;
            c.Report(SoundCaptionKind.Explosion, Ahead, 10f, 0.0);
            Assert.AreEqual(1, c.Lines.Count);
            c.Enabled = false;
            Assert.AreEqual(0, c.Lines.Count);
        }

        [Test]
        public void Bus_WhenBothFeaturesOff_ReportsNothing_AndWhenOnMeasuresDistanceFromListener()
        {
            double t = 5.0;
            SoundCaptionBus.Clock = () => t;
            SoundCaptionBus.SetListener(new Vector3(100f, 0f, 100f), 0f);
            SoundCaptionBus.Report(SoundCaptionKind.Explosion, new Vector3(100f, 0f, 150f));
            Assert.AreEqual(0, SoundCaptionBus.Captions.Lines.Count);
            Assert.AreEqual(0, SoundCaptionBus.Direction.ActivePings);

            SoundCaptionBus.CaptionsEnabled = true;
            SoundCaptionBus.DirectionEnabled = true;
            SoundCaptionBus.Report(SoundCaptionKind.Gunshot, new Vector3(100f, 0f, 150f));
            Assert.AreEqual(1, SoundCaptionBus.Captions.Lines.Count);
            Assert.AreEqual(50f, SoundCaptionBus.Captions.Lines[0].Distance, 1e-3f);
            Assert.AreEqual(SoundCaptionKind.GunshotNear, SoundCaptionBus.Captions.Lines[0].Kind, "50 m < 60 m");
            Assert.AreEqual(1, SoundCaptionBus.Direction.ActivePings);
        }

        [Test]
        public void Text_FallsBackToTheRightLanguage_AndShowsDistance()
        {
            string prev = Loc.Language;
            try
            {
                Assert.AreEqual("Tiếng nổ", SoundCaptionText.Fallback(SoundCaptionKind.Explosion, Loc.Vi));
                Assert.AreEqual("Explosion", SoundCaptionText.Fallback(SoundCaptionKind.Explosion, Loc.En));
                Assert.AreEqual("hud.air.title", SoundCaptionText.KeyOf(SoundCaptionKind.Helicopter), "trực thăng dùng lại khoá có sẵn");
                var line = new CaptionLine { Kind = SoundCaptionKind.GunshotNear, Count = 1, Distance = 44.6f };
                Loc.SetLanguage(Loc.En, persist: false);
                StringAssert.Contains("45 m", SoundCaptionText.Format(line));
                StringAssert.DoesNotContain("×", SoundCaptionText.Format(line), "một lần thì không có ×N");
            }
            finally
            {
                Loc.SetLanguage(prev, persist: false);
            }
        }

        // ---------------------------------------------------------------- hướng

        [TestCase(0f, 0)]
        [TestCase(90f, 6)]
        [TestCase(180f, 4)]
        [TestCase(270f, 2)]
        public void Direction_SourceAtWorldNorth_IsRelativeToCameraYaw(float yaw, int expected)
        {
            // Nguồn ở +Z (0°). Nhìn 0° thì ở trước; nhìn 90° (về +X) thì ở bên trái; nhìn 180° thì sau lưng; nhìn 270° thì bên phải.
            Assert.AreEqual(expected, SoundDirection.Sector(0f, 30f, yaw));
        }

        [Test]
        public void Direction_EightSectorsAroundTheListener_AtYawZero()
        {
            // Nguồn đặt ở tám hướng la bàn quanh người nghe, nhìn về +Z.
            Assert.AreEqual(0, SoundDirection.Sector(0f, 10f, 0f), "trước");
            Assert.AreEqual(1, SoundDirection.Sector(10f, 10f, 0f), "trước-phải");
            Assert.AreEqual(2, SoundDirection.Sector(10f, 0f, 0f), "phải");
            Assert.AreEqual(3, SoundDirection.Sector(10f, -10f, 0f), "sau-phải");
            Assert.AreEqual(4, SoundDirection.Sector(0f, -10f, 0f), "sau");
            Assert.AreEqual(5, SoundDirection.Sector(-10f, -10f, 0f), "sau-trái");
            Assert.AreEqual(6, SoundDirection.Sector(-10f, 0f, 0f), "trái");
            Assert.AreEqual(7, SoundDirection.Sector(-10f, 10f, 0f), "trước-trái");
        }

        [Test]
        public void Direction_SourceBehindTheListener_IsSectorFour_WhateverTheYaw()
        {
            foreach (float yaw in new[] { 0f, 33f, 90f, 200f, 359f })
            {
                float rad = (yaw + 180f) * Mathf.Deg2Rad; // thẳng sau lưng
                Assert.AreEqual(4, SoundDirection.Sector(Mathf.Sin(rad) * 20f, Mathf.Cos(rad) * 20f, yaw), "yaw " + yaw);
            }
        }

        [Test]
        public void Indicator_LightsTheRightSector_StrongerWhenNear_AndFadesOut()
        {
            var ind = new SoundDirectionIndicator();
            var sectors = new float[SoundDirection.SectorCount];
            ind.Report(new Vector3(10f, 0f, 0f), 10f, 0.0); // bên phải, gần
            Assert.IsTrue(ind.Sample(0.0, Vector3.zero, 0f, sectors));
            Assert.Greater(sectors[2], 0.9f);
            for (int i = 0; i < sectors.Length; i++) if (i != 2) Assert.AreEqual(0f, sectors[i], 1e-6f);

            float early = sectors[2];
            ind.Sample(0.7, Vector3.zero, 0f, sectors);
            Assert.Less(sectors[2], early, "mờ dần theo tuổi");

            Assert.IsFalse(ind.Sample(SoundDirectionIndicator.PingLife + 0.01, Vector3.zero, 0f, sectors));
            Assert.AreEqual(0, ind.ActivePings, "vệt hết hạn bị bỏ");

            Assert.Greater(SoundDirection.DistanceStrength(10f), SoundDirection.DistanceStrength(120f));
            Assert.GreaterOrEqual(SoundDirection.DistanceStrength(1000f), 0.25f);
        }

        [Test]
        public void Indicator_FollowsCameraTurn_AndDisabledShowsNothing()
        {
            var ind = new SoundDirectionIndicator();
            var s = new float[SoundDirection.SectorCount];
            ind.Report(new Vector3(0f, 0f, 20f), 20f, 0.0);
            ind.Sample(0.0, Vector3.zero, 90f, s); // quay sang +X: nguồn ở +Z thành bên trái
            Assert.Greater(s[6], 0f);
            Assert.AreEqual(0f, s[0], 1e-6f);

            var off = new SoundDirectionIndicator { Enabled = false };
            off.Report(new Vector3(0f, 0f, 20f), 20f, 0.0);
            Assert.AreEqual(0, off.ActivePings);
            Assert.IsFalse(off.Sample(0.0, Vector3.zero, 0f, s));
        }
    }
}
