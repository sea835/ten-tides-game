using System;
using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Combat;
using TenTides.Core.Destruction;
using TenTides.Core.Gadgets;
using TenTides.Core.MapGen;
using TenTides.Core.Protocol;
using TenTides.DestructionView;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TenTides.Tests.EditMode.Destruction
{
    public class DestructionViewTests : InputTestFixture
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private readonly List<LoadedMap> _loadedMaps = new List<LoadedMap>();

        [TearDown]
        public override void TearDown()
        {
            for (int i = _loadedMaps.Count - 1; i >= 0; i--)
            {
                _loadedMaps[i]?.Dispose();
            }
            _loadedMaps.Clear();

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

        private LoadedMap LoadFrontier()
        {
            LoadedMap map = MapLoader.Load("frontier", 1u);
            _loadedMaps.Add(map);
            return map;
        }

        private static IslandState MakeBattleState(string battleMode = "war")
        {
            return new IslandState
            {
                mode = "battle",
                battleMode = battleMode,
                phase = "battle",
            };
        }

        [Test]
        public void BrokenBoxes_OnFrontierMap_DisablesExactCollidersAndUpdatesChunkMesh()
        {
            LoadedMap map = LoadFrontier();
            var worldGo = Track(new GameObject("DestructionWorldBoxesTest"));
            var dw = worldGo.AddComponent<DestructionWorld>();
            dw.BindLoadedMap(map);

            // Chọn 3 hộp solid để phá (255), 1 hộp để làm hư (128), và 1 hộp giữ nguyên làm đối chứng.
            var solidIndices = new List<int>();
            BoxPlacement[] boxes = map.Placements.boxes;
            for (int i = 0; i < boxes.Length && solidIndices.Count < 8; i++)
            {
                if (boxes[i].solid && map.GetBoxCollider(i) != null)
                {
                    solidIndices.Add(i);
                }
            }
            Assert.GreaterOrEqual(solidIndices.Count, 5, "Frontier must have at least 5 solid boxes");

            int brokenA = solidIndices[0];
            int brokenB = solidIndices[1];
            int brokenC = solidIndices[2];
            int damagedD = solidIndices[3];
            int intactE = solidIndices[4];

            Assert.IsTrue(dw.TryGetChunkTriangleCount(brokenA, out int beforeTrisA));
            Assert.IsTrue(dw.TryGetChunkTriangleCount(intactE, out int beforeTrisE));

            // Prime với state rỗng trước, rồi phá hộp để kiểm tra vừa tắt collider vừa sinh mảnh vỡ.
            IslandState state = MakeBattleState();
            dw.ReconcileState(state);

            state.broken[brokenA.ToString()] = 255;
            state.broken[brokenB.ToString()] = 255;
            state.broken[brokenC.ToString()] = 255;
            state.broken[damagedD.ToString()] = 128;
            dw.ReconcileState(state);

            Assert.IsFalse(map.GetBoxCollider(brokenA).enabled, "Broken box A collider must be disabled");
            Assert.IsFalse(map.GetBoxCollider(brokenB).enabled, "Broken box B collider must be disabled");
            Assert.IsFalse(map.GetBoxCollider(brokenC).enabled, "Broken box C collider must be disabled");
            Assert.IsTrue(map.GetBoxCollider(damagedD).enabled, "Damaged (non-255) box D collider must stay enabled");
            Assert.IsTrue(map.GetBoxCollider(intactE).enabled, "Intact box E collider must stay enabled");
            Assert.AreEqual(3, dw.BrokenBoxCount);
            Assert.AreEqual(1, dw.DebrisPool.ActiveOverlayCount, "Damaged box D should show 1 overlay");
            Assert.Greater(dw.DebrisPool.ActiveDebrisCount, 0, "Breaking boxes after prime should spawn debris chunks");

            // Đếm số hộp bị phá nằm cùng chunk với brokenA để kiểm tra số tam giác còn lại.
            int brokenInChunkA = CountBrokenInSameChunk(boxes, map.Meta.half, brokenA, brokenA, brokenB, brokenC);
            Assert.IsTrue(dw.TryGetChunkTriangleCount(brokenA, out int afterTrisA));
            Assert.AreEqual(beforeTrisA - brokenInChunkA * 36, afterTrisA, "Chunk A triangle index count must drop by 36 per broken box");

            // Khôi phục lại state (ván mới): collider bật lại và mesh chunk đủ tam giác như ban đầu.
            state.broken.Remove(brokenA.ToString());
            state.broken.Remove(brokenB.ToString());
            state.broken.Remove(brokenC.ToString());
            state.broken.Remove(damagedD.ToString());
            dw.ReconcileState(state);
            Assert.IsTrue(map.GetBoxCollider(brokenA).enabled);
            Assert.IsTrue(map.GetBoxCollider(brokenB).enabled);
            Assert.IsTrue(map.GetBoxCollider(brokenC).enabled);
            Assert.AreEqual(0, dw.BrokenBoxCount);
            Assert.AreEqual(0, dw.DebrisPool.ActiveOverlayCount);
            Assert.IsTrue(dw.TryGetChunkTriangleCount(brokenA, out int restoredTrisA));
            Assert.AreEqual(beforeTrisA, restoredTrisA);
            Assert.IsTrue(dw.TryGetChunkTriangleCount(intactE, out int afterTrisE));
            Assert.AreEqual(beforeTrisE, afterTrisE);
        }

        private static int CountBrokenInSameChunk(BoxPlacement[] boxes, float metaHalf, int targetIdx, params int[] brokenIndices)
        {
            float half = metaHalf > 0f ? metaHalf : 240f;
            BoxPlacement t = boxes[targetIdx];
            string tMat = string.IsNullOrEmpty(t.mat) ? "concrete" : t.mat;
            int tcx = Mathf.FloorToInt((-t.x + half) / MapLoader.ChunkSize);
            int tcz = Mathf.FloorToInt((t.z + half) / MapLoader.ChunkSize);

            int count = 0;
            foreach (int idx in brokenIndices)
            {
                BoxPlacement b = boxes[idx];
                string bMat = string.IsNullOrEmpty(b.mat) ? "concrete" : b.mat;
                int cx = Mathf.FloorToInt((-b.x + half) / MapLoader.ChunkSize);
                int cz = Mathf.FloorToInt((b.z + half) / MapLoader.ChunkSize);
                if (cx == tcx && cz == tcz && bMat == tMat) count++;
            }
            return count;
        }

        [Test]
        public void DebrisPool_ChunksShareMaterialsWithoutPropertyBlocks()
        {
            var poolGo = Track(new GameObject("DebrisPoolSrpTest"));
            var pool = poolGo.AddComponent<DebrisPool>();
            pool.Prewarm();
            pool.SpawnBlast(0, 1, 0, true);
            pool.SpawnBlast(5, 1, 0, true);

            var materials = new System.Collections.Generic.HashSet<Material>();
            int active = 0;
            foreach (MeshRenderer r in poolGo.transform.Find("Pool_DebrisChunks").GetComponentsInChildren<MeshRenderer>())
            {
                Assert.IsFalse(r.HasPropertyBlock(), "MPB làm mảnh vỡ rơi khỏi SRP Batcher");
                materials.Add(r.sharedMaterial);
                active++;
            }
            Assert.Greater(active, 0);
            Assert.Less(materials.Count, active, "mảnh cùng bậc màu phải dùng chung vật liệu");
        }

        [Test]
        public void DebrisPool_AfterNTicks_MatchesCoreDebrisFlightWithin1mm()
        {
            ITerrain terrain = WarMaps.TerrainOf("frontier");
            var poolGo = Track(new GameObject("DebrisPoolTest"));
            var pool = poolGo.AddComponent<DebrisPool>();
            pool.SetWorldProbe(terrain);
            pool.Prewarm();
            Assert.AreEqual(DebrisPool.MaxDebris + DebrisPool.MaxDust + DebrisPool.MaxDamagedOverlays, pool.TotalPooledCount);

            double blastX = 12.5;
            double blastZ = -18.0;
            double blastY = terrain.HeightAt(blastX, blastZ);

            var rngCore = new System.Random(2026);
            var rngView = new System.Random(2026);
            Func<double, double, double, double> floorAt = (x, z, _) => terrain.HeightAt(x, z);

            List<DebrisChunk> refChunks = DebrisFlight.Spawn(blastX, blastY, blastZ, big: true, "high", () => rngCore.NextDouble(), floorAt);
            int spawned = pool.SpawnBlast(blastX, blastY, blastZ, big: true, "high", () => rngView.NextDouble(), floorAt);
            Assert.AreEqual(refChunks.Count, spawned);
            Assert.AreEqual(refChunks.Count, pool.ActiveDebrisCount);

            const int ticks = 90;
            const float dt = 1f / 60f;
            double age = 0.0;
            for (int t = 0; t < ticks; t++)
            {
                age += (double)dt;
                pool.Step(dt);
            }

            int matched = 0;
            for (int i = 0; i < refChunks.Count; i++)
            {
                if (age >= refChunks[i].Life) continue;
                Assert.IsTrue(pool.TryGetActiveDebris(i, out Vector3 actualUnity, out _, out double slotAge));
                Assert.AreEqual(age, slotAge, 1e-6);

                (double X, double Y, double Z) refWeb = DebrisFlight.PositionAt(refChunks[i], age);
                Vector3 expectedUnity = NetClient.WebToUnityPosition(refWeb.X, refWeb.Y, refWeb.Z);
                float errMeters = Vector3.Distance(actualUnity, expectedUnity);
                Assert.LessOrEqual(errMeters, 0.001f, $"Chunk {i} diverged by {errMeters * 1000f:F3} mm after {ticks} ticks");
                matched++;
            }
            Assert.Greater(matched, 0, "Should verify at least 1 active debris chunk after N ticks");

            // Kiểm tra vòng đệm pool không vượt quá MaxDebris khi nổ liên tiếp và tự tắt khi hết Life.
            for (int k = 0; k < 20; k++)
            {
                pool.SpawnBlast(0, 0, 0, big: true, "high");
            }
            Assert.LessOrEqual(pool.ActiveDebrisCount, DebrisPool.MaxDebris);

            for (int t = 0; t < 360; t++)
            {
                pool.Step(dt);
            }
            Assert.AreEqual(0, pool.ActiveDebrisCount, "All debris chunks must deactivate after Life expires");
        }

        [Test]
        public void Airdrop_MatchesAirdropSim_AndEnablesWorldColliderOnLand()
        {
            Assert.IsTrue(MapLoader.TryReadMapFiles("frontier", out MapMeta meta, out MapPlacements placements, out _, out string err), err);
            ITerrain terrain = WarMaps.TerrainOf("frontier");
            MapLayout layout = MapScatter.BuildLayout(placements);
            BoxIndex index = Boxes.BuildIndex(WarKit.ToBattleBoxes(layout.Boxes));
            double half = meta != null && meta.half > 0 ? meta.half : 240.0;

            var airdropMap = new Airdrop.Map
            {
                World = terrain,
                Index = index,
                Trees = Array.Empty<MapTree>(),
                Half = half,
            };

            var rng = new System.Random(77);
            var sim = new AirdropSim(airdropMap, () => rng.NextDouble(), _ => "7.62");
            var zone = new AirdropZone { X = 0, Z = 0, R = 160 };

            double dropX = 10.0;
            double dropZ = 15.0;
            double dropGround = terrain.HeightAt(dropX, dropZ);
            Crate crate = sim.DropAt("battle", dropX, dropGround, dropZ, StreakTable.SpecialLoot(SpecialPick.Jugg));
            Assert.IsNotNull(crate);
            string crateId = "d1";

            var worldGo = Track(new GameObject("DestructionWorldAirdropTest"));
            var dw = worldGo.AddComponent<DestructionWorld>();
            IslandState state = MakeBattleState();
            dw.SyncFromAirdropSim(sim, state);

            Assert.AreEqual(1, dw.AirdropCount);
            Assert.IsTrue(dw.TryGetAirdrop(crateId, out AirdropCrateRefs refs));
            Assert.IsNotNull(refs.CrateCollider);
            Assert.AreEqual(LayerMask.NameToLayer("World"), refs.Root.layer);
            Assert.AreEqual(AirdropModelBuilder.CrateColliderSize, refs.CrateCollider.size);
            Assert.IsFalse(refs.CrateCollider.enabled, "Falling airdrop collider must be disabled");
            Assert.IsTrue(refs.ChuteGroup.gameObject.activeSelf, "Parachute must be visible while falling");

            const float dt = 1f / 60f;
            double nowSec = 10.0;
            // Bước 180 tick (3 giây) khi thùng đang rơi.
            for (int tick = 0; tick < 180; tick++)
            {
                nowSec += dt;
                sim.Tick(dt, "battle", "war", zone);
                dw.SyncFromAirdropSim(sim, state);
                dw.StepVisuals(state, dt, nowSec);
            }

            Assert.IsFalse(crate.Landed);
            Vector3 fallingActual = refs.Root.transform.position;
            Vector3 fallingExpected = NetClient.WebToUnityPosition(crate.X, crate.Y, crate.Z);
            Assert.LessOrEqual(Vector3.Distance(fallingActual, fallingExpected), 0.001f, "Falling airdrop must match AirdropSim within 1 mm");
            Assert.IsFalse(refs.CrateCollider.enabled);

            // Bước tiếp tới khi thùng chạm đất hẳn.
            for (int tick = 0; tick < 800 && !crate.Landed; tick++)
            {
                nowSec += dt;
                sim.Tick(dt, "battle", "war", zone);
                dw.SyncFromAirdropSim(sim, state);
                dw.StepVisuals(state, dt, nowSec);
            }

            Assert.IsTrue(crate.Landed, "AirdropSim crate must land");
            Vector3 landedActual = refs.Root.transform.position;
            Vector3 landedExpected = NetClient.WebToUnityPosition(crate.X, crate.Ground, crate.Z);
            Assert.LessOrEqual(Vector3.Distance(landedActual, landedExpected), 0.001f, "Landed airdrop must match AirdropSim within 1 mm");
            Assert.IsTrue(refs.CrateCollider.enabled, "Landed airdrop BoxCollider must be enabled");
            Assert.IsFalse(refs.LinesGroup.activeSelf, "Suspension lines must hide on landing");
        }

        [Test]
        public void FakeKeyboardInput_ProducesValidStreakMessagesThroughMessageValidator()
        {
            Keyboard kb = InputSystem.AddDevice<Keyboard>();

            var sharedInput = new DestructionInput();
            try
            {
                sharedInput.Enable();

                var ctrlGo = Track(new GameObject("StreakCtrlInputTest"));
                var ctrl = ctrlGo.AddComponent<StreakController>();
                ctrl.SetInput(sharedInput);

                var camGo = Track(new GameObject("StreakTestCam"));
                var cam = camGo.AddComponent<Camera>();
                cam.transform.position = new Vector3(0f, 10f, 0f);
                cam.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
                ctrl.SetReferences(null, null, null, null, cam);

                var sent = new List<(string name, Dictionary<string, object> wire)>();
                ctrl.OnOutboundMessageValidated += (n, w) => sent.Add((n, w));

                IslandState state = MakeBattleState("war");
                var me = new PlayerState
                {
                    alive = true,
                    team = "blue",
                    x = 0,
                    y = 0,
                    z = 0,
                    rotY = 0,
                    gear = new GearState { tp = 4000 },
                };
                state.players["me"] = me;

                V3 eye = new V3(0, 10, 0);
                V3 dir = new V3(0, -0.34, 0.94);

                // 1. Nhấn K mở menu, nhấn 1 gọi UAV -> MessageValidator.Validate == null.
                Press(kb.kKey);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 1000.0);
                Assert.IsTrue(ctrl.IsMenuOpen);

                Release(kb.kKey);
                Press(kb.digit1Key);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 1020.0);
                Assert.IsFalse(ctrl.IsMenuOpen);
                Assert.AreEqual(1, sent.Count);
                Assert.AreEqual(MessageNames.Streak, sent[0].name);
                Assert.AreEqual(StreakMessage.KindValues.Uav, sent[0].wire["kind"]);
                Assert.IsNull(MessageValidator.Validate(new StreakMessage { kind = StreakMessage.KindValues.Uav }));

                // 2. Nhấn K -> 2 (Artillery) -> hướng camera về điểm >= 30m -> Enter -> hợp lệ.
                sent.Clear();
                Release(kb.digit1Key);
                Press(kb.kKey);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 2000.0);
                Release(kb.kKey);
                Press(kb.digit2Key);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 2020.0);
                Assert.IsTrue(ctrl.IsTargetMode);
                Assert.AreEqual(StreakKind.Artillery, ctrl.ActiveTargetKind);

                V3 farDir = new V3(0, -0.15, 0.988); // ~66m từ mắt cao 10m
                Release(kb.digit2Key);
                Press(kb.enterKey);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in farDir, 2040.0);
                Assert.IsFalse(ctrl.IsTargetMode);
                Assert.AreEqual(1, sent.Count);
                Assert.AreEqual(StreakMessage.KindValues.Artillery, sent[0].wire["kind"]);
                Assert.IsNull(MessageValidator.Validate(new StreakMessage
                {
                    kind = StreakMessage.KindValues.Artillery,
                    x = (double)sent[0].wire["x"],
                    z = (double)sent[0].wire["z"],
                }));

                // 3. Nhấn K -> 3 (Airdrop) -> Tab đổi sang TOW -> Enter -> hợp lệ.
                sent.Clear();
                Release(kb.enterKey);
                Press(kb.kKey);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 3000.0);
                Release(kb.kKey);
                Press(kb.digit3Key);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 3020.0);
                Assert.IsTrue(ctrl.IsTargetMode);
                Assert.AreEqual(StreakKind.Airdrop, ctrl.ActiveTargetKind);
                Assert.AreEqual(SpecialPick.Jugg, ctrl.ActiveTargetPick);

                Release(kb.digit3Key);
                Press(kb.tabKey);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 3040.0);
                Assert.AreEqual(SpecialPick.Tow, ctrl.ActiveTargetPick);

                Release(kb.tabKey);
                Press(kb.enterKey);
                ctrl.StepFrame(state, "me", me, ctrl.ReadControlInput(), in eye, in dir, 3060.0);
                Assert.AreEqual(1, sent.Count);
                Assert.AreEqual(StreakMessage.KindValues.Airdrop, sent[0].wire["kind"]);
                Assert.AreEqual(StreakMessage.PickValues.Tow, sent[0].wire["pick"]);
                Assert.IsNull(MessageValidator.Validate(new StreakMessage
                {
                    kind = StreakMessage.KindValues.Airdrop,
                    x = (double)sent[0].wire["x"],
                    z = (double)sent[0].wire["z"],
                    pick = StreakMessage.PickValues.Tow,
                }));

                // 4. Kiểm tra TOW steer message hợp lệ khi đang cầm TOW và giữ chuột bắn.
                sent.Clear();
                me.kit = new KitState { active = "primary1", primary1 = "tow" };
                ctrl.NotifyTowLaunched(4000.0);
                Release(kb.enterKey);
                var holdFireInput = new StreakControlInput { HoldFire = true };
                ctrl.StepFrame(state, "me", me, in holdFireInput, in eye, in farDir, 4100.0);
                Assert.AreEqual(1, sent.Count);
                Assert.AreEqual(MessageNames.TowSteer, sent[0].name);
            }
            finally
            {
                sharedInput.Dispose();
            }
        }

        [Test]
        public void StreakHudAndKillStreak_BindsUxml_UpdatesCalloutsAndReadyPips_AndResetsOnDeath()
        {
            VisualTreeAsset asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/UI/Hud/StreakHud.uxml");
            Assert.IsNotNull(asset, "Assets/UI/Hud/StreakHud.uxml must exist");

            VisualElement root = asset.CloneTree();
            var hudGo = Track(new GameObject("StreakHudCtrlTest"));
            var hud = hudGo.AddComponent<StreakHudController>();
            hud.BindRoot(root);
            Assert.IsTrue(hud.IsBound);

            var ctrlGo = Track(new GameObject("StreakCtrlHudTest"));
            var ctrl = ctrlGo.AddComponent<StreakController>();
            ctrl.SetReferences(null, null, null, hud, null);

            IslandState state = MakeBattleState("war");
            var me = new PlayerState { alive = true, team = "blue", gear = new GearState { tp = 1250 } };
            state.players["me"] = me;
            state.traps["uav1"] = new TrapState { defId = "uav", team = "blue", hp = 17 };

            // Hạ 2 mạng liên tiếp -> DOUBLE KILL, sau đó lên 5 mạng trong 1 mạng sống -> KHÔNG THỂ CẢN PHÁ.
            ctrl.HandleHit(new HitMessage { kind = HitMessage.KindValues.Kill }, 1000.0);
            ctrl.HandleHit(new HitMessage { kind = HitMessage.KindValues.Kill }, 2000.0);
            ctrl.HandlePoints(new PointsMessage { kind = "kill", amount = 100, total = 1250 }, 2000.0);
            ctrl.StepFrame(state, "me", me, default, new V3(0, 1.5, 0), new V3(0, 0, 1), 2050.0);
            hud.Refresh();

            VisualElement callout = root.Q<VisualElement>("killstreak-callout");
            Assert.AreEqual(DisplayStyle.Flex, callout.style.display.value);
            Assert.AreEqual("DOUBLE KILL", root.Q<Label>("killstreak-title").text);
            StringAssert.Contains("1250", root.Q<Label>("streak-tp-label").text);
            Assert.IsTrue(root.Q<Label>("streak-pip-uav").ClassListContains("on"), "UAV pip must be ready at 1250 TP");
            Assert.IsTrue(root.Q<Label>("streak-pip-artillery").ClassListContains("on"), "Artillery pip must be ready at 1250 TP");
            Assert.IsFalse(root.Q<Label>("streak-pip-airdrop").ClassListContains("on"), "Airdrop pip must NOT be ready at 1250 TP");
            StringAssert.Contains("17s", root.Q<Label>("streak-uav-label").text);

            // Đạt mốc 5 mạng không chết (nhảy bằng crew = 3).
            ctrl.HandleHit(new HitMessage { kind = HitMessage.KindValues.Kill, crew = 3 }, 3500.0);
            ctrl.StepFrame(state, "me", me, default, new V3(0, 1.5, 0), new V3(0, 0, 1), 3550.0);
            hud.Refresh();
            Assert.AreEqual("KHÔNG THỂ CẢN PHÁ", root.Q<Label>("killstreak-title").text);
            Assert.IsTrue(callout.ClassListContains("tier-4"));

            // Chết -> reset chuỗi hạ gục.
            me.alive = false;
            ctrl.StepFrame(state, "me", me, default, new V3(0, 1.5, 0), new V3(0, 0, 1), 4000.0);
            Assert.AreEqual(0, ctrl.CurrentKillStreak.Life);
            Assert.AreEqual(0, ctrl.CurrentKillStreak.Chain);
        }

        [Test]
        public void StreakWorld_SpawnsUavArtilleryMarkerAndTow_WithExpectedPositions()
        {
            var worldGo = Track(new GameObject("StreakWorldTest"));
            var sw = worldGo.AddComponent<StreakWorld>();

            IslandState state = MakeBattleState("war");
            state.traps["uav1"] = new TrapState { defId = "uav", team = "blue", x = 0, y = UavSpec.Height, z = 0, hp = 20 };
            state.traps["arty1"] = new TrapState { defId = "artillery", team = "blue", x = 40, y = 2, z = -30, hp = 10 };
            state.projectiles["tow1"] = new ProjectileState { itemId = "tow", x = 5, y = 12, z = 25 };

            sw.ReconcileState(state);
            sw.StepVisuals(state, 1f / 60f, 10.0);

            Assert.AreEqual(1, sw.UavCount);
            Assert.AreEqual(1, sw.ArtilleryMarkerCount);
            Assert.AreEqual(1, sw.TowCount);

            Assert.IsTrue(sw.TryGetUavRoot("uav1", out GameObject uavRoot));
            Vector3 uPos = uavRoot.transform.position;
            Assert.AreEqual((float)UavSpec.Height, uPos.y, 0.001f);
            float orbitRadius = Mathf.Sqrt(uPos.x * uPos.x + uPos.z * uPos.z);
            Assert.AreEqual((float)UavSpec.Orbit, orbitRadius, 0.01f);

            Assert.IsTrue(sw.TryGetArtilleryMarkerRoot("arty1", out GameObject artyRoot));
            Assert.LessOrEqual(Vector3.Distance(artyRoot.transform.position, NetClient.WebToUnityPosition(40, 2, -30)), 0.001f);

            Assert.IsTrue(sw.TryGetTowRoot("tow1", out GameObject towRoot));
            Assert.LessOrEqual(Vector3.Distance(towRoot.transform.position, NetClient.WebToUnityPosition(5, 12, 25)), 0.001f);
        }
    }
}
