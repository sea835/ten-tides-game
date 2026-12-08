using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Air
{
    public class AirViewTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private readonly List<InputDevice> _devices = new List<InputDevice>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _devices.Count - 1; i >= 0; i--)
            {
                if (_devices[i] != null && _devices[i].added)
                {
                    InputSystem.RemoveDevice(_devices[i]);
                }
            }
            _devices.Clear();

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private static IslandState MakeAirState()
        {
            return new IslandState
            {
                mode = "battle",
                battleMode = "war",
                phase = "battle",
            };
        }

        [Test]
        public void ReconcileState_SpawnsOneHeliAndOneAa_WithExpectedGameObjectsAndWorldColliders()
        {
            var worldGo = Track(new GameObject("AirWorldTest"));
            var aw = worldGo.AddComponent<AirWorld>();

            IslandState state = MakeAirState();
            state.vehicles["h1"] = new VehicleState
            {
                kind = "heli",
                x = 10, y = 2, z = 20,
                rotY = 0.4,
                hp = (short)HeliSpec.Hp,
                rockets = (byte)HeliSpec.Rockets,
                flares = (byte)HeliSpec.Flares,
                team = "blue",
            };
            state.vehicles["aa1"] = new VehicleState
            {
                kind = "aa",
                x = -12, y = 0, z = 8,
                rotY = 1.1,
                hp = (short)AirGeometry.AaEmplacementSpec.Hp,
                team = "red",
            };
            state.traps["uav1"] = new TrapState { defId = "uav", team = "blue", x = 0, y = UavSpec.Height, z = 0, hp = 20 };
            state.airdrops["drop1"] = new AirdropState { x = 5, y = 40, z = -5, ground = 0, landed = false };
            state.projectiles["tow1"] = new ProjectileState { itemId = "tow", x = 0, y = 10, z = 0 };

            aw.ReconcileState(state);

            Assert.AreEqual(2, aw.SpawnedCount, "Expected 1 heli + 1 AA");
            Assert.AreEqual(1, aw.HeliCount);
            Assert.AreEqual(1, aw.AaCount);
            Assert.AreEqual(1, aw.UavCount);
            Assert.AreEqual(1, aw.AirdropCount);
            Assert.AreEqual(1, aw.TowCount);

            int worldLayer = LayerMask.NameToLayer("World");
            Assert.GreaterOrEqual(worldLayer, 0, "World layer must exist");

            // Kiểm tra trực thăng: đúng collider HeliSpec.Half và đủ bộ phận thủ tục.
            Assert.IsTrue(aw.TryGetEntry("h1", out AirWorld.AirEntry heli));
            Assert.IsNotNull(heli.Visuals?.Root);
            Assert.IsNotNull(heli.Visuals.PrimaryCollider);
            Assert.AreEqual(worldLayer, heli.Visuals.PrimaryCollider.gameObject.layer);
            Assert.AreEqual(new Vector3((float)(HeliSpec.Half[0] * 2), (float)(HeliSpec.Half[1] * 2), (float)(HeliSpec.Half[2] * 2)), heli.Visuals.PrimaryCollider.size);
            Assert.AreEqual(new Vector3(0f, (float)HeliSpec.Half[1], 0f), heli.Visuals.PrimaryCollider.center);
            Assert.AreEqual(1, heli.Visuals.Root.GetComponentsInChildren<Collider>(true).Length, "Heli should only have 1 collider");
            Assert.IsNotNull(heli.Visuals.MainRotorPivot);
            Assert.IsNotNull(heli.Visuals.TailRotorPivot);
            Assert.IsNotNull(heli.Visuals.Gun1YawPivot);
            Assert.IsNotNull(heli.Visuals.Gun2YawPivot);

            // Kiểm tra ụ AA: đúng collider AaEmplacementSpec.Half trên layer World.
            Assert.IsTrue(aw.TryGetEntry("aa1", out AirWorld.AirEntry aa));
            Assert.IsNotNull(aa.Visuals?.Root);
            Assert.IsNotNull(aa.Visuals.PrimaryCollider);
            Assert.AreEqual(worldLayer, aa.Visuals.PrimaryCollider.gameObject.layer);
            double[] aaHalf = AirGeometry.AaEmplacementSpec.Half;
            Assert.AreEqual(new Vector3((float)(aaHalf[0] * 2), (float)(aaHalf[1] * 2), (float)(aaHalf[2] * 2)), aa.Visuals.PrimaryCollider.size);
            Assert.AreEqual(new Vector3(0f, (float)aaHalf[1], 0f), aa.Visuals.PrimaryCollider.center);
            Assert.AreEqual(1, aa.Visuals.Root.GetComponentsInChildren<Collider>(true).Length, "AA should only have 1 collider");
            Assert.IsNotNull(aa.Visuals.TurretPivot);
            Assert.IsNotNull(aa.Visuals.GunPivot);

            // Xoá ụ AA khỏi state -> huỷ GameObject tương ứng.
            state.vehicles.Remove("aa1");
            aw.ReconcileState(state);
            Assert.AreEqual(1, aw.SpawnedCount);
            Assert.AreEqual(0, aw.AaCount);
            Assert.IsFalse(aw.TryGetEntry("aa1", out _));
        }

        [Test]
        public void HeliFlight300TicksOnFrontier_UnityTransformMatchesCoreHeliFlightWithin1mm()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("frontier", out MapMeta meta, out MapPlacements placements, out _, out string err), err);
            ITerrain terrain = WarMaps.TerrainOf("frontier");
            MapLayout layout = MapScatter.BuildLayout(placements);
            BoxIndex index = Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
            double half = meta != null && meta.half > 0 ? meta.half : 240.0;
            var map = new VehicleMap(terrain, index, half);

            double startX = 0.0;
            double startZ = 0.0;
            double startY = HeliFlight.Ground(map, startX, startZ);
            double startRot = 0.25;

            var worldGo = Track(new GameObject("AirWorldFrontier"));
            var aw = worldGo.AddComponent<AirWorld>();
            aw.SetVehicleMapOverride(map);

            var ctrlGo = Track(new GameObject("HeliControllerFrontier"));
            var ctrl = ctrlGo.AddComponent<HeliController>();
            ctrl.SetReferences(null, null, null, aw, null, null);

            IslandState state = MakeAirState();
            state.vehicles["h1"] = new VehicleState
            {
                kind = "heli",
                x = startX, y = startY, z = startZ,
                rotY = startRot,
                hp = (short)HeliSpec.Hp,
                rockets = (byte)HeliSpec.Rockets,
                flares = (byte)HeliSpec.Flares,
                team = "blue",
                driver = "me",
            };
            var me = new PlayerState { alive = true, team = "blue", vehicle = "h1", x = startX, y = startY, z = startZ };
            state.players["me"] = me;
            aw.ReconcileState(state);

            var corePose = new HeliPose(startX, startY, startZ, startRot, 0.0, 0.0);
            var coreMotion = new HeliMotion(0.0, 0.0, 0.0);
            const double dt = 1.0 / 60.0;
            double nowMs = 5000.0;

            for (int tick = 0; tick < 300; tick++)
            {
                bool climb = tick < 120;
                bool descend = tick >= 240;
                bool pitchFwd = tick >= 40 && tick < 200;
                bool pitchBack = tick >= 200 && tick < 250;
                bool yawRight = tick >= 60 && tick < 140;
                bool yawLeft = tick >= 140 && tick < 180;
                bool strafeRight = tick >= 100 && tick < 160;

                nowMs += dt * 1000.0;

                var keys = new HeliKeys(
                    w: pitchFwd,
                    a: yawLeft,
                    s: pitchBack,
                    d: yawRight,
                    q: false,
                    e: strafeRight,
                    space: climb,
                    shift: descend,
                    ctrl: false,
                    alt: true); // Alt giữ góc nhìn tự do để yaw chỉ theo A/D

                // Khi Alt == true, viewYaw không ảnh hưởng ControlsFromKeys.
                HeliInput hi = AirClient.ControlsFromKeys(keys, 0.0, corePose.RotY);
                HeliStepResult coreStep = HeliFlight.Step(map, corePose, coreMotion, hi, dt);
                corePose = coreStep.Pose;
                coreMotion = coreStep.Motion;

                var input = new HeliControlInput
                {
                    W = keys.W, A = keys.A, S = keys.S, D = keys.D,
                    Q = keys.Q, E = keys.E, Space = keys.Space, Shift = keys.Shift,
                    Alt = true,
                    SeatRequest = -1,
                };
                ctrl.StepFrame(state, "me", me, in input, (float)dt, nowMs);
                aw.StepVisuals(state, (float)dt, nowMs / 1000.0);
            }

            Assert.IsTrue(aw.TryGetEntry("h1", out AirWorld.AirEntry entry));
            Vector3 actualUnity = entry.Visuals.Root.transform.position;
            Vector3 expectedUnity = NetClient.WebToUnityPosition(corePose.X, corePose.Y, corePose.Z);

            float distErr = Vector3.Distance(actualUnity, expectedUnity);
            Assert.LessOrEqual(distErr, 0.001f, $"Expected <= 1mm after 300 ticks, got {distErr * 1000f:F3} mm");

            Quaternion expectedRot = AirUtils.WebHeliRotation(corePose.RotY, corePose.Tilt, corePose.Roll);
            float angErr = Quaternion.Angle(entry.Visuals.Root.transform.rotation, expectedRot);
            Assert.LessOrEqual(angErr, 0.05f, $"Expected rotation error <= 0.05 deg, got {angErr:F3} deg");
            Assert.Greater(Mathf.Abs(entry.RotorAngle), 1f, "Main rotor should spin during flight");
        }

        [Test]
        public void FakeKeyboardAndMouseInput_ProducesValidMessagesThroughMessageValidator()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            _devices.Add(kb);
            _devices.Add(mouse);

            var airInput = new AirInput();
            try
            {
                airInput.EnableAll();

                var worldGo = Track(new GameObject("AirWorldInput"));
                var aw = worldGo.AddComponent<AirWorld>();

                var heliGo = Track(new GameObject("HeliCtrlInput"));
                var heliCtrl = heliGo.AddComponent<HeliController>();
                heliCtrl.SetReferences(null, null, null, aw, null, null);
                heliCtrl.SetInput(airInput);

                var aaGo = Track(new GameObject("AaCtrlInput"));
                var aaCtrl = aaGo.AddComponent<AirDefenseController>();
                aaCtrl.SetReferences(null, null, null, aw, null, null);
                aaCtrl.SetInput(airInput);

                var streakGo = Track(new GameObject("StreakCtrlInput"));
                var streakCtrl = streakGo.AddComponent<AirStreakController>();
                streakCtrl.SetReferences(null, null, null, null);
                streakCtrl.SetInput(airInput);

                var validatedMessages = new List<string>();
                heliCtrl.OnOutboundMessageValidated += (name, _) => validatedMessages.Add(name);
                aaCtrl.OnOutboundMessageValidated += (name, _) => validatedMessages.Add(name);
                streakCtrl.OnOutboundMessageValidated += (name, _) => validatedMessages.Add(name);

                IslandState state = MakeAirState();
                state.vehicles["h1"] = new VehicleState
                {
                    kind = "heli",
                    x = 0, y = 0, z = 0, rotY = 0,
                    hp = (short)HeliSpec.Hp,
                    rockets = (byte)HeliSpec.Rockets,
                    flares = (byte)HeliSpec.Flares,
                    team = "blue",
                };
                state.vehicles["enemyHeli"] = new VehicleState
                {
                    kind = "heli",
                    x = 0, y = 25, z = 120, rotY = 0,
                    hp = (short)HeliSpec.Hp,
                    team = "red",
                };

                var me = new PlayerState
                {
                    alive = true,
                    team = "blue",
                    vehicle = "",
                    x = 1.5, y = 0, z = 1.5,
                    kit = new KitState { active = "primary1", primary1 = "igla" },
                    gear = new GearState { tp = 3000 },
                };
                state.players["me"] = me;
                aw.ReconcileState(state);

                // 1. Đứng cạnh trực thăng, nhấn F -> vehicleEnter.
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.F));
                InputSystem.Update();
                heliCtrl.StepFrame(state, "me", me, heliCtrl.ReadControlInput(), 1f / 60f, 1000.0);
                Assert.Contains(MessageNames.VehicleEnter, validatedMessages);

                // 2. Ngồi lái trực thăng (ghế 0): W + D + Space + Chuột trái + X + C -> vehicleMove, tankFire, heliFlare.
                validatedMessages.Clear();
                me.vehicle = "h1";
                state.vehicles["h1"].driver = "me";
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W, Key.D, Key.Space, Key.X, Key.C));
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();

                double nowMs = 5000.0;
                for (int i = 0; i < 6; i++)
                {
                    nowMs += 20.0;
                    heliCtrl.StepFrame(state, "me", me, heliCtrl.ReadControlInput(), 0.02f, nowMs);
                }

                Assert.Contains(MessageNames.VehicleMove, validatedMessages);
                Assert.Contains(MessageNames.TankFire, validatedMessages);
                Assert.Contains(MessageNames.HeliFlare, validatedMessages);
                Assert.IsTrue(heliCtrl.IsCockpitCamera);

                // Xác nhận trực tiếp qua MessageValidator.
                Assert.IsNull(MessageValidator.Validate(new VehicleMoveMessage
                {
                    x = heliCtrl.PredictedPose.X,
                    y = heliCtrl.PredictedPose.Y,
                    z = heliCtrl.PredictedPose.Z,
                    rotY = heliCtrl.PredictedPose.RotY,
                    turret = 0,
                    pitch = 0,
                    moving = true,
                    tilt = heliCtrl.PredictedPose.Tilt,
                    roll = heliCtrl.PredictedPose.Roll,
                    impact = 0,
                }));

                // 3. Nhấn phím 2 đổi sang ghế xạ thủ cửa trái -> vehicleSeat.
                validatedMessages.Clear();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit2));
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                heliCtrl.StepFrame(state, "me", me, heliCtrl.ReadControlInput(), 0.02f, 5200.0);
                Assert.Contains(MessageNames.VehicleSeat, validatedMessages);

                // Giả lập server chuyển ghế 1 (súng cửa trái), giữ LMB -> vehicleAim + vehicleGun.
                validatedMessages.Clear();
                state.vehicles["h1"].driver = "";
                state.vehicles["h1"].seats["1"] = "me";
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                for (int i = 0; i < 7; i++)
                {
                    heliCtrl.StepFrame(state, "me", me, heliCtrl.ReadControlInput(), 0.02f, 5300.0 + i * 20.0);
                }
                Assert.Contains(MessageNames.VehicleAim, validatedMessages);
                Assert.Contains(MessageNames.VehicleGun, validatedMessages);

                // 4. Nhấn F nhảy ra khỏi trực thăng -> vehicleExit.
                validatedMessages.Clear();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.F));
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                heliCtrl.StepFrame(state, "me", me, heliCtrl.ReadControlInput(), 0.02f, 5500.0);
                Assert.Contains(MessageNames.VehicleExit, validatedMessages);

                // 5. Đi bộ cầm IGLA, giữ RMB ngắm trực thăng địch -> aaLock hợp lệ.
                validatedMessages.Clear();
                me.vehicle = "";
                state.vehicles["h1"].seats.Remove("1");
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 2 }); // Right button
                InputSystem.Update();

                var camWeb = new V3(0, 1.55, 0);
                var fwdWeb = new V3(0, (25.0 + 1.2 - 1.55) / 120.0, 1.0);
                double fLen = JsMath.Hypot(fwdWeb.X, fwdWeb.Y, fwdWeb.Z);
                fwdWeb = new V3(fwdWeb.X / fLen, fwdWeb.Y / fLen, fwdWeb.Z / fLen);

                for (int i = 0; i < 6; i++)
                {
                    aaCtrl.StepLockFrame(state, "me", me, aaCtrl.ReadControlInput(), in camWeb, in fwdWeb, 0.25f, 6000.0 + i * 250.0);
                }
                Assert.Contains(MessageNames.AaLock, validatedMessages);
                Assert.AreEqual("enemyHeli", aaCtrl.LockedTargetId);
                Assert.Greater(aaCtrl.LockProgress, 0.4);

                // 6. Chi viện trên không (K -> 1 gọi UAV) + lái TOW (towSteer).
                validatedMessages.Clear();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.K));
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                streakCtrl.StepFrame(state, "me", me, streakCtrl.ReadControlInput(), in camWeb, in fwdWeb, 8000.0);
                Assert.IsTrue(streakCtrl.IsMenuOpen);

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit1));
                InputSystem.Update();
                streakCtrl.StepFrame(state, "me", me, streakCtrl.ReadControlInput(), in camWeb, in fwdWeb, 8050.0);
                Assert.Contains(MessageNames.Streak, validatedMessages);

                me.kit.primary1 = "tow";
                streakCtrl.NotifyTowLaunched(8100.0);
                var towInput = new AirStreakControlInput { HoldFire = true };
                streakCtrl.StepFrame(state, "me", me, in towInput, in camWeb, in fwdWeb, 8200.0);
                Assert.Contains(MessageNames.TowSteer, validatedMessages);
            }
            finally
            {
                airInput.Dispose();
            }
        }

        [Test]
        public void AirFxPool_HandlesFlaresMissilesAndBooms()
        {
            var go = Track(new GameObject("AirFxPoolTest"));
            var pool = go.AddComponent<AirFxPool>();
            pool.Prewarm();
            Assert.AreEqual(AirFxPool.MaxFlashes + AirFxPool.MaxTracers + AirFxPool.MaxFlares + AirFxPool.MaxBooms, pool.TotalPooledCount);

            pool.HandleAirFx(new AirFxMessage { kind = AirFxMessage.KindValues.Flare, id = "h1", x = 0, y = 20, z = 0 }, 1f);
            Assert.AreEqual(10, pool.ActiveFlareCount);

            pool.HandleAirFx(new AirFxMessage { kind = AirFxMessage.KindValues.Missile, id = "m1", x = 1, y = 2, z = 3, px = 1, py = 2, pz = 3, speed = 55 }, 1f);
            Assert.AreEqual(1, pool.ActiveFlashCount);

            pool.HandleAirFx(new AirFxMessage { kind = AirFxMessage.KindValues.End, id = "m1", x = 10, y = 20, z = 30, px = 5, py = 10, pz = 15, speed = 175 }, 1.2f);
            Assert.AreEqual(1, pool.ActiveTracerCount);
            Assert.AreEqual(1, pool.ActiveBoomCount);

            pool.Step(6f, 5f);
            Assert.AreEqual(0, pool.ActiveFlareCount);
            Assert.AreEqual(0, pool.ActiveFlashCount);
            Assert.AreEqual(0, pool.ActiveBoomCount);
        }

        [Test]
        public void AirHudController_BindsAirHudUxml_AndUpdatesHeliAaAndStreakFields()
        {
            VisualTreeAsset asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/AirHud.uxml");
            Assert.IsNotNull(asset, "AirHud.uxml must exist");

            VisualElement root = asset.CloneTree();
            var go = Track(new GameObject("AirHudCtrlTest"));
            var hud = go.AddComponent<AirHudController>();
            hud.BindRoot(root);
            Assert.IsTrue(hud.IsBound);

            hud.SetHeliSnapshot(new HeliHudSnapshot
            {
                Active = true,
                SeatIndex = 0,
                Hp = 610,
                MaxHp = 1000,
                AltitudeMeters = 84f,
                SpeedMps = 35f,
                ClimbMps = 4.5f,
                Rockets = 24,
                MaxRockets = 32,
                Flares = 5,
                MaxFlares = 6,
                FlareReady = true,
                AlertLevel = 3,
                RocketAimOnScreen = true,
                RocketAimX = 0.5f,
                RocketAimY = 0.5f,
            });
            hud.SetAaSnapshot(new AaHudSnapshot
            {
                Active = true,
                HasTarget = true,
                OnScreen = true,
                ScreenX = 0.45f,
                ScreenY = 0.40f,
                Progress = 1f,
                Locked = true,
            });
            hud.SetStreakSnapshot(new AirStreakHudSnapshot
            {
                Enabled = true,
                TacticalPoints = 1250,
                UavSecondsLeft = 14,
            });
            hud.Refresh();

            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("heli-hud").style.display.value);
            Assert.AreEqual("Độ cao 84 m", root.Q<Label>("heli-alt").text);
            Assert.AreEqual("126 km/h", root.Q<Label>("heli-speed").text);
            Assert.AreEqual("610/1000", root.Q<Label>("heli-hp-text").text);
            Assert.AreEqual("Rocket 24/32", root.Q<Label>("heli-rockets").text);
            Assert.AreEqual("Pháo sáng 5/6", root.Q<Label>("heli-flares").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("heli-alert-banner").style.display.value);
            StringAssert.Contains("TÊN LỬA", root.Q<Label>("heli-alert-label").text);

            VisualElement lockBox = root.Q<VisualElement>("aa-lock-box");
            Assert.AreEqual(DisplayStyle.Flex, lockBox.style.display.value);
            Assert.IsTrue(lockBox.ClassListContains("locked"));
            StringAssert.Contains("ĐÃ KHOÁ", root.Q<Label>("aa-lock-label").text);

            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("air-streak-hud").style.display.value);
            StringAssert.Contains("1250", root.Q<Label>("streak-tp-label").text);
            StringAssert.Contains("14s", root.Q<Label>("streak-uav-label").text);
        }
    }
}
