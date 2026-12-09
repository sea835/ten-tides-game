using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.CommsView;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.War
{
    /// <summary>Bản đồ chỉ huy war: ánh xạ toạ độ, luật quyền, chọn lính, lệnh gửi đúng schema, clearOrders, controller.</summary>
    public sealed class WarCommandTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T o) where T : UnityEngine.Object
        {
            _created.Add(o);
            return o;
        }

        private static PlayerState P(string team, bool bot, double x = 0, double z = 0, bool alive = true)
        {
            return new PlayerState { name = "p", team = team, bot = bot, x = x, z = z, alive = alive };
        }

        /// <summary>Phe xanh: người "me" ở (0,0) và 6 lính máy dọc trục x; phe đỏ có 2 máy.</summary>
        private static IslandState WarState(string phase = "battle")
        {
            var s = new IslandState { mode = "battle", battleMode = "war", phase = phase };
            s.players["me"] = P("blue", false, 0, 0);
            for (int i = 1; i <= 6; i++) s.players["bot" + i] = P("blue", true, i * 20, 10);
            s.players["bot7"] = P("blue", true, 500, 500, alive: false);
            s.players["bot21"] = P("red", true, -40, -40);
            s.players["bot22"] = P("red", true, -60, -40);
            return s;
        }

        private sealed class Sink
        {
            public readonly List<WarCommandMessage> Sent = new List<WarCommandMessage>();
            public bool Accept = true;

            public bool Send(WarCommandMessage m)
            {
                string err = MessageValidator.Validate(m);
                Assert.IsNull(err, "gói gửi đi phải hợp lệ: " + err);
                if (!Accept) return false;
                Sent.Add(m);
                return true;
            }
        }

        private static WarCommandModel NewModel(IslandState s, Sink sink, double half = 336, double u = 1)
        {
            return new WarCommandModel(sink.Send) { State = s, MyId = "me", Half = half, MetersPerPixel = u, NowMs = () => 1000.0 };
        }

        // ------------------------------------------------------------------ ánh xạ toạ độ

        [Test]
        public void MapTransform_CornersAndCenter()
        {
            var t = new WarMapTransform(240.0, 960f);
            Assert.AreEqual(0f, t.ToMap(-240, -240).x, 1e-3f);
            Assert.AreEqual(0f, t.ToMap(-240, -240).y, 1e-3f);
            Assert.AreEqual(960f, t.ToMap(240, 240).x, 1e-3f);
            Assert.AreEqual(960f, t.ToMap(240, 240).y, 1e-3f);
            Assert.AreEqual(480f, t.ToMap(0, 0).x, 1e-3f);
            Assert.AreEqual(2.0, t.PixelsPerMeter, 1e-6);
            Assert.AreEqual(0.5, t.MetersPerPixel, 1e-9);
        }

        [Test]
        public void MapTransform_RoundTripWorldToMapToWorld()
        {
            var t = new WarMapTransform(336.0, 777f);
            var rnd = new System.Random(7);
            for (int i = 0; i < 200; i++)
            {
                double x = (rnd.NextDouble() * 2 - 1) * 336.0;
                double z = (rnd.NextDouble() * 2 - 1) * 336.0;
                WarPoint w = t.ToWorld(t.ToMap(x, z));
                Assert.AreEqual(x, w.X, 0.01);
                Assert.AreEqual(z, w.Z, 0.01);
            }
        }

        [Test]
        public void MapTransform_ScreenYGrowsWithZ_LikeWebSvg()
        {
            var t = new WarMapTransform(100.0, 200f);
            Assert.Greater(t.ToMap(0, 50).y, t.ToMap(0, -50).y, "z lớn hơn nằm thấp hơn trên màn hình");
            Assert.Greater(t.ToMap(50, 0).x, t.ToMap(-50, 0).x, "x lớn hơn nằm bên phải");
        }

        [Test]
        public void MapTransform_GuardsAgainstZeroSize()
        {
            var t = new WarMapTransform(0.0, 0f);
            Assert.Greater(t.Half, 0.0);
            Assert.GreaterOrEqual(t.Size, 1f);
            Assert.IsFalse(float.IsNaN(t.ToMap(1, 1).x));
        }

        // ------------------------------------------------------------------ quyền

        [Test]
        public void CanCommand_OnlyAliveHumanWithTeamInWarFight()
        {
            IslandState s = WarState();
            Assert.IsTrue(WarCommandRules.CanCommand(s, "me"));
            Assert.IsTrue(WarCommandRules.CanCommand(WarState("prep"), "me"));
            Assert.IsFalse(WarCommandRules.CanCommand(WarState("ended"), "me"), "hết trận");
            Assert.IsFalse(WarCommandRules.CanCommand(WarState("lobby"), "me"));
            Assert.IsFalse(WarCommandRules.CanCommand(s, "bot1"), "máy không chỉ huy");
            Assert.IsFalse(WarCommandRules.CanCommand(s, "ghost"));
            Assert.IsFalse(WarCommandRules.CanCommand(s, ""));
            Assert.IsFalse(WarCommandRules.CanCommand(null, "me"));
            s.battleMode = "squad";
            Assert.IsFalse(WarCommandRules.CanCommand(s, "me"), "chỉ chế độ war");
            s.battleMode = "war";
            s.players["me"].alive = false;
            Assert.IsFalse(WarCommandRules.CanCommand(s, "me"), "chết thì nhường màn hồi sinh");
            s.players["me"].alive = true;
            s.players["me"].team = "";
            Assert.IsFalse(WarCommandRules.CanCommand(s, "me"));
        }

        // ------------------------------------------------------------------ đội trưởng (đối chiếu war.test.ts dòng 140–156)

        [Test]
        public void SquadLeader_MatchesWebTest()
        {
            var s = new IslandState();
            s.players["bot3"] = P("blue", true);
            s.players["zed"] = P("blue", false);
            s.players["bot1"] = P("blue", true);
            s.players["bot2"] = P("red", true);
            s.players["bot10"] = P("blue", true);
            s.players["bot4"] = P("blue", true);
            s.players["bot5"] = P("blue", true);
            s.players["bot6"] = P("blue", true);
            Assert.AreEqual("zed", WarCommandRules.SquadLeader(s, "bot4"));
            Assert.AreEqual("zed", WarCommandRules.SquadLeader(s, "zed"));
            Assert.AreEqual("bot6", WarCommandRules.SquadLeader(s, "bot10"));
            Assert.AreEqual("bot2", WarCommandRules.SquadLeader(s, "bot2"));
            Assert.AreEqual("", WarCommandRules.SquadLeader(s, "nobody"));
        }

        [Test]
        public void DigitsOf_JoinsAllDigitsLikeWebRegex()
        {
            Assert.AreEqual(10, WarCommandRules.DigitsOf("bot10"));
            Assert.AreEqual(12, WarCommandRules.DigitsOf("a1b2"));
            Assert.AreEqual(0, WarCommandRules.DigitsOf("zed"));
            Assert.AreEqual(0, WarCommandRules.DigitsOf(null));
        }

        [TestCase(0.0, 12.0)]
        [TestCase(11.9, 12.0)]
        [TestCase(30.0, 30.0)]
        [TestCase(60.0, 60.0)]
        [TestCase(400.0, 60.0)]
        public void ClampRing_Keeps12To60(double drag, double expected)
        {
            Assert.AreEqual(expected, WarCommandRules.ClampRing(drag), 1e-9);
        }

        // ------------------------------------------------------------------ chọn lính

        [Test]
        public void Mine_ListsAliveFriendlyBotsExceptSelf()
        {
            var m = NewModel(WarState(), new Sink());
            var ids = m.Mine().Select(kv => kv.Key).OrderBy(x => x).ToArray();
            CollectionAssert.AreEqual(new[] { "bot1", "bot2", "bot3", "bot4", "bot5", "bot6" }, ids, "không có lính chết, người thật, địch");
        }

        [Test]
        public void SelectAll_AndSelectSquad()
        {
            var m = NewModel(WarState(), new Sink());
            m.SelectAll();
            Assert.AreEqual(6, m.Selected.Count);
            m.SelectSquad();
            // me, bot1..bot4 là tổ đầu (5 người); bot5, bot6 là tổ sau.
            CollectionAssert.AreEquivalent(new[] { "bot1", "bot2", "bot3", "bot4" }, m.Selected);
        }

        [Test]
        public void DragBox_SelectsInsideOnly_ShiftAdds()
        {
            var m = NewModel(WarState(), new Sink());
            // bot1 (20,10), bot2 (40,10), bot3 (60,10).
            m.PointerDown(0, new WarPoint(10, 0), false);
            m.PointerMove(new WarPoint(50, 30));
            Assert.IsTrue(m.HasBox);
            m.PointerUp(0, new WarPoint(50, 30), false);
            Assert.IsFalse(m.HasBox);
            CollectionAssert.AreEquivalent(new[] { "bot1", "bot2" }, m.Selected);

            // Khoanh lần hai không Shift thay thế; có Shift thì thêm.
            m.PointerDown(0, new WarPoint(55, 0), false);
            m.PointerUp(0, new WarPoint(70, 30), false);
            CollectionAssert.AreEquivalent(new[] { "bot3" }, m.Selected);
            m.PointerDown(0, new WarPoint(10, 0), true);
            m.PointerUp(0, new WarPoint(30, 30), true);
            CollectionAssert.AreEquivalent(new[] { "bot1", "bot3" }, m.Selected);
        }

        [Test]
        public void ClickPicksNearestDot_ShiftClickTogglesOff()
        {
            var m = NewModel(WarState(), new Sink(), u: 1.0);
            m.PointerDown(0, new WarPoint(42, 12), false);
            m.PointerUp(0, new WarPoint(42, 12), false);
            CollectionAssert.AreEquivalent(new[] { "bot2" }, m.Selected);
            // Bấm chỗ trống (xa hơn 10u) khi không Shift: bỏ chọn hết.
            m.PointerDown(0, new WarPoint(200, 200), false);
            m.PointerUp(0, new WarPoint(200, 200), false);
            Assert.AreEqual(0, m.Selected.Count);
            // Shift + bấm chấm đã chọn thì bỏ.
            m.PointerDown(0, new WarPoint(20, 10), false);
            m.PointerUp(0, new WarPoint(20, 10), false);
            m.PointerDown(0, new WarPoint(40, 10), true);
            m.PointerUp(0, new WarPoint(40, 10), true);
            CollectionAssert.AreEquivalent(new[] { "bot1", "bot2" }, m.Selected);
            m.PointerDown(0, new WarPoint(40, 10), true);
            m.PointerUp(0, new WarPoint(40, 10), true);
            CollectionAssert.AreEquivalent(new[] { "bot1" }, m.Selected);
        }

        [Test]
        public void ClickRadiusScalesWithMetersPerPixel()
        {
            var m = NewModel(WarState(), new Sink(), u: 3.0);
            // u = 3: ngưỡng chọn 30 m, bot2 cách 5 m nên chọn được.
            m.PointerDown(0, new WarPoint(45, 10), false);
            m.PointerUp(0, new WarPoint(45, 10), false);
            Assert.IsTrue(m.Selected.Contains("bot2"));
            var m2 = NewModel(WarState(), new Sink(), u: 0.5);
            m2.PointerDown(0, new WarPoint(30, 10), false);
            m2.PointerUp(0, new WarPoint(30, 10), false);
            Assert.AreEqual(0, m2.Selected.Count, "cách 10 m, ngưỡng 5 m");
        }

        // ------------------------------------------------------------------ gửi lệnh

        [Test]
        public void RightDrag_SendsAttackWithClampedRadius_AndRecordsOrder()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            m.PointerDown(1, new WarPoint(100, -50), false);
            m.PointerMove(new WarPoint(130, -50));
            Assert.IsTrue(m.HasRing);
            Assert.AreEqual(30.0, m.RingPreviewRadius, 1e-9);
            m.PointerUp(1, new WarPoint(130, -50), false);

            Assert.AreEqual(1, sink.Sent.Count);
            WarCommandMessage msg = sink.Sent[0];
            Assert.AreEqual("attack", msg.kind);
            Assert.AreEqual(100.0, msg.x, 1e-9);
            Assert.AreEqual(-50.0, msg.z, 1e-9);
            Assert.AreEqual(30.0, msg.r.Value, 1e-9);
            CollectionAssert.AreEqual(new[] { "bot1", "bot2", "bot3", "bot4", "bot5", "bot6" }, msg.ids);
            Assert.AreEqual(1, m.Orders.Count);
            Assert.AreEqual(6, m.AliveIn(m.Orders[0]));
            StringAssert.Contains("6 lính", m.Toast);
        }

        [Test]
        public void RightClickWithoutDrag_UsesMinimumRadius12()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            m.PointerDown(1, new WarPoint(10, 10), false);
            m.PointerUp(1, new WarPoint(10, 10), false);
            Assert.AreEqual(12.0, sink.Sent[0].r.Value, 1e-9);
        }

        [Test]
        public void ShiftRightClick_SendsHold_EitherWhenPressedOrReleased()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            m.PointerDown(1, new WarPoint(0, 0), true);
            m.PointerUp(1, new WarPoint(20, 0), false);
            Assert.AreEqual("hold", sink.Sent[0].kind);
            m.PointerDown(1, new WarPoint(0, 0), false);
            m.PointerUp(1, new WarPoint(20, 0), true);
            Assert.AreEqual("hold", sink.Sent[1].kind);
            StringAssert.Contains("nấp giữ", m.Toast);
        }

        [Test]
        public void SendWithoutSelection_ShowsHintAndSendsNothing()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.PointerDown(1, new WarPoint(10, 10), false);
            m.PointerUp(1, new WarPoint(10, 10), false);
            Assert.AreEqual(0, sink.Sent.Count);
            Assert.AreEqual(WarCommandModel.ToastPickFirst, m.Toast);
            Assert.AreEqual(0, m.Orders.Count);
        }

        [Test]
        public void SendSkipsDeadSelected_AndDropsThemFromAlive()
        {
            var sink = new Sink();
            IslandState s = WarState();
            var m = NewModel(s, sink);
            m.SelectAll();
            s.players["bot2"].alive = false;
            m.PointerDown(1, new WarPoint(0, 0), false);
            m.PointerUp(1, new WarPoint(0, 0), false);
            CollectionAssert.DoesNotContain(sink.Sent[0].ids, "bot2");
            Assert.AreEqual(5, sink.Sent[0].ids.Length);
        }

        [Test]
        public void NewOrderTakesSoldiersFromOldOrder_EmptyOrderIsRemoved()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            m.PointerDown(1, new WarPoint(100, 0), false);
            m.PointerUp(1, new WarPoint(100, 0), false);
            Assert.AreEqual(1, m.Orders.Count);

            // bot1, bot2 sang vùng khác: lệnh cũ còn 4 người.
            m.PointerDown(0, new WarPoint(10, 0), false);
            m.PointerUp(0, new WarPoint(50, 30), false);
            m.PointerDown(1, new WarPoint(-100, 0), false);
            m.PointerUp(1, new WarPoint(-100, 0), false);
            Assert.AreEqual(2, m.Orders.Count);
            Assert.AreEqual(4, m.Orders[0].Ids.Count);
            Assert.AreEqual(2, m.Orders[1].Ids.Count);

            // Tất cả sang một vùng: lệnh cũ hết người nên biến mất.
            m.SelectAll();
            m.PointerDown(1, new WarPoint(0, 100), false);
            m.PointerUp(1, new WarPoint(0, 100), false);
            Assert.AreEqual(1, m.Orders.Count);
        }

        [Test]
        public void Free_SendsFreeAtMyPositionWithRadius10_AndRemovesOldOrders()
        {
            var sink = new Sink();
            IslandState s = WarState();
            s.players["me"].x = 12;
            s.players["me"].z = -8;
            var m = NewModel(s, sink);
            m.SelectAll();
            m.PointerDown(1, new WarPoint(100, 0), false);
            m.PointerUp(1, new WarPoint(100, 0), false);
            Assert.AreEqual(1, m.Orders.Count);
            Assert.IsTrue(m.Free());
            WarCommandMessage f = sink.Sent[1];
            Assert.AreEqual("free", f.kind);
            Assert.AreEqual(12.0, f.x, 1e-9);
            Assert.AreEqual(-8.0, f.z, 1e-9);
            Assert.AreEqual(10.0, f.r.Value, 1e-9);
            Assert.AreEqual(0, m.Orders.Count, "free không để lại vùng");
            StringAssert.Contains("tự do", m.Toast);
        }

        [Test]
        public void Send_ClampsTargetInsideMapHalf()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink, half: 240);
            m.SelectAll();
            Assert.IsTrue(m.Send("attack", new WarPoint(900, -900), 20));
            Assert.AreEqual(240.0, sink.Sent[0].x, 1e-9);
            Assert.AreEqual(-240.0, sink.Sent[0].z, 1e-9);
        }

        [Test]
        public void Send_NeverExceeds60Ids()
        {
            var sink = new Sink();
            IslandState s = WarState();
            for (int i = 100; i < 190; i++) s.players["bot" + i] = P("blue", true, i, 0);
            var m = NewModel(s, sink);
            m.SelectAll();
            Assert.Greater(m.Selected.Count, 60);
            Assert.IsTrue(m.Send("attack", new WarPoint(0, 0), 20));
            Assert.AreEqual(60, sink.Sent[0].ids.Length);
        }

        [Test]
        public void SendRejectedBySink_LeavesOrdersUntouched()
        {
            var sink = new Sink { Accept = false };
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            Assert.IsFalse(m.Send("attack", new WarPoint(0, 0), 20));
            Assert.AreEqual(0, m.Orders.Count);
        }

        [Test]
        public void WireDictionary_HasOnlySchemaFields()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            m.Send("hold", new WarPoint(5, 6), 25);
            Dictionary<string, object> w = sink.Sent[0].ToWire();
            CollectionAssert.AreEquivalent(new[] { "ids", "kind", "x", "z", "r" }, w.Keys);
            Assert.AreEqual("hold", w["kind"]);
        }

        // ------------------------------------------------------------------ clearOrders

        [Test]
        public void ClearOrders_ForgetsOrdersKeepsSelection_ResetAllForgetsBoth()
        {
            var sink = new Sink();
            var m = NewModel(WarState(), sink);
            m.SelectAll();
            m.Send("attack", new WarPoint(0, 0), 20);
            Assert.AreEqual(1, m.Orders.Count);
            m.ClearOrders();
            Assert.AreEqual(0, m.Orders.Count);
            Assert.AreEqual(6, m.Selected.Count);
            m.Send("hold", new WarPoint(0, 0), 20);
            m.ResetAll();
            Assert.AreEqual(0, m.Orders.Count);
            Assert.AreEqual(0, m.Selected.Count);
        }

        // ------------------------------------------------------------------ backdrop

        [Test]
        public void Backdrop_ShadesSeaShallowAndLand_TopRowIsMinusZ()
        {
            // Đất (cao 20 m) chỉ ở nửa z < 0, tức nửa trên màn hình.
            Func<double, double, double> h = (x, z) => z < 0 ? 20.0 : -10.0;
            Color32[] px = WarCommandBackdrop.BuildPixels(h, 100.0, 8);
            Color32 land = WarCommandBackdrop.Shade(20.0);
            Color32 sea = WarCommandBackdrop.Shade(-10.0);
            Assert.AreNotEqual(land.g, sea.g);
            // Hàng j = 7 (trên cùng của ảnh) ứng với z = −half.
            Assert.AreEqual(land.r, px[7 * 8 + 3].r);
            Assert.AreEqual(sea.r, px[0 * 8 + 3].r);
            Assert.AreNotEqual(WarCommandBackdrop.Shade(-1.0).b, WarCommandBackdrop.Shade(-10.0).b, "nước nông khác biển sâu");
        }

        // ------------------------------------------------------------------ controller

        private WarCommandController NewController(IslandState state)
        {
            var go = Track(new GameObject("WarCommandTest"));
            WarCommandController c = go.AddComponent<WarCommandController>();
            c.SetManualContext(state, "me");
            return c;
        }

        [Test]
        public void Controller_MKeyOpensOnlyWhenAllowed_ClosesWithM()
        {
            IslandState s = WarState();
            WarCommandController c = NewController(s);
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 0);
            Assert.IsTrue(c.IsOpen);
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 16);
            Assert.IsFalse(c.IsOpen);

            // Không phải war: không mở.
            s.battleMode = "squad";
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 32);
            Assert.IsFalse(c.IsOpen);
            s.battleMode = "war";

            // Đang gõ chat: không mở.
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true, TypingElsewhere = true }, 48);
            Assert.IsFalse(c.IsOpen);

            // Máy không mở được.
            c.StepFrame(s, "bot1", new WarCommandInput { MapPressed = true }, 64);
            Assert.IsFalse(c.IsOpen);
        }

        [Test]
        public void Controller_ClosesOnEscapeDeathAndMatchEnd_AndClearsOrdersAtMatchEnd()
        {
            IslandState s = WarState();
            WarCommandController c = NewController(s);
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 0);
            Assert.IsTrue(c.IsOpen);
            c.StepFrame(s, "me", new WarCommandInput { EscapePressed = true }, 10);
            Assert.IsFalse(c.IsOpen);

            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 20);
            s.players["me"].alive = false;
            c.StepFrame(s, "me", default, 30);
            Assert.IsFalse(c.IsOpen, "chết thì đóng");
            s.players["me"].alive = true;

            c.Model.SelectAll();
            c.Model.Send("attack", new WarPoint(0, 0), 20);
            Assert.AreEqual(1, c.Model.Orders.Count);
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 40);
            Assert.IsTrue(c.IsOpen);
            s.phase = "ended";
            c.StepFrame(s, "me", default, 50);
            Assert.IsFalse(c.IsOpen);
            Assert.AreEqual(0, c.Model.Orders.Count, "hết trận thì clearOrders");
            Assert.AreEqual(0, c.Model.Selected.Count);
        }

        [Test]
        public void Controller_KeysAQX_SelectAndFree_SendValidatedMessages()
        {
            IslandState s = WarState();
            WarCommandController c = NewController(s);
            var seen = new List<WarCommandMessage>();
            c.OnOutboundMessageValidated += seen.Add;
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 0);
            c.StepFrame(s, "me", new WarCommandInput { SelectAllPressed = true }, 10);
            Assert.AreEqual(6, c.Model.Selected.Count);
            c.StepFrame(s, "me", new WarCommandInput { SelectSquadPressed = true }, 20);
            Assert.AreEqual(4, c.Model.Selected.Count);
            c.StepFrame(s, "me", new WarCommandInput { FreePressed = true }, 30);
            Assert.AreEqual(1, seen.Count);
            Assert.AreEqual("free", seen[0].kind);
            Assert.AreEqual(4, seen[0].ids.Length);
        }

        [Test]
        public void Controller_BindRoot_WithUxmlFromResources_BuildsMapAndHelp()
        {
            VisualTreeAsset tree = Resources.Load<VisualTreeAsset>(WarCommandController.UxmlResource);
            Assert.IsNotNull(tree, "Resources/WarCommand.uxml phải nạp được");
            VisualElement root = tree.Instantiate();
            IslandState s = WarState();
            WarCommandController c = NewController(s);
            c.BindRoot(root);
            Assert.IsNotNull(c.MapElement);
            Assert.IsNotNull(root.Q<VisualElement>("wc-map-host"));
            Assert.IsNotNull(root.Q<Button>("wc-close"));
            Assert.AreSame(root.Q<VisualElement>("wc-map-host"), c.MapElement.parent);

            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 0);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("wc-root").style.display.value);
            c.StepFrame(s, "me", new WarCommandInput { SelectAllPressed = true }, 10);
            Assert.AreEqual("6 lính đã chọn", root.Q<Label>("wc-selected").text);
            c.StepFrame(s, "me", new WarCommandInput { MapPressed = true }, 20);
            Assert.AreEqual(DisplayStyle.None, root.Q<VisualElement>("wc-root").style.display.value);
        }

        [Test]
        public void Element_PointerToWorld_UsesSquareTransform()
        {
            IslandState s = WarState();
            WarCommandController c = NewController(s);
            var map = new WarCommandMapElement();
            map.Bind(c.Model, 200.0, Array.Empty<Site>(), null);
            Assert.AreEqual(200.0, c.Model.Half, 1e-9);
            Assert.GreaterOrEqual(map.MapTransform.Size, 1f);
        }
    }
}
