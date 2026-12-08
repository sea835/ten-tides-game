using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.Core.Vehicles;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.VehiclesView;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode
{
    public class VehiclesViewTests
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

        private static IslandState MakeStateWithVehicles(params (string id, string kind, double x, double y, double z, double rotY, short hp)[] items)
        {
            var state = new IslandState
            {
                mode = "battle",
                battleMode = "war",
                phase = "battle",
            };

            foreach (var item in items)
            {
                var v = new VehicleState
                {
                    kind = item.kind,
                    x = item.x,
                    y = item.y,
                    z = item.z,
                    rotY = item.rotY,
                    turret = item.rotY,
                    pitch = item.kind == "mortar" ? 60.0 * Math.PI / 180.0 : 0.0,
                    hp = item.hp,
                    team = "blue",
                };
                state.vehicles[item.id] = v;
            }
            return state;
        }

        [Test]
        public void ReconcileState_SpawnsExpectedCountAndFootprintCollidersOnWorldLayer()
        {
            var worldGo = Track(new GameObject("VehicleWorldTest"));
            var vw = worldGo.AddComponent<VehicleWorld>();

            IslandState state = MakeStateWithVehicles(
                ("v_tank", "tank", 10, 0, 20, 0.3, 1000),
                ("v_jeep", "jeep", -15, 0, 12, 1.1, 420),
                ("v_mortar", "mortar", 5, 0, -8, 0.0, 220)
            );

            vw.ReconcileState(state);
            Assert.AreEqual(3, vw.SpawnedCount, "Should spawn 1 tank + 1 jeep + 1 mortar");

            int worldLayer = LayerMask.NameToLayer("World");
            Assert.GreaterOrEqual(worldLayer, 0, "World layer must exist");

            AssertColliderMatchesSpec(vw, "v_tank", "tank", worldLayer);
            AssertColliderMatchesSpec(vw, "v_jeep", "jeep", worldLayer);
            AssertColliderMatchesSpec(vw, "v_mortar", "mortar", worldLayer);

            // Kiểm tra thêm/bớt động theo state.
            state.vehicles["v_boat"] = new VehicleState { kind = "boat", x = 0, y = 0, z = -100, hp = 520 };
            vw.ReconcileState(state);
            Assert.AreEqual(4, vw.SpawnedCount);
            AssertColliderMatchesSpec(vw, "v_boat", "boat", worldLayer);

            state.vehicles.Remove("v_jeep");
            vw.ReconcileState(state);
            Assert.AreEqual(3, vw.SpawnedCount);
            Assert.IsFalse(vw.TryGetEntry("v_jeep", out _));
        }

        private static void AssertColliderMatchesSpec(VehicleWorld vw, string id, string kind, int worldLayer)
        {
            Assert.IsTrue(vw.TryGetEntry(id, out VehicleWorld.VehicleEntry entry), $"Missing entry {id}");
            Assert.IsNotNull(entry.Visuals?.Root);
            Assert.IsNotNull(entry.Visuals.PrimaryCollider);

            Assert.AreEqual(worldLayer, entry.Visuals.PrimaryCollider.gameObject.layer, $"{id} collider must be on World layer");
            double[] half = VehicleSpecs.Of(kind).Half;
            Vector3 expectedSize = new Vector3((float)(half[0] * 2.0), (float)(half[1] * 2.0), (float)(half[2] * 2.0));
            Vector3 expectedCenter = new Vector3(0f, (float)half[1], 0f);

            BoxCollider col = entry.Visuals.PrimaryCollider;
            Assert.AreEqual(expectedSize.x, col.size.x, 1e-4f, $"{id} width mismatch");
            Assert.AreEqual(expectedSize.y, col.size.y, 1e-4f, $"{id} height mismatch");
            Assert.AreEqual(expectedSize.z, col.size.z, 1e-4f, $"{id} length mismatch");
            Assert.AreEqual(expectedCenter.x, col.center.x, 1e-4f);
            Assert.AreEqual(expectedCenter.y, col.center.y, 1e-4f);
            Assert.AreEqual(expectedCenter.z, col.center.z, 1e-4f);

            // Chỉ PrimaryCollider tồn tại trên xe (không có collider thừa từ primitive).
            Collider[] allCols = entry.Visuals.Root.GetComponentsInChildren<Collider>(true);
            Assert.AreEqual(1, allCols.Length, $"{id} should only have its footprint BoxCollider");
        }

        [Test]
        public void TankDrive200TicksOnFrontier_UnityPositionMatchesCoreVehicleDriveWithin1mm()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("frontier", out MapMeta meta, out MapPlacements placements, out _, out string err), err);
            ITerrain terrain = WarMaps.TerrainOf("frontier");
            MapLayout layout = MapScatter.BuildLayout(placements);
            BoxIndex index = Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
            double half = meta != null && meta.half > 0 ? meta.half : 240.0;
            var map = new VehicleMap(terrain, index, half);

            double startX = 0.0;
            double startZ = 0.0;
            double startY = VehicleFit.TankGround(map, startX, startZ);
            double startRot = 0.25;

            var worldGo = Track(new GameObject("VehicleWorldFrontier"));
            var vw = worldGo.AddComponent<VehicleWorld>();
            vw.SetVehicleMapOverride(map);

            var ctrlGo = Track(new GameObject("VehicleControllerFrontier"));
            var ctrl = ctrlGo.AddComponent<VehicleController>();
            ctrl.SetReferences(null, null, null, vw, null, null);

            IslandState state = MakeStateWithVehicles(("t1", "tank", startX, startY, startZ, startRot, 1000));
            var me = new PlayerState { alive = true, team = "blue", vehicle = "t1", x = startX, y = startY, z = startZ };
            state.players["me"] = me;
            state.vehicles["t1"].driver = "me";

            vw.ReconcileState(state);

            // Chạy song song Core VehicleDrive thuần và VehicleController + VehicleWorld trong 200 tick.
            var corePose = new VehiclePose(startX, startY, startZ, startRot, "tank");
            double coreSpeed = 0.0;
            const double dt = 1.0 / 60.0;
            double nowMs = 5000.0;

            for (int tick = 0; tick < 200; tick++)
            {
                float throttle = tick < 130 ? 1f : (tick < 160 ? 0f : -1f);
                float steer = tick < 60 ? 0.5f : (tick < 120 ? -0.75f : 0f);
                nowMs += dt * 1000.0;

                DriveStep coreStep = VehicleDrive.VehicleStep("tank", map, corePose, throttle, steer, coreSpeed, dt, drive: true);
                corePose = coreStep.Pose;
                coreSpeed = coreStep.Speed;

                var input = new VehicleControlInput { Throttle = throttle, Steer = steer };
                ctrl.StepFrame(state, "me", me, in input, (float)dt, nowMs);
                vw.StepVisuals(state, (float)dt, nowMs / 1000.0);
            }

            Assert.IsTrue(vw.TryGetEntry("t1", out VehicleWorld.VehicleEntry entry));
            Vector3 actualUnity = entry.Visuals.Root.transform.position;
            Vector3 expectedUnity = NetClient.WebToUnityPosition(corePose.X, corePose.Y, corePose.Z);

            float distErr = Vector3.Distance(actualUnity, expectedUnity);
            Assert.LessOrEqual(distErr, 0.001f, $"Expected <= 1mm after 200 ticks, got {distErr * 1000f:F3} mm");

            float expectedYawDeg = (float)(-corePose.RotY * Mathf.Rad2Deg);
            float actualYawDeg = entry.Visuals.Root.transform.eulerAngles.y;
            Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(expectedYawDeg, actualYawDeg)), 0.05f, "Yaw mismatch after 200 ticks");
        }

        [Test]
        public void FakeKeyboardAndMouseInput_ProducesValidMessagesThroughMessageValidator()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            _devices.Add(kb);
            _devices.Add(mouse);

            var sharedInput = new TenTidesInput();
            try
            {
                sharedInput.Vehicle.Enable();

                var worldGo = Track(new GameObject("VehicleWorldInput"));
                var vw = worldGo.AddComponent<VehicleWorld>();
                var ctrlGo = Track(new GameObject("VehicleCtrlInput"));
                var ctrl = ctrlGo.AddComponent<VehicleController>();
                ctrl.SetReferences(null, null, null, vw, null, null);
                ctrl.SetInput(sharedInput);

                var validatedMessages = new List<string>();
                ctrl.OnOutboundMessageValidated += (name, _) => validatedMessages.Add(name);

                // 1. Đứng cạnh xe tăng, nhấn F -> vehicleEnter.
                IslandState state = MakeStateWithVehicles(
                    ("t1", "tank", 0, 0, 0, 0, 1000),
                    ("j1", "jeep", 20, 0, 0, 0, 420),
                    ("m1", "mortar", -20, 0, 0, 0, 220)
                );
                var me = new PlayerState { alive = true, team = "blue", vehicle = "", x = 1.0, y = 0.0, z = 1.0 };
                state.players["me"] = me;
                vw.ReconcileState(state);

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.F));
                InputSystem.Update();
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 1f / 60f, 1000.0);
                Assert.Contains(MessageNames.VehicleEnter, validatedMessages);

                // 2. Ngồi lái xe tăng: W + D + Chuột trái -> vehicleMove + tankFire qua MessageValidator.
                validatedMessages.Clear();
                me.vehicle = "t1";
                state.vehicles["t1"].driver = "me";

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.W, Key.D));
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 }); // Left button
                InputSystem.Update();

                double nowMs = 2000.0;
                for (int i = 0; i < 6; i++)
                {
                    nowMs += 20.0;
                    ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, nowMs);
                }
                // Vượt thời gian chờ 1.5s lúc mới lên xe để bắn pháo.
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 4000.0);

                Assert.Contains(MessageNames.VehicleMove, validatedMessages);
                Assert.Contains(MessageNames.TankFire, validatedMessages);
                Assert.IsNull(MessageValidator.Validate(new VehicleMoveMessage
                {
                    x = ctrl.PredictedPose.X, y = ctrl.PredictedPose.Y, z = ctrl.PredictedPose.Z,
                    rotY = ctrl.PredictedPose.RotY, turret = ctrl.AimTurret, pitch = Math.Clamp(ctrl.AimPitch, -1.0, 1.0), moving = true
                }));
                Assert.IsNull(MessageValidator.Validate(new TankFireMessage
                {
                    turret = ctrl.AimTurret, pitch = Math.Clamp(ctrl.AimPitch, -1.0, 1.0)
                }));

                // 3. Đổi sang xe jeep: nhấn phím 3 -> vehicleSeat, sau đó ngồi ghế xạ thủ bắn -> vehicleAim + vehicleGun.
                validatedMessages.Clear();
                me.vehicle = "j1";
                state.vehicles["t1"].driver = "";
                state.vehicles["j1"].driver = "me";

                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 4100.0);

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit3));
                InputSystem.Update();
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 4200.0);
                Assert.Contains(MessageNames.VehicleSeat, validatedMessages);

                // Giả lập state server đã chuyển ghế 2 (xạ thủ jeep).
                validatedMessages.Clear();
                state.vehicles["j1"].driver = "";
                state.vehicles["j1"].seats["2"] = "me";
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                for (int i = 0; i < 7; i++)
                {
                    ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 4300.0 + i * 20.0);
                }
                Assert.Contains(MessageNames.VehicleAim, validatedMessages);
                Assert.Contains(MessageNames.VehicleGun, validatedMessages);

                // 4. Ngồi ụ cối: nhả chuột trước, rồi chỉnh góc (S) + nhấn chuột trái bắn -> mortarFire + vehicleAim hợp lệ.
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();

                validatedMessages.Clear();
                me.vehicle = "m1";
                state.vehicles["m1"].driver = "me";
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.S));
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                for (int i = 0; i < 3; i++)
                {
                    ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.05f, 5000.0 + i * 50.0);
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    InputSystem.Update();
                }
                Assert.Contains(MessageNames.MortarFire, validatedMessages);
                Assert.Contains(MessageNames.VehicleAim, validatedMessages);

                // 5. Nhấn F để xuống xe -> vehicleExit.
                validatedMessages.Clear();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.F));
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 5100.0);
                Assert.Contains(MessageNames.VehicleExit, validatedMessages);
            }
            finally
            {
                sharedInput.Vehicle.Disable();
                sharedInput.Player.Disable();
                if (Application.isPlaying) sharedInput.Dispose();
                else UnityEngine.Object.DestroyImmediate(sharedInput.asset);
            }
        }

        [Test]
        public void VehicleFxPool_HandlesFxAndBoomMessages_AndStepsMortarShell()
        {
            var go = Track(new GameObject("VehicleFxPoolTest"));
            var pool = go.AddComponent<VehicleFxPool>();
            pool.Prewarm();
            Assert.AreEqual(VehicleFxPool.MaxFlashes + VehicleFxPool.MaxTracers + VehicleFxPool.MaxMortarShells + VehicleFxPool.MaxBooms, pool.TotalPooledCount);

            pool.HandleVehicleFx(new VehicleFxMessage { kind = VehicleFxMessage.KindValues.Ricochet, vid = "t1", x = 1, y = 1.5, z = 2 }, 1f);
            Assert.AreEqual(1, pool.ActiveFlashCount);

            pool.HandleBoom(new BoomMessage { kind = BoomMessage.KindValues.Shell, x = 5, y = 0.5, z = 5 }, 1f);
            Assert.AreEqual(1, pool.ActiveBoomCount);

            pool.HandleMortarFx(new MortarFxMessage { kind = MortarFxMessage.KindValues.Fire, vid = "m1", x = 0, y = 2, z = 0, vx = 10, vy = 45, vz = 0 }, 1f);
            Assert.AreEqual(1, pool.ActiveMortarShellCount);

            var flat = new FlatTerrain();
            pool.Step(2f, flat);
            Assert.AreEqual(0, pool.ActiveFlashCount, "Flash should expire after 1s");
            Assert.AreEqual(0, pool.ActiveBoomCount, "Boom should expire after 1s");
            Assert.AreEqual(1, pool.ActiveMortarShellCount, "Mortar shell should still be in flight at t+1s");

            pool.Step(15f, flat);
            Assert.AreEqual(0, pool.ActiveMortarShellCount, "Mortar shell should hit ground and deactivate");
        }

        [Test]
        public void VehicleHudController_BindsBattleHudUxml_AndUpdatesTankAndMortarFields()
        {
            VisualTreeAsset asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/BattleHud.uxml");
            Assert.IsNotNull(asset, "BattleHud.uxml must exist");

            VisualElement root = asset.CloneTree();
            var go = Track(new GameObject("VehicleHudCtrlTest"));
            var hud = go.AddComponent<VehicleHudController>();
            hud.BindRoot(root);
            Assert.IsTrue(hud.IsBound);

            hud.SetSnapshot(new VehicleHudSnapshot
            {
                Active = true,
                Kind = "tank",
                Hp = 650,
                MaxHp = 1000,
                SpeedMps = 7.5f,
                ReloadFraction = 0.5f,
                TracksSeconds = 6,
                HasTurretIndicator = true,
                TurretRelativeDeg = 35f,
                AimOnScreen = true,
                AimScreenX = 0.52f,
                AimScreenY = 0.48f,
            });
            hud.Refresh();

            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("vehicle-hud").style.display.value);
            Assert.AreEqual("650/1000", root.Q<Label>("vehicle-hp-text").text);
            Assert.AreEqual("50%", root.Q<Label>("vehicle-reload-text").text);
            Assert.AreEqual("+35°", root.Q<Label>("vehicle-turret-deg").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<Label>("vehicle-tracks-warn").style.display.value);
            StringAssert.Contains("6s", root.Q<Label>("vehicle-tracks-warn").text);

            hud.SetSnapshot(new VehicleHudSnapshot
            {
                Active = true,
                Kind = "mortar",
                Hp = 220,
                MaxHp = 220,
                ReloadFraction = 1f,
                MortarElevDeg = 60.0f,
                MortarBearingDeg = 180f,
                MortarRangeMeters = 257f,
                MortarFlightSec = 9.5f,
            });
            hud.Refresh();

            Label mortarInfo = root.Q<Label>("vehicle-mortar-info");
            Assert.AreEqual(DisplayStyle.Flex, mortarInfo.style.display.value);
            StringAssert.Contains("60.0°", mortarInfo.text);
            StringAssert.Contains("257 m", mortarInfo.text);
        }

        [Test]
        public void PlayerMotor_InVehicleFlag_TogglesCleanly()
        {
            var go = Track(new GameObject("MotorVehicleFlagTest"));
            var motor = go.AddComponent<PlayerMotor>();
            Assert.IsFalse(motor.InVehicle);
            motor.InVehicle = true;
            Assert.IsTrue(motor.InVehicle);
            motor.InVehicle = false;
            Assert.IsFalse(motor.InVehicle);
        }
    }
}
