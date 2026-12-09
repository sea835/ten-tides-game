using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    public sealed class VehicleVisualRefs
    {
        public string Kind;
        public GameObject Root;
        public Transform HullRoot;
        public Transform TurretPivot;
        public Transform GunPivot;
        public Transform RecoilGroup;
        public Transform BipodPivot;
        public BoxCollider PrimaryCollider;

        public readonly List<Transform> WheelPivots = new List<Transform>();
        public readonly List<RiderSlot> RiderSlots = new List<RiderSlot>();

        public readonly List<Renderer> BodyRenderers = new List<Renderer>();
        public readonly List<Renderer> DarkRenderers = new List<Renderer>();
        public readonly List<Renderer> SteelRenderers = new List<Renderer>();
        public readonly List<Renderer> GlassRenderers = new List<Renderer>();
        public readonly List<Renderer> SandbagRenderers = new List<Renderer>();
        public readonly List<Renderer> SandbagDarkRenderers = new List<Renderer>();
        public readonly List<Renderer> TeamStripeRenderers = new List<Renderer>();

        public GameObject WreckFireRoot;
        public Transform SmokeGroup;
        public Transform FlameGroup;
        /// <summary>Hệ hạt billboard khói xác (Mat_Fx_SmokeLit); null nếu chưa sinh asset khói mềm.</summary>
        public ParticleSystem SmokePs;
        /// <summary>Bộ đệm hạt dựng lại mỗi khung (không cấp phát).</summary>
        public ParticleSystem.Particle[] SmokeParticles;
        public Transform[] FlameTongues;
        public float[] WreckSeeds;

        public bool LastWreck;
        public string LastTeam = "__unset__";
        public double WreckSinceSec;

        public struct RiderSlot
        {
            public GameObject Root;
            public Renderer TorsoRenderer;
        }
    }

    /// <summary>
    /// Xây dựng mô hình thủ tục chi tiết (mesh gộp theo vật liệu, vật liệu PBR atlas có bùn, cạnh mòn &amp; decal)
    /// cho xe tăng, jeep, thuyền, xuồng RHIB, ổ đại liên và cối 82mm; giữ đúng điểm gắn và BoxCollider trên layer World.
    /// </summary>
    public sealed class VehicleModelBuilder : IDisposable
    {
        /// <summary>Số cụm khói xác mỗi xe (không đổi so với 11 khối cầu cũ).</summary>
        public const int WreckPuffCount = 11;
        private const int WreckTongueCount = 5;
        /// <summary>Tên Resources của khói mềm dùng chung (cùng Mat_Fx_SmokeLit với Debris/Gadget/Naval).</summary>
        public const string SmokeResourceName = "Mat_Fx_SmokeLit";
        /// <summary>Đường kính khối cầu cũ → cạnh quad billboard (hình khói chiếm khoảng 0,7 quad, như DebrisPool.DustQuadScale).</summary>
        public const float WreckQuadScale = 1.5f;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private readonly Dictionary<string, Material> _teamMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly int _worldLayer;

        private Shader _litShader;
        private Shader _unlitShader;
        private Material _groundMat;
        private Material _navalMat;
        private Material _glassMat;
        private Material _skinMat;
        private Material _wreckMat;
        /// <summary>Khói mềm dùng chung (tài sản trong Resources, không thuộc _ownedAssets nên không bị huỷ theo builder).</summary>
        private Material _smokeLitMat;
        private Material _flameMat;
        private Material _flameCoreMat;
        private Mesh _coneMesh;
        private Mesh _riderTorsoMesh;
        private Mesh _riderHeadHelmetMesh;
        private bool _materialsReady;
        private bool _disposed;

        private GroundVehicleMeshes.TankSet _tankMeshes;
        private GroundVehicleMeshes.JeepSet _jeepMeshes;
        private GroundVehicleMeshes.BoatSet _boatMeshes;
        private GroundVehicleMeshes.BoatSet _rhibMeshes;
        private GroundVehicleMeshes.NestSet _nestMeshes;
        private GroundVehicleMeshes.MortarSet _mortarMeshes;

        public VehicleModelBuilder()
        {
            _worldLayer = LayerMask.NameToLayer("World");
        }

        public VehicleVisualRefs Build(string id, string rawKind, string team, bool wreck)
        {
            EnsureMaterials();
            string kind = VehicleUtils.NormalizeKind(rawKind);
            VehicleSpecInfo spec = VehicleSpecs.Of(kind);

            var root = new GameObject($"Vehicle_{kind}_{id}");
            root.AddComponent<TenTides.GrassView.GrassTrampler>().Radius = 2.5f;
            if (_worldLayer >= 0)
            {
                root.layer = _worldLayer;
            }

            var refs = new VehicleVisualRefs
            {
                Kind = kind,
                Root = root,
            };

            // Collider đúng footprint từ VehicleSpecs.Of(kind).Half trên layer World.
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3((float)(spec.Half[0] * 2.0), (float)(spec.Half[1] * 2.0), (float)(spec.Half[2] * 2.0));
            col.center = new Vector3(0f, (float)spec.Half[1], 0f);
            refs.PrimaryCollider = col;

            var hull = new GameObject("HullRoot");
            hull.transform.SetParent(root.transform, false);
            refs.HullRoot = hull.transform;

            switch (kind)
            {
                case "jeep":
                    BuildJeep(refs);
                    BuildRiders(refs, kind);
                    BuildWreckFire(refs, 0.7f, 1.4f);
                    break;
                case "boat":
                    BuildBoat(refs);
                    BuildRiders(refs, kind);
                    BuildWreckFire(refs, 0.8f, 0.9f);
                    break;
                case "rhib":
                    BuildRhib(refs);
                    BuildRiders(refs, kind);
                    BuildWreckFire(refs, 0.8f, 0.9f);
                    break;
                case "hmg_nest":
                    BuildHmgNest(refs);
                    BuildRiders(refs, kind);
                    BuildWreckFire(refs, 0.5f, 1.0f);
                    break;
                case "mortar":
                    BuildMortar(refs);
                    BuildRiders(refs, kind);
                    BuildWreckFire(refs, 0.5f, 0.6f);
                    break;
                default:
                    BuildTank(refs);
                    BuildWreckFire(refs, 1.0f, 2.2f);
                    break;
            }

            ApplyWreckAndTeam(refs, wreck, team ?? "", force: true);
            return refs;
        }

        public void ApplyWreckAndTeam(VehicleVisualRefs refs, bool wreck, string team, bool force = false)
        {
            if (refs == null) return;
            string safeTeam = team ?? "";
            if (!force && refs.LastWreck == wreck && string.Equals(refs.LastTeam, safeTeam, StringComparison.Ordinal))
            {
                return;
            }

            refs.LastWreck = wreck;
            refs.LastTeam = safeTeam;

            Material bodyMat = wreck ? _wreckMat : GetBodyMaterial(refs.Kind);
            Material glassMat = wreck ? _wreckMat : _glassMat;
            Material teamMat = GetTeamMaterial(safeTeam);

            SetMaterial(refs.BodyRenderers, bodyMat);
            SetMaterial(refs.DarkRenderers, bodyMat);
            SetMaterial(refs.SteelRenderers, bodyMat);
            SetMaterial(refs.SandbagRenderers, bodyMat);
            SetMaterial(refs.SandbagDarkRenderers, bodyMat);
            SetMaterial(refs.GlassRenderers, glassMat);

            for (int i = 0; i < refs.TeamStripeRenderers.Count; i++)
            {
                Renderer r = refs.TeamStripeRenderers[i];
                if (r != null)
                {
                    r.enabled = !wreck;
                    r.sharedMaterial = teamMat;
                }
            }

            for (int i = 0; i < refs.RiderSlots.Count; i++)
            {
                Renderer r = refs.RiderSlots[i].TorsoRenderer;
                if (r != null)
                {
                    r.sharedMaterial = teamMat;
                }
            }

            if (refs.WreckFireRoot != null)
            {
                refs.WreckFireRoot.SetActive(wreck);
            }
            if (!wreck)
            {
                refs.WreckSinceSec = 0.0;
            }
        }

        public static void UpdateRiders(VehicleVisualRefs refs, VehicleState v, bool wreck, bool hideLocalGunner, int localSeat)
        {
            if (refs == null || refs.RiderSlots.Count == 0 || v == null) return;
            for (int i = 0; i < refs.RiderSlots.Count; i++)
            {
                GameObject go = refs.RiderSlots[i].Root;
                if (go == null) continue;
                bool occupied = !wreck && !string.IsNullOrEmpty(VehicleUtils.GetOccupant(v, i));
                bool visible = occupied && !(hideLocalGunner && i == localSeat);
                if (go.activeSelf != visible)
                {
                    go.SetActive(visible);
                }
            }
        }

        public static void AnimateWreckFire(VehicleVisualRefs refs, bool wreck, float size, float top, double nowSec)
        {
            if (refs == null || refs.WreckFireRoot == null) return;
            if (!wreck)
            {
                if (refs.WreckFireRoot.activeSelf) refs.WreckFireRoot.SetActive(false);
                refs.WreckSinceSec = 0.0;
                return;
            }

            if (!refs.WreckFireRoot.activeSelf) refs.WreckFireRoot.SetActive(true);
            if (refs.WreckSinceSec <= 0.0) refs.WreckSinceSec = nowSec;

            double age = Math.Max(0.0, nowSec - refs.WreckSinceSec);
            float burn = (float)Math.Max(0.15, 1.0 - age / VehicleTimers.WreckSeconds);
            float t = (float)nowSec;

            StepWreckSmoke(refs, size, top, burn, t);

            if (refs.FlameTongues != null)
            {
                for (int i = 0; i < refs.FlameTongues.Length; i++)
                {
                    Transform f = refs.FlameTongues[i];
                    if (f == null) continue;
                    float seed = refs.WreckSeeds[i];
                    float flick = 0.75f + 0.35f * Mathf.Sin(t * (9f + i * 2.3f) + seed * 10f) + 0.15f * Mathf.Sin(t * 23f + i);
                    f.localScale = new Vector3(size * (0.8f + 0.3f * flick), size * flick * burn * 1.4f, size * (0.8f + 0.3f * flick));
                    bool vis = burn > 0.2f || i < 2;
                    if (f.gameObject.activeSelf != vis) f.gameObject.SetActive(vis);
                }
            }
        }

        /// <summary>
        /// Dựng lại 11 hạt khói xác: cùng quỹ đạo/kích cỡ như khối cầu cũ, nhưng là billboard Mat_Fx_SmokeLit (mép mềm, soft particles).
        /// Đầu và cuối vòng đời mỗi cụm mờ dần nên không "nhảy" khi quay về đáy. Bỏ qua khi renderer đã bị pool hiệu ứng tắt
        /// (VehicleFxPool tắt mọi Renderer dưới WreckFireRoot và tự phát khói Shuriken).
        /// </summary>
        private static void StepWreckSmoke(VehicleVisualRefs refs, float size, float top, float burn, float t)
        {
            ParticleSystem ps = refs.SmokePs;
            if (ps == null || refs.SmokeParticles == null) return;
            if (!ps.GetComponent<ParticleSystemRenderer>().enabled) return;
            if (!ps.isPlaying) ps.Play(true);

            ParticleSystem.Particle[] arr = refs.SmokeParticles;
            for (int i = 0; i < arr.Length; i++)
            {
                float seed = refs.WreckSeeds[i];
                float u = (t * 0.18f + (float)i / arr.Length + seed * 0.05f) % 1f;
                float drift = u * u * 4f;
                float s = (0.7f + u * 3.2f) * size * (0.6f + 0.4f * burn);
                Color c = (i % 3 == 2) ? new Color(0.30f, 0.29f, 0.27f, 0.55f) : new Color(0.10f, 0.10f, 0.10f, 0.75f);
                c.a *= Mathf.Clamp01(u / 0.1f) * Mathf.Clamp01((1f - u) / 0.3f);
                ref ParticleSystem.Particle p = ref arr[i];
                p.position = new Vector3(
                    Mathf.Sin(i * 2.1f + t * 0.3f) * (0.3f + u) * size + drift * 0.6f,
                    top + u * 14f * size,
                    Mathf.Cos(i * 1.7f + t * 0.2f) * (0.3f + u) * size + drift * 0.3f);
                p.velocity = Vector3.zero;
                p.startSize = s * WreckQuadScale;
                p.startColor = c;
                p.rotation = seed * 360f + t * (i % 2 == 0 ? 5f : -5f);
                p.randomSeed = (uint)(i * 7919 + 17);
                p.startLifetime = 1000f;
                p.remainingLifetime = 1000f;
            }
            ps.SetParticles(arr, arr.Length);
        }

        /// <summary>
        /// Hệ hạt billboard một cái cho khói xác: Mat_Fx_SmokeLit (flipbook 4×4 mép mềm, normal map, soft particles), mô phỏng local
        /// theo thân xe, tự dựng từng khung (xem <see cref="StepWreckSmoke"/>). Trả về null nếu thiếu vật liệu khói mềm.
        /// </summary>
        private ParticleSystem BuildWreckSmoke(GameObject go, VehicleVisualRefs refs)
        {
            if (_smokeLitMat == null) return null;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = WreckPuffCount;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            // Khung flipbook cố định theo randomSeed của hạt (frameOverTime = 0): mỗi cụm một hình.
            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
            tsa.cycleCount = 1;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = _smokeLitMat;
            psr.sortMode = ParticleSystemSortMode.Distance;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = true;
            psr.maxParticleSize = 4f;
            psr.minParticleSize = 0f;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            });
            refs.SmokeParticles = new ParticleSystem.Particle[WreckPuffCount];
            return ps;
        }

        private void BuildTank(VehicleVisualRefs refs)
        {
            _tankMeshes ??= GroundVehicleMeshes.CreateTank(_ownedAssets);
            Transform parent = refs.HullRoot;

            AddMeshPart("Hull", parent, Vector3.zero, Quaternion.identity, _tankMeshes.Hull, _groundMat, refs.BodyRenderers);

            var turret = new GameObject("TurretPivot").transform;
            turret.SetParent(parent, false);
            turret.localPosition = new Vector3(0f, 1.55f, -0.3f);
            refs.TurretPivot = turret;

            AddMeshPart("TurretBody", turret, Vector3.zero, Quaternion.identity, _tankMeshes.Turret, _groundMat, refs.BodyRenderers);
            AddMeshPart("TeamStripe", turret, Vector3.zero, Quaternion.identity, _tankMeshes.TurretTeam, _groundMat, refs.TeamStripeRenderers);

            var gun = new GameObject("GunPivot").transform;
            gun.SetParent(turret, false);
            gun.localPosition = new Vector3(0f, (float)TankSpec.GunY - 1.55f, 1.2f);
            refs.GunPivot = gun;

            AddMeshPart("Mantlet", gun, Vector3.zero, Quaternion.identity, _tankMeshes.Mantlet, _groundMat, refs.BodyRenderers);

            var recoil = new GameObject("RecoilGroup").transform;
            recoil.SetParent(gun, false);
            refs.RecoilGroup = recoil;

            AddMeshPart("Barrel", recoil, Vector3.zero, Quaternion.identity, _tankMeshes.Barrel, _groundMat, refs.BodyRenderers);
        }

        private void BuildJeep(VehicleVisualRefs refs)
        {
            _jeepMeshes ??= GroundVehicleMeshes.CreateJeep(_ownedAssets);
            Transform parent = refs.HullRoot;

            Vector3[] wheelCoords =
            {
                VehicleUtils.WebToUnityLocal(0.95, 0.45, 1.5),
                VehicleUtils.WebToUnityLocal(-0.95, 0.45, 1.5),
                VehicleUtils.WebToUnityLocal(0.95, 0.45, -1.5),
                VehicleUtils.WebToUnityLocal(-0.95, 0.45, -1.5),
            };

            for (int i = 0; i < wheelCoords.Length; i++)
            {
                var wp = new GameObject($"Wheel_{i}").transform;
                wp.SetParent(parent, false);
                wp.localPosition = wheelCoords[i];
                refs.WheelPivots.Add(wp);
                AddMeshPart("WheelMesh", wp, Vector3.zero, Quaternion.identity, _jeepMeshes.Wheel, _groundMat, refs.BodyRenderers);
            }

            AddMeshPart("Hull", parent, Vector3.zero, Quaternion.identity, _jeepMeshes.Hull, _groundMat, refs.BodyRenderers);
            AddMeshPart("WindshieldGlass", parent, Vector3.zero, Quaternion.identity, _jeepMeshes.Glass, _glassMat, refs.GlassRenderers);
            AddMeshPart("TeamStripe", parent, Vector3.zero, Quaternion.identity, _jeepMeshes.Team, _groundMat, refs.TeamStripeRenderers);

            V3 mount = VehicleGeometry.SeatsOf("jeep").Mount;
            BuildMountedGun(refs, parent, mount, _jeepMeshes.Gun, _groundMat);
        }

        private void BuildBoat(VehicleVisualRefs refs)
        {
            _boatMeshes ??= GroundVehicleMeshes.CreateBoat(_ownedAssets);
            Transform parent = refs.HullRoot;

            AddMeshPart("Hull", parent, Vector3.zero, Quaternion.identity, _boatMeshes.Hull, _navalMat, refs.BodyRenderers);
            AddMeshPart("Windshield", parent, Vector3.zero, Quaternion.identity, _boatMeshes.Glass, _glassMat, refs.GlassRenderers);
            AddMeshPart("TeamStripe", parent, Vector3.zero, Quaternion.identity, _boatMeshes.Team, _navalMat, refs.TeamStripeRenderers);

            V3 mount = VehicleGeometry.SeatsOf("boat").Mount;
            BuildMountedGun(refs, parent, mount, _boatMeshes.Gun, _navalMat);
        }

        private void BuildRhib(VehicleVisualRefs refs)
        {
            _rhibMeshes ??= GroundVehicleMeshes.CreateRhib(_ownedAssets);
            Transform parent = refs.HullRoot;

            AddMeshPart("Hull", parent, Vector3.zero, Quaternion.identity, _rhibMeshes.Hull, _navalMat, refs.BodyRenderers);
            AddMeshPart("Windshield", parent, Vector3.zero, Quaternion.identity, _rhibMeshes.Glass, _glassMat, refs.GlassRenderers);
            AddMeshPart("TeamStripe", parent, Vector3.zero, Quaternion.identity, _rhibMeshes.Team, _navalMat, refs.TeamStripeRenderers);

            V3 mount = VehicleGeometry.SeatsOf("rhib").Mount;
            BuildMountedGun(refs, parent, mount, _rhibMeshes.Gun, _navalMat);
        }

        private void BuildMountedGun(VehicleVisualRefs refs, Transform parent, V3 mount, Mesh gunMesh, Material mat)
        {
            Vector3 mPos = VehicleUtils.WebToUnityLocal(mount.X, mount.Y, mount.Z);

            var yaw = new GameObject("TurretPivot").transform;
            yaw.SetParent(parent, false);
            yaw.localPosition = mPos;
            refs.TurretPivot = yaw;

            var pitch = new GameObject("GunPivot").transform;
            pitch.SetParent(yaw, false);
            refs.GunPivot = pitch;

            var recoil = new GameObject("RecoilGroup").transform;
            recoil.SetParent(pitch, false);
            refs.RecoilGroup = recoil;

            AddMeshPart("Gun", recoil, Vector3.zero, Quaternion.identity, gunMesh, mat, refs.BodyRenderers);
        }

        private void BuildHmgNest(VehicleVisualRefs refs)
        {
            _nestMeshes ??= GroundVehicleMeshes.CreateHmgNest(_ownedAssets);
            Transform parent = refs.HullRoot;

            AddMeshPart("Base", parent, Vector3.zero, Quaternion.identity, _nestMeshes.Base, _groundMat, refs.BodyRenderers);

            V3 m = NestSpec.Mount;
            Vector3 mPos = VehicleUtils.WebToUnityLocal(m.X, m.Y, m.Z);

            var yaw = new GameObject("TurretPivot").transform;
            yaw.SetParent(parent, false);
            yaw.localPosition = mPos;
            refs.TurretPivot = yaw;

            var pitch = new GameObject("GunPivot").transform;
            pitch.SetParent(yaw, false);
            refs.GunPivot = pitch;

            var recoil = new GameObject("RecoilGroup").transform;
            recoil.SetParent(pitch, false);
            refs.RecoilGroup = recoil;

            AddMeshPart("Gun", recoil, Vector3.zero, Quaternion.identity, _nestMeshes.Gun, _groundMat, refs.BodyRenderers);
        }

        private void BuildMortar(VehicleVisualRefs refs)
        {
            _mortarMeshes ??= GroundVehicleMeshes.CreateMortar(_ownedAssets);
            Transform parent = refs.HullRoot;

            AddMeshPart("Base", parent, Vector3.zero, Quaternion.identity, _mortarMeshes.Base, _groundMat, refs.BodyRenderers);

            var yaw = new GameObject("TurretPivot").transform;
            yaw.SetParent(parent, false);
            yaw.localPosition = VehicleUtils.WebToUnityLocal(MortarSpec.Mount.X, MortarSpec.Mount.Y, MortarSpec.Mount.Z);
            refs.TurretPivot = yaw;

            var pitch = new GameObject("GunPivot").transform;
            pitch.SetParent(yaw, false);
            refs.GunPivot = pitch;

            var recoil = new GameObject("RecoilGroup").transform;
            recoil.SetParent(pitch, false);
            refs.RecoilGroup = recoil;

            AddMeshPart("Tube", recoil, Vector3.zero, Quaternion.identity, _mortarMeshes.Tube, _groundMat, refs.BodyRenderers);

            var bipod = new GameObject("BipodPivot").transform;
            bipod.SetParent(pitch, false);
            bipod.localPosition = new Vector3(0f, 0f, (float)MortarSpec.Tube * 0.62f);
            refs.BipodPivot = bipod;

            AddMeshPart("BipodLegs", bipod, Vector3.zero, Quaternion.identity, _mortarMeshes.Bipod, _groundMat, refs.BodyRenderers);
        }

        private void BuildRiders(VehicleVisualRefs refs, string kind)
        {
            EnsureRiderMeshes();
            V3[] seats = VehicleGeometry.SeatsOf(kind).Seats;
            for (int i = 0; i < seats.Length; i++)
            {
                var slotGo = new GameObject($"Rider_{i}");
                slotGo.transform.SetParent(refs.HullRoot, false);
                slotGo.transform.localPosition = VehicleUtils.WebToUnityLocal(seats[i].X, seats[i].Y - 0.35, seats[i].Z);
                slotGo.SetActive(false);

                Renderer torso = AddMeshPart("Torso", slotGo.transform, Vector3.zero, Quaternion.identity, _riderTorsoMesh, _groundMat, null);
                AddMeshPart("Head", slotGo.transform, Vector3.zero, Quaternion.identity, _riderHeadHelmetMesh, _skinMat, null);

                refs.RiderSlots.Add(new VehicleVisualRefs.RiderSlot
                {
                    Root = slotGo,
                    TorsoRenderer = torso,
                });
            }
        }

        private void EnsureRiderMeshes()
        {
            if (_riderTorsoMesh != null) return;
            var b = new VehicleMeshBuilder();
            b.AddBeveledBox(new Vector3(0f, 0.31f, 0f), new Vector3(0.46f, 0.58f, 0.28f), 0.04f, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor);
            b.AddBeveledBox(new Vector3(0f, 0.34f, 0f), new Vector3(0.48f, 0.34f, 0.31f), 0.02f, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            _riderTorsoMesh = b.ToMesh("Rider_Torso", recalculateTangents: false);
            _ownedAssets.Add(_riderTorsoMesh);

            b.Clear();
            b.AddCylinder(new Vector3(0f, 0.72f, 0f), 0.13f, 0.12f, 0.20f, 10, Quaternion.identity, VehicleAtlasRegions.Armor, VehicleAtlasRegions.Armor);
            b.AddCylinder(new Vector3(0f, 0.80f, 0f), 0.155f, 0.12f, 0.13f, 10, Quaternion.identity, VehicleAtlasRegions.EdgeWear, VehicleAtlasRegions.EdgeWear);
            _riderHeadHelmetMesh = b.ToMesh("Rider_Head", recalculateTangents: false);
            _ownedAssets.Add(_riderHeadHelmetMesh);
        }

        private void BuildWreckFire(VehicleVisualRefs refs, float size, float top)
        {
            var root = new GameObject("WreckFire");
            root.transform.SetParent(refs.HullRoot, false);
            root.SetActive(false);
            refs.WreckFireRoot = root;

            var smokeGroup = new GameObject("Smoke").transform;
            smokeGroup.SetParent(root.transform, false);
            refs.SmokeGroup = smokeGroup;
            refs.SmokePs = BuildWreckSmoke(smokeGroup.gameObject, refs);

            var flameGroup = new GameObject("Flames").transform;
            flameGroup.SetParent(root.transform, false);
            refs.FlameGroup = flameGroup;
            refs.FlameTongues = new Transform[WreckTongueCount];
            Mesh cone = GetOrCreateConeMesh();
            for (int i = 0; i < WreckTongueCount; i++)
            {
                float a = (float)i / WreckTongueCount * Mathf.PI * 2f;
                var flame = new GameObject($"Flame_{i}");
                flame.transform.SetParent(flameGroup, false);
                flame.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.7f * size, top - 0.35f, Mathf.Sin(a) * 1.1f * size);
                var mf = flame.AddComponent<MeshFilter>();
                mf.sharedMesh = cone;
                var mr = flame.AddComponent<MeshRenderer>();
                mr.sharedMaterial = i % 2 == 1 ? _flameCoreMat : _flameMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                refs.FlameTongues[i] = flame.transform;
            }

            refs.WreckSeeds = new float[Mathf.Max(WreckPuffCount, WreckTongueCount)];
            for (int i = 0; i < refs.WreckSeeds.Length; i++)
            {
                refs.WreckSeeds[i] = ((i * 73 + 19) % 97) / 97f;
            }
        }

        private static Renderer AddMeshPart(
            string name,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Mesh mesh,
            Material mat,
            List<Renderer> bucket)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            bucket?.Add(mr);
            return mr;
        }

        private Material GetBodyMaterial(string kind)
        {
            switch (kind)
            {
                case "boat":
                case "rhib":
                    return _navalMat;
                default:
                    return _groundMat;
            }
        }

        private Material GetTeamMaterial(string team)
        {
            string key = team ?? "";
            if (_teamMaterials.TryGetValue(key, out Material cached) && cached != null)
            {
                return cached;
            }

            Color c = VehicleUtils.TeamColor(key);
            Material mat = VehicleTextureAtlas.CreateLitMaterial(_litShader, $"Team_{key}", c, 0.35f, 0.12f);
            _ownedAssets.Add(mat);
            _teamMaterials[key] = mat;
            return mat;
        }

        private static void SetMaterial(List<Renderer> list, Material mat)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].sharedMaterial != mat)
                {
                    list[i].sharedMaterial = mat;
                }
            }
        }

        private void EnsureMaterials()
        {
            if (_materialsReady) return;
            _materialsReady = true;

            _litShader = ShaderLibrary.ResolveLit();
            _unlitShader = ShaderLibrary.ResolveUnlit() ?? _litShader;

            VehicleTextureAtlas.MaterialPack pack = VehicleTextureAtlas.CreateAll(_litShader, _ownedAssets);
            _groundMat = pack.GroundMat;
            _navalMat = pack.NavalMat;
            _glassMat = pack.GlassMat;
            _wreckMat = pack.WreckMat;

            _skinMat = VehicleTextureAtlas.CreateLitMaterial(_litShader, "Veh_Skin", new Color(0.788f, 0.627f, 0.478f, 1f), 0.2f, 0f);
            _ownedAssets.Add(_skinMat);

            _smokeLitMat = Resources.Load<Material>(SmokeResourceName);
            _flameMat = CreateUnlitTransparent("Veh_Flame", new Color(1f, 0.48f, 0.10f, 0.85f));
            _flameCoreMat = CreateUnlitTransparent("Veh_FlameCore", new Color(1f, 0.83f, 0.42f, 0.90f));
        }

        private Material CreateUnlitTransparent(string name, Color color)
        {
            var mat = new Material(_unlitShader) { name = name };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            mat.renderQueue = (int)RenderQueue.Transparent;
            _ownedAssets.Add(mat);
            return mat;
        }

        private Mesh GetOrCreateConeMesh()
        {
            if (_coneMesh != null) return _coneMesh;

            const int segs = 6;
            const float radius = 0.35f;
            const float height = 1.3f;
            var verts = new Vector3[segs + 2];
            verts[0] = new Vector3(0f, height, 0f);
            verts[1] = Vector3.zero;
            for (int i = 0; i < segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                verts[i + 2] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            }

            var tris = new int[segs * 6];
            for (int i = 0; i < segs; i++)
            {
                int next = (i + 1) % segs;
                tris[i * 3 + 0] = 0;
                tris[i * 3 + 1] = next + 2;
                tris[i * 3 + 2] = i + 2;

                int b = segs * 3 + i * 3;
                tris[b + 0] = 1;
                tris[b + 1] = i + 2;
                tris[b + 2] = next + 2;
            }

            _coneMesh = new Mesh { name = "WreckFlameCone" };
            _coneMesh.vertices = verts;
            _coneMesh.triangles = tris;
            _coneMesh.RecalculateNormals();
            _ownedAssets.Add(_coneMesh);
            return _coneMesh;
        }

        private static void DestroyCollider(Collider col)
        {
            if (col == null) return;
            UnityEngine.Object.DestroyImmediate(col);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            for (int i = _ownedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _ownedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                    else UnityEngine.Object.DestroyImmediate(obj);
                }
            }
            _ownedAssets.Clear();
            _teamMaterials.Clear();
            _coneMesh = null;
            _riderTorsoMesh = null;
            _riderHeadHelmetMesh = null;
            _tankMeshes = null;
            _jeepMeshes = null;
            _boatMeshes = null;
            _rhibMeshes = null;
            _nestMeshes = null;
            _mortarMeshes = null;
        }
    }
}
