using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.Character;
using TenTides.Core.Weapons;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.PerfGc2
{
    /// <summary>Lính, xe, súng của người chơi: các hàm chạy mỗi khung không cấp phát (trừ phần nằm ngoài vùng của việc này, ghi rõ ở từng test).</summary>
    public sealed class ViewGcTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] == null) continue;
                if (_created[i] is GameObject go)
                {
                    var anim = go.GetComponent<SoldierAnimator>();
                    if (anim != null) anim.ResetAnimatorState();
                }
                UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            SoldierFootFx.Dispose();
            SoldierFootFx.MaxDistance = 45f;
            FootFxWorld.Reset();
        }

        private T Own<T>(T o) where T : UnityEngine.Object
        {
            _created.Add(o);
            return o;
        }

        // ------------------------------------------------------------------ SoldierAnimator

        private SoldierAnimator SpawnSoldier()
        {
            // Hạt bước chân nằm ngoài vùng (SoldierFootFx.cs, có cấp phát khi phát hạt ≈ 0,05 lần/khung): đặt tầm 0 để đo riêng phần Step của lính.
            SoldierFootFx.MaxDistance = 0f;
            FootFxWorld.Reset();
            SoldierFootFx.ResetState();
            // Đặt tay bioma/mặt biển: không có RoomMapLoader thì FootFxWorld.Refresh gọi FindFirstObjectByType mỗi 2 s (Editor cấp phát khi trả null; trong trận loader được nhớ lại).
            FootFxWorld.Set("desert", -1000f);
            // Camera chính: SoldierFootFx.Emit tra Camera.main mỗi bước chân; không có camera thì Editor cấp phát khi trả null (không xảy ra trong trận).
            GameObject camGo = Own(new GameObject("GcCam") { tag = "MainCamera" });
            camGo.AddComponent<Camera>();
            camGo.transform.position = new Vector3(0f, 3f, -5f);
            GameObject ground = Own(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(400f, 1f, 400f);
            Physics.SyncTransforms();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Soldier.prefab");
            Assert.IsNotNull(prefab, "thiếu Soldier.prefab");
            GameObject go = Own(UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity));
            var a = go.GetComponent<SoldierAnimator>();
            a.EnsureInitialized();
            a.SetGroundProbeSettings(Physics.DefaultRaycastLayers, true);
            return a;
        }

        [TestCase("m416", false, false, false, 0)]
        [TestCase("awm", false, false, true, 0)]
        [TestCase("m416", true, false, false, 8)]
        // Đi/chạy: mỗi bước chân (≈ 3 lần/s) gọi FootSurface.Classify (Core/Character, ngoài vùng) cấp phát 1 lần: cho phép tối đa 1 lần/bước chân (~8 trong 90 khung).
        [TestCase("m416", true, true, false, 8)]
        public void SoldierAnimatorStep_ZeroAllocations(string weapon, bool moving, bool running, bool aimingCrouch, int allowed)
        {
            SoldierAnimator a = SpawnSoldier();
            var m = new RemoteSoldierMotion { Hp = 100f, Weapon = weapon, Team = "blue", Reload = -1f, Moving = moving, Running = running, Speed = running ? 6f : (moving ? 2f : 0f), Aiming = aimingCrouch, Crouching = aimingCrouch };
            a.ApplyMotion(in m);
            const float dt = 1f / 60f;
            double now = 1.0;
            Action step = () =>
            {
                if (m.Moving) a.transform.position += a.transform.forward * (m.Speed * dt);
                now += dt;
                a.Step(dt, now);
            };
            Assert.LessOrEqual(GcMeter.Total(step, frames: 90, warm: 200), allowed,
                "SoldierAnimator.Step cấp phát (Mathf.Max 3 đối số là params float[] — aimW)");
        }

        // ------------------------------------------------------------------ VehicleWorld

        private VehicleWorld MakeWorld(out IslandState state, params string[] kinds)
        {
            var go = Own(new GameObject("VehicleWorldGc"));
            var vw = go.AddComponent<VehicleWorld>();
            state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            for (int i = 0; i < kinds.Length; i++)
            {
                var v = new VehicleState { kind = kinds[i], x = i * 9.0, y = 1.0, z = 4.0, rotY = i * 0.5, turret = 0.2 * i, hp = 400, team = i % 2 == 0 ? "blue" : "red", driver = "p" + i };
                v.seats.Add("1", "g" + i);
                state.vehicles["v" + i] = v;
            }
            vw.ReconcileState(state);
            vw.PushNetSample(state, Time.realtimeSinceStartupAsDouble);
            return vw;
        }

        [Test]
        public void VehicleWorldStep_BoatsAndEmplacements_ZeroAllocations()
        {
            // rhib, boat, mortar, hmg_nest không dùng VehicleRig/HeightAt: toàn bộ phần còn lại của StepVisuals (kể cả ghế ngồi) phải sạch.
            VehicleWorld vw = MakeWorld(out IslandState state, "rhib", "boat", "mortar", "hmg_nest", "rhib");
            IslandState s = state;
            Assert.AreEqual(0, GcMeter.Total(() => vw.StepVisuals(s, 0.016f, Time.realtimeSinceStartupAsDouble), frames: 60, warm: 30),
                "VehicleWorld.StepVisuals cấp phát cho thuyền/ụ súng (UpdateRiders → GetOccupant → ToString?)");
        }

        [Test]
        public void VehicleWorldOccupantOf_MatchesVehicleUtils_AndDoesNotAllocate()
        {
            var v = new VehicleState { kind = "jeep", driver = "d0" };
            v.seats.Add("1", "s1");
            v.seats.Add("3", "s3");
            for (int seat = 0; seat < 6; seat++)
            {
                Assert.AreEqual(VehicleUtils.GetOccupant(v, seat), VehicleWorld.OccupantOf(v, seat), "ghế " + seat);
            }
            Assert.AreEqual("", VehicleWorld.OccupantOf(null, 0));
            string sink = null;
            Assert.AreEqual(0, GcMeter.Total(() => { sink = VehicleWorld.OccupantOf(v, 1); }, 30, 5), "tra ghế 1 vẫn cấp phát");
            Assert.AreEqual("s1", sink);
        }

        // ------------------------------------------------------------------ WeaponController

        private WeaponController MakeWeapon(out WeaponTables tables)
        {
            var go = Own(new GameObject("WeaponGc"));
            var wc = go.AddComponent<WeaponController>();
            tables = WeaponTables.LoadDefault();
            typeof(WeaponController).GetField("_tables", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(wc, tables);
            return wc;
        }

        [Test]
        public void WeaponControllerFittedStats_CachesAndMatchesFitting()
        {
            WeaponController wc = MakeWeapon(out WeaponTables tables);
            Func<WeaponDef, string, AttachmentStats> fit = (Func<WeaponDef, string, AttachmentStats>)Delegate.CreateDelegate(
                typeof(Func<WeaponDef, string, AttachmentStats>), wc, typeof(WeaponController).GetMethod("FittedStats", BindingFlags.Instance | BindingFlags.NonPublic));
            WeaponDef def = tables.Catalog.Weapons["m416"];

            AttachmentStats a1 = fit(def, "");
            AttachmentStats a2 = fit(def, "");
            Assert.AreSame(a1, a2, "cùng (súng, phụ kiện) phải trả cùng đối tượng, không dựng lại mỗi khung");
            AttachmentStats expect = Fitting.WithAttachments(def, "", tables.Catalog);
            Assert.AreEqual(expect.Mag, a1.Mag);
            Assert.AreEqual(expect.Spread, a1.Spread, 1e-12);
            Assert.AreEqual(expect.RecoilV, a1.RecoilV, 1e-12);

            string someAtt = null;
            foreach (KeyValuePair<string, AttachmentDef> kv in tables.Catalog.Attachments)
            {
                if (Fitting.AttachmentFits(kv.Key, def, tables.Catalog)) { someAtt = kv.Key; break; }
            }
            Assert.IsNotNull(someAtt, "m416 phải có ít nhất một phụ kiện lắp được");
            AttachmentStats a3 = fit(def, someAtt);
            Assert.AreNotSame(a1, a3, "đổi phụ kiện phải tính lại");
            Assert.AreEqual(Fitting.WithAttachments(def, someAtt, tables.Catalog).Spread, a3.Spread, 1e-12);
            AttachmentStats a4 = fit(def, "");
            Assert.AreEqual(expect.Spread, a4.Spread, 1e-12, "quay lại tay không phải ra số cũ");
            Assert.IsNull(fit(null, ""), "không có súng thì không có chỉ số");
        }

        [Test]
        public void WeaponControllerFittedStats_ZeroAllocationsWhenUnchanged()
        {
            WeaponController wc = MakeWeapon(out WeaponTables tables);
            var fit = (Func<WeaponDef, string, AttachmentStats>)Delegate.CreateDelegate(
                typeof(Func<WeaponDef, string, AttachmentStats>), wc, typeof(WeaponController).GetMethod("FittedStats", BindingFlags.Instance | BindingFlags.NonPublic));
            WeaponDef def = tables.Catalog.Weapons["m416"];
            AttachmentStats sink = null;
            Assert.AreEqual(0, GcMeter.Total(() => { sink = fit(def, ""); }));
            Assert.IsNotNull(sink);
        }
    }
}
