using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Naval;
using TenTides.Core.Protocol;
using TenTides.Map;
using TenTides.NavalView;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Naval
{
    public class NavalViewTests : InputTestFixture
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

        private static IslandState MakeNavalState(params (string id, string cls, string team, double x, double y, double z, double rotY, short hp)[] ships)
        {
            var state = new IslandState
            {
                mode = "battle",
                battleMode = "naval",
                phase = "battle",
                naval = new NavalState { timeLeft = 900 },
            };

            foreach (var s in ships)
            {
                ShipClass spec = NavalShips.Get(s.cls);
                state.naval.ships[s.id] = new ShipState
                {
                    cls = s.cls,
                    team = s.team,
                    x = s.x,
                    y = s.y,
                    z = s.z,
                    rotY = s.rotY,
                    hp = s.hp,
                    maxHp = (short)spec.Hp,
                    depth = -9,
                    air = 100,
                };
            }
            return state;
        }

        [Test]
        public void ReconcileState_SpawnsShipsAndCarrier_WithWorldLayerDeckColliders()
        {
            var go = Track(new GameObject("NavalWorldSpawnTest"));
            var nw = go.AddComponent<NavalWorld>();

            IslandState state = MakeNavalState(
                ("blue", "battleship", "blue", -200, 0, -400, 0.2, 13500),
                ("red", "carrier", "red", 250, 0, 400, -0.35, 10500),
                ("dd", "destroyer", "blue", -400, 0, 100, 0.0, 8000),
                ("cg", "cruiser", "red", 420, 0, -150, 1.2, 9000),
                ("ss", "submarine", "blue", 0, -6, 0, 0.5, 5200)
            );

            nw.ReconcileState(state);
            Assert.AreEqual(5, nw.SpawnedShipCount, "Should spawn all 4 surface ships + 1 carrier");

            int worldLayer = LayerMask.NameToLayer("World");
            Assert.GreaterOrEqual(worldLayer, 0, "World layer must exist");

            foreach (var kv in nw.Ships)
            {
                NavalWorld.ShipEntry entry = kv.Value;
                Assert.IsNotNull(entry.Visuals?.Root);
                Assert.IsNotNull(entry.Visuals.DeckCollidersRoot);
                Assert.AreEqual(worldLayer, entry.Visuals.DeckCollidersRoot.gameObject.layer, $"{kv.Key} DeckColliders must be on World layer");

                int expectedSolid = entry.ClassSpec.Boxes.Count(b => b.Solid);
                Collider[] cols = entry.Visuals.Root.GetComponentsInChildren<Collider>(true);
                Assert.AreEqual(expectedSolid, cols.Length, $"{kv.Key} collider count must match Solid boxes");
                for (int i = 0; i < cols.Length; i++)
                {
                    Assert.AreEqual(worldLayer, cols[i].gameObject.layer, $"{kv.Key} every collider must be on World layer");
                }
            }

            // Raycast xuống sàn bay tàu sân bay (toạ độ web: (250, 0, 400), rotY=-0.35, tâm sàn bay local (1, 19.5, 2) -> top=20.0).
            Physics.SyncTransforms();
            Assert.IsTrue(nw.TryGetShip("red", out NavalWorld.ShipEntry carrierEntry));
            V3 deckWorldWeb = NavalGeometry.ShipToWorld(new ShipPose(250, 0, 400, -0.35), 1.0, 25.0, 2.0);
            Vector3 rayOrigin = NavalUtils.WebToUnityPos(deckWorldWeb);
            Assert.IsTrue(Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 20f, 1 << worldLayer),
                "Raycast onto carrier flight deck must hit World layer BoxCollider");
            Assert.AreEqual(20.0f, hit.point.y, 0.01f, "Carrier flight deck top must be at y = 20m");
            Assert.IsTrue(hit.collider.transform.IsChildOf(carrierEntry.Visuals.Root.transform));

            // Thêm/bớt đơn vị động.
            state.naval.units["u1"] = new NavalUnitState { kind = "plane", team = "red", x = 250, y = 22, z = 400, speed = 80 };
            state.naval.units["u2"] = new NavalUnitState { kind = "missile", team = "red", x = 0, y = 12, z = 0, speed = 68 };
            nw.ReconcileState(state);
            Assert.AreEqual(2, nw.SpawnedUnitCount);

            state.naval.units.Remove("u1");
            state.naval.ships.Remove("dd");
            nw.ReconcileState(state);
            Assert.AreEqual(1, nw.SpawnedUnitCount);
            Assert.AreEqual(4, nw.SpawnedShipCount);
        }

        [Test]
        public void ShipHelm300Ticks_UnityPositionAndYawMatchCoreWithin1mm()
        {
            var worldGo = Track(new GameObject("NavalWorld300Test"));
            var nw = worldGo.AddComponent<NavalWorld>();

            var ctrlGo = Track(new GameObject("NavalCtrl300Test"));
            var ctrl = ctrlGo.AddComponent<NavalController>();
            ctrl.SetReferences(null, null, null, nw, null, null);

            double startX = -320.0, startY = 0.0, startZ = -450.0, startRot = 0.35;
            IslandState state = MakeNavalState(("blue", "battleship", "blue", startX, startY, startZ, startRot, 13500));
            var me = new PlayerState { alive = true, team = "blue", vehicle = "ship:blue:0", x = startX, y = 10, z = startZ };
            state.players["me"] = me;
            state.naval.ships["blue"].crew["0"] = "me";

            nw.ReconcileState(state);

            var coreShip = new ShipSim
            {
                Team = "blue",
                Cls = NavalShips.Get("battleship"),
                X = startX,
                Y = startY,
                Z = startZ,
                RotY = startRot,
                Speed = 0.0,
                Hp = 13500,
                MaxHp = 13500,
            };

            const double dt = 1.0 / 60.0;
            double nowSec = 10.0;
            double coreThrottle = 0.0;

            for (int tick = 0; tick < 300; tick++)
            {
                // Tick 0: tăng ga 2 nấc (0 -> 0.25 -> 0.5), tick 100: lên 1.0, tick 220: lùi về -0.5.
                bool upPressed = tick == 0 || tick == 1 || tick == 100 || tick == 101;
                bool downPressed = tick == 220 || tick == 221 || tick == 222 || tick == 223 || tick == 224;
                if (upPressed)
                {
                    coreThrottle = tick < 100 ? (tick == 0 ? 0.25 : 0.5) : (tick == 100 ? 0.75 : 1.0);
                }
                else if (downPressed)
                {
                    int stepDown = tick - 220;
                    double[] seq = { 0.75, 0.5, 0.25, 0.0, -0.5 };
                    coreThrottle = seq[stepDown];
                }

                float rudder = tick < 140 ? 0.8f : (tick < 240 ? -0.6f : 0.0f);
                nowSec += dt;

                NavalSim.MoveShip(coreShip, coreThrottle, rudder, dt, battle: true, NavalUtils.NavalTerrain, NavalConst.Half);

                var input = new NavalControlInput
                {
                    ThrottleUpPressed = upPressed,
                    ThrottleDownPressed = downPressed,
                    Rudder = rudder,
                };
                ctrl.StepFrame(state, "me", me, in input, (float)dt, nowSec);
                nw.StepVisuals(state, (float)dt, nowSec);
            }

            Assert.IsTrue(nw.TryGetShip("blue", out NavalWorld.ShipEntry entry));
            Vector3 actualUnity = entry.Visuals.Root.transform.position;
            Vector3 expectedUnity = NavalUtils.WebToUnityPos(coreShip.X, coreShip.Y, coreShip.Z);
            float distErr = Vector3.Distance(actualUnity, expectedUnity);
            Assert.LessOrEqual(distErr, 0.001f, $"Expected <= 1mm after 300 ticks, got {distErr * 1000f:F4} mm");

            float expectedYawDeg = (float)(-coreShip.RotY * Mathf.Rad2Deg);
            float actualYawDeg = entry.Visuals.Root.transform.eulerAngles.y;
            Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(expectedYawDeg, actualYawDeg)), 0.05f, "Ship yaw mismatch after 300 ticks");
        }

        [Test]
        public void FakeKeyboardAndMouseInput_ProducesValidNavalMessagesThroughMessageValidator()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();

            InputActionAsset asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(NavalUtils.InputAssetPath);
            Assert.IsNotNull(asset, "Naval.inputactions must exist at Assets/Scripts/Naval/Naval.inputactions");
            InputActionAsset assetInstance = Track(UnityEngine.Object.Instantiate(asset));

            var worldGo = Track(new GameObject("NavalWorldInputTest"));
            var nw = worldGo.AddComponent<NavalWorld>();
            var ctrlGo = Track(new GameObject("NavalCtrlInputTest"));
            var ctrl = ctrlGo.AddComponent<NavalController>();
            ctrl.SetReferences(null, null, null, nw, null, null);
            ctrl.SetInputAsset(assetInstance);

            var validated = new List<string>();
            ctrl.OnOutboundMessageValidated += (name, _) => validated.Add(name);

            ShipClass bb = NavalShips.Get("battleship");
            ShipRole capRole = bb.Roles[0];
            IslandState state = MakeNavalState(
                ("blue", "battleship", "blue", 0, 0, 0, 0, 13500),
                ("red", "carrier", "red", 0, 0, 800, 0, 10500)
            );
            var me = new PlayerState { alive = true, team = "blue", vehicle = "", x = capRole.Station.X, y = capRole.Station.Y, z = capRole.Station.Z };
            state.players["me"] = me;
            nw.ReconcileState(state);

            // 1. Đứng cạnh bàn thuyền trưởng, bấm F -> navalStation.
            Press(kb.fKey);
            ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 1f / 60f, 1.0);
            Assert.Contains(MessageNames.NavalStation, validated);
            Assert.IsNull(MessageValidator.Validate(new NavalStationMessage { station = 0 }));

            // 2. Đứng cạnh đám cháy, giữ F -> navalAct("extinguish").
            validated.Clear();
            state.naval.ships["blue"].fires["mid"] = 40;
            V3 firePt = NavalGeometry.FirePointOf(bb, "mid");
            me.x = firePt.X; me.y = firePt.Y; me.z = firePt.Z;
            ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 1f / 60f, 2.0);
            Assert.Contains(MessageNames.NavalAct, validated);
            Assert.IsNull(MessageValidator.Validate(new NavalActMessage { act = NavalActMessage.ActValues.Extinguish }));

            // 3. Thuyền trưởng lái tàu: W + D + Chuột trái -> navalHelm + navalFire("torpedo").
            validated.Clear();
            state.naval.ships["blue"].fires.Remove("mid");
            me.vehicle = "ship:blue:0";
            state.naval.ships["blue"].crew["0"] = "me";
            Release(kb.fKey);
            Press(kb.dKey);
            Press(kb.wKey);
            Press(mouse.leftButton);
            ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 1f / 60f, 3.0);
            Assert.Contains(MessageNames.NavalHelm, validated);
            Assert.Contains(MessageNames.NavalFire, validated);

            // 4. Pháo thủ chính (station 1): giữ aim & bấm chuột trái -> navalAim + navalFire("bbGun").
            validated.Clear();
            Release(kb.wKey);
            Release(kb.dKey);
            Release(mouse.leftButton);
            ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 1f / 60f, 3.5);

            me.vehicle = "ship:blue:1";
            state.naval.ships["blue"].crew["1"] = "me";
            Press(mouse.leftButton);
            for (int i = 0; i < 10; i++)
            {
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 4.0 + i * 0.02);
                Release(mouse.leftButton);
            }
            Assert.Contains(MessageNames.NavalAim, validated);
            Assert.Contains(MessageNames.NavalFire, validated);

            // 5. Lái máy bay trên tàu sân bay: 2 (chọn cluster), W, Chuột trái (jetGun), Chuột phải (cluster), F (eject).
            validated.Clear();
            state.naval.ships["blue"].cls = "carrier";
            state.naval.units["jet_me"] = new NavalUnitState
            {
                kind = "plane", team = "blue", owner = "me", ship = "blue",
                x = 0, y = 50, z = 100, yaw = 0, pitch = 0, roll = 0, speed = 80, hp = 260, bombs = 3, cluster = 2, torps = 1, rockets = 8,
            };
            Press(kb.wKey);
            Press(mouse.leftButton);
            Press(kb.digit2Key, queueEventOnly: true);
            Press(mouse.rightButton);
            for (int i = 0; i < 6; i++)
            {
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 5.0 + i * 0.02);
                if (i == 0) InputSystem.Update();
            }
            Assert.AreEqual("cluster", ctrl.SelectedOrdnance);
            Assert.Contains(MessageNames.NavalUnit, validated);
            Assert.Contains(MessageNames.NavalFire, validated);
            Assert.Contains(MessageNames.NavalAct, validated);

            validated.Clear();
            Release(kb.digit2Key);
            Release(kb.wKey);
            Release(mouse.leftButton);
            Release(mouse.rightButton);
            Press(kb.fKey);
            ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), 0.02f, 5.5);
            Assert.Contains(MessageNames.NavalAct, validated);
        }

        [Test]
        public void NavalFxPool_PrewarmsAndProcessesAllFxMessages()
        {
            var go = Track(new GameObject("NavalFxPoolTest"));
            var pool = go.AddComponent<NavalFxPool>();
            pool.Prewarm();
            Assert.Greater(pool.TotalPooledCount, 100);

            var state = MakeNavalState(("blue", "battleship", "blue", 0, 0, 0, 0, 13500));
            ShipPose? Lookup(string id) => id == "blue" ? new ShipPose(0, 0, 0, 0) : (ShipPose?)null;

            pool.HandleNavalFx(new NavalFxMessage { k = "shell", x = 0, y = 10, z = 50, v = new[] { 0.0, 25.0, 120.0 }, weapon = "bbGun", ship = "blue" }, state.naval, "blue", 1.0, Lookup);
            Assert.AreEqual(1, pool.ActiveShellCount);
            Assert.AreEqual(1, pool.ActiveFlashCount);

            pool.HandleNavalFx(new NavalFxMessage { k = "splash", x = 10, y = 0, z = 120, weapon = "bbGun" }, state.naval, "blue", 1.0, Lookup);
            Assert.AreEqual(1, pool.ActiveSplashCount);

            pool.HandleNavalFx(new NavalFxMessage { k = "dmg", x = 0, y = 5, z = 20, ship = "blue", dmg = 350 }, state.naval, "blue", 1.0, Lookup);
            Assert.AreEqual(1, pool.ActiveDamageMarkCount);
            Assert.AreEqual(1, pool.FloatingTexts.Count);

            pool.HandleNavalFx(new NavalFxMessage { k = "blast", x = 5, y = 1, z = 15, weapon = "torpedo" }, state.naval, "blue", 1.0, Lookup);
            Assert.AreEqual(1, pool.ActiveBlastCount);

            pool.HandleNavalFx(new NavalFxMessage { k = "jet", x = 0, y = 60, z = 0, v = new[] { 0.0, 0.0, 1.0 } }, state.naval, "blue", 1.0, Lookup);
            Assert.AreEqual(2, pool.ActiveTracerCount);

            pool.Step(10.0, 0.02f, state.naval, Lookup);
            Assert.AreEqual(0, pool.ActiveFlashCount);
            Assert.AreEqual(0, pool.ActiveBlastCount);
            Assert.AreEqual(0, pool.ActiveSplashCount);
        }

        [Test]
        public void NavalOcean_BuildsRadialMeshAndWarDrabShader()
        {
            var go = Track(new GameObject("NavalOceanTest"));
            var ocean = go.AddComponent<NavalOcean>();
            ocean.EnsureBuilt();

            Assert.IsTrue(ocean.IsBuilt);
            Assert.IsNotNull(ocean.OceanMesh);
            Assert.IsNotNull(ocean.OceanMaterial);
            Assert.LessOrEqual(ocean.TriangleCount, 40000, "Ocean mesh should stay lightweight (single grid)");
            Assert.AreEqual(NavalOcean.ShaderName, ocean.OceanMaterial.shader.name);

            float wave = NavalOcean.SampleWaveHeightUnity(12f, -34f, 2.5f);
            Assert.IsTrue(float.IsFinite(wave));
            Assert.Less(Mathf.Abs(wave), 2.0f, "Wave swells should stay gentle around deck height");
        }

        [Test]
        public void NavalHudController_BindsNavalHudUxml_AndUpdatesSnapshot()
        {
            VisualTreeAsset uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/NavalHud.uxml");
            Assert.IsNotNull(uxml, "NavalHud.uxml must exist");

            VisualElement root = uxml.CloneTree();
            var go = Track(new GameObject("NavalHudCtrlTest"));
            var hud = go.AddComponent<NavalHudController>();
            hud.BindRoot(root);
            Assert.IsTrue(hud.IsBound);

            hud.SetSnapshot(new NavalHudSnapshot
            {
                Active = true,
                TimeLeftSec = 754f,
                Alive = true,
                MyTeam = "blue",
                BlueCard = new NavalShipCardData { Visible = true, IsMine = true, Team = "blue", ClassName = "Thiết giáp hạm", Hp = 12000, MaxHp = 13500 },
                RedCard = new NavalShipCardData { Visible = true, IsMine = false, Team = "red", ClassName = "Tàu sân bay", Hp = 9500, MaxHp = 10500, FireCount = 2 },
                ShowOwnPanel = true,
                OwnHeader = "Thiết giáp hạm · 28 hl/g · máy 100%",
                StationIndex = 0,
                RoleName = "Thuyền trưởng",
                ShowHelm = true,
                Throttle = 0.5f,
                Rudder = 0.25f,
                HelmSpeedText = "14 hl/g / tối đa 28 hl/g",
                ShowEnemyMarker = true,
                EnemyFront = true,
                EnemyDistMeters = 842f,
            });
            hud.Refresh();

            Assert.AreEqual("12:34", root.Q<Label>("nv-clock").text);
            Assert.AreEqual("12000 / 13500", root.Q<Label>("nv-blue-hp").text);
            Assert.AreEqual("Cháy (2)", root.Q<Label>("nv-red-tags").text);
            Assert.AreEqual(DisplayStyle.Flex, root.Q<VisualElement>("nv-station").style.display.value);
            Assert.IsTrue(root.Q<Label>("nv-tel-4").ClassListContains("on"), "Throttle 0.5 should highlight telegraph step 4");
            Assert.AreEqual("▼ 842 m", root.Q<Label>("nv-enemy").text);
        }

        [Test]
        public void NavalHudController_HiddenOutsideNaval_ShownWhenActive()
        {
            // Trận war: NavalController gửi snapshot mặc định (Active = false); HUD tàu không được hiện.
            VisualElement root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/NavalHud.uxml").CloneTree();
            var hud = Track(new GameObject("NavalHudHiddenTest")).AddComponent<NavalHudController>();
            hud.BindRoot(root);
            VisualElement hudRoot = root.Q<VisualElement>("naval-hud-root") ?? root;

            hud.SetSnapshot(default);
            hud.Refresh();
            Assert.AreEqual(DisplayStyle.None, hudRoot.style.display.value);

            hud.SetSnapshot(new NavalHudSnapshot { Active = true });
            hud.Refresh();
            Assert.AreEqual(DisplayStyle.Flex, hudRoot.style.display.value);
        }
    }
}
