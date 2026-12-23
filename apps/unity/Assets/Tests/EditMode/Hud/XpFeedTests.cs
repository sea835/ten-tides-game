using System;
using NUnit.Framework;
using TenTides.Core.Meta;
using TenTides.Localization;
using TenTides.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Hud
{
    /// <summary>Dòng "+100 XP · Hạ gục" và "Lên quân hàm …!" giữa màn hình (port XpFeed của web).</summary>
    public class XpFeedTests
    {
        private static string Text(XpFeedLine l) => HudView.XpAmountText(l.Amount) + " · " + HudView.XpKindLabel(l.Kind);

        private static void InEnglish(Action a)
        {
            string prev = Loc.Language;
            Loc.SetLanguage(Loc.En, persist: false);
            try { a(); }
            finally { Loc.SetLanguage(prev, persist: false); }
        }

        [Test]
        public void OneMessage_GivesOneLine_Vietnamese()
        {
            var f = new XpFeedState();
            f.Add("kill", 100, 3, 10.0);
            Assert.AreEqual(1, f.Lines.Count);
            Assert.AreEqual("+100 XP · Hạ gục", Text(f.Lines[0]));
            Assert.AreEqual("+150 XP · Hạ gục bằng phát vào đầu", HudView.XpAmountText(150) + " · " + HudView.XpKindLabel("headshot"));
            Assert.AreEqual("Bắn trúng tàu địch", HudView.XpKindLabel("shipDamage"), "kind chữ hoa lẫn thường vẫn ra đúng khoá");
        }

        [Test]
        public void OneMessage_GivesOneLine_English()
        {
            InEnglish(() =>
            {
                var f = new XpFeedState();
                f.Add("kill", 100, 3, 10.0);
                Assert.AreEqual(1, f.Lines.Count);
                Assert.AreEqual("+100 XP · Kill", Text(f.Lines[0]));
                Assert.AreEqual("Sink an enemy ship", HudView.XpKindLabel("sink"));
            });
        }

        [Test]
        public void Line_ExpiresAfter1Point8Seconds()
        {
            var f = new XpFeedState();
            f.Add("kill", 100, 3, 10.0);
            Assert.IsFalse(f.Expire(11.79), "chưa tới 1,8 s");
            Assert.AreEqual(1, f.Lines.Count);
            Assert.IsTrue(f.Expire(11.8));
            Assert.AreEqual(0, f.Lines.Count);
        }

        [Test]
        public void RankUp_AddsLine_AndExpiresAfter3Point2Seconds()
        {
            var f = new XpFeedState();
            f.Add("kill", 100, 3, 0.0);
            f.Add("capture", 400, 4, 5.0);
            Assert.AreEqual(3, f.Lines.Count, "dòng kill (đã hết hạn chưa dọn) + capture + rankup");
            f.Expire(5.0);
            Assert.AreEqual(4, f.Lines[f.Lines.Count - 1].RankUp);
            Assert.AreEqual("+400 XP · Chiếm cứ điểm", Text(f.Lines[f.Lines.Count - 2]));

            f.Expire(6.9); // 1,9 s sau: dòng XP hết, dòng rankup còn
            Assert.AreEqual(1, f.Lines.Count);
            Assert.AreEqual(4, f.Lines[0].RankUp);
            f.Expire(8.19);
            Assert.AreEqual(1, f.Lines.Count, "chưa tới 3,2 s");
            f.Expire(8.2);
            Assert.AreEqual(0, f.Lines.Count);
        }

        [Test]
        public void RankUpText_UsesRankNameInBothLanguages()
        {
            RankDef def = Ranks.RankDefOf(4);
            Assert.AreEqual("Lên quân hàm " + def.Name + "!", HudView.XpRankUpText(4));
            InEnglish(() => Assert.AreEqual("Promoted to " + def.En + "!", HudView.XpRankUpText(4)));
        }

        [Test]
        public void FirstRankZero_NoRankUpLine_ThenNextRiseCounts()
        {
            var f = new XpFeedState();
            f.Add("kill", 100, 5, 0.0, seedRank: 0); // chưa biết quân hàm (0) → không báo, nhưng nhớ mốc 5
            Assert.AreEqual(1, f.Lines.Count);
            Assert.AreEqual(0, f.Lines[0].RankUp);
            Assert.AreEqual(5, f.LastRank);
            f.Add("kill", 100, 5, 1.0);
            Assert.AreEqual(2, f.Lines.Count, "cùng quân hàm: không rankup");
            f.Add("kill", 100, 6, 2.0);
            Assert.AreEqual(6, f.Lines[f.Lines.Count - 1].RankUp, "lần tăng sau đó có rankup");
        }

        [Test]
        public void SeedRank_FromPlayerBadge_MakesFirstRiseAnnounced()
        {
            var f = new XpFeedState();
            f.Add("kill", 100, 8, 0.0, seedRank: 7);
            Assert.AreEqual(8, f.Lines[f.Lines.Count - 1].RankUp);
            var g = new XpFeedState();
            g.Add("kill", 100, 8, 0.0, seedRank: 9); // quân hàm không giảm thành rankup
            Assert.AreEqual(0, g.Lines[g.Lines.Count - 1].RankUp);
        }

        [Test]
        public void MoreThanFourLines_KeepsFourNewest()
        {
            var f = new XpFeedState();
            for (int i = 1; i <= 7; i++) f.Add("kill", i * 10, 3, 0.0 + i * 0.01);
            Assert.AreEqual(4, f.Lines.Count);
            Assert.AreEqual(40, f.Lines[0].Amount);
            Assert.AreEqual(70, f.Lines[3].Amount);

            // Hai dòng thêm cùng lúc (xp + rankup) cũng không vượt bốn.
            f.Add("kill", 80, 4, 1.0);
            f.Add("kill", 90, 5, 1.1);
            Assert.AreEqual(4, f.Lines.Count);
            Assert.AreEqual(5, f.Lines[3].RankUp);
        }

        [Test]
        public void UnknownKind_ShowsRawKind()
        {
            var f = new XpFeedState();
            f.Add("moonwalk", 25, 3, 0.0);
            Assert.AreEqual("+25 XP · moonwalk", Text(f.Lines[0]));
            Assert.AreEqual("moonwalk", HudView.XpKindLabel("moonwalk"));
            Assert.AreEqual(string.Empty, HudView.XpKindLabel(null));
        }

        [Test]
        public void Idle_DoesNotAllocate()
        {
            var f = new XpFeedState();
            f.Expire(1.0); // nạp sẵn
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) f.Expire(i);
            Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        [Test]
        public void Pose_FollowsWebKeyframes()
        {
            XpFeedState.Pose(0, 1.8, out float o0, out float y0);
            Assert.AreEqual(0f, o0, 1e-5f);
            Assert.AreEqual(8f, y0, 1e-4f);
            XpFeedState.Pose(0.9, 1.8, out float o1, out float y1);
            Assert.AreEqual(1f, o1, 1e-5f);
            Assert.AreEqual(0f, y1, 1e-5f);
            XpFeedState.Pose(1.8, 1.8, out float o2, out float y2);
            Assert.AreEqual(0f, o2, 1e-5f);
            Assert.AreEqual(-14f, y2, 1e-4f);
        }

        [Test]
        public void HudView_BuildsXpFeedElements_AndShowsThenHidesRows()
        {
            var go = new GameObject("XpFeedHudTest");
            try
            {
                var view = go.AddComponent<HudView>();
                double now = 100.0;
                view.XpClock = () => now;
                var model = new HudModel();
                var root = new VisualElement { name = "hud-root" };
                Assert.DoesNotThrow(() => view.BindRoot(root, model));
                Assert.IsNotNull(view.XpFeedRoot, "phần tử XpFeed phải được dựng");
                Assert.AreSame(root, view.XpFeedRoot.parent);
                Assert.AreEqual(0, view.XpVisibleRows);

                model.XpFeed.Add("kill", 100, 3, now);
                model.XpFeed.Add("capture", 400, 4, now);
                Assert.DoesNotThrow(() => view.Refresh());
                Assert.AreEqual(3, view.XpVisibleRows);
                Assert.AreEqual("+100 XP · Hạ gục", view.XpRowText(0));
                Assert.AreEqual("+400 XP · Chiếm cứ điểm", view.XpRowText(1));
                Assert.AreEqual(XpTextRank(4), view.XpRowText(2));
                Assert.AreEqual(DisplayStyle.Flex, view.XpFeedRoot.style.display.value);

                now += 2.0;
                view.Refresh();
                Assert.AreEqual(1, view.XpVisibleRows, "chỉ còn dòng rankup");
                now += 1.5;
                view.Refresh();
                Assert.AreEqual(0, view.XpVisibleRows);
                Assert.AreEqual(DisplayStyle.None, view.XpFeedRoot.style.display.value);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HudView_BindsFullUxml_WithXpFeedWithoutThrowing()
        {
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
            Assert.IsNotNull(asset, "thiếu BattleHud.uxml");
            var root = new VisualElement { name = "test-doc-root" };
            asset.CloneTree(root);
            var go = new GameObject("XpFeedHudUxmlTest");
            try
            {
                var view = go.AddComponent<HudView>();
                var model = new HudModel();
                Assert.DoesNotThrow(() => view.BindRoot(root, model));
                Assert.IsNotNull(root.Q<VisualElement>("xp-feed"));
                model.XpFeed.Add("revive", 150, 2, Time.unscaledTimeAsDouble);
                Assert.DoesNotThrow(() => view.Refresh());
                Assert.AreEqual(1, view.XpVisibleRows);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Teamkill_ShowsNegativeXpWithItsOwnLabel_AndDoesNotBreakTheFeed()
        {
            var f = new XpFeedState();
            f.Add("teamkill", -50, 3, 10.0);
            Assert.AreEqual(-50, f.Lines[0].Amount);
            Assert.AreEqual("−50 XP · Bắn nhầm đồng đội", Text(f.Lines[0]));
            Assert.AreEqual("+100 XP", HudView.XpAmountText(100), "XP dương vẫn như cũ");
            InEnglish(() => Assert.AreEqual("−50 XP · Friendly fire", Text(f.Lines[0])));
        }

        private static string XpTextRank(int rank) => HudView.XpRankUpText(rank);
    }
}
