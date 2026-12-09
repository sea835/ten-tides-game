using System.Collections.Generic;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core.Air;
using TenTides.Core.Fire;
using TenTides.DestructionView;
using TenTides.Map;
using TenTides.Net.Schema;
using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Tests.EditMode.Fixes
{
    /// <summary>
    /// Kiểm các sửa lỗi gom từ wave A: (1) chi tiết nhà biến mất theo khối vỡ, (2) UAV/TOW/thùng dù chỉ một hệ vẽ,
    /// (4) băng bó huỷ nạp đạn. (3) gộp StreakModelKit được kiểm trong Models/StreakModelKitTests.
    /// </summary>
    public sealed class FixesTests
    {
        private readonly List<Object> _created = new List<Object>();
        private readonly List<LoadedMap> _maps = new List<LoadedMap>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            for (int i = 0; i < _maps.Count; i++) _maps[i].Dispose();
            _maps.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            _created.Add(obj);
            return obj;
        }

        private LoadedMap LoadFrontier()
        {
            LoadedMap map = MapLoader.Load("frontier", 1u);
            _maps.Add(map);
            return map;
        }

        private static BuildingDetailsRuntime RuntimeOf(LoadedMap map)
        {
            Transform t = map.Root.transform.Find("BuildingDetails");
            Assert.IsNotNull(t, "thiếu BuildingDetails");
            BuildingDetailsRuntime rt = t.GetComponent<BuildingDetailsRuntime>();
            Assert.IsNotNull(rt, "BuildingDetails thiếu BuildingDetailsRuntime");
            return rt;
        }

        private static int IndexCount(LoadedMap map)
        {
            int n = 0;
            foreach (MeshFilter mf in map.Root.transform.Find("BuildingDetails").GetComponentsInChildren<MeshFilter>())
            {
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) n += (int)mf.sharedMesh.GetIndexCount(s);
            }
            return n;
        }

        // ------------------------------------------------------------------ 1. chi tiết nhà theo khối vỡ

        [Test]
        public void Generate_AssignsOwnerBoxesToEveryDetail()
        {
            var boxes = new[]
            {
                new BoxPlacement { x = 0f, y = 9.3f, z = 0f, w = 10f, h = 1.5f, d = 8f, mat = "concrete", part = "base", building = 1 },
                new BoxPlacement { x = -2f, y = 10.55f, z = -3.8f, w = 2f, h = 1.0f, d = 0.25f, mat = "wood", part = "wall", building = 1 },
                new BoxPlacement { x = -2f, y = 12.625f, z = -3.8f, w = 2f, h = 0.85f, d = 0.25f, mat = "wood", part = "wall", building = 1 },
                new BoxPlacement { x = 0f, y = 12.775f, z = -3.8f, w = 2f, h = 0.55f, d = 0.25f, mat = "wood", part = "wall", building = 1 },
                new BoxPlacement { x = 0f, y = 13.8f, z = -2.2f, w = 10.6f, h = 0.18f, d = 4.6f, pitch = -0.35f, mat = "roof", part = "roof", building = 1 },
                new BoxPlacement { x = 0f, y = 13.8f, z = 2.2f, w = 10.6f, h = 0.18f, d = 4.6f, pitch = 0.35f, mat = "roof", part = "roof", building = 1 },
            };

            List<DetailBox> details = BuildingDetails.Generate(boxes);
            int window = 0, door = 0, plinth = 0, roof4 = 0, roof5 = 0;
            foreach (DetailBox d in details)
            {
                Assert.GreaterOrEqual(d.Owner, 0, "mọi chi tiết phải gắn một khối");
                if (d.Owner == 1 && d.Owner2 == 2) window++;
                else if (d.Owner == 3 && d.Owner2 < 0) door++;
                else if (d.Owner == 0) plinth++;
                else if (d.Owner == 4) roof4++;
                else if (d.Owner == 5) roof5++;
            }
            Assert.AreEqual(6, window, "khung cửa sổ: bệ, thanh trên, hai thanh dọc, hai đố — thuộc bệ (1) và thanh trên (2)");
            Assert.AreEqual(3, door, "khung cửa ra vào: thanh trên và hai thanh dọc — thuộc thanh trên cửa (3)");
            Assert.GreaterOrEqual(plinth, 4 + 2, "viền móng và bậc thềm thuộc khối móng (0)");
            Assert.Greater(roof4, 0);
            Assert.Greater(roof5, 0);
        }

        [Test]
        public void Runtime_HidesAllDetailsWhenEveryBoxBroken_AndRestoresThem()
        {
            LoadedMap map = LoadFrontier();
            BuildingDetailsRuntime rt = RuntimeOf(map);
            Assert.Greater(rt.DetailCount, 0);
            Assert.AreEqual(rt.DetailCount, rt.VisibleDetailCount);
            int indicesBefore = IndexCount(map);
            Assert.AreEqual(rt.DetailCount * 36, indicesBefore);

            BoxPlacement[] boxes = map.Placements.boxes;
            for (int i = 0; i < boxes.Length; i++) rt.SetBoxBroken(i, true);
            Assert.Greater(rt.PendingCells, 0, "phải có ô chờ dựng lại");
            rt.FlushPending();
            Assert.AreEqual(0, rt.PendingCells);
            Assert.AreEqual(0, rt.VisibleDetailCount, "nhà sập hết thì không còn chi tiết lơ lửng");
            Assert.AreEqual(0, IndexCount(map));
            foreach (MeshRenderer r in map.Root.transform.Find("BuildingDetails").GetComponentsInChildren<MeshRenderer>())
            {
                Assert.IsFalse(r.enabled, $"{r.name} không còn chi tiết nên phải tắt renderer");
            }

            for (int i = 0; i < boxes.Length; i++) rt.SetBoxBroken(i, false);
            rt.FlushPending();
            Assert.AreEqual(rt.DetailCount, rt.VisibleDetailCount);
            Assert.AreEqual(indicesBefore, IndexCount(map));
        }

        [Test]
        public void Runtime_BreakingOneBox_HidesExactlyItsDetails()
        {
            LoadedMap map = LoadFrontier();
            BuildingDetailsRuntime rt = RuntimeOf(map);
            BoxPlacement[] boxes = map.Placements.boxes;
            List<DetailBox> all = BuildingDetails.Generate(boxes);

            // Chọn khối sở hữu chi tiết cửa sổ (có Owner2) để kiểm cả luật "vỡ một trong hai là mất khung".
            int target = -1;
            foreach (DetailBox d in all)
            {
                if (d.Owner >= 0 && d.Owner2 >= 0) { target = d.Owner; break; }
            }
            if (target < 0) target = all[0].Owner;
            int expectedHidden = 0;
            foreach (DetailBox d in all)
            {
                if (d.Owner == target || d.Owner2 == target) expectedHidden++;
            }
            Assert.Greater(expectedHidden, 0);

            rt.SetBoxBroken(target, true);
            rt.FlushPending();
            Assert.AreEqual(rt.DetailCount - expectedHidden, rt.VisibleDetailCount);
            Assert.AreEqual((rt.DetailCount - expectedHidden) * 36, IndexCount(map));

            rt.SetBoxBroken(target, false);
            rt.FlushPending();
            Assert.AreEqual(rt.DetailCount, rt.VisibleDetailCount);
        }

        [Test]
        public void Runtime_FlushPending_RespectsCellBudget()
        {
            LoadedMap map = LoadFrontier();
            BuildingDetailsRuntime rt = RuntimeOf(map);
            for (int i = 0; i < map.Placements.boxes.Length; i++) rt.SetBoxBroken(i, true);
            int pending = rt.PendingCells;
            if (pending < 2) Assert.Inconclusive("Frontier chỉ có một ô chi tiết nên không đo được ngân sách");

            int before = rt.RebuildCount;
            Assert.AreEqual(1, rt.FlushPending(1));
            Assert.AreEqual(pending - 1, rt.PendingCells, "mỗi lần chỉ dựng đúng số ô được phép");
            Assert.AreEqual(before + 1, rt.RebuildCount);
            rt.FlushPending();
            Assert.AreEqual(0, rt.PendingCells);
        }

        [Test]
        public void DestructionWorld_BrokenBoxState_HidesDetailsOfThatBox()
        {
            LoadedMap map = LoadFrontier();
            BuildingDetailsRuntime rt = RuntimeOf(map);
            var dwGo = Track(new GameObject("DestructionWorldDetailsTest"));
            var dw = dwGo.AddComponent<DestructionWorld>();
            dw.BindLoadedMap(map);

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            dw.ReconcileState(state);

            List<DetailBox> all = BuildingDetails.Generate(map.Placements.boxes);
            int target = all[0].Owner;
            int expectedHidden = 0;
            foreach (DetailBox d in all)
            {
                if (d.Owner == target || d.Owner2 == target) expectedHidden++;
            }

            state.broken[target.ToString()] = 255;
            dw.ReconcileState(state);
            rt.FlushPending();
            Assert.AreEqual(rt.DetailCount - expectedHidden, rt.VisibleDetailCount, "khối vỡ trong state phải làm chi tiết của nó biến mất");

            state.broken.Remove(target.ToString());
            dw.ReconcileState(state);
            rt.FlushPending();
            Assert.AreEqual(rt.DetailCount, rt.VisibleDetailCount, "khối hồi lại thì chi tiết hiện lại");
        }

        // ------------------------------------------------------------------ 2. UAV / TOW / thùng dù chỉ một hệ vẽ

        [Test]
        public void StreakObjects_AreDrawnOnlyByDestructionSystems_NotByAirWorld()
        {
            var air = Track(new GameObject("AirWorldDupTest")).AddComponent<AirWorld>();
            var streak = Track(new GameObject("StreakWorldDupTest")).AddComponent<StreakWorld>();
            var destruction = Track(new GameObject("DestructionWorldDupTest")).AddComponent<DestructionWorld>();

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            state.traps["uav1"] = new TrapState { defId = "uav", team = "blue", x = 0, y = UavSpec.Height, z = 0, hp = 20 };
            state.traps["arty1"] = new TrapState { defId = "artillery", team = "blue", x = 40, y = 2, z = -30, hp = 10 };
            state.airdrops["drop1"] = new AirdropState { x = 5, y = 40, z = -5, ground = 0, landed = false };
            state.projectiles["tow1"] = new ProjectileState { itemId = "tow", x = 5, y = 12, z = 25 };

            air.ReconcileState(state);
            streak.ReconcileState(state);
            destruction.ReconcileState(state);
            air.StepVisuals(state, 1f / 60f, 10.0);

            foreach (Transform child in air.transform)
            {
                Assert.IsFalse(child.name.StartsWith("Air_uav_") || child.name.StartsWith("Air_airdrop_") || child.name.StartsWith("Air_tow_") || child.name.StartsWith("Air_arty_"),
                    $"AirWorld không được vẽ UAV/pháo kích/thùng dù/TOW: {child.name}");
            }
            Assert.AreEqual(1, streak.UavCount);
            Assert.AreEqual(1, streak.ArtilleryMarkerCount);
            Assert.AreEqual(1, streak.TowCount);
            Assert.AreEqual(1, destruction.AirdropCount);
        }

        // ------------------------------------------------------------------ 4. băng bó huỷ nạp đạn

        private static FireState Reloading(double now)
        {
            var s = new FireState();
            s.Gun.ReloadUntil = now + 2000;
            s.Gun.ReloadDur = 2.0;
            s.Gun.DualPending = "primary1|m416";
            return s;
        }

        [Test]
        public void Heal_CancelsReload_AndStartsHealClock()
        {
            const double now = 100000;
            FireState s = Reloading(now);

            Assert.IsTrue(WeaponController.TryStartHeal(s, "bandage", alive: true, inVehicle: false, have: 3, hp: 50, nowMs: now));
            Assert.AreEqual(0.0, s.Gun.ReloadUntil, "băng bó phải bỏ lần nạp dở");
            Assert.AreEqual("", s.Gun.DualPending);
            Assert.AreEqual(now + 2500, s.Gun.HealUntil, 1e-6, "băng gạc 2,5 giây");

            FireState m = Reloading(now);
            Assert.IsTrue(WeaponController.TryStartHeal(m, "medkit", true, false, 1, 20, now));
            Assert.AreEqual(0.0, m.Gun.ReloadUntil);
            Assert.AreEqual(now + 6000, m.Gun.HealUntil, 1e-6, "hộp cứu thương 6 giây");
        }

        [Test]
        public void Heal_NotAllowed_LeavesReloadAlone()
        {
            const double now = 100000;
            // Hết món, máu đã đầy (băng gạc tối đa 75), đã chết, đang ngồi xe: web không gửi heal nên cũng không huỷ nạp.
            var cases = new (string kind, bool alive, bool veh, int have, double hp)[]
            {
                ("bandage", true, false, 0, 50),
                ("bandage", true, false, 3, 75),
                ("bandage", false, false, 3, 50),
                ("bandage", true, true, 3, 50),
                ("medkit", true, false, 1, 100),
                ("unknown", true, false, 1, 10),
            };
            foreach (var c in cases)
            {
                FireState s = Reloading(now);
                Assert.IsFalse(WeaponController.TryStartHeal(s, c.kind, c.alive, c.veh, c.have, c.hp, now), $"{c.kind}/{c.have}/{c.hp}");
                Assert.AreEqual(now + 2000, s.Gun.ReloadUntil, 1e-6, "không băng bó được thì lần nạp vẫn chạy");
                Assert.AreEqual(0.0, s.Gun.HealUntil);
            }
        }

        [Test]
        public void Heal_BlocksFiringUntilDone_AndHurtCancelsIt()
        {
            const double now = 100000;
            var s = new FireState();
            WeaponController.TryStartHeal(s, "medkit", true, false, 1, 20, now);
            Assert.Greater(s.Gun.HealUntil, now);

            Assert.IsFalse(WeaponController.CancelHealIfHurt(s, lastHp: 20, hp: 30, nowMs: now + 100), "máu tăng (đang hồi) không phải bị thương");
            Assert.IsFalse(WeaponController.CancelHealIfHurt(s, lastHp: -1, hp: 5, nowMs: now + 100), "chưa có mẫu máu trước");
            Assert.Greater(s.Gun.HealUntil, now);

            Assert.IsTrue(WeaponController.CancelHealIfHurt(s, lastHp: 30, hp: 22, nowMs: now + 200), "bị thương thì hết băng bó");
            Assert.AreEqual(0.0, s.Gun.HealUntil);
            Assert.IsFalse(WeaponController.CancelHealIfHurt(s, lastHp: 22, hp: 10, nowMs: now + 300), "không còn băng bó để huỷ");
        }
    }
}
