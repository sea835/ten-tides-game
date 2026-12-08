using System.Collections.Generic;
using NUnit.Framework;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Core.Fire;
using TenTides.Core.Protocol;
using TenTides.Core.Weapons;
using TenTides.Map;
using TenTides.Weapons;
using UnityEngine;
using ProtoFireMessage = TenTides.Core.Protocol.FireMessage;
using CoreFireMessage = TenTides.Core.Fire.FireMessage;

namespace TenTides.Tests.EditMode
{
    public class WeaponsRuntimeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                {
                    Object.DestroyImmediate(_created[i]);
                }
            }
            _created.Clear();
        }

        [Test]
        public void WeaponTables_LoadsAllWeaponsAttachmentsSightsAndAmmo()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            Assert.IsNotNull(tables);

            // 16 weapons + 2 streakWeapons = 18
            string[] expectedWeapons =
            {
                "p92", "deagle", "ump45", "vector", "m416", "akm", "scar",
                "m249", "dp28", "s686", "s1897", "sks", "kar98k", "rpg7",
                "igla", "awm", "minigun", "tow"
            };
            Assert.AreEqual(expectedWeapons.Length, tables.Catalog.Weapons.Count, "Expected all 18 weapons from weapons.json");
            for (int i = 0; i < expectedWeapons.Length; i++)
            {
                string id = expectedWeapons[i];
                Assert.IsTrue(tables.Catalog.Weapons.TryGetValue(id, out WeaponDef def), $"Missing weapon '{id}'");
                Assert.IsFalse(string.IsNullOrEmpty(def.Class), $"Weapon '{id}' missing Class");
                Assert.Greater(def.Velocity, 0.0, $"Weapon '{id}' Velocity");
                Assert.Greater(def.Rpm, 0.0, $"Weapon '{id}' Rpm");
            }

            Assert.AreEqual(WeaponCatalog.DefaultAttachmentOrder.Length, tables.Catalog.Attachments.Count, "Expected all 14 attachments");
            Assert.AreEqual(WeaponCatalog.DefaultSightOrder.Length, tables.Catalog.Sights.Count, "Expected all 7 sights");
            Assert.AreEqual(8, tables.Ammo.Count, "Expected all 8 ammo types");
            Assert.Greater(tables.ManifestModels.Count, 0, "Expected gun manifest entries");

            // Kiểm tra chi tiết một vài khẩu đặc biệt (explosive, boost, shell/pump, extMag).
            WeaponDef m416 = tables.Catalog.Weapons["m416"];
            Assert.AreEqual("ar", m416.Class);
            Assert.AreEqual(30, m416.Mag);
            Assert.AreEqual(40, m416.ExtMag);
            Assert.IsTrue(m416.Auto);

            WeaponDef s1897 = tables.Catalog.Weapons["s1897"];
            Assert.AreEqual(9, s1897.Pellets);
            Assert.IsTrue(s1897.Pump);
            Assert.Greater(s1897.Shell, 0.0);

            WeaponDef rpg = tables.Catalog.Weapons["rpg7"];
            Assert.IsNotNull(rpg.Explosive);
            Assert.IsTrue(rpg.Boost.HasValue);
            Assert.Greater(rpg.Boost.Value.Vmax, rpg.Velocity);

            AttachmentStats extStats = Fitting.WithAttachments(m416, "comp,vgrip,extmag", tables.Catalog);
            Assert.AreEqual(40, extStats.Mag);
            Assert.Less(extStats.RecoilV, 1.0);
        }

        [Test]
        public void FireShot_BuildsValidProtocolFireMessage_ForAllWeapons()
        {
            WeaponTables tables = WeaponTables.LoadDefault();

            // Tạo một bức tường hộp có BoxColliderRef trên layer World.
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "TestWall";
            int worldLayer = LayerMask.NameToLayer("World");
            wall.layer = worldLayer >= 0 ? worldLayer : 0;
            wall.transform.position = new Vector3(0f, 1.5f, 12f);
            wall.transform.localScale = new Vector3(10f, 4f, 1f);
            BoxColliderRef colRef = wall.AddComponent<BoxColliderRef>();
            // Đặt BoxIndex = 0 qua SerializedObject không cần thiết nếu test BoxColliderRef; kiểm tra IsTrue >= 0.
            _created.Add(wall);
            Physics.SyncTransforms();

            var shotWorld = new UnityShotWorld();
            var enemy = new ShotTarget
            {
                Id = "bot_1",
                Alive = true,
                Team = "red",
                Pose = new BodyPose { X = 0.0, Y = 0.0, Z = 8.0, RotY = 0.0 }
            };
            var enemies = new List<ShotTarget> { enemy };

            // Kiểm tra ShotCast trả về hit hợp lệ trên tường.
            ShotCast? wallCast = shotWorld.Cast(new V3(0, 1.6, 0), new V3(0, 0, 1), 30.0);
            Assert.IsTrue(wallCast.HasValue, "Expected UnityShotWorld.Cast to hit TestWall");
            Assert.That(wallCast.Value.T, Is.InRange(11.4, 11.6));

            var rng = new System.Random(12345);
            foreach (WeaponDef def in tables.Catalog.Weapons.Values)
            {
                var fireState = new FireState();
                var stance = new FireStance
                {
                    FirstPerson = true,
                    Zero = Fitting.ZeroRange(def, "", tables.Catalog).Base,
                    Zoom = def.Zoom,
                };
                AttachmentStats eff = Fitting.WithAttachments(def, "", tables.Catalog);

                var frame = new FrameInput
                {
                    Now = 2000.0,
                    Dt = 1.0 / 60.0,
                    Kind = SlotKind.Gun,
                    Slot = def.Class == "pistol" ? "pistol" : "primary1",
                    WeaponId = def.Id,
                    Sight = "",
                    Def = def,
                    ServerMag = def.Mag,
                    AimIntent = false,
                    Stance = stance,
                    AttSpread = eff.Spread,
                };

                // Khung 1: rút súng xong (đặt ReadyAt về quá khứ để test bắn ngay).
                FireTrigger.Frame(fireState, frame, () => false, out _);
                fireState.Gun.ReadyAt = 1000.0;
                fireState.Spin.Start = 1000.0;
                fireState.Spin.Last = 2000.0;
                fireState.Input.Held = true;
                fireState.Input.Pressed = true;
                fireState.Input.PressedAt = 2000.0;

                FireAction action = FireTrigger.Frame(fireState, frame, () => false, out _);
                Assert.AreEqual(FireAction.Fired, action, $"Expected FireAction.Fired for '{def.Id}'");

                var req = new ShotRequest
                {
                    Def = def,
                    Eff = eff,
                    Stance = stance,
                    CamPos = new V3(0, 1.72, 0),
                    Fwd = new V3(0, 0, 1),
                    LocalPos = new V3(0, 0, 0),
                    Now = 2000.0,
                    World = shotWorld,
                    Enemies = enemies,
                };

                ShotResult shot = FireShot.Fire(fireState, req, () => rng.NextDouble());
                ProtoFireMessage proto = ToProtocolFire(shot.Message);
                string err = MessageValidator.Validate(proto);
                Assert.IsNull(err, $"MessageValidator rejected '{def.Id}': {err}");
                Assert.AreEqual(def.Pellets, proto.rays.Length, $"Expected {def.Pellets} rays for '{def.Id}'");
            }
        }

        [Test]
        public void UnityShotWorld_Cast_IgnoresNonTerrainColliderOnDefaultLayer()
        {
            // Vật không phải địa hình nằm trên layer Default (mask có layer 0 vì terrain cũng ở đó) không được chặn đạn.
            GameObject prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prop.name = "TestDefaultProp";
            prop.layer = 0;
            prop.transform.position = new Vector3(0f, 1.5f, 5f);
            prop.transform.localScale = new Vector3(2f, 2f, 1f);
            _created.Add(prop);

            int worldLayer = LayerMask.NameToLayer("World");
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "TestWall";
            wall.layer = worldLayer >= 0 ? worldLayer : 0;
            wall.transform.position = new Vector3(0f, 1.5f, 12f);
            wall.transform.localScale = new Vector3(10f, 4f, 1f);
            _created.Add(wall);
            Physics.SyncTransforms();

            ShotCast? cast = new UnityShotWorld().Cast(new V3(0, 1.6, 0), new V3(0, 0, 1), 30.0);
            Assert.IsTrue(cast.HasValue, "Expected the World wall to block the ray");
            Assert.That(cast.Value.T, Is.InRange(11.4, 11.6), "Default-layer prop must not block; the wall at z=12 should");
        }

        [Test]
        public void UnityShotWorld_Cast_StillBlocksOnTerrain()
        {
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(200f, 10f, 200f) };
            GameObject terrain = Terrain.CreateTerrainGameObject(data);
            terrain.transform.position = new Vector3(-100f, 0f, -100f);
            _created.Add(terrain);
            Physics.SyncTransforms();

            ShotCast? cast = new UnityShotWorld().Cast(new V3(0, 5.0, 0), new V3(0, -1, 0), 20.0);
            Assert.IsTrue(cast.HasValue, "Terrain (layer Default) must still block shots");
            Assert.That(cast.Value.T, Is.InRange(4.9, 5.1));
        }

        [Test]
        public void WeaponController_HitClaimsOnlyInBattlePhase()
        {
            Assert.IsTrue(WeaponController.HitClaimsAllowed("battle"));
            Assert.IsFalse(WeaponController.HitClaimsAllowed("prep"));
            Assert.IsFalse(WeaponController.HitClaimsAllowed("lobby"));
            Assert.IsFalse(WeaponController.HitClaimsAllowed("ended"));
            Assert.IsFalse(WeaponController.HitClaimsAllowed(""));
        }

        [Test]
        public void FireShot_ClaimsHit_ForTargetDirectlyAhead()
        {
            WeaponTables tables = WeaponTables.LoadDefault();
            WeaponDef def = tables.Catalog.Weapons["m416"];
            AttachmentStats eff = Fitting.WithAttachments(def, "", tables.Catalog);
            var stance = new FireStance
            {
                FirstPerson = true,
                Zero = Fitting.ZeroRange(def, "", tables.Catalog).Base,
                Zoom = def.Zoom,
            };
            var enemy = new ShotTarget
            {
                Id = "bot_ahead",
                Alive = true,
                Team = "",
                Pose = new BodyPose { X = 0.0, Y = 0.0, Z = 20.0, RotY = 0.0 },
            };

            ShotResult shot = FireShot.Fire(new FireState(), new ShotRequest
            {
                Def = def,
                Eff = eff,
                Stance = stance,
                CamPos = new V3(0, 1.72, 0),
                Fwd = new V3(0, 0, 1),
                LocalPos = new V3(0, 0, 0),
                Now = 2000.0,
                World = new UnityShotWorld(),
                Enemies = new List<ShotTarget> { enemy },
            }, () => 0.5);

            Assert.AreEqual(1, shot.Message.Hits.Count, "A clear body 20 m ahead must produce one hit claim");
            Assert.AreEqual("bot_ahead", shot.Message.Hits[0].Target);
            ProtoFireMessage proto = ToProtocolFire(shot.Message);
            Assert.IsNull(MessageValidator.Validate(proto));
            Assert.AreEqual(1, proto.hits.Length);
            Assert.AreEqual("bot_ahead", proto.hits[0].target);
        }

        [Test]
        public void WeaponFxPool_DoesNotGrowAfter1000Shots()
        {
            var go = new GameObject("TestFxPool");
            _created.Add(go);

            WeaponFxPool pool = go.AddComponent<WeaponFxPool>();
            pool.Prewarm();

            int initialPoolCount = pool.TotalPooledObjectCount;
            Assert.Greater(initialPoolCount, 0);

            int worldMask = ~0;
            for (int i = 0; i < 1000; i++)
            {
                float t = i * 0.016f;
                Vector3 origin = new Vector3(0f, 1.6f, 0f);
                Vector3 end = new Vector3((i % 5) * 0.1f, 1.6f, 30f);

                pool.SpawnTracer(origin, end, 880f, t, mine: true);
                pool.SpawnDecal(end, Vector3.back, 0.12f);
                pool.SpawnImpactSparks(end, Vector3.back, 3);
                pool.SpawnBlood(end, Vector3.forward, (i % 10) == 0);
                pool.SpawnCasing(origin, Vector3.right, Vector3.forward, 0f, 1f, t);
                pool.SpawnWorldFlash(origin, t, 0.2f);
                pool.Step(t, 0.016f, origin, worldMask);
            }

            Assert.AreEqual(initialPoolCount, pool.TotalPooledObjectCount, "FX pool must not allocate new objects after 1000 shots");
            Assert.LessOrEqual(pool.ActiveDecalCount, WeaponFxPool.MaxDecals, "Decal count must stay capped at MaxDecals");
        }

        [Test]
        public void ViewInspect_And_ViewArms_PosesAreValid()
        {
            var pose = new ViewInspect.Pose();
            ViewInspect.Evaluate(0f, ref pose);
            Assert.AreEqual(0f, pose.Rz, 1e-4f);

            ViewInspect.Evaluate(0.45f, ref pose);
            Assert.That(pose.Rz, Is.EqualTo(0.78f).Within(0.02f));
            Assert.Less(pose.Ry, 0f);

            ViewInspect.Evaluate(ViewInspect.Duration, ref pose);
            Assert.AreEqual(0f, pose.Rz, 1e-4f);

            Assert.AreSame(ViewArmsRig.SpecRightPistol.Grip, ViewArmsRig.RightArm("pistol").Grip);
            Assert.AreSame(ViewArmsRig.SpecLeftVgrip.Grip, ViewArmsRig.LeftArm("ar", "vgrip").Grip);
            Assert.AreSame(ViewArmsRig.SpecLeftAgrip.Grip, ViewArmsRig.LeftArm("ar", "agrip").Grip);
            Assert.AreSame(ViewArmsRig.SpecLeftWide.Grip, ViewArmsRig.LeftArm("lmg", "").Grip);
        }

        private static ProtoFireMessage ToProtocolFire(CoreFireMessage src)
        {
            var rays = new double[src.Rays.Count][];
            for (int i = 0; i < src.Rays.Count; i++)
            {
                rays[i] = new[] { src.Rays[i].X, src.Rays[i].Y, src.Rays[i].Z };
            }

            var hits = new ProtoFireMessage.HitsItem[src.Hits.Count];
            for (int i = 0; i < src.Hits.Count; i++)
            {
                FireHit h = src.Hits[i];
                hits[i] = new ProtoFireMessage.HitsItem
                {
                    target = h.Target,
                    part = h.Part == HitPart.Head
                        ? ProtoFireMessage.HitsItem.PartValues.Head
                        : ProtoFireMessage.HitsItem.PartValues.Body,
                    d = h.D,
                    ray = h.Ray,
                };
            }

            return new ProtoFireMessage
            {
                weapon = src.Weapon,
                o = new[] { src.O.X, src.O.Y, src.O.Z },
                rays = rays,
                hits = hits,
            };
        }
    }
}
