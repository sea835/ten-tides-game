using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.GadgetsView;
using TenTides.Input;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

namespace TenTides.Tests.Gadgets
{
    public class GadgetsViewTests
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

        private static IslandState MakeWarState(string cls, bool aa = false)
        {
            var state = new IslandState
            {
                mode = "battle",
                battleMode = "war",
                phase = "battle",
            };
            var me = new PlayerState
            {
                alive = true,
                team = "blue",
                x = 0,
                y = 0,
                z = 0,
                rotY = 0,
                kit = new KitState
                {
                    primary1 = "m416",
                    mag1 = 30,
                    frag = 2,
                    smoke = 1,
                    flash = 1,
                    mine = 1,
                    active = "primary1",
                },
                gear = BuildGear(cls, aa),
            };
            state.players["me"] = me;
            return state;
        }

        private static GearState BuildGear(string cls, bool aa = false)
        {
            ClassDef cdef = ClassCatalog.Get(cls);
            string g1 = cdef.Gadgets.Length > 0 ? cdef.Gadgets[0] : "";
            string g2 = cdef.Gadgets.Length > 1 ? cdef.Gadgets[1] : "";
            GadgetDef d1 = GadgetCatalog.Get(g1);
            GadgetDef d2 = GadgetCatalog.Get(g2);
            return new GearState
            {
                cls = cls,
                n1 = (byte)(d1 != null ? d1.Charges : 0),
                n2 = (byte)(d2 != null ? d2.Charges : 0),
                aa = aa,
            };
        }

        [Test]
        public void ReconcileState_SpawnsSandbagAmmoBoxFriendlyMines_WithExpectedColliders()
        {
            var go = Track(new GameObject("DeployablesWorldTest"));
            var world = go.AddComponent<DeployablesWorld>();

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            state.traps["sb1"] = new TrapState { defId = "sandbag", x = 2.5, y = 0, z = 4.0, rot = 0.4, team = "blue", owner = "ally1", hp = 100 };
            state.traps["ab1"] = new TrapState { defId = "ammobox", x = -1.0, y = 0, z = 2.0, rot = 0.0, team = "blue", owner = "ally2", hp = 100 };
            state.traps["m_blue"] = new TrapState { defId = "atmine", x = 3.0, y = 0, z = 6.0, rot = 0.0, team = "blue", owner = "ally3", hp = 100 };
            state.traps["m_red"] = new TrapState { defId = "atmine", x = -4.0, y = 0, z = 8.0, rot = 0.0, team = "red", owner = "enemy1", hp = 100 };

            world.ReconcileState(state, myId: "me", myTeam: "blue");
            Assert.AreEqual(3, world.SpawnedTrapCount, "Only sandbag, ammobox, and friendly AT mine should spawn; enemy mine must be hidden");

            int worldLayer = LayerMask.NameToLayer("World");
            Assert.GreaterOrEqual(worldLayer, 0, "World layer must exist");

            Assert.IsTrue(world.TryGetEntry("sb1", out DeployablesWorld.DeployableEntry sb));
            Assert.IsNotNull(sb.Visuals.PrimaryCollider);
            Assert.AreEqual(worldLayer, sb.Visuals.PrimaryCollider.gameObject.layer);
            Assert.AreEqual((float)GadgetConst.SandbagW, sb.Visuals.PrimaryCollider.size.x, 1e-4f);
            Assert.AreEqual((float)GadgetConst.SandbagH, sb.Visuals.PrimaryCollider.size.y, 1e-4f);
            Assert.AreEqual((float)GadgetConst.SandbagD, sb.Visuals.PrimaryCollider.size.z, 1e-4f);
            Assert.AreEqual((float)GadgetConst.SandbagH * 0.5f, sb.Visuals.PrimaryCollider.center.y, 1e-4f);
            Assert.AreEqual(1, sb.Visuals.Root.GetComponentsInChildren<Collider>(true).Length);

            Assert.IsTrue(world.TryGetEntry("ab1", out DeployablesWorld.DeployableEntry ab));
            Assert.AreEqual(0, ab.Visuals.Root.GetComponentsInChildren<Collider>(true).Length);

            Assert.IsTrue(world.TryGetEntry("m_blue", out DeployablesWorld.DeployableEntry mb));
            Assert.AreEqual(0, mb.Visuals.Root.GetComponentsInChildren<Collider>(true).Length);

            Assert.IsFalse(world.TryGetEntry("m_red", out _), "Enemy mine must not be visible");

            // Kiểm tra tin nhắn "myMines" của server.
            world.ApplyMyMines(new[]
            {
                new MyMinesPayload { at = true, x = 1.0, y = 0.0, z = 1.0 },
                new MyMinesPayload { at = false, x = -2.0, y = 0.0, z = 1.0 },
            }, "blue");
            Assert.AreEqual(2, world.SpawnedMyMineCount);
            Assert.AreEqual(5, world.TotalSpawnedCount);

            // Xoá bao cát khỏi state -> huỷ đúng GameObject.
            state.traps.Remove("sb1");
            world.ReconcileState(state, myId: "me", myTeam: "blue");
            Assert.AreEqual(2, world.SpawnedTrapCount);
            Assert.IsFalse(world.TryGetEntry("sb1", out _));
        }

        [Test]
        public void AllSoldierClassesAndGadgets_WithFakeInput_ProduceValidMessagesViaMessageValidator()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            _devices.Add(kb);
            _devices.Add(mouse);

            var sharedInput = new TenTidesInput();
            try
            {
                sharedInput.Player.Enable();

                var worldGo = Track(new GameObject("DeployablesWorldInput"));
                var dw = worldGo.AddComponent<DeployablesWorld>();
                var ctrlGo = Track(new GameObject("GadgetCtrlInput"));
                var ctrl = ctrlGo.AddComponent<GadgetController>();
                ctrl.SetReferences(null, null, null, null, dw, null, null);
                ctrl.SetInput(sharedInput);

                var sent = new List<(string name, string detail)>();
                ctrl.OnOutboundMessageValidated += (name, detail) => sent.Add((name, detail));

                // 1. Assault: Key 0 -> gadget1 (syringe), LMB -> gadget(syringe); Key 0 -> gadget2 (m203), LMB -> gadget(m203).
                IslandState assaultState = MakeWarState("assault");
                PlayerState assaultMe = assaultState.players["me"];

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit0));
                InputSystem.Update();
                ctrl.StepFrame(assaultState, "me", assaultMe, ctrl.ReadControlInput(), 1000.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.SwitchSlot && x.detail == "gadget1"));

                sent.Clear();
                assaultMe.kit.active = "gadget1";
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(assaultState, "me", assaultMe, ctrl.ReadControlInput(), 1100.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                ctrl.StepFrame(assaultState, "me", assaultMe, ctrl.ReadControlInput(), 1600.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "syringe"));
                Assert.IsNull(MessageValidator.Validate(GadgetGate.Message("syringe")));

                // Chuyển sang M203.
                sent.Clear();
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit0));
                InputSystem.Update();
                ctrl.StepFrame(assaultState, "me", assaultMe, ctrl.ReadControlInput(), 1700.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.SwitchSlot && x.detail == "gadget2"));

                sent.Clear();
                assaultMe.kit.active = "gadget2";
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.Update();
                ctrl.StepFrame(assaultState, "me", assaultMe, ctrl.ReadControlInput(), 1800.0);
                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                ctrl.StepFrame(assaultState, "me", assaultMe, ctrl.ReadControlInput(), 2300.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "m203"));

                // 2. Recon: binoculars -> chuột phải ngắm (4x, scoped), chuột trái đánh dấu địch phía trước.
                sent.Clear();
                IslandState reconState = MakeWarState("recon");
                PlayerState reconMe = reconState.players["me"];
                reconMe.rotY = Math.PI; // camera hướng -z (viewYaw = 0 -> fwd = (0,0,-1))
                reconMe.kit.active = "gadget1";
                reconState.players["enemy_1"] = new PlayerState { alive = true, team = "red", x = 0, y = 0, z = -30 };

                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(reconState, "me", reconMe, ctrl.ReadControlInput(), 3000.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 3 }); // LMB + RMB
                InputSystem.Update();
                ctrl.StepFrame(reconState, "me", reconMe, ctrl.ReadControlInput(), 3500.0);
                Assert.IsTrue(ctrl.IsAimingGadget);
                Assert.IsTrue(ctrl.IsScopedGadget);
                Assert.AreEqual((float)GadgetConst.SpotZoom, ctrl.CurrentZoom, 0.01f);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "binoculars"));
                Assert.IsNull(MessageValidator.Validate(GadgetGate.Message("binoculars", target: "enemy_1")));

                // 3. Support: ammobox + sandbag.
                sent.Clear();
                IslandState supState = MakeWarState("support");
                PlayerState supMe = supState.players["me"];
                supMe.kit.active = "gadget1";
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(supState, "me", supMe, ctrl.ReadControlInput(), 4000.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                ctrl.StepFrame(supState, "me", supMe, ctrl.ReadControlInput(), 4500.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "ammobox"));

                sent.Clear();
                supMe.kit.active = "gadget2";
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(supState, "me", supMe, ctrl.ReadControlInput(), 4600.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                ctrl.StepFrame(supState, "me", supMe, ctrl.ReadControlInput(), 5100.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "sandbag"));

                // 4. Engineer: repair + atmine + IGLA pickClass.
                sent.Clear();
                IslandState engState = MakeWarState("engineer", aa: true);
                PlayerState engMe = engState.players["me"];
                engState.vehicles["t1"] = new VehicleState { kind = "tank", team = "blue", x = 0, y = 0, z = 2.0, hp = 600 };
                engMe.kit.active = "gadget1";

                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 5500.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 6000.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "repair"));
                Assert.AreEqual("t1", ctrl.ActiveRepairVehicleId);
                Assert.IsNull(MessageValidator.Validate(GadgetGate.Message("repair", target: "t1")));

                sent.Clear();
                engMe.kit.active = "gadget2";
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 6100.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 });
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 6600.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Gadget && x.detail == "atmine"));

                // 5. Dao (Key V) & Lựu đạn (Key 4 -> giữ + thả chuột) & PickClass.
                sent.Clear();
                engMe.kit.active = "primary1";
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.V));
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 7200.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.Melee));

                sent.Clear();
                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit4));
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 7300.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.SwitchSlot && x.detail == "frag"));

                sent.Clear();
                engMe.kit.active = "frag";
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 7400.0);

                InputSystem.QueueStateEvent(mouse, new MouseState { buttons = 1 }); // cook
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 7900.0);

                InputSystem.QueueStateEvent(mouse, new MouseState()); // release -> throw
                InputSystem.Update();
                ctrl.StepFrame(engState, "me", engMe, ctrl.ReadControlInput(), 8000.0);
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.BattleThrow && x.detail == "frag"));

                Assert.IsTrue(ctrl.TrySendPickClass("engineer", true));
                Assert.IsTrue(sent.Exists(x => x.name == MessageNames.PickClass && x.detail == "engineer"));
            }
            finally
            {
                sharedInput.Player.Disable();
                if (Application.isPlaying) sharedInput.Dispose();
                else UnityEngine.Object.DestroyImmediate(sharedInput.asset);
            }
        }

        [Test]
        public void SandbagAndSnapPreview_MatchesCoreDeployAndCoreSnap()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("frontier", out _, out MapPlacements placements, out _, out string err), err);
            ITerrain terrain = WarMaps.TerrainOf("frontier");
            MapLayout layout = MapScatter.BuildLayout(placements);
            BoxIndex index = Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));

            var ctrlGo = Track(new GameObject("GadgetPreviewTest"));
            var ctrl = ctrlGo.AddComponent<GadgetController>();

            IslandState state = MakeWarState("support");
            PlayerState me = state.players["me"];
            me.x = 0.0;
            me.z = 0.0;
            me.y = terrain.HeightAt(0.0, 0.0);
            me.rotY = 0.65;
            me.kit.active = "gadget2"; // sandbag

            var none = new GadgetControlInput();
            ctrl.StepFrame(state, "me", me, in none, 1000.0, index, terrain);

            Func<double, double, double, double> floorBelow = (x, yTop, z) => Floor.Below(index, (ax, az) => terrain.HeightAt(ax, az), x, yTop, z);
            SandbagPlan corePlan = TenTides.Core.Gadgets.Sandbag.Plan(
                me.x, me.y, me.z, me.rotY, index, floorBelow,
                Array.Empty<TenTides.Core.Gadgets.Sandbag.Body>(),
                Array.Empty<(double X, double Z)>());

            DeployPreview actual = ctrl.CurrentPreview;
            Assert.IsTrue(actual.Active);
            Assert.AreEqual(corePlan.Ok, actual.Valid);
            if (corePlan.Ok)
            {
                Assert.AreEqual(corePlan.X, actual.X, 1e-4);
                Assert.AreEqual(corePlan.Ground, actual.Y, 1e-4);
                Assert.AreEqual(corePlan.Z, actual.Z, 1e-4);
            }

            // Kiểm tra hàm xem trước lưới Snap khớp Core.Gadgets.Snap.
            double campX = 12.0, campZ = -6.0;
            double wx = 17.4, wz = -2.1;
            SnapPreviewResult snapRes = GadgetUtils.ComputeSnapPreview("wall", wx, wz, 0, me.rotY, campX, campZ, (ax, az) => terrain.HeightAt(ax, az));
            SnapPiece corePiece = Snap.Piece("wall", wx - campX, wz - campZ, 0, me.rotY);
            (double dx, double dz, double rot) = Snap.Offset(corePiece);
            double expectedBase = Snap.Base((ax, az) => terrain.HeightAt(ax, az), campX, campZ, corePiece);
            double expectedY = Snap.Y(expectedBase, corePiece.Level);

            Assert.IsTrue(snapRes.Valid);
            Assert.AreEqual(corePiece.I, snapRes.Piece.I);
            Assert.AreEqual(corePiece.J, snapRes.Piece.J);
            Assert.AreEqual(corePiece.Side, snapRes.Piece.Side);
            Assert.AreEqual(campX + dx, snapRes.X, 1e-4);
            Assert.AreEqual(expectedY, snapRes.Y, 1e-4);
            Assert.AreEqual(campZ + dz, snapRes.Z, 1e-4);
            Assert.AreEqual(rot, snapRes.RotY, 1e-4);
        }

        [Test]
        public void GadgetFxPool_HandlesServerMessages_AndStepsProjectiles()
        {
            var go = Track(new GameObject("GadgetFxPoolTest"));
            var pool = go.AddComponent<GadgetFxPool>();
            pool.Prewarm();
            Assert.AreEqual(GadgetFxPool.MaxBlasts + GadgetFxPool.MaxProjectiles + GadgetFxPool.MaxClickRings, pool.TotalPooledCount);

            pool.HandleFx(new FxMessage { kind = FxMessage.KindValues.Poof, x = 1, y = 1, z = 2 }, 1f);
            pool.HandleBoom(new BoomMessage { kind = BoomMessage.KindValues.Mine, x = 3, y = 0.2, z = 4 }, 1f);
            Assert.AreEqual(1, pool.ActiveBlastCount);

            pool.HandleMineClick(new MineClickPayload { x = 3, y = 0, z = 4 }, 1f);
            Assert.AreEqual(1, pool.ActiveClickRingCount);

            pool.HandlePing(new PingBroadcast { from = "ally", kind = PingBroadcast.KindValues.Spotted, target = "e1", x = 10, y = 0, z = 20, ttl = 15000 }, 1.0);
            Assert.AreEqual(1, pool.SpottedMarkers.Count);

            pool.SpawnM203Projectile(new V3(0, 1.5, 0), new V3(0, 0.25, 1), 1f);
            Assert.AreEqual(1, pool.ActiveProjectileCount);

            pool.Step(1.2f, 0.05f);
            Assert.AreEqual(1, pool.ActiveProjectileCount);

            pool.Step(3.0f, 0.05f);
            Assert.AreEqual(0, pool.ActiveBlastCount);
            Assert.AreEqual(0, pool.ActiveClickRingCount);

            pool.Step(17.0f, 0.05f);
            Assert.AreEqual(0, pool.SpottedMarkers.Count);
        }

        [Test]
        public void GadgetHudController_BindsGadgetHudUxml_AndUpdatesSlotsAndOverlays()
        {
            VisualTreeAsset asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/GadgetHud.uxml");
            Assert.IsNotNull(asset, "GadgetHud.uxml must exist");

            VisualElement root = asset.CloneTree();
            var hudGo = Track(new GameObject("GadgetHudCtrlTest"));
            var hud = hudGo.AddComponent<GadgetHudController>();
            hud.BindRoot(root);
            Assert.IsTrue(hud.IsBound);

            var ctrlGo = Track(new GameObject("GadgetCtrlHudTest"));
            var ctrl = ctrlGo.AddComponent<GadgetController>();
            ctrl.SetReferences(null, null, null, null, null, hud, null);

            IslandState state = MakeWarState("assault");
            PlayerState me = state.players["me"];
            me.kit.active = "gadget1";
            me.gear.boost = 5.0; // nửa bình Adrenaline

            var none = new GadgetControlInput();
            ctrl.StepFrame(state, "me", me, in none, 1000.0);
            hud.Refresh();

            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("gadget-slots").style.display.value);
            StringAssert.Contains("Đột Kích", root.Q<Label>("gadget-class-label").text);
            Assert.AreEqual(GadgetConst.KeyLabel, root.Q<Label>("gadget-slot-1-key").text);
            Assert.IsTrue(root.Q<VisualElement>("gadget-slot-1").ClassListContains("on"));
            Assert.AreEqual("×3", root.Q<Label>("gadget-slot-1-count").text);
            Assert.AreEqual("×4", root.Q<Label>("gadget-slot-2-count").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("gadget-boost").style.display.value);

            // Chuyển sang Support đứng cạnh hộp tiếp đạn.
            state = MakeWarState("support");
            me = state.players["me"];
            me.kit.active = "gadget2";
            state.traps["ab"] = new TrapState { defId = "ammobox", team = "blue", x = 1.0, y = 0.0, z = 1.0 };
            ctrl.StepFrame(state, "me", me, in none, 1200.0);
            hud.Refresh();
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("gadget-supply").style.display.value);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<Label>("gadget-deploy-hint").style.display.value);
        }

        [Test]
        public void InputActions_VehicleEnterExit_UsesFOnly_AndGadgetUses0()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            _devices.Add(kb);

            var input = new TenTidesInput();
            try
            {
                input.Player.Enable();
                input.Vehicle.Enable();

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.E));
                InputSystem.Update();
                Assert.IsFalse(input.Vehicle.EnterExit.WasPressedThisFrame(), "Key E must NOT trigger Vehicle/EnterExit (reserved for Lean)");

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.F));
                InputSystem.Update();
                Assert.IsTrue(input.Vehicle.EnterExit.WasPressedThisFrame(), "Key F must trigger Vehicle/EnterExit");

                InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Digit0));
                InputSystem.Update();
                Assert.IsTrue(input.Player.Gadget.WasPressedThisFrame(), "Digit0 must trigger Player/Gadget");
            }
            finally
            {
                input.Vehicle.Disable();
                input.Player.Disable();
                if (Application.isPlaying) input.Dispose();
                else UnityEngine.Object.DestroyImmediate(input.asset);
            }
        }
    }
}
