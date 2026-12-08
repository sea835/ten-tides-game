using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.CommsView;
using TenTides.Core;
using TenTides.Core.Comms;
using TenTides.Core.Protocol;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Comms
{
    public class CommsViewTests : InputTestFixture
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public override void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();

            base.TearDown();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private static IslandState MakeBattleState(string battleMode = "squad", string phase = "battle")
        {
            return new IslandState
            {
                mode = "battle",
                battleMode = battleMode,
                phase = phase,
                ticketsBlue = 285,
                ticketsRed = 240,
                timeLeft = 420,
            };
        }

        private static PlayerState MakePlayer(string name, string team, bool alive, double x, double y, double z, ushort kills = 0, bool bot = false, string cls = "assault")
        {
            var p = new PlayerState
            {
                name = name,
                team = team,
                alive = alive,
                hp = (short)(alive ? 85 : 0),
                maxHp = 100,
                x = x,
                y = y,
                z = z,
                kills = kills,
                bot = bot,
                kit = new KitState { active = "primary1", primary1 = "m416", armor = 2, helmet = 1 },
                gear = new GearState { cls = cls },
            };
            return p;
        }

        // ------------------------------------------------------------------ 1. Input giả -> Ping / Radio / Chat hợp lệ qua MessageValidator

        [Test]
        public void CommsInput_ActionAsset_BindsExpectedCommsAndSpectateKeys()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();

            using var input = new CommsInput();
            input.EnableAll();

            // Tab -> Scoreboard, Backquote -> RadioWheel, Enter -> Chat
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Tab, Key.Backquote, Key.Enter));
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 << (int)UnityEngine.InputSystem.LowLevel.MouseButton.Middle });
            InputSystem.Update();

            Assert.IsTrue(input.Scoreboard.IsPressed());
            Assert.IsTrue(input.RadioWheel.WasPressedThisFrame());
            Assert.IsTrue(input.Chat.WasPressedThisFrame());
            Assert.IsTrue(input.Ping.WasPressedThisFrame());

            // Spectate Q/E/Space
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Q, Key.E, Key.Space));
            InputSystem.Update();

            Assert.IsTrue(input.PrevTarget.WasPressedThisFrame());
            Assert.IsTrue(input.NextTarget.WasPressedThisFrame());
            Assert.IsTrue(input.FreeCamToggle.WasPressedThisFrame());
            Assert.IsTrue(input.SkipKillcam.WasPressedThisFrame());
        }

        [Test]
        public void CommsController_FakePingRadioChatInputs_ProduceMessageValidatorValidPayloads()
        {
            var camGo = Track(new GameObject("TestCam"));
            var cam = camGo.AddComponent<Camera>();
            // Đặt camera Unity tại (0, 1.6, 0) nhìn dọc +Z (web cũng là (0, 1.6, 0) nhìn +Z).
            cam.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.identity);

            var ctrlGo = Track(new GameObject("CommsCtrlTest"));
            var world = ctrlGo.AddComponent<CommsWorld>();
            var ctrl = ctrlGo.AddComponent<CommsController>();
            ctrl.SetReferences(null, null, null, world, null, null, null, cam);

            IslandState state = MakeBattleState("squad", "battle");
            state.players["me"] = MakePlayer("Toi", "blue", true, 0, 0, 0);
            state.players["e1"] = MakePlayer("Dich1", "red", true, 0, 0, 20);
            state.groundItems["g1"] = new GroundItemState { itemId = "armor:3", x = 5, y = 0, z = 12 };
            ctrl.SetManualContext(state, "me", overrideProbePhysicsT: 20.0, overrideHeightAt: (_, _) => 0.0);

            var sent = new List<(string Name, object Msg)>();
            ctrl.OnOutboundMessageValidated += (name, msg) => sent.Add((name, msg));

            // 1) Quick ping vào địch ở +Z 20m -> PingMessage("enemy") hợp lệ
            var pingTapDown = new CommsControlInput { PingDown = true, PingHeld = true };
            var pingTapUp = new CommsControlInput { PingUp = true };
            ctrl.StepFrame(state, "me", in pingTapDown, 1000.0);
            ctrl.StepFrame(state, "me", in pingTapUp, 1050.0);
            Assert.AreEqual(0, sent.Count, "Quick tap waits DoubleMs window before sending");
            var idle = new CommsControlInput();
            ctrl.StepFrame(state, "me", in idle, 1000.0 + 50.0 + CommsRules.DoubleMs + 10.0);

            Assert.AreEqual(1, sent.Count);
            Assert.AreEqual(MessageNames.Ping, sent[0].Name);
            var enemyPing = sent[0].Msg as PingMessage;
            Assert.IsNotNull(enemyPing);
            Assert.AreEqual(PingMessage.KindValues.Enemy, enemyPing.kind);
            Assert.AreEqual("e1", enemyPing.target);
            Assert.IsNull(MessageValidator.Validate(enemyPing));

            // 2) Double-click ping trong DoubleMs -> PingMessage("danger") hợp lệ
            sent.Clear();
            ctrl.StepFrame(state, "me", in pingTapDown, 2000.0);
            ctrl.StepFrame(state, "me", in pingTapUp, 2030.0);
            ctrl.StepFrame(state, "me", in pingTapDown, 2120.0); // bấm lần 2 trước DoubleMs
            Assert.AreEqual(1, sent.Count);
            var dangerPing = sent[0].Msg as PingMessage;
            Assert.IsNotNull(dangerPing);
            Assert.AreEqual(PingMessage.KindValues.Danger, dangerPing.kind);
            Assert.IsNull(dangerPing.target);
            Assert.IsNull(MessageValidator.Validate(dangerPing));

            // 3) Giữ chuột giữa mở vòng chọn dấu + kéo chuột lên (InputSystem +Y) -> ô 0 ("attack")
            sent.Clear();
            var pingHoldDown = new CommsControlInput { PingDown = true, PingHeld = true };
            var pingHoldMoveUp = new CommsControlInput { PingHeld = true, LookDelta = new Vector2(0f, 60f) };
            var pingHoldUp = new CommsControlInput { PingUp = true };
            ctrl.StepFrame(state, "me", in pingHoldDown, 3000.0);
            ctrl.StepFrame(state, "me", new CommsControlInput { PingHeld = true }, 3250.0); // > PingHoldMs (220ms)
            Assert.IsTrue(ctrl.IsPingWheelOpen);
            ctrl.StepFrame(state, "me", in pingHoldMoveUp, 3260.0);
            Assert.AreEqual(0, ctrl.PingWheelPick, "Moving cursor UP selects top slice (0 = attack)");
            ctrl.StepFrame(state, "me", in pingHoldUp, 3300.0);
            Assert.IsFalse(ctrl.IsPingWheelOpen);
            Assert.AreEqual(1, sent.Count);
            var wheelPing = sent[0].Msg as PingMessage;
            Assert.IsNotNull(wheelPing);
            Assert.AreEqual(CommsRules.PingWheel[0], wheelPing.kind);
            Assert.IsNull(MessageValidator.Validate(wheelPing));

            // 4) Giữ phím Radio (~) + kéo chuột sang phải -> ô 2 ("medic"), thả -> RadioMessage hợp lệ
            sent.Clear();
            ctrl.StepFrame(state, "me", new CommsControlInput { RadioDown = true, RadioHeld = true }, 4000.0);
            Assert.IsTrue(ctrl.IsRadioWheelOpen);
            ctrl.StepFrame(state, "me", new CommsControlInput { RadioHeld = true, LookDelta = new Vector2(60f, 0f) }, 4020.0);
            Assert.AreEqual(2, ctrl.RadioWheelPick, "Moving cursor RIGHT on 8-slice radio wheel selects index 2 (medic)");
            ctrl.StepFrame(state, "me", new CommsControlInput { RadioUp = true }, 4050.0);
            Assert.IsFalse(ctrl.IsRadioWheelOpen);
            Assert.AreEqual(1, sent.Count);
            Assert.AreEqual(MessageNames.Radio, sent[0].Name);
            var radioMsg = sent[0].Msg as RadioMessage;
            Assert.IsNotNull(radioMsg);
            Assert.AreEqual("medic", radioMsg.line);
            Assert.IsNull(MessageValidator.Validate(radioMsg));

            // 5) Chat: Enter mở ô chat, gửi chuỗi có khoảng trắng thừa -> cắt trim và kiểm tra qua MessageValidator; spam nhanh bị chặn
            sent.Clear();
            ctrl.StepFrame(state, "me", new CommsControlInput { ChatTogglePressed = true }, 5000.0);
            Assert.IsTrue(ctrl.IsChatOpen);
            ctrl.StepFrame(state, "me", new CommsControlInput { SubmitChatPressed = true, ChatDraft = "   Xin chào đội!   " }, 5100.0);
            Assert.IsFalse(ctrl.IsChatOpen);
            Assert.AreEqual(1, sent.Count);
            Assert.AreEqual(MessageNames.Chat, sent[0].Name);
            var chatMsg = sent[0].Msg as ChatMessage;
            Assert.IsNotNull(chatMsg);
            Assert.AreEqual("Xin chào đội!", chatMsg.text);
            Assert.IsNull(MessageValidator.Validate(chatMsg));

            // Thử gửi lại trong vòng < 700ms (ChatMinIntervalMs) -> bị chặn nhịp
            Assert.IsFalse(ctrl.TrySendChat("Spam nhanh", 5400.0));
            Assert.IsTrue(ctrl.TrySendChat("Sau 700ms hợp lệ", 5900.0));
            Assert.AreEqual(2, sent.Count);
        }

        // ------------------------------------------------------------------ 2. CommsWorld marker projection & edge clamp

        [Test]
        public void CommsWorld_StepMarkers_ProjectsInFrontClampsBehindAndTracksDistance()
        {
            var camGo = Track(new GameObject("WorldCam"));
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.aspect = 16f / 9f;
            cam.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); // nhìn +Z

            var go = Track(new GameObject("CommsWorldTest"));
            var cw = go.AddComponent<CommsWorld>();

            IslandState state = MakeBattleState("squad", "battle");
            state.players["e1"] = MakePlayer("Dich1", "red", true, 0, 0, 30);

            // Ping 1: phía trước (+Z 30m), Ping 2: sau lưng (-Z 25m)
            cw.AddPing(new PingBroadcast { from = "mate", name = "Binh", kind = "enemy", target = "e1", x = 0, y = 0, z = 30, ttl = 6000 }, "me", 1000.0);
            cw.AddPing(new PingBroadcast { from = "me", name = "Toi", kind = "loot", item = "armor:3", x = 5, y = 0, z = -25, ttl = 12000 }, "me", 1000.0);

            // Di chuyển địch sang (0, 0, 40) và kiểm tra marker bám theo địch
            state.players["e1"].z = 40;
            var markers = new List<PingMarkerHudItem>();
            cw.StepMarkers(state, "me", cam, 1920f, 1080f, Vector3.zero, 1500.0, markers);

            Assert.AreEqual(2, markers.Count);
            Assert.IsFalse(markers[0].Edge, "Front ping should not be clamped to edge");
            Assert.AreEqual(40, markers[0].DistanceMeters, "Enemy ping should track moved enemy to 40m");
            StringAssert.Contains("Phát hiện địch!", markers[0].Text);
            StringAssert.Contains("Binh", markers[0].Text);

            Assert.IsTrue(markers[1].Edge, "Ping behind camera must clamp to edge with arrow");
            StringAssert.Contains("Áo giáp cấp 3", markers[1].Text);
            Assert.AreEqual(25, markers[1].DistanceMeters); // Hypot(5, 0, -25) = 25.495 -> Round = 25

            // Quá TTL của enemy (1000 + 6000 = 7000) -> chỉ còn loot
            cw.StepMarkers(state, "me", cam, 1920f, 1080f, Vector3.zero, 7500.0, markers);
            Assert.AreEqual(1, markers.Count);
            Assert.AreEqual("loot", markers[0].Kind);
        }

        // ------------------------------------------------------------------ 3. Killcam chọn đúng khung theo Core Killcam + ReplayBuffer

        [Test]
        public void KillcamController_RecordsAndReplaysCorrectWindowAndCameraFromCoreKillcam()
        {
            var camGo = Track(new GameObject("KcCam"));
            var cam = camGo.AddComponent<Camera>();

            var kcGo = Track(new GameObject("KillcamTest"));
            var kc = kcGo.AddComponent<KillcamController>();
            kc.SetReferences(null, null, cam);

            IslandState state = MakeBattleState("squad", "battle");
            state.players["me"] = MakePlayer("Toi", "blue", true, 2, 0, 10);
            state.players["k1"] = MakePlayer("SatThu", "red", true, 12, 1, 30);
            state.players["k1"].rotY = 0.5;
            state.players["k1"].aimPitch = -0.1;

            // Ghi băng 20 Hz trong 6 giây (t = 10.0 .. 16.0), di chuyển sát thủ dần dần.
            for (int step = 0; step <= 120; step++)
            {
                double t = 10.0 + step * 0.05;
                state.players["k1"].x = 10.0 + step * 0.05;
                state.players["k1"].z = 25.0 + step * 0.04;
                kc.StepFrame(state, "me", t, 0.05f, cam, skipPressed: false);
            }

            // Ghi một phát bắn của sát thủ ở t = 15.6s
            kc.RecordManualShot(new ShotMessage
            {
                id = "k1",
                w = "m416",
                o = new[] { 15.5, 1.5, 29.5 },
                e = new[] { new[] { 2.0, 1.4, 10.0 } },
                s = 0,
            }, 15.6);

            var replayedShots = new List<(ShotRec Shot, bool FromKiller)>();
            kc.OnReplayShot += (s, fromKiller) => replayedShots.Add((s, fromKiller));

            // Người chơi chết ở t = 16.05s và KillState xuất hiện trong feed
            state.players["me"].alive = false;
            state.feed.items.Add(new KillState { killer = "k1", victim = "me", weapon = "m416", headshot = true, n = 1 });

            double deathTime = 16.05;
            kc.StepFrame(state, "me", deathTime, 0.05f, cam, skipPressed: false);

            Assert.IsTrue(kc.IsActive, "Killcam must start when killer track and window >= MinWindow");
            Assert.AreEqual("k1", kc.KillerId);
            Assert.AreEqual(deathTime - KillcamRules.Before, kc.ActiveWindow.T0, 1e-6);
            Assert.AreEqual(deathTime + KillcamRules.After, kc.ActiveWindow.TEnd, 1e-6);
            Assert.IsTrue(kc.CurrentHudSnapshot.Active);
            Assert.AreEqual("SatThu", kc.CurrentHudSnapshot.KillerName);
            Assert.IsTrue(kc.CurrentHudSnapshot.Headshot);

            // Kiểm tra khung đầu tiên đặt camera đúng công thức KillcamView.CameraWant (chuyển sang Unity x = -webX).
            ReplayPose kp0 = kc.GetReplayPose("k1");
            Assert.IsNotNull(kp0);
            double eyeH = KillcamView.EyeHeight(kp0.Prone, kp0.Crouching);
            V3 expectedCamWeb = KillcamView.CameraWant(kp0.X, kp0.Y, kp0.Z, kp0.RotY, eyeH);
            Vector3 expectedCamUnity = NetClient.WebToUnityPosition(expectedCamWeb.X, expectedCamWeb.Y, expectedCamWeb.Z);
            Assert.AreEqual(expectedCamUnity.x, kc.CurrentCameraUnityPos.x, 1e-3f);
            Assert.AreEqual(expectedCamUnity.y, kc.CurrentCameraUnityPos.y, 1e-3f);
            Assert.AreEqual(expectedCamUnity.z, kc.CurrentCameraUnityPos.z, 1e-3f);

            // Tua đến gần cuối (t = deathTime + 5.05s -> rt = 16.05 + 0.05? Wait: rt = T0 + (now - Started) = 11.05 + 5.05 = 16.10s)
            // Phát bắn ở t = 15.6s phải được phát lại!
            kc.StepFrame(state, "me", deathTime + 5.05, 0.05f, cam, skipPressed: false);
            Assert.IsTrue(kc.IsActive);
            Assert.GreaterOrEqual(replayedShots.Count, 1, "Shot recorded inside replay window must replay");
            Assert.IsTrue(replayedShots[0].FromKiller);

            // Bỏ qua bằng Space -> dừng ngay
            kc.StepFrame(state, "me", deathTime + 5.10, 0.05f, cam, skipPressed: true);
            Assert.IsFalse(kc.IsActive, "Skip must stop killcam immediately");
            Assert.IsFalse(kc.CurrentHudSnapshot.Active);
        }

        // ------------------------------------------------------------------ 4. Spectator xoay vòng đúng thứ tự theo Core Spectate

        [Test]
        public void SpectatorController_CyclesAliveTeammatesInOrder_AndSupportsFreeCamUntilRespawn()
        {
            var camGo = Track(new GameObject("SpecCam"));
            var cam = camGo.AddComponent<Camera>();

            var spGo = Track(new GameObject("SpectatorTest"));
            var sp = spGo.AddComponent<SpectatorController>();
            sp.SetReferences(null, null, null, null, null, cam);

            IslandState state = MakeBattleState("squad", "battle");
            state.players["me"] = MakePlayer("Toi", "blue", alive: false, 0, 0, 0);
            state.players["m1"] = MakePlayer("DongDoi1", "blue", alive: true, 10, 0, 10);
            state.players["m_dead"] = MakePlayer("DongDoiGuc", "blue", alive: false, 15, 0, 15);
            state.players["m2"] = MakePlayer("DongDoi2", "blue", alive: true, 20, 0, 20);
            state.players["e1"] = MakePlayer("Dich1", "red", alive: true, 50, 0, 50);

            // Trong lúc killcam đang chạy -> Spectator chưa chiếm quyền
            var none = new SpectateControlInput();
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: true, in none, (_, _) => 0.0, 240.0);
            Assert.IsFalse(sp.IsWatching);

            // Killcam xong -> Spectator tự chọn đồng đội sống đầu tiên ("m1")
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: false, in none, (_, _) => 0.0, 240.0);
            Assert.IsTrue(sp.IsWatching);
            Assert.AreEqual("m1", sp.SpectatingId);
            Assert.AreEqual("DongDoi1", sp.CurrentHudSnapshot.TargetName);

            // Bấm E (Next) -> chuyển sang "m2" (bỏ qua "m_dead" và không nhảy sang địch "e1")
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: false, new SpectateControlInput { NextPressed = true }, (_, _) => 0.0, 240.0);
            Assert.AreEqual("m2", sp.SpectatingId);

            // Bấm E lần nữa -> xoay vòng lại "m1"
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: false, new SpectateControlInput { NextPressed = true }, (_, _) => 0.0, 240.0);
            Assert.AreEqual("m1", sp.SpectatingId);

            // Bấm Q (Prev) -> xoay ngược lại "m2"
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: false, new SpectateControlInput { PrevPressed = true }, (_, _) => 0.0, 240.0);
            Assert.AreEqual("m2", sp.SpectatingId);

            // Bấm Space -> bật camera tự do và bay về trước
            V3 startBefore = CommsUtils.UnityToWebV3(cam.transform.position);
            sp.StepFrame(state, "me", 0.05f, cam, killcamActive: false,
                new SpectateControlInput { FreeCamTogglePressed = true, FlyMove = new Vector2(0f, 1f), FlyFast = true },
                (_, _) => 0.0, 240.0);
            Assert.IsTrue(sp.FreeCam);
            Assert.IsTrue(sp.CurrentHudSnapshot.FreeCam);
            Assert.Greater(sp.FreeCamWebPos.Y, 1.2); // kẹp trên mặt đất >= 1.2m
            Assert.AreNotEqual(startBefore.Z, sp.FreeCamWebPos.Z);

            // Hồi sinh -> Spectator tắt và nhả camera
            state.players["me"].alive = true;
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: false, in none, (_, _) => 0.0, 240.0);
            Assert.IsFalse(sp.IsWatching);
            Assert.IsFalse(sp.FreeCam);
            Assert.IsNull(sp.SpectatingId);

            // Chế độ "war" không bật Spectator (theo Core Spectate.Watching)
            state.battleMode = "war";
            state.players["me"].alive = false;
            sp.StepFrame(state, "me", 0.016f, cam, killcamActive: false, in none, (_, _) => 0.0, 240.0);
            Assert.IsFalse(sp.IsWatching);
        }

        // ------------------------------------------------------------------ 5. Bảng điểm Tab sắp xếp đúng từ state giả

        [Test]
        public void CommsScoreboard_BuildsTwoTeamsAndSortsByScoreKillsDeathsAliveName()
        {
            IslandState state = MakeBattleState("war", "battle");
            state.players["b_low"] = MakePlayer("Zeta", "blue", alive: true, 0, 0, 0, kills: 1, bot: false, cls: "recon");
            state.players["b_top"] = MakePlayer("Alpha", "blue", alive: true, 0, 0, 0, kills: 4, bot: false, cls: "assault");
            state.players["b_tie_dead"] = MakePlayer("Bravo", "blue", alive: false, 0, 0, 0, kills: 2, bot: true, cls: "support");
            state.players["b_tie_less_deaths"] = MakePlayer("Charlie", "blue", alive: true, 0, 0, 0, kills: 2, bot: false, cls: "engineer");
            state.players["r1"] = MakePlayer("RedOne", "red", alive: true, 0, 0, 0, kills: 3, bot: false);
            state.players["r2"] = MakePlayer("RedTwo", "red", alive: false, 0, 0, 0, kills: 5, bot: false);

            // Lịch sử feed: b_tie_dead chết 2 lần, b_tie_less_deaths chết 1 lần, r2 chết 1 lần
            state.feed.items.Add(new KillState { killer = "r1", victim = "b_tie_dead", n = 1 });
            state.feed.items.Add(new KillState { killer = "r2", victim = "b_tie_dead", n = 2 });
            state.feed.items.Add(new KillState { killer = "r1", victim = "b_tie_less_deaths", n = 3 });
            state.feed.items.Add(new KillState { killer = "b_top", victim = "r2", n = 4 });

            var sb = new CommsScoreboard();
            var pings = new Dictionary<string, int>
            {
                ["b_top"] = 24,
                ["b_tie_less_deaths"] = 41,
                ["b_low"] = 33,
                ["r1"] = 58,
                ["r2"] = 19,
            };

            var snap = new ScoreboardSnapshot();
            sb.BuildSnapshot(state, "b_tie_less_deaths", pings, null, snap);

            Assert.IsTrue(snap.IsTeamMode);
            Assert.AreEqual(4, snap.BlueRows.Count);
            Assert.AreEqual(2, snap.RedRows.Count);
            Assert.AreEqual(3, snap.BlueAlive);
            Assert.AreEqual(1, snap.RedAlive);

            // Thứ tự Phe Xanh: b_top (400) -> b_tie_less_deaths (200, 1D) -> b_tie_dead (200, 2D) -> b_low (100)
            Assert.AreEqual("b_top", snap.BlueRows[0].Id);
            Assert.AreEqual(400, snap.BlueRows[0].Score);
            Assert.AreEqual(24, snap.BlueRows[0].PingMs);

            Assert.AreEqual("b_tie_less_deaths", snap.BlueRows[1].Id);
            Assert.IsTrue(snap.BlueRows[1].IsMe);
            Assert.AreEqual(1, snap.BlueRows[1].Deaths);

            Assert.AreEqual("b_tie_dead", snap.BlueRows[2].Id);
            Assert.IsTrue(snap.BlueRows[2].Bot);
            Assert.AreEqual(2, snap.BlueRows[2].Deaths);

            Assert.AreEqual("b_low", snap.BlueRows[3].Id);

            // Thứ tự Phe Đỏ: r2 (500) -> r1 (300)
            Assert.AreEqual("r2", snap.RedRows[0].Id);
            Assert.AreEqual("r1", snap.RedRows[1].Id);
        }

        // ------------------------------------------------------------------ 6. CommsHud.uxml/.uss binds cleanly and renders all panels

        [Test]
        public void CommsHudController_BindsUxmlAndUpdatesChatRadioKillcamSpectatorAndScoreboard()
        {
            VisualTreeAsset asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(CommsHudController.DefaultUxmlPath);
            Assert.IsNotNull(asset, $"Missing {CommsHudController.DefaultUxmlPath}");

            VisualElement root = asset.CloneTree();
            var go = Track(new GameObject("CommsHudCtrlTest"));
            var hud = go.AddComponent<CommsHudController>();
            hud.BindRoot(root);
            Assert.IsTrue(hud.IsBound);

            var snap = new CommsHudSnapshot
            {
                RadioWheelOpen = true,
                RadioWheelPick = 2,
                ChatOpen = true,
                ChatChannelLabel = "Đội",
                Killcam = new KillcamHudSnapshot
                {
                    Active = true,
                    KillerName = "SatThu",
                    WeaponLabel = "M416",
                    Headshot = true,
                    DistanceMeters = 42,
                    Progress01 = 0.5f,
                },
                Spectator = new SpectatorHudSnapshot
                {
                    Active = true,
                    EverAlive = true,
                    SquadMode = true,
                    TargetName = "DongDoi1",
                    Hp = 75f,
                    MaxHp = 100f,
                    WeaponLabel = "AKM",
                    ArmorLevel = 2,
                    HelmetLevel = 1,
                },
            };
            snap.RadioFeed.Add(new RadioFeedHudItem { Key = 1, Name = "An", Text = "Cần y tế", Mine = false });
            snap.ChatFeed.Add(new ChatFeedHudItem { Key = 1, Name = "Bình", Text = "Tấn công cứ điểm B!", Channel = "room", Mine = true });
            snap.Markers.Add(new PingMarkerHudItem { Key = 1, Kind = "enemy", Text = "Phát hiện địch! · An", DistanceMeters = 55, ScreenX = 640f, ScreenY = 320f });

            snap.Scoreboard.Visible = true;
            snap.Scoreboard.IsTeamMode = true;
            snap.Scoreboard.ModeLabel = "Chiến trường 50 vs 50";
            snap.Scoreboard.TimeLeftSeconds = 305;
            snap.Scoreboard.BlueTickets = 260;
            snap.Scoreboard.RedTickets = 210;
            snap.Scoreboard.BlueAlive = 1;
            snap.Scoreboard.RedAlive = 1;
            snap.Scoreboard.BlueRows.Add(new ScoreboardRow { Id = "p1", Name = "Minh", Team = "blue", RoleTag = "A", Kills = 6, Deaths = 1, Score = 600, PingMs = 22, Alive = true, IsMe = true });
            snap.Scoreboard.RedRows.Add(new ScoreboardRow { Id = "r1", Name = "DichA", Team = "red", RoleTag = "R", Kills = 4, Deaths = 2, Score = 400, PingMs = 45, Alive = true });

            hud.SetSnapshot(snap);
            hud.Refresh();

            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("cm-radio-wheel").style.display.value);
            Assert.AreEqual(CommsRules.RadioText[CommsRules.RadioWheel[2]], root.Q<Label>("cm-radio-hub").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("cm-chat-input-row").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("cm-killcam").style.display.value);
            StringAssert.Contains("SatThu", root.Q<Label>("cm-kc-who").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("cm-spectate").style.display.value);
            Assert.AreEqual("DongDoi1", root.Q<Label>("cm-sp-name").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("cm-scoreboard").style.display.value);
            Assert.AreEqual("PHE XANH", root.Q<Label>("cm-sb-blue-title").text);
            StringAssert.Contains("260", root.Q<Label>("cm-sb-blue-info").text);
            StringAssert.Contains("210", root.Q<Label>("cm-sb-red-info").text);
        }
    }
}
