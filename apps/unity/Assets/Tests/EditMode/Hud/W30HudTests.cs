using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TenTides.Core.Combat;
using TenTides.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BodyPart = TenTides.UI.BodyPart;

namespace TenTides.Tests.EditMode.Hud
{
    public class W30HudTests
    {
        private const int LostArmL = WoundState.Bits.LostArmL;

        private static int Bleed(int level) => level << WoundState.Bits.BleedShift;

        // Hướng nhìn Unity → vectơ nhìn trên mặt bằng web (x = −x Unity).
        private static Vector2 WebForward(float unityYawDeg)
        {
            Vector3 f = Quaternion.Euler(0f, unityYawDeg, 0f) * Vector3.forward;
            return new Vector2(-f.x, f.z);
        }

        [Test]
        public void Minimap_RotatingMode_WhatIsAheadIsUp_NorthUpMode_ArrowTurns()
        {
            foreach (float yawDeg in new[] { 0f, 90f, -45f, 137f, 180f })
            {
                float yaw = -yawDeg * Mathf.Deg2Rad;
                Vector2 ahead = WebForward(yawDeg);

                float turn = MinimapMath.MapRotationRad(yaw, false);
                Vector2 p = MinimapMath.Rotate(ahead, turn);
                Assert.AreEqual(0f, p.x, 1e-4f, $"xoay, yaw {yawDeg}");
                Assert.AreEqual(-1f, p.y, 1e-4f, $"xoay, yaw {yawDeg}");
                Assert.AreEqual(0f, Mathf.DeltaAngle(0f, (MinimapElement.ArrowAngleRad(yaw) + turn) * Mathf.Rad2Deg), 1e-3f, "mũi tên mình luôn chỉ lên");

                Assert.AreEqual(0f, MinimapMath.MapRotationRad(yaw, true), "bắc cố định: bản đồ đứng yên");
                float a = MinimapElement.ArrowAngleRad(yaw);
                Assert.AreEqual(ahead.x, Mathf.Sin(a), 1e-4f, $"bắc cố định, yaw {yawDeg}");
                Assert.AreEqual(ahead.y, -Mathf.Cos(a), 1e-4f, $"bắc cố định, yaw {yawDeg}");
            }
        }

        [Test]
        public void Minimap_TeammateConeFollowsWebRotY()
        {
            foreach (float r in new[] { 0f, 1.2f, -2.5f })
            {
                float a = MinimapElement.ArrowAngleRad(r);
                Assert.AreEqual(Mathf.Sin(r), Mathf.Sin(a), 1e-4f);
                Assert.AreEqual(Mathf.Cos(r), -Mathf.Cos(a), 1e-4f);
            }
        }

        [Test]
        public void Minimap_ZoomClampLevelAndShotFade()
        {
            Assert.Greater(MinimapMath.SpanFor(0, false), MinimapMath.SpanFor(1, false));
            Assert.Greater(MinimapMath.SpanFor(1, false), MinimapMath.SpanFor(2, false));
            Assert.Greater(MinimapMath.SpanFor(2, true), MinimapMath.SpanFor(2, false), "lên xe thì thu nhỏ");

            var p = new Vector2(500f, 120f);
            Assert.IsTrue(MinimapMath.ClampToFrame(ref p, 240f, 240f, 10f));
            Assert.AreEqual(230f, p.x, 1e-3f);
            Assert.AreEqual(120f, p.y, 1e-3f);
            Assert.IsFalse(MinimapMath.ClampToFrame(ref p, 240f, 240f, 10f));

            Assert.AreEqual(1, MinimapMath.Level(10f, 2f));
            Assert.AreEqual(-1, MinimapMath.Level(2f, 10f));
            Assert.AreEqual(0, MinimapMath.Level(3f, 2f));

            Assert.AreEqual(1f, MinimapMath.ShotAlpha(1.5f), 1e-5f);
            Assert.AreEqual(0f, MinimapMath.ShotAlpha(MinimapMath.ShotSeconds), 1e-5f);
        }

        [Test]
        public void Minimap_EdgeDotsNeverOverlap_EvenWhenSameBearing()
        {
            var p = new Vector2[8];
            for (int i = 0; i < p.Length; i++)
            {
                p[i] = new Vector2(900f, 120f + i % 3); // cùng một góc
                MinimapMath.ClampToFrame(ref p[i], 240f, 240f, 11f);
            }

            p[6] = new Vector2(11f, 11f); // ngay góc khung
            p[7] = new Vector2(13f, 11f);
            MinimapMath.SpreadOnEdge(p, p.Length, 240f, 240f, 11f, 26f);
            for (int i = 0; i < p.Length; i++)
            {
                Assert.IsTrue(Mathf.Abs(p[i].x - 11f) < 0.01f || Mathf.Abs(p[i].x - 229f) < 0.01f
                    || Mathf.Abs(p[i].y - 11f) < 0.01f || Mathf.Abs(p[i].y - 229f) < 0.01f, $"còn trên mép: {p[i]}");
                for (int k = 0; k < i; k++)
                    Assert.Greater(Vector2.Distance(p[i], p[k]), 18f, $"{i}/{k}");
            }
        }

        [Test]
        public void Minimap_DistanceGoesInward_AndAvoidsNeighbourDots()
        {
            const float w = 240f, h = 240f, m = 11f;
            var none = new Vector2[1];
            Assert.AreEqual(new Vector2(120f, 32f), MinimapMath.PlaceBeside(new Vector2(120f, m), w, h, m, none, 0), "mép trên: dưới chấm");
            Assert.AreEqual(new Vector2(43f, 120f), MinimapMath.PlaceBeside(new Vector2(m, 120f), w, h, m, none, 0), "mép trái: bên phải");

            Vector2[] others = { new Vector2(m, 37f), new Vector2(37f, m) }; // góc trên trái chật
            var dot = new Vector2(m, m);
            Vector2 p = MinimapMath.PlaceBeside(dot, w, h, m, others, others.Length);
            foreach (Vector2 o in new[] { dot, others[0], others[1] })
                Assert.IsTrue(Mathf.Abs(p.x - o.x) >= 30f || Mathf.Abs(p.y - o.y) >= 19f, $"{p} đè {o}");
        }

        [Test]
        public void Minimap_EdgeDotLetter_ReadableInEveryPalette()
        {
            foreach (ColorblindMode mode in (ColorblindMode[])System.Enum.GetValues(typeof(ColorblindMode)))
            {
                PaletteColors p = ColorblindPalette.For(mode);
                foreach (Color team in new[] { p.Friend, p.Enemy })
                {
                    Color fill = MinimapMath.DotFill(team);
                    Assert.GreaterOrEqual(HudPalette.Contrast(Color.white, fill, fill), 4.5f, mode.ToString());
                }

                Assert.GreaterOrEqual(HudPalette.Contrast(new Color32(8, 10, 12, 255), p.Neutral, p.Neutral), 4.5f, mode.ToString());
            }
        }

        [Test]
        public void Context_GadgetPanel_HintOnlyAfterRespawnOrWhileHeld()
        {
            var c = new HudContext();
            c.UpdateGadget(0f, false, true, false, 1);
            Assert.IsTrue(c.Gadget && c.GadgetHint, "vừa hồi sinh");
            c.UpdateGadget(10f, false, true, false, 1);
            Assert.IsFalse(c.Gadget || c.GadgetHint);
            c.UpdateGadget(11f, false, true, false, 2);
            Assert.IsTrue(c.Gadget, "số lượt đổi");
            Assert.IsFalse(c.GadgetHint);
            c.UpdateGadget(30f, false, true, true, 2);
            Assert.IsTrue(c.Gadget && c.GadgetHint, "đang cầm");
        }

        [Test]
        public void Shots_OnePerShooter_ExpireAfterFade()
        {
            var m = new HudModel();
            m.AddShot("a", 1f, 2f);
            m.AddShot("a", 3f, 4f);
            m.AddShot("b", 5f, 6f);
            Assert.AreEqual(2, m.Shots.Count);
            Assert.AreEqual(3f, m.Shots[0].WorldX);
            m.TickTimers(1.6f);
            Assert.AreEqual(2, m.Shots.Count, "hết 1,5 s thì còn đang mờ");
            m.TickTimers(1f);
            Assert.AreEqual(0, m.Shots.Count);
        }

        [Test]
        public void Raster_DrawsWaterTrenchAndRotatedRoad()
        {
            const int size = 64;
            const float half = 32f; // 1 m / điểm ảnh
            // Nước ở x < −16; hào chạy dọc ở x = 16.
            float Height(float x, float z) => x < -16f ? -3f : Mathf.Abs(x - 16f) < 1f ? 2f : 4f;
            var road = new MinimapRect { X = 0f, Z = 0f, W = 20f, D = 2f, Rot = Mathf.PI / 2f, Shape = MinimapShape.Road };
            Color32[] px = MinimapRaster.Bake(size, half, Height, 0f, new Color32(100, 100, 100, 255), new[] { road });
            Color32 At(int col, int row) => px[row * size + col];

            Assert.Greater(At(4, 10).b, At(4, 10).r + 20, "nước xanh");
            Assert.Less(At(48, 10).r, At(40, 10).r, "đáy hào tối hơn đất bằng");
            Assert.AreEqual(At(32, 32), At(32, 24), "đường xoay 90° chạy theo trục z");
            Assert.AreNotEqual(At(32, 32), At(24, 32), "không chạy theo trục x");
        }

        [Test]
        public void Body_StatesAreDistinct_AndTourniquetHintOnlyForBleedingStump()
        {
            Assert.AreEqual(BodyState.Ok, BodyElement.StateOf(0, BodyPart.ArmL));
            Assert.AreEqual(BodyState.Wounded, BodyElement.StateOf(WoundState.Bits.LegR, BodyPart.LegR));
            Assert.AreEqual(BodyState.Ok, BodyElement.StateOf(WoundState.Bits.LegR, BodyPart.LegL));
            Assert.AreEqual(BodyState.Bleeding, BodyElement.StateOf(WoundState.Bits.Torso | Bleed(1), BodyPart.Torso));
            Assert.AreEqual(BodyState.Wounded, BodyElement.StateOf(WoundState.Bits.Torso, BodyPart.Torso));
            Assert.AreEqual(BodyState.Lost, BodyElement.StateOf(LostArmL, BodyPart.ArmL));
            Assert.AreEqual(BodyState.Bleeding, BodyElement.StateOf(LostArmL | Bleed(2), BodyPart.ArmL));
            Assert.AreEqual(BodyState.Tourniquet, BodyElement.StateOf(LostArmL | WoundState.Bits.Tourniquet, BodyPart.ArmL));
            Assert.AreEqual(BodyState.Lost, BodyElement.StateOf(WoundState.Bits.LostLegR, BodyPart.LegR));

            Assert.IsTrue(BodyElement.NeedsTourniquet(LostArmL | Bleed(2)));
            Assert.IsFalse(BodyElement.NeedsTourniquet(LostArmL | Bleed(2) | WoundState.Bits.Tourniquet));
            Assert.IsFalse(BodyElement.NeedsTourniquet(WoundState.Bits.Torso | Bleed(1)), "chảy máu thân không garô được");
        }

        [Test]
        public void SetAction_ClampsAndNegativeHides()
        {
            var m = new HudModel();
            m.SetAction("Garô", 1.4f);
            Assert.AreEqual("Garô", m.ActionText);
            Assert.AreEqual(1f, m.ActionProgress);
            m.SetAction("Garô", -1f);
            Assert.AreEqual(string.Empty, m.ActionText);
            Assert.Less(m.ActionProgress, 0f);
        }

        [Test]
        public void Context_IdleHidesExtras_ChangeShowsAtOnce_ThenFades()
        {
            var c = new HudContext();
            var m = new HudModel();
            c.Update(m);
            Assert.IsFalse(c.Compass || c.Squad || c.Money || c.Slots || c.Items || c.Tickets);

            m.Money = 100;
            m.ActiveWeaponIndex = 1;
            c.Update(m);
            Assert.IsTrue(c.Money);
            Assert.IsTrue(c.Slots);

            m.TickTimers(6f);
            c.Update(m);
            Assert.IsFalse(c.Money || c.Slots);

            m.ShowAll = true;
            c.Update(m);
            Assert.IsTrue(c.Compass && c.Squad && c.Money && c.Slots && c.Items && c.Tickets);
        }

        [Test]
        public void Context_FeedRowsExpire()
        {
            var e = new KillfeedEntry { PushedAt = 10f };
            Assert.IsTrue(HudContext.FeedRowVisible(e, 12f, false));
            Assert.IsFalse(HudContext.FeedRowVisible(e, 16f, false));
            Assert.IsTrue(HudContext.FeedRowVisible(e, 16f, true));
            e.IsLocalInvolved = true;
            Assert.IsTrue(HudContext.FeedRowVisible(e, 16f, false));
        }

        [Test]
        public void HudView_Idle_HidesExtras_ShowsActionRingAndHint()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
            var go = new GameObject("w30-hud");
            try
            {
                VisualElement root = uxml.CloneTree();
                var m = new HudModel();
                var view = go.AddComponent<HudView>();
                view.BindRoot(root, m);

                foreach (string hidden in new[] { "compass", "money-box", "slot-1", "tickets-blue", "tickets-red" })
                    Assert.AreEqual(Visibility.Hidden, root.Q(hidden).style.visibility.value, hidden);
                foreach (string shown in new[] { "vitals-box", "ammo-box", "minimap-frame", "war-flags" })
                    Assert.AreNotEqual(Visibility.Hidden, root.Q(shown).style.visibility.value, shown);
                Assert.IsNotNull(root.Q<BodyElement>(), "hình người cạnh máu");
                VisualElement items = root.Q("item-frag").parent;
                Assert.AreEqual(DisplayStyle.None, items.style.display.value, "khung máu co lại");
                Assert.AreEqual(0, items.parent.IndexOf(items), "hàng đồ trên cùng");

                m.SetAction("Đang garô", 0.5f);
                view.Refresh();
                Assert.AreEqual(DisplayStyle.Flex, root.Q("action-progress").style.display.value);
                Assert.AreEqual("Đang garô", root.Q<Label>("action-progress-label").text);
                Assert.AreEqual(0.5f, root.Q<ProgressRingElement>().Progress, 1e-4f);

                m.SetAction(null, -1f);
                view.Refresh();
                Assert.AreEqual(DisplayStyle.None, root.Q("action-progress").style.display.value);

                m.Wounds = LostArmL | Bleed(2);
                view.Refresh();
                Assert.AreEqual(DisplayStyle.Flex, root.Q("action-progress").style.display.value);
                Assert.AreEqual(DisplayStyle.None, root.Q<ProgressRingElement>().style.display.value);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HudText_ContrastAtLeast4_5_OverPureWhite_ForEveryPalette()
        {
            PaletteSet[] sets =
            {
                PaletteSet.Default(),
                HudView.ToHudPalette(ColorblindMode.Deuteranopia),
                HudView.ToHudPalette(ColorblindMode.Protanopia),
                HudView.ToHudPalette(ColorblindMode.Tritanopia),
            };
            for (int i = 0; i < sets.Length; i++)
            {
                PaletteSet s = sets[i];
                Color[] text = { HudPalette.TextMain, HudPalette.TextDim, s.Friend, s.Enemy, s.Squad, s.Neutral, s.Hit, s.Kill, s.Warn, s.Accent };
                for (int k = 0; k < text.Length; k++)
                    Assert.GreaterOrEqual(HudPalette.Contrast(text[k], HudPalette.PanelFill, Color.white), 4.5f, $"bảng {i}, màu {k}");
            }
        }

        [Test]
        public void BattleHudUss_BattlePanelsAreOpaqueEnough_AndNoTinyText()
        {
            string uss = File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "Assets/UI/Hud/BattleHud.uss"));
            string hud = uss.Substring(0, uss.IndexOf(".m-root", System.StringComparison.Ordinal));
            foreach (Match f in Regex.Matches(hud, @"--tt-fill: rgba\((\d+), \d+, \d+, ([\d.]+)\)"))
            {
                if (int.Parse(f.Groups[1].Value) >= 60) continue; // lớp phủ trắng / màu nhạt nằm trên khung tối
                Assert.GreaterOrEqual(float.Parse(f.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), HudPalette.PanelFill.a - 0.005f, f.Value);
            }

            foreach (Match s in Regex.Matches(hud, @"font-size: ([\d.]+)px"))
                Assert.GreaterOrEqual(float.Parse(s.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 13f, s.Value);
        }
    }
}
