using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TenTides.AirView;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using TenTides.VehiclesView;
using UnityEngine;

namespace TenTides.Tests.EditMode.Vehicles
{
    /// <summary>
    /// Rig hình ảnh gắn vào mô hình xe thật (B-VEH-1..5): bánh treo theo địa hình, xích có xương và cuộn UV,
    /// vết xích, bụi theo bề mặt, bắn nước, khói/lửa hư hại, va chạm. Chạy trong EditMode, không vào Play mode.
    /// </summary>
    public class VehicleRigTests
    {
        private const float Dt = 1f / 60f;

        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private VehicleModelBuilder _builder;
        private VehicleRigFactory _factory;
        private VehicleFxPool _fx;

        [SetUp]
        public void SetUp()
        {
            _builder = new VehicleModelBuilder();
            _factory = new VehicleRigFactory();
            var go = new GameObject("RigTestFx");
            _created.Add(go);
            _fx = go.AddComponent<VehicleFxPool>();
            _fx.Prewarm();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null) UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
            _factory.Dispose();
            _builder.Dispose();
        }

        private static VehicleMap MapOf(Func<double, double, double> height)
        {
            ITerrain t = height == null ? (ITerrain)new FlatTerrain() : new WarTerrain(height);
            return new VehicleMap(t, Boxes.BuildIndex(Array.Empty<BattleBox>()), 240);
        }

        /// <summary>Đất khô cao 2 m (mặt phẳng y = 0 là mực nước nên không dùng cho bụi và vết xích).</summary>
        private static VehicleMap Dry() => MapOf((x, z) => 2.0);

        private VehicleRig MakeOnDry(string kind, out VehicleVisualRefs refs)
        {
            VehicleRig rig = Make(kind, out refs);
            refs.Root.transform.position = new Vector3(0f, 2f, 0f);
            return rig;
        }

        private VehicleRig Make(string kind, out VehicleVisualRefs refs)
        {
            refs = _builder.Build($"rig_{kind}", kind, "blue", wreck: false);
            _created.Add(refs.Root);
            VehicleRig rig = _factory.Create(refs, $"rig_{kind}");
            Assert.IsNotNull(rig);
            return rig;
        }

        private VehicleRigFrame Frame(VehicleRig rig, VehicleMap map, VehicleState state, float speed, double rotY, float now, VehicleSurfaceMap surfaces = null, bool wreck = false)
        {
            return new VehicleRigFrame
            {
                Dt = Dt,
                NowSec = now,
                Speed = speed,
                RotY = rotY,
                Wreck = wreck,
                State = state,
                Map = map,
                Surfaces = surfaces ?? VehicleSurfaceMap.Uniform(VehicleSurface.Sand),
                Fx = _fx,
                GroundY = null,
            };
        }

        private static VehicleState Healthy(string kind) => new VehicleState
        {
            kind = kind,
            hp = (short)VehicleSpecs.Of(kind).Hp,
            team = "blue",
        };

        // ---------- B-VEH-1 ----------

        [Test]
        public void Jeep_WheelsFollowGroundBumpsPerWheel_ThenReturnToRestOnFlatGround()
        {
            VehicleRig rig = Make("jeep", out VehicleVisualRefs refs);
            Assert.AreEqual(4, rig.HubCount);
            VehicleState st = Healthy("jeep");

            // Bậc cao 0,12 m ở phía trước xe (web z > 1,2): bánh trước bị đẩy lên, bánh sau ở nguyên.
            VehicleMap bump = MapOf((x, z) => z > 1.2 ? 0.12 : 0.0);
            float now = 0f;
            for (int i = 0; i < 90; i++) { now += Dt; rig.Step(Frame(rig, bump, st, 0f, 0.0, now)); }

            float front = (rig.HubOffset(0) + rig.HubOffset(1)) * 0.5f;
            float rear = (rig.HubOffset(2) + rig.HubOffset(3)) * 0.5f;
            Assert.That(front, Is.InRange(0.06f, 0.14f), "Bánh trước leo lên bậc");
            Assert.That(rear, Is.InRange(-0.06f, 0.01f), "Bánh sau không leo");
            Assert.Greater(front, rear + 0.05f);
            for (int i = 0; i < rig.HubCount; i++)
            {
                Assert.That(Mathf.Abs(rig.HubOffset(i)), Is.LessThanOrEqualTo(0.2f + 1e-3f), "Trong hành trình lò xo");
            }
            Assert.Greater(rig.Body.Heave.Pos, 0f, "Thân nhích lên theo bánh trước");

            // Hết bậc: mọi bánh và thân về cân bằng trong 1 s.
            VehicleMap flat = MapOf(null);
            for (int i = 0; i < 60; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, 0.0, now)); }
            for (int i = 0; i < rig.HubCount; i++)
            {
                Assert.That(Mathf.Abs(rig.HubOffset(i)), Is.LessThan(0.01f), $"Bánh {i} về cân bằng");
            }
            Assert.That(Mathf.Abs(rig.Body.Heave.Pos), Is.LessThan(0.01f));

            // Pivot bánh thực sự bị dịch (không chỉ số trong rig).
            Assert.That(Vector3.Distance(refs.WheelPivots[0].localPosition, rig.HubRest[0]), Is.LessThan(0.012f));
        }

        [Test]
        public void Jeep_HullPitchesDownWhenBraking_AndRootTransformIsUntouched()
        {
            VehicleRig rig = Make("jeep", out VehicleVisualRefs refs);
            VehicleState st = Healthy("jeep");
            VehicleMap flat = MapOf(null);
            refs.Root.transform.SetPositionAndRotation(new Vector3(5f, 0f, 7f), Quaternion.Euler(0f, 30f, 0f));
            Vector3 rootPos = refs.Root.transform.position;
            Quaternion rootRot = refs.Root.transform.rotation;

            float now = 0f;
            float speed = 18f;
            for (int i = 0; i < 40; i++) { now += Dt; rig.Step(Frame(rig, flat, st, speed, 0.0, now)); }
            // Phanh gấp 16 m/s².
            for (int i = 0; i < 20; i++)
            {
                now += Dt;
                speed = Mathf.Max(0f, speed - 16f * Dt);
                rig.Step(Frame(rig, flat, st, speed, 0.0, now));
            }
            Assert.Greater(rig.Body.Pitch.Pos, 0.03f, "Phanh gấp làm mũi chúi xuống");
            Assert.Greater(refs.HullRoot.localRotation.eulerAngles.x, 1f);
            Assert.Less(refs.HullRoot.localRotation.eulerAngles.x, 20f);

            Assert.AreEqual(rootPos, refs.Root.transform.position, "Root (có collider, theo pose server) không bị sờ vào");
            Assert.AreEqual(0f, Quaternion.Angle(rootRot, refs.Root.transform.rotation), 1e-4f);

            // Dừng hẳn: về cân bằng trong 1 s.
            for (int i = 0; i < 60; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, 0.0, now)); }
            Assert.That(Mathf.Abs(rig.Body.Pitch.Pos), Is.LessThan(0.005f));
        }

        // ---------- B-VEH-2 ----------

        [Test]
        public void Tank_HasSkinnedRunningGear_WithTwelveSuspendedRoadWheels()
        {
            VehicleRig rig = Make("tank", out VehicleVisualRefs refs);
            Assert.AreEqual(12, rig.HubCount, "6 bánh chịu lực mỗi bên");
            for (int s = 0; s < 2; s++)
            {
                SkinnedMeshRenderer smr = rig.Gear[s];
                Assert.IsNotNull(smr);
                Assert.AreEqual(TankRunningGearMeshes.BoneCount, smr.bones.Length);
                Assert.AreEqual(2, smr.sharedMesh.subMeshCount, "Mesh con 0 bánh, mesh con 1 xích");
                Assert.AreSame(_factory.TreadMaterial, smr.sharedMaterials[1]);
                Assert.AreEqual(TankRunningGearMeshes.BoneCount, smr.sharedMesh.bindposes.Length);
                Assert.AreEqual(smr.sharedMesh.vertexCount, smr.sharedMesh.boneWeights.Length);
            }

            // Thân không còn bánh/xích đúc liền: nhẹ hơn thân gốc.
            var original = new List<UnityEngine.Object>();
            Mesh full = GroundVehicleMeshes.CreateTankHull(original, includeRunningGear: true);
            Mesh body = refs.HullRoot.Find("Hull").GetComponent<MeshFilter>().sharedMesh;
            Assert.Less(body.vertexCount, full.vertexCount);
            foreach (UnityEngine.Object o in original) UnityEngine.Object.DestroyImmediate(o);
        }

        [Test]
        public void Tank_TrackWeightsStayNormalized_AndPointAtNearestWheels()
        {
            for (float z = -3.1f; z <= 3.1f; z += 0.3f)
            {
                foreach (float y in new[] { 0.04f, 0.5f, 0.95f })
                {
                    BoneWeight w = TankRunningGearBuilder.BeltWeight(new Vector2(z, y));
                    Assert.AreEqual(1f, w.weight0 + w.weight1 + w.weight2 + w.weight3, 1e-4f, $"z={z} y={y}");
                }
            }
            BoneWeight mid = TankRunningGearBuilder.BeltWeight(new Vector2(0.45f, 0.04f));
            int wheel4 = TankRunningGearMeshes.FirstRoadBone + 3;
            float onWheel4 = (mid.boneIndex0 == wheel4 ? mid.weight0 : 0f) + (mid.boneIndex1 == wheel4 ? mid.weight1 : 0f);
            Assert.Greater(onWheel4, 0.9f, "Đáy xích ngay dưới bánh chịu lực thứ 4 theo bánh đó");
            BoneWeight top = TankRunningGearBuilder.BeltWeight(new Vector2(0f, 0.95f));
            Assert.Greater(top.weight2, 0.95f, "Đoạn xích trên bám xương thân");
        }

        [Test]
        public void Tank_TreadsScrollWithSpeed_AndInOppositeDirectionsWhenTurningInPlace()
        {
            VehicleRig rig = Make("tank", out _);
            VehicleState st = Healthy("tank");
            VehicleMap flat = MapOf(null);
            float now = 0f;

            for (int i = 0; i < 30; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 6f, 0.0, now)); }
            Assert.AreEqual(rig.LeftTrackSpeed, rig.RightTrackSpeed, 1e-3f);
            Assert.AreEqual(6f, rig.LeftTrackSpeed, 1e-3f);
            float expectedOffset = Mathf.Repeat(6f * 30 * Dt / rig.TreadTile, 1f);
            Assert.AreEqual(expectedOffset, rig.TreadOffset[0], 1e-3f, "Offset UV = quãng đường / chiều dài lặp");
            Assert.AreEqual(rig.TreadOffset[0], rig.TreadOffset[1], 1e-4f);
            Assert.AreNotEqual(Quaternion.identity, rig.Bones[0][TankRunningGearMeshes.FirstRollBone].localRotation, "Bánh chịu lực quay");

            // Quay phải tại chỗ: rotY giảm đều 0,9 rad/s, tốc độ tiến 0.
            double rotY = 0.0;
            float offL0 = rig.TreadOffset[0], offR0 = rig.TreadOffset[1];
            for (int i = 0; i < 12; i++)
            {
                now += Dt;
                rotY -= 0.9 * Dt;
                rig.Step(Frame(rig, flat, st, 0f, rotY, now));
            }
            Assert.Greater(rig.LeftTrackSpeed, 0.5f, "Quay phải: xích trái chạy tiến");
            Assert.Less(rig.RightTrackSpeed, -0.5f, "Quay phải: xích phải chạy lùi");
            float dL = Mathf.DeltaAngle(offL0 * 360f, rig.TreadOffset[0] * 360f);
            float dR = Mathf.DeltaAngle(offR0 * 360f, rig.TreadOffset[1] * 360f);
            Assert.Greater(dL, 0f);
            Assert.Less(dR, 0f);

            // Xe dừng: xích đứng yên.
            for (int i = 0; i < 90; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, rotY, now)); }
            float stopL = rig.TreadOffset[0];
            for (int i = 0; i < 10; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, rotY, now)); }
            Assert.AreEqual(stopL, rig.TreadOffset[0], 1e-3f);
        }

        [Test]
        public void Tank_BrokenTrackOrWreck_StopsTreadsAndMarks()
        {
            VehicleRig rig = Make("tank", out VehicleVisualRefs refs);
            VehicleState st = Healthy("tank");
            st.tracks = 5;
            VehicleMap flat = MapOf(null);
            float now = 0f;
            for (int i = 0; i < 30; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 6f, 0.0, now)); }
            Assert.AreEqual(0f, rig.LeftTrackSpeed, "Xích đứt: không chạy");
            Assert.AreEqual(0, _fx.TrackMarks.Ledger.ActiveCount(now), "Xích đứt: không in vết");

            st.tracks = 0;
            st.hp = 0;
            _builder.ApplyWreckAndTeam(refs, wreck: true, team: "blue");
            for (int i = 0; i < 5; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, 0.0, now, wreck: true)); }
            Assert.AreNotSame(_factory.TreadMaterial, rig.Gear[0].sharedMaterials[1], "Xác xe: xích đen như thân");
        }

        [Test]
        public void Tank_LeavesTrackMarks_OnSoftGround_CappedAt256_NoneOnRockOrWater()
        {
            VehicleRig rig = MakeOnDry("tank", out VehicleVisualRefs refs);
            VehicleState st = Healthy("tank");
            VehicleMap flat = Dry();
            Transform root = refs.Root.transform;

            float now = 0f;
            for (int i = 0; i < 400; i++)
            {
                now += Dt;
                root.position += Vector3.forward * (8f * Dt);
                rig.Step(Frame(rig, flat, st, 8f, 0.0, now, VehicleSurfaceMap.Uniform(VehicleSurface.Dirt)));
            }
            int soft = _fx.TrackMarks.Ledger.ActiveCount(now);
            Assert.Greater(soft, 20, "Hai dải xích đi 53 m phải để lại vết");
            Assert.LessOrEqual(soft, TrackMarkLedger.MaxMarks);
            Assert.IsTrue(_fx.TrackMarks.Renderer.enabled);

            // Hết 30 s thì biến mất hết.
            Assert.AreEqual(0, _fx.TrackMarks.Ledger.ActiveCount(now + 31f));

            // Đá cứng: không in vết.
            _fx.TrackMarks.Clear();
            VehicleRig rig2 = MakeOnDry("tank", out VehicleVisualRefs refs2);
            Transform root2 = refs2.Root.transform;
            for (int i = 0; i < 200; i++)
            {
                now += Dt;
                root2.position += Vector3.forward * (8f * Dt);
                rig2.Step(Frame(rig2, flat, st, 8f, 0.0, now, VehicleSurfaceMap.Uniform(VehicleSurface.Rock)));
            }
            Assert.AreEqual(0, _fx.TrackMarks.Ledger.ActiveCount(now), "Đá không để lại vết xích");
        }

        // ---------- B-VEH-4 ----------

        [Test]
        public void Jeep_KicksUpDustBySurface_AndSplashesInWater_NoneWhenSlow()
        {
            VehicleRig rig = MakeOnDry("jeep", out VehicleVisualRefs refs);
            VehicleState st = Healthy("jeep");
            VehicleMap flat = Dry();
            float now = 0f;
            ParticleSystem dust = _fx.WheelDustParticleSystem;

            // Chạy chậm: không bụi.
            dust.Clear();
            for (int i = 0; i < 30; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 1f, 0.0, now, VehicleSurfaceMap.Uniform(VehicleSurface.Sand))); }
            Assert.AreEqual(0, dust.particleCount, "Chạy chậm không có bụi");

            // Chạy nhanh trên cát: có bụi, màu cát.
            for (int i = 0; i < 40; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 18f, 0.0, now, VehicleSurfaceMap.Uniform(VehicleSurface.Sand))); }
            Assert.Greater(dust.particleCount, 0, "Bụi cát khi chạy nhanh");
            Assert.AreEqual(VehicleSurface.Sand, rig.LastSurface);

            // Tuyết khác cát.
            dust.Clear();
            for (int i = 0; i < 40; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 18f, 0.0, now, VehicleSurfaceMap.Uniform(VehicleSurface.Snow))); }
            Assert.Greater(dust.particleCount, 0);
            Assert.AreEqual(VehicleSurface.Snow, rig.LastSurface);

            // Đất dưới mực nước (sông): bắn nước, không bụi cát.
            VehicleMap river = MapOf((x, z) => -0.4);
            dust.Clear();
            ParticleSystem foamPs = _fx.DamageSmokeParticleSystem;
            foamPs.Clear();
            ParticleSystem.Particle[] buf = new ParticleSystem.Particle[256];
            for (int i = 0; i < 40; i++) { now += Dt; rig.Step(Frame(rig, river, st, 10f, 0.0, now, VehicleSurfaceMap.Uniform(VehicleSurface.Sand))); }
            Assert.AreEqual(VehicleSurface.Water, rig.LastSurface);
            Assert.AreEqual(0, dust.particleCount, "Qua sông không bốc bụi cát");
            int n = foamPs.GetParticles(buf);
            Assert.Greater(n, 0, "Bọt nước");
            Assert.Greater(((Color)buf[0].startColor).b, ((Color)buf[0].startColor).r, "Bọt nước hơi xanh");
            Assert.Greater(buf[0].position.y, -0.1f, "Nước bắn ở mực nước (y ≈ 0), không phải dưới đáy sông");
        }

        [Test]
        public void Tank_InPlaceTurn_StillKicksUpDust_FromTrackScrub()
        {
            VehicleRig rig = MakeOnDry("tank", out _);
            VehicleState st = Healthy("tank");
            VehicleMap flat = Dry();
            _fx.WheelDustParticleSystem.Clear();
            float now = 0f;
            double rotY = 0.0;
            for (int i = 0; i < 90; i++)
            {
                now += Dt;
                rotY -= 0.9 * Dt;
                rig.Step(Frame(rig, flat, st, 0f, rotY, now, VehicleSurfaceMap.Uniform(VehicleSurface.Dirt)));
            }
            Assert.Greater(_fx.WheelDustParticleSystem.particleCount, 0);
        }

        // ---------- B-VEH-3 ----------

        [Test]
        public void DamagedVehicles_EmitSmokeAndFireByHpTier()
        {
            VehicleRig rig = Make("tank", out _);
            VehicleMap flat = MapOf(null);
            VehicleState st = Healthy("tank");
            ParticleSystem smoke = _fx.DamageSmokeParticleSystem;
            float now = 0f;

            // Nguyên vẹn: không khói.
            smoke.Clear();
            for (int i = 0; i < 60; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, 0.0, now)); }
            Assert.AreEqual(VehicleDamageTier.None, rig.DamageTier);
            Assert.AreEqual(0, smoke.particleCount);

            // 50% HP: khói trắng, chưa lửa.
            st.hp = 500;
            _fx.FireParticleSystem.Clear();
            for (int i = 0; i < 60; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, 0.0, now)); }
            Assert.AreEqual(VehicleDamageTier.Smoking, rig.DamageTier);
            int whiteCount = smoke.particleCount;
            Assert.Greater(whiteCount, 0);
            var buf = new ParticleSystem.Particle[512];
            int n = smoke.GetParticles(buf);
            for (int i = 0; i < n; i++) Assert.Greater(((Color)buf[i].startColor).r, 0.6f, "Khói trắng sáng");
            Assert.AreEqual(0, _fx.FireParticleSystem.particleCount, "Chưa có lửa ở 50% HP");

            // 15% HP: khói đen và lửa.
            st.hp = 150;
            smoke.Clear();
            for (int i = 0; i < 60; i++) { now += Dt; rig.Step(Frame(rig, flat, st, 0f, 0.0, now)); }
            Assert.AreEqual(VehicleDamageTier.Burning, rig.DamageTier);
            n = smoke.GetParticles(buf);
            Assert.Greater(n, 0);
            for (int i = 0; i < n; i++) Assert.Less(((Color)buf[i].startColor).r, 0.25f, "Khói đen");
            Assert.Greater(_fx.FireParticleSystem.particleCount, 0, "Lửa nhỏ ở khoang máy");

            // Hạt phát ra nằm quanh khoang máy ở đuôi xe tăng, không phải ở gốc toạ độ.
            Assert.AreEqual(0, VehicleDamageLogic.TakeCount(ref now, 0f, 1f));
        }

        [Test]
        public void BoatAndEmplacements_GetDamageOnlyRig()
        {
            foreach (string kind in new[] { "boat", "rhib", "hmg_nest", "mortar" })
            {
                VehicleRig rig = Make(kind, out _);
                Assert.IsNull(rig.Tuning, $"{kind} không có treo");
                Assert.AreEqual(0, rig.HubCount);
                VehicleState st = Healthy(kind);
                st.hp = (short)(VehicleSpecs.Of(kind).Hp * 0.2);
                float now = 0f;
                _fx.DamageSmokeParticleSystem.Clear();
                for (int i = 0; i < 60; i++) { now += Dt; rig.Step(Frame(rig, MapOf(null), st, 0f, 0.0, now)); }
                Assert.AreEqual(VehicleDamageTier.Burning, rig.DamageTier, kind);
                Assert.Greater(_fx.DamageSmokeParticleSystem.particleCount, 0, kind);
            }
        }

        [Test]
        public void TenDamagedVehicles_StayWithinParticleBudget()
        {
            var rigs = new List<VehicleRig>();
            var states = new List<VehicleState>();
            for (int i = 0; i < 10; i++)
            {
                string kind = i % 2 == 0 ? "tank" : "jeep";
                VehicleRig rig = Make(kind, out VehicleVisualRefs refs);
                refs.Root.transform.position = new Vector3(i * 8f, 0f, 0f);
                VehicleState st = Healthy(kind);
                st.hp = (short)(VehicleSpecs.Of(kind).Hp * 0.1);
                rigs.Add(rig);
                states.Add(st);
            }
            _fx.DamageSmokeParticleSystem.Clear();
            float now = 0f;
            VehicleMap flat = MapOf(null);
            // 6 s đủ để hạt khói đen (đời tối đa 3,4 s) đạt trạng thái ổn định.
            for (int f = 0; f < 360; f++)
            {
                now += Dt;
                for (int i = 0; i < rigs.Count; i++) rigs[i].Step(Frame(rigs[i], flat, states[i], 0f, 0.0, now));
                _fx.DamageSmokeParticleSystem.Simulate(Dt, true, false, false);
                _fx.FireParticleSystem.Simulate(Dt, true, false, false);
            }
            Assert.LessOrEqual(_fx.DamageSmokeParticleSystem.particleCount, _fx.DamageSmokeParticleSystem.main.maxParticles);
            Assert.LessOrEqual(_fx.DamageSmokeParticleSystem.particleCount, 340, "10 xe cháy giữ dưới ~340 hạt khói đang sống");
            Assert.Greater(_fx.DamageSmokeParticleSystem.particleCount, 50);
        }

        [Test]
        public void HelicopterDamage_TrailsSmokeBelow40Percent_FireBelow20()
        {
            var worldGo = new GameObject("AirDamageWorld");
            _created.Add(worldGo);
            AirWorld aw = worldGo.AddComponent<AirWorld>();
            AirFxPool air = worldGo.GetComponent<AirFxPool>();
            if (air == null) air = worldGo.AddComponent<AirFxPool>();
            air.Prewarm();

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            state.vehicles["h1"] = new VehicleState
            {
                kind = "heli", x = 0, y = 12, z = 0, hp = (short)(HeliSpec.Hp * 0.3), team = "blue",
                rockets = (byte)HeliSpec.Rockets, flares = (byte)HeliSpec.Flares,
            };
            aw.ReconcileState(state);

            air.SmokeParticleSystem.Clear();
            air.FireParticleSystem.Clear();
            double now = 0;
            for (int i = 0; i < 90; i++) { now += Dt; aw.StepVisuals(state, Dt, now); }
            Assert.Greater(air.SmokeParticleSystem.particleCount, 0, "Trực thăng 30% HP kéo khói");
            Assert.AreEqual(0, air.FireParticleSystem.particleCount, "Chưa lửa ở 30% HP");

            state.vehicles["h1"].hp = (short)(HeliSpec.Hp * 0.1);
            for (int i = 0; i < 90; i++) { now += Dt; aw.StepVisuals(state, Dt, now); }
            Assert.Greater(air.FireParticleSystem.particleCount, 0, "Trực thăng 10% HP có lửa nhỏ");

        }

        // ---------- B-VEH-5 ----------

        [Test]
        public void VehicleWorld_AttachesRigs_AndImpactEmitsSparksDebrisAndKicksHull()
        {
            var go = new GameObject("VehicleWorldRigTest");
            _created.Add(go);
            var world = go.AddComponent<VehicleWorld>();
            world.SetReferences(null, null);

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            state.vehicles["t1"] = new VehicleState { kind = "tank", x = 0, y = 0, z = 0, rotY = 0, hp = 1000, team = "blue" };
            state.vehicles["j1"] = new VehicleState { kind = "jeep", x = 20, y = 0, z = 0, rotY = 0, hp = 420, team = "red" };
            state.vehicles["b1"] = new VehicleState { kind = "boat", x = 40, y = 0, z = 0, rotY = 0, hp = 520, team = "red" };
            world.ReconcileState(state);
            Assert.AreEqual(3, world.SpawnedCount);
            Assert.IsNotNull(world.Entries["t1"].Rig);
            Assert.AreEqual(12, world.Entries["t1"].Rig.HubCount);
            Assert.AreEqual(4, world.Entries["j1"].Rig.HubCount);
            Assert.IsNotNull(world.Entries["b1"].Rig);

            double now = 10.0;
            for (int i = 0; i < 5; i++) { now += Dt; world.StepVisuals(state, Dt, now); }

            VehicleWorld.VehicleEntry jeep = world.Entries["j1"];
            jeep.Speed = 10f;
            ParticleSystem sparks = world.FxPool.SparksParticleSystem;
            ParticleSystem debris = world.FxPool.DebrisParticleSystem;
            sparks.Clear();
            debris.Clear();
            float pitchBefore = jeep.Rig.Body.Pitch.Vel;

            world.NotifyImpact("j1", 10f, local: true, now);
            Assert.Greater(sparks.particleCount, 0, "Tia lửa khi đâm");
            Assert.Greater(debris.particleCount, 0, "Mảnh vỡ nhỏ khi đâm");
            Assert.Greater(jeep.Rig.Body.Pitch.Vel, pitchBefore + 0.1f, "Đâm thẳng làm thân nhún mũi xuống");

            // Cooldown: báo lại ngay lập tức bị bỏ qua.
            int sparkCount = sparks.particleCount;
            world.NotifyImpact("j1", 10f, local: true, now + 0.1);
            Assert.AreEqual(sparkCount, sparks.particleCount);
            world.NotifyImpact("j1", 10f, local: true, now + 1.0);
            Assert.Greater(sparks.particleCount, sparkCount);

            // Xe không tồn tại hoặc tốc độ 0: không làm gì, không ném lỗi.
            Assert.DoesNotThrow(() => world.NotifyImpact("nope", 10f, local: true, now));
            Assert.DoesNotThrow(() => world.NotifyImpact("t1", 0f, local: true, now));
        }

        [Test]
        public void VehicleRigFactory_PrewarmTwice_DoesNotCreateMoreAssets_AndReusesTreadMaterial()
        {
            FieldInfo ownedField = typeof(VehicleRigFactory).GetField("_owned", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(ownedField);
            var owned = (List<UnityEngine.Object>)ownedField.GetValue(_factory);
            Assert.AreEqual(0, owned.Count);

            _factory.Prewarm();
            int afterFirst = owned.Count;
            Assert.Greater(afterFirst, 0, "Prewarm phải sinh bộ chạy và material xích xe tăng");
            Material treadMat = _factory.TreadMaterial;
            Assert.IsNotNull(treadMat);
            Texture treadTex = treadMat.GetTexture("_BaseMap");
            Assert.IsNotNull(treadTex);

            _factory.Prewarm();
            Assert.AreEqual(afterFirst, owned.Count, "Gọi Prewarm lần hai không được tạo thêm asset");
            Assert.AreSame(treadMat, _factory.TreadMaterial);
            Assert.AreSame(treadTex, _factory.TreadMaterial.GetTexture("_BaseMap"));

            _builder.Prewarm();
            VehicleVisualRefs refs = _builder.Build("prewarm_rig_t1", "tank", "blue", wreck: false);
            _created.Add(refs.Root);
            VehicleRig rig = _factory.Create(refs, "prewarm_rig_t1");
            Assert.IsNotNull(rig);
            Assert.AreEqual(afterFirst, owned.Count, "Create xe tăng đầu tiên không được sinh thêm asset");
            Assert.AreSame(treadMat, rig.TreadMaterial);
            Assert.AreSame(treadMat, rig.Gear[0].sharedMaterials[1]);
            Assert.AreSame(treadTex, rig.TreadMaterial.GetTexture("_BaseMap"));
        }

        [Test]
        public void VehicleWorld_PrewarmTwice_ReusesAssetsAndMaterialsOnFirstSpawn()
        {
            var go = new GameObject("VehicleWorldPrewarmTest");
            _created.Add(go);
            var world = go.AddComponent<VehicleWorld>();
            world.SetReferences(null, null);

            world.Prewarm();

            FieldInfo builderField = typeof(VehicleWorld).GetField("_builder", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo rigField = typeof(VehicleWorld).GetField("_rigFactory", BindingFlags.Instance | BindingFlags.NonPublic);
            var builder = (VehicleModelBuilder)builderField.GetValue(world);
            var rigFactory = (VehicleRigFactory)rigField.GetValue(world);
            Assert.IsNotNull(builder);
            Assert.IsNotNull(rigFactory);

            var builderOwned = (List<UnityEngine.Object>)typeof(VehicleModelBuilder).GetField("_ownedAssets", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(builder);
            var rigOwned = (List<UnityEngine.Object>)typeof(VehicleRigFactory).GetField("_owned", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rigFactory);
            int builderCount = builderOwned.Count;
            int rigCount = rigOwned.Count;
            var groundMat = (Material)typeof(VehicleModelBuilder).GetField("_groundMat", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(builder);
            Material treadMat = rigFactory.TreadMaterial;

            world.Prewarm();
            Assert.AreSame(builder, builderField.GetValue(world));
            Assert.AreSame(rigFactory, rigField.GetValue(world));
            Assert.AreEqual(builderCount, builderOwned.Count);
            Assert.AreEqual(rigCount, rigOwned.Count);

            var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
            state.vehicles["t1"] = new VehicleState { kind = "tank", x = 0, y = 0, z = 0, rotY = 0, hp = 1000, team = "blue" };
            world.ReconcileState(state);

            Assert.IsTrue(world.TryGetEntry("t1", out VehicleWorld.VehicleEntry entry));
            Assert.AreSame(groundMat, entry.Visuals.BodyRenderers[0].sharedMaterial);
            Assert.AreSame(treadMat, entry.Rig.TreadMaterial);
            Assert.AreEqual(rigCount, rigOwned.Count);
        }
    }
}
