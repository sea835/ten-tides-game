using System;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using UnityEngine;

namespace TenTides.VehiclesView
{
    /// <summary>Dữ liệu một khung cho <see cref="VehicleRig.Step"/>.</summary>
    public struct VehicleRigFrame
    {
        public float Dt;
        public float NowSec;
        /// <summary>Tốc độ tiến (m/s, có dấu) đã làm mượt.</summary>
        public float Speed;
        /// <summary>Hướng thân (rad, hệ web).</summary>
        public double RotY;
        public bool Wreck;
        public VehicleState State;
        public VehicleMap Map;
        public VehicleSurfaceMap Surfaces;
        public VehicleFxPool Fx;
        /// <summary>Độ cao đất Unity tại (x, z); null thì dùng VehicleMap.</summary>
        public Func<float, float, float> GroundY;
    }

    /// <summary>
    /// Phần hình ảnh động của một xe mặt đất: treo lò xo từng bánh, chúi/nghiêng thân, xích chạy, vết xích,
    /// bụi bánh theo bề mặt, bắn nước, khói/lửa hư hại. Chỉ chạm Transform của mô hình (HullRoot, bánh, xương xích);
    /// không đụng pose gửi server và không đụng root có collider.
    /// </summary>
    public sealed class VehicleRig
    {
        private const float DustSpeedFullJeep = 18f;
        private const float DustSpeedFullTank = 7f;

        public readonly string Kind;
        public readonly VehicleVisualRefs Visuals;
        public readonly VehicleSuspensionTuning Tuning;
        public readonly VehicleBodyMotion Body = new VehicleBodyMotion();

        // Bánh treo (jeep: 4 bánh; xe tăng: 12 bánh chịu lực hai bên).
        public Transform[] Hubs = Array.Empty<Transform>();
        public Vector3[] HubRest = Array.Empty<Vector3>();
        public float[] HubRadius = Array.Empty<float>();
        public SpringDamper[] HubSpring = Array.Empty<SpringDamper>();
        /// <summary>Hệ số bụi theo bánh (bánh sau nhiều hơn).</summary>
        public float[] DustWeight = Array.Empty<float>();
        public float[] DustAcc = Array.Empty<float>();

        // Xích xe tăng.
        public SkinnedMeshRenderer[] Gear = new SkinnedMeshRenderer[2];
        public Transform[][] Bones = new Transform[2][];
        public MaterialPropertyBlock[] TreadBlocks = new MaterialPropertyBlock[2];
        public float[] TreadOffset = new float[2];
        public float[] GearRoll = new float[2];
        public float TreadTile = 0.68f;
        public Material TreadMaterial;
        /// <summary>Renderer thân (đã được builder đổi sang vật liệu xác khi xe cháy): bộ chạy lấy vật liệu từ đây.</summary>
        public Renderer BodyReference;
        private Material _gearBodyMat;
        public TrackMarkTrail[] Trails = new TrackMarkTrail[2];

        public float WheelLiftMean { get; private set; }
        public float LeftTrackSpeed { get; private set; }
        public float RightTrackSpeed { get; private set; }
        public VehicleDamageTier DamageTier { get; private set; }
        public VehicleSurface LastSurface { get; private set; } = VehicleSurface.Dirt;

        private float _prevSpeed;
        private double _prevRotY;
        private float _yawRateRight;
        private bool _started;
        private bool _gearWreck;
        private float _smokeAcc, _blackAcc, _fireAcc, _sparkAcc, _brokenSparkAcc;
        private readonly int _brokenSide;

        private static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");

        public VehicleRig(string kind, VehicleVisualRefs visuals, int brokenSide)
        {
            Kind = kind;
            Visuals = visuals;
            Tuning = VehicleSuspensionTuning.For(kind);
            _brokenSide = brokenSide;
        }

        /// <summary>Số bánh treo (để test).</summary>
        public int HubCount => Hubs.Length;

        public void SetHubs(Transform[] hubs, float[] radius, float[] dustWeight)
        {
            Hubs = hubs;
            HubRadius = radius;
            DustWeight = dustWeight;
            HubRest = new Vector3[hubs.Length];
            HubSpring = new SpringDamper[hubs.Length];
            DustAcc = new float[hubs.Length];
            for (int i = 0; i < hubs.Length; i++) HubRest[i] = hubs[i].localPosition;
        }

        /// <summary>Độ dịch dọc hiện tại của bánh i (m, dương là lên).</summary>
        public float HubOffset(int i) => HubSpring[i].Pos;

        public void Step(in VehicleRigFrame f)
        {
            float dt = Mathf.Clamp(f.Dt, 1e-4f, 0.05f);
            Transform hull = Visuals.HullRoot;
            if (hull == null || Visuals.Root == null) return;

            if (Tuning == null)
            {
                // Thuyền và ụ súng: không treo hay xích, chỉ có khói/lửa hư hại.
                StepDamage(f, dt);
                return;
            }

            if (!_started)
            {
                _started = true;
                _prevSpeed = f.Speed;
                _prevRotY = f.RotY;
            }

            // Vận tốc quay: Unity yaw = -rotY, nên quay phải (yaw tăng) ứng với rotY giảm.
            double dRot = -VehicleAim.Wrap(f.RotY - _prevRotY) / dt;
            _prevRotY = f.RotY;
            _yawRateRight = VehicleSuspensionMath.Smooth(_yawRateRight, (float)dRot, dt, 0.08f);

            float longAccel = VehicleSuspensionMath.LongitudinalAccel(_prevSpeed, f.Speed, dt);
            _prevSpeed = f.Speed;
            float latAccel = VehicleSuspensionMath.LateralAccel(f.Speed, _yawRateRight);

            if (f.Wreck)
            {
                longAccel = 0f;
                latAccel = 0f;
            }

            StepWheels(f, hull, dt);
            Body.Step(longAccel, latAccel, f.Wreck ? 0f : WheelLiftMean, Tuning, dt);
            ApplyHull(hull);

            if (Kind == "tank") StepTracks(f, dt);
            if (!f.Wreck) StepDust(f, dt);
            StepDamage(f, dt);
        }

        private void ApplyHull(Transform hull)
        {
            Quaternion q = Body.LocalRotation();
            // Xoay quanh khối tâm (cao 0,8 m) chứ không quanh mặt đất để mũi và đuôi không trượt ngang.
            Vector3 pivot = new Vector3(0f, 0.8f, 0f);
            hull.localRotation = q;
            hull.localPosition = new Vector3(0f, Body.Heave.Pos, 0f) + (pivot - q * pivot);
        }

        private void StepWheels(in VehicleRigFrame f, Transform hull, float dt)
        {
            float sum = 0f;
            int n = Hubs.Length;
            for (int i = 0; i < n; i++)
            {
                Transform hub = Hubs[i];
                if (hub == null) continue;
                Vector3 restWorld = hull.TransformPoint(HubRest[i]);
                float target = 0f;
                if (!f.Wreck)
                {
                    float g = GroundHeightUnity(f, restWorld.x, restWorld.z);
                    target = VehicleSuspensionMath.WheelTargetOffset(g, restWorld.y, HubRadius[i], Tuning);
                }
                HubSpring[i].Step(target, Tuning.WheelStiffness, Tuning.WheelDamping, dt);
                Vector3 p = HubRest[i];
                p.y += HubSpring[i].Pos;
                hub.localPosition = p;
                sum += HubSpring[i].Pos;
            }
            WheelLiftMean = n > 0 ? sum / n : 0f;
        }

        private static float GroundHeightUnity(in VehicleRigFrame f, float ux, float uz)
        {
            if (f.GroundY != null) return f.GroundY(ux, uz);
            return f.Map != null ? (float)VehicleFit.TankGround(f.Map, -ux, uz) : 0f;
        }

        private void StepTracks(in VehicleRigFrame f, float dt)
        {
            bool broken = f.State != null && f.State.tracks > 0;
            float speed = (f.Wreck || broken) ? 0f : f.Speed;
            float yaw = (f.Wreck || broken) ? 0f : _yawRateRight;
            TrackKinematics.SideSpeeds(speed, yaw, TrackKinematics.TankHalfGauge, out float left, out float right);
            LeftTrackSpeed = left;
            RightTrackSpeed = right;

            for (int s = 0; s < 2; s++)
            {
                float v = s == 0 ? left : right;
                TreadOffset[s] = TrackKinematics.Advance(TreadOffset[s], v, dt, TreadTile);
                GearRoll[s] += TrackKinematics.WheelAngleDelta(v, dt, TankRunningGearMeshes.RoadWheelRadius);
                GearRoll[s] = Mathf.Repeat(GearRoll[s], Mathf.PI * 2f);

                Transform[] bones = Bones[s];
                if (bones != null)
                {
                    Quaternion road = Quaternion.Euler(GearRoll[s] * Mathf.Rad2Deg, 0f, 0f);
                    for (int i = 0; i < TankRunningGearMeshes.RoadWheelCount; i++)
                    {
                        bones[TankRunningGearMeshes.FirstRollBone + i].localRotation = road;
                    }
                    float spr = TankRunningGearMeshes.RoadWheelRadius / TankRunningGearMeshes.SprocketRadius;
                    float idl = TankRunningGearMeshes.RoadWheelRadius / TankRunningGearMeshes.IdlerRadius;
                    bones[TankRunningGearMeshes.SprocketBone].localRotation = Quaternion.Euler(GearRoll[s] * spr * Mathf.Rad2Deg, 0f, 0f);
                    bones[TankRunningGearMeshes.IdlerBone].localRotation = Quaternion.Euler(GearRoll[s] * idl * Mathf.Rad2Deg, 0f, 0f);
                }

                if (Gear[s] != null && TreadBlocks[s] != null)
                {
                    TreadBlocks[s].SetVector(BaseMapSt, new Vector4(1f, 1f, TreadOffset[s], 0f));
                    Gear[s].SetPropertyBlock(TreadBlocks[s], 1);
                }
            }

            // Bộ chạy theo vật liệu thân: xe sống thì xích dùng vật liệu họa tiết, xác xe thì đen như thân.
            Material bodyMat = BodyReference != null ? BodyReference.sharedMaterial : null;
            if (bodyMat != null && (f.Wreck != _gearWreck || bodyMat != _gearBodyMat))
            {
                _gearWreck = f.Wreck;
                _gearBodyMat = bodyMat;
                for (int s = 0; s < 2; s++)
                {
                    if (Gear[s] == null) continue;
                    Gear[s].sharedMaterials = new[] { bodyMat, f.Wreck ? bodyMat : TreadMaterial };
                }
            }

            if (!f.Wreck && !broken && f.Fx != null && f.Fx.TrackMarks != null)
            {
                StepTrackMarks(f);
            }
        }

        private void StepTrackMarks(in VehicleRigFrame f)
        {
            Transform root = Visuals.Root.transform;
            float yawAbs = Mathf.Abs(_yawRateRight);
            // Thẳng thì đoạn dài (ít đoạn hơn, vết kéo dài được 30 s); quay gắt thì đoạn ngắn cho vết cong.
            float minStep = Mathf.Lerp(2.2f, 0.5f, Mathf.Clamp01(yawAbs / 0.6f));
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                Vector3 p = root.TransformPoint(new Vector3(side * TankRunningGearMeshes.TrackX, 0f, 0f));
                float gy = GroundHeightUnity(f, p.x, p.z);
                p.y = gy;
                VehicleSurface surf = f.Surfaces != null ? f.Surfaces.SurfaceAt(p.x, p.z, gy) : VehicleSurface.Dirt;
                if (!VehicleSurfaceLogic.LeavesTracks(surf))
                {
                    Trails[s].Reset();
                    continue;
                }
                float sideSpeed = s == 0 ? LeftTrackSpeed : RightTrackSpeed;
                if (Mathf.Abs(sideSpeed) < 0.3f)
                {
                    continue;
                }
                if (Trails[s].TryStep(p, minStep, 6f, out Vector3 from))
                {
                    f.Fx.TrackMarks.Add(from, p, 0.31f, f.NowSec, f.GroundY);
                }
            }
        }

        private void StepDust(in VehicleRigFrame f, float dt)
        {
            if (f.Fx == null || Hubs.Length == 0) return;
            bool tank = Kind == "tank";
            Transform root = Visuals.Root.transform;
            float speedFull = tank ? DustSpeedFullTank : DustSpeedFullJeep;
            float perPointMax = tank ? 14f : 22f;
            float sizeScale = tank ? 1.5f : 1.25f;
            Vector3 fwd = root.forward;
            bool broken = f.State != null && f.State.tracks > 0;

            if (tank)
            {
                // Hai điểm bụi mỗi bên: sau (bánh chủ động) và trước; tốc độ theo mặt xích từng bên.
                for (int s = 0; s < 2; s++)
                {
                    float sideSpeed = broken ? 0f : (s == 0 ? LeftTrackSpeed : RightTrackSpeed);
                    // Xe tăng quay tại chỗ thì xích trượt cào đất: cộng thêm thành phần trượt theo tốc độ quay.
                    float skid = broken ? 0f : Mathf.Abs(LeftTrackSpeed - RightTrackSpeed) * 0.5f;
                    float effSpeed = Mathf.Sign(sideSpeed) * (Mathf.Abs(sideSpeed) + skid * 1.5f);
                    for (int e = 0; e < 2; e++)
                    {
                        int idx = s * 2 + e;
                        if (idx >= DustAcc.Length) break;
                        float z = e == 0 ? -2.7f : 2.7f;
                        Vector3 local = new Vector3((s == 0 ? -1f : 1f) * TankRunningGearMeshes.TrackX, 0f, z);
                        EmitDustPoint(f, ref DustAcc[idx], root.TransformPoint(local), fwd, effSpeed, e == 0 ? 1f : 0.45f, speedFull, perPointMax, sizeScale, dt);
                    }
                }
            }
            else
            {
                for (int i = 0; i < Hubs.Length; i++)
                {
                    if (Hubs[i] == null) continue;
                    Vector3 contact = Hubs[i].position;
                    contact.y -= HubRadius[i] - 0.05f;
                    EmitDustPoint(f, ref DustAcc[i], contact, fwd, f.Speed, DustWeight[i], speedFull, perPointMax, sizeScale, dt);
                }
            }
        }

        private void EmitDustPoint(in VehicleRigFrame f, ref float acc, Vector3 pos, Vector3 fwd, float signedSpeed, float weight, float speedFull, float perPointMax, float sizeScale, float dt)
        {
            float gy = GroundHeightUnity(f, pos.x, pos.z);
            VehicleSurface surf = f.Surfaces != null ? f.Surfaces.SurfaceAt(pos.x, pos.z, gy) : (gy < VehicleSurfaceLogic.WaterBelow ? VehicleSurface.Water : VehicleSurface.Dirt);
            LastSurface = surf;
            float rate = VehicleSurfaceLogic.DustPerSec(surf, Mathf.Abs(signedSpeed), speedFull, perPointMax) * weight;
            int count = VehicleDamageLogic.TakeCount(ref acc, rate, dt);
            if (count <= 0) return;

            // Hạt bay ngược hướng chạy một chút; nước thì bắn ở mực nước (y = 0), bụi thì ở mặt đất.
            Vector3 back = -fwd * Mathf.Sign(signedSpeed == 0f ? 1f : signedSpeed) * Mathf.Min(Mathf.Abs(signedSpeed), 12f) * 0.18f;
            if (surf == VehicleSurface.Water)
            {
                Vector3 at = new Vector3(pos.x, (float)WaterLevel.Level + 0.08f, pos.z);
                float intensity = Mathf.Clamp01(Mathf.Abs(signedSpeed) / Mathf.Max(1f, speedFull));
                for (int i = 0; i < count; i++) f.Fx.EmitSplash(at, back, intensity);
            }
            else
            {
                Vector3 at = new Vector3(pos.x, gy + 0.12f, pos.z);
                DustProfile prof = VehicleSurfaceLogic.ProfileOf(surf);
                for (int i = 0; i < count; i++) f.Fx.EmitWheelDust(at, back, prof, sizeScale);
            }
        }

        private void StepDamage(in VehicleRigFrame f, float dt)
        {
            if (f.Fx == null || f.State == null) return;
            double maxHp = VehicleSpecs.Of(Kind).Hp;
            DamageTier = VehicleDamageLogic.TierOf(Kind, f.State.hp, maxHp);

            Transform hull = Visuals.HullRoot;
            if (DamageTier != VehicleDamageTier.None && DamageTier != VehicleDamageTier.Wreck)
            {
                float frac = VehicleDamageLogic.HpFraction(f.State.hp, maxHp);
                DamageEmission em = VehicleDamageLogic.EmissionFor(Kind, DamageTier, frac, VehicleDamageLogic.SizeFor(Kind));
                Vector3 engine = hull.TransformPoint(VehicleDamageLogic.EngineLocal(Kind));
                int white = VehicleDamageLogic.TakeCount(ref _smokeAcc, em.WhiteSmokePerSec, dt);
                for (int i = 0; i < white; i++) f.Fx.EmitDamageSmoke(engine, false, em.Size);
                int black = VehicleDamageLogic.TakeCount(ref _blackAcc, em.BlackSmokePerSec, dt);
                for (int i = 0; i < black; i++) f.Fx.EmitDamageSmoke(engine + Vector3.up * 0.1f, true, em.Size);
                int fire = VehicleDamageLogic.TakeCount(ref _fireAcc, em.FirePerSec, dt);
                for (int i = 0; i < fire; i++) f.Fx.EmitDamageFire(engine, em.Size);
                int spark = VehicleDamageLogic.TakeCount(ref _sparkAcc, em.SparkPerSec, dt);
                if (spark > 0) f.Fx.EmitSparkPuff(engine, Vector3.up, spark * 2);
            }
            else
            {
                _smokeAcc = _blackAcc = _fireAcc = _sparkAcc = 0f;
            }

            // Xích đứt: tia lửa cọ ở bên đứt (bên chọn cố định theo mã xe).
            if (Kind == "tank" && f.State.tracks > 0 && !f.Wreck)
            {
                int n = VehicleDamageLogic.TakeCount(ref _brokenSparkAcc, 5f, dt);
                if (n > 0)
                {
                    Transform root = Visuals.Root.transform;
                    float z = UnityEngine.Random.Range(-2.6f, 2.6f);
                    Vector3 p = root.TransformPoint(new Vector3((_brokenSide == 0 ? -1f : 1f) * TankRunningGearMeshes.TrackX, 0.12f, z));
                    f.Fx.EmitSparkPuff(p, -root.forward + Vector3.up, 4 * n);
                }
            }
            else
            {
                _brokenSparkAcc = 0f;
            }
        }
    }
}
