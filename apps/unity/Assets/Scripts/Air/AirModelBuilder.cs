using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using TenTides.StreakModels;

namespace TenTides.AirView
{
    public sealed class AirVisualRefs
    {
        public string Kind;
        public GameObject Root;
        public Transform HullRoot;
        public BoxCollider PrimaryCollider;

        // Trực thăng
        public Transform MainRotorPivot;
        public Transform TailRotorPivot;
        public Renderer RotorDiscRenderer;
        public Material RotorDiscMaterial;
        public Transform Gun1YawPivot;
        public Transform Gun1PitchPivot;
        public Transform Gun2YawPivot;
        public Transform Gun2PitchPivot;

        // Ụ AA
        public Transform TurretPivot;
        public Transform GunPivot;

        public readonly List<RiderSlot> RiderSlots = new List<RiderSlot>();
        public readonly List<Renderer> BodyRenderers = new List<Renderer>();
        public readonly List<Renderer> DarkRenderers = new List<Renderer>();
        public readonly List<Renderer> SteelRenderers = new List<Renderer>();
        public readonly List<Renderer> GlassRenderers = new List<Renderer>();
        public readonly List<Renderer> SandbagRenderers = new List<Renderer>();
        public readonly List<Renderer> TeamStripeRenderers = new List<Renderer>();

        public GameObject WreckFireRoot;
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
    /// Xây dựng mô hình thủ tục chi tiết (mesh gộp theo vật liệu, vật liệu PBR atlas có cạnh mòn &amp; decal)
    /// cho trực thăng (HeliSpec) và ụ AA (AaEmplacementSpec). UAV, thùng chi viện, TOW do StreakModelKit (StreakModels) dựng.
    /// Mọi collider phụ trên primitive đều bị xoá, chỉ giữ một BoxCollider đúng kích thước trên layer World.
    /// </summary>
    public sealed class AirModelBuilder : IDisposable
    {
        /// <summary>Số cụm khói xác mỗi máy bay (không đổi so với 11 khối cầu cũ).</summary>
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
        private Material _bodyMat;
        private Material _steelMat;
        private Material _glassMat;
        private Material _skinMat;
        private Material _wreckMat;
        private Texture2D _rotorDiscTex;
        /// <summary>Khói mềm dùng chung (tài sản trong Resources, không thuộc _ownedAssets nên không bị huỷ theo builder).</summary>
        private Material _smokeLitMat;
        private Material _flameMat;
        private Material _flameCoreMat;
        private Mesh _coneMesh;
        private Mesh _riderTorsoMesh;
        private Mesh _riderHeadHelmetMesh;
        private bool _materialsReady;
        private bool _disposed;

        private AirVehicleMeshes.HeliSet _heliMeshes;
        private AirVehicleMeshes.AaSet _aaMeshes;

        public AirModelBuilder()
        {
            _worldLayer = LayerMask.NameToLayer("World");
        }

        public AirVisualRefs BuildHeli(string id, string team, bool wreck)
        {
            EnsureMaterials();
            _heliMeshes ??= AirVehicleMeshes.CreateHeli(_ownedAssets);

            var root = new GameObject($"Air_heli_{id}");
            if (_worldLayer >= 0) root.layer = _worldLayer;

            var refs = new AirVisualRefs { Kind = "heli", Root = root };

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3((float)(HeliSpec.Half[0] * 2.0), (float)(HeliSpec.Half[1] * 2.0), (float)(HeliSpec.Half[2] * 2.0));
            col.center = new Vector3(0f, (float)HeliSpec.Half[1], 0f);
            refs.PrimaryCollider = col;

            var hull = new GameObject("HullRoot");
            hull.transform.SetParent(root.transform, false);
            refs.HullRoot = hull.transform;

            AddMeshPart("Hull", hull.transform, Vector3.zero, Quaternion.identity, _heliMeshes.Hull, _bodyMat, refs.BodyRenderers);
            AddMeshPart("CanopyGlass", hull.transform, Vector3.zero, Quaternion.identity, _heliMeshes.Glass, _glassMat, refs.GlassRenderers);
            AddMeshPart("TeamStripe", hull.transform, Vector3.zero, Quaternion.identity, _heliMeshes.Team, _bodyMat, refs.TeamStripeRenderers);

            // Hai súng máy cửa hông (ghế 1 trái, ghế 2 phải).
            BuildDoorGun(hull.transform, "DoorGunLeft", AirGeometry.DoorMountLeft, refs, isLeft: true);
            BuildDoorGun(hull.transform, "DoorGunRight", AirGeometry.DoorMountRight, refs, isLeft: false);

            // Trục & đĩa cánh quạt chính (bán kính HeliSpec.Rotor = 5.2 m, cao 2.85 m).
            var rotorPivot = new GameObject("MainRotorPivot").transform;
            rotorPivot.SetParent(hull.transform, false);
            rotorPivot.localPosition = new Vector3(0f, 2.85f, -0.15f);
            refs.MainRotorPivot = rotorPivot;

            AddMeshPart("MainRotor", rotorPivot, Vector3.zero, Quaternion.identity, _heliMeshes.MainRotor, _bodyMat, refs.BodyRenderers);

            Material discMat = CreateUnlitTransparent("Heli_RotorDisc", new Color(0.11f, 0.12f, 0.11f, 0f));
            if (_rotorDiscTex != null && discMat.HasProperty("_BaseMap")) discMat.SetTexture("_BaseMap", _rotorDiscTex);
            if (_rotorDiscTex != null && discMat.HasProperty("_MainTex")) discMat.SetTexture("_MainTex", _rotorDiscTex);
            refs.RotorDiscMaterial = discMat;
            Renderer discR = AddMeshPart("RotorDisc", hull.transform, new Vector3(0f, 2.86f, -0.15f), Quaternion.identity, _heliMeshes.RotorDisc, discMat, null);
            discR.shadowCastingMode = ShadowCastingMode.Off;
            discR.receiveShadows = false;
            discR.enabled = false;
            refs.RotorDiscRenderer = discR;

            // Cánh quạt đuôi (bên trái đuôi: Web x=+0.2 -> Unity x=-0.2).
            var tailPivot = new GameObject("TailRotorPivot").transform;
            tailPivot.SetParent(hull.transform, false);
            tailPivot.localPosition = AirUtils.WebToUnityLocal(0.2, 2.0, -4.9);
            refs.TailRotorPivot = tailPivot;
            AddMeshPart("TailRotor", tailPivot, Vector3.zero, Quaternion.identity, _heliMeshes.TailRotor, _bodyMat, refs.BodyRenderers);

            // 4 vị trí lính ngồi trên trực thăng.
            for (int i = 0; i < AirGeometry.HeliSeats.Length; i++)
            {
                V3 seat = AirGeometry.HeliSeats[i];
                AddRiderSlot(hull.transform, $"Rider_{i}", AirUtils.WebToUnityLocal(seat.X, seat.Y - 0.35, seat.Z), refs);
            }

            BuildWreckFire(refs, 0.85f, 2.2f);
            ApplyWreckAndTeam(refs, wreck, team ?? "", force: true);
            return refs;
        }

        public AirVisualRefs BuildAaEmplacement(string id, string team, bool wreck)
        {
            EnsureMaterials();
            _aaMeshes ??= AirVehicleMeshes.CreateAa(_ownedAssets);

            var root = new GameObject($"Air_aa_{id}");
            if (_worldLayer >= 0) root.layer = _worldLayer;

            var refs = new AirVisualRefs { Kind = "aa", Root = root };

            double[] half = AirGeometry.AaEmplacementSpec.Half;
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3((float)(half[0] * 2.0), (float)(half[1] * 2.0), (float)(half[2] * 2.0));
            col.center = new Vector3(0f, (float)half[1], 0f);
            refs.PrimaryCollider = col;

            var hull = new GameObject("HullRoot");
            hull.transform.SetParent(root.transform, false);
            refs.HullRoot = hull.transform;

            AddMeshPart("Base", hull.transform, Vector3.zero, Quaternion.identity, _aaMeshes.Base, _bodyMat, refs.BodyRenderers);

            var turret = new GameObject("TurretPivot").transform;
            turret.SetParent(hull.transform, false);
            turret.localPosition = new Vector3(0f, 0.12f, 0f);
            refs.TurretPivot = turret;

            AddMeshPart("Turret", turret, Vector3.zero, Quaternion.identity, _aaMeshes.Turret, _bodyMat, refs.BodyRenderers);
            AddMeshPart("TeamStripe", turret, Vector3.zero, Quaternion.identity, _aaMeshes.Team, _bodyMat, refs.TeamStripeRenderers);

            var gun = new GameObject("GunPivot").transform;
            gun.SetParent(turret, false);
            gun.localPosition = new Vector3(0f, 1.33f, 0f);
            refs.GunPivot = gun;

            AddMeshPart("Launcher", gun, Vector3.zero, Quaternion.identity, _aaMeshes.Launcher, _bodyMat, refs.BodyRenderers);
            AddMeshPart("OpticGlass", gun, Vector3.zero, Quaternion.identity, _aaMeshes.OpticGlass, _glassMat, refs.GlassRenderers);

            V3 seat = AirGeometry.AaEmplacementSpec.Seat;
            AddRiderSlot(turret, "Rider_0", AirUtils.WebToUnityLocal(seat.X, seat.Y - 0.12, seat.Z), refs);

            BuildWreckFire(refs, 0.55f, 1.2f);
            ApplyWreckAndTeam(refs, wreck, team ?? "", force: true);
            return refs;
        }

        public void ApplyWreckAndTeam(AirVisualRefs refs, bool wreck, string team, bool force = false)
        {
            if (refs == null) return;
            string safeTeam = team ?? "";
            if (!force && refs.LastWreck == wreck && string.Equals(refs.LastTeam, safeTeam, StringComparison.Ordinal))
            {
                return;
            }

            refs.LastWreck = wreck;
            refs.LastTeam = safeTeam;

            Material bodyMat = wreck ? _wreckMat : _bodyMat;
            Material glassMat = wreck ? _wreckMat : _glassMat;
            Material teamMat = GetTeamMaterial(safeTeam);

            SetMaterial(refs.BodyRenderers, bodyMat);
            SetMaterial(refs.DarkRenderers, bodyMat);
            SetMaterial(refs.SteelRenderers, bodyMat);
            SetMaterial(refs.SandbagRenderers, bodyMat);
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
                if (r != null) r.sharedMaterial = teamMat;
            }

            if (refs.RotorDiscRenderer != null && wreck)
            {
                refs.RotorDiscRenderer.enabled = false;
            }

            if (refs.WreckFireRoot != null)
            {
                refs.WreckFireRoot.SetActive(wreck);
            }
            if (!wreck) refs.WreckSinceSec = 0.0;
        }

        public static void UpdateRiders(AirVisualRefs refs, VehicleState v, bool wreck, int hideSeatIndex)
        {
            if (refs == null || refs.RiderSlots.Count == 0 || v == null) return;
            for (int i = 0; i < refs.RiderSlots.Count; i++)
            {
                GameObject go = refs.RiderSlots[i].Root;
                if (go == null) continue;
                bool occupied = !wreck && !string.IsNullOrEmpty(AirUtils.GetOccupant(v, i));
                bool visible = occupied && i != hideSeatIndex;
                if (go.activeSelf != visible) go.SetActive(visible);
            }
        }

        public static void AnimateWreckFire(AirVisualRefs refs, bool wreck, float size, float top, double nowSec)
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
        /// Đầu và cuối vòng đời mỗi cụm mờ dần nên không "nhảy" khi quay về đáy. Bỏ qua khi renderer đã bị pool hiệu ứng tắt.
        /// </summary>
        private static void StepWreckSmoke(AirVisualRefs refs, float size, float top, float burn, float t)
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
                Color c = (i % 3 == 0) ? new Color(0.30f, 0.29f, 0.27f, 0.55f) : new Color(0.10f, 0.10f, 0.10f, 0.75f);
                c.a *= Mathf.Clamp01(u / 0.1f) * Mathf.Clamp01((1f - u) / 0.3f);
                ref ParticleSystem.Particle p = ref arr[i];
                p.position = new Vector3(
                    Mathf.Sin(i * 2.1f + t * 0.3f) * (0.3f + u) * size + drift * 0.6f,
                    top + u * 14f * size,
                    Mathf.Cos(i * 1.7f + t * 0.2f) * (0.3f + u) * size + drift * 0.3f);
                p.velocity = Vector3.zero;
                p.startSize = s * WreckQuadScale;
                p.startColor = c;
                p.rotation = seed * 36f + t * (i % 2 == 0 ? 5f : -5f);
                p.randomSeed = (uint)(i * 7919 + 17);
                p.startLifetime = 1000f;
                p.remainingLifetime = 1000f;
            }
            ps.SetParticles(arr, arr.Length);
        }

        /// <summary>
        /// Hệ hạt billboard một cái cho khói xác: Mat_Fx_SmokeLit (flipbook 4×4 mép mềm, normal map, soft particles), mô phỏng local
        /// theo thân máy bay, tự dựng từng khung (xem <see cref="StepWreckSmoke"/>). Trả về null nếu thiếu vật liệu khói mềm.
        /// </summary>
        private ParticleSystem BuildWreckSmoke(Transform parent, AirVisualRefs refs)
        {
            if (_smokeLitMat == null) return null;
            var go = new GameObject("WreckSmoke");
            go.transform.SetParent(parent, false);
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

        private void BuildDoorGun(Transform parent, string name, V3 mountWeb, AirVisualRefs refs, bool isLeft)
        {
            var mountRoot = new GameObject(name).transform;
            mountRoot.SetParent(parent, false);
            mountRoot.localPosition = AirUtils.WebToUnityLocal(mountWeb.X, mountWeb.Y, mountWeb.Z);

            var yawPivot = new GameObject("YawPivot").transform;
            yawPivot.SetParent(mountRoot, false);
            var pitchPivot = new GameObject("PitchPivot").transform;
            pitchPivot.SetParent(yawPivot, false);

            AddMeshPart("DoorGunMesh", pitchPivot, Vector3.zero, Quaternion.identity, _heliMeshes.DoorGun, _bodyMat, refs.BodyRenderers);

            if (isLeft)
            {
                refs.Gun1YawPivot = yawPivot;
                refs.Gun1PitchPivot = pitchPivot;
            }
            else
            {
                refs.Gun2YawPivot = yawPivot;
                refs.Gun2PitchPivot = pitchPivot;
            }
        }

        private void AddRiderSlot(Transform parent, string name, Vector3 localPos, AirVisualRefs refs)
        {
            EnsureRiderMeshes();
            var riderRoot = new GameObject(name);
            riderRoot.transform.SetParent(parent, false);
            riderRoot.transform.localPosition = localPos;
            Renderer torso = AddMeshPart("Torso", riderRoot.transform, Vector3.zero, Quaternion.identity, _riderTorsoMesh, _bodyMat, null);
            AddMeshPart("Head", riderRoot.transform, Vector3.zero, Quaternion.identity, _riderHeadHelmetMesh, _skinMat, null);
            riderRoot.SetActive(false);
            refs.RiderSlots.Add(new AirVisualRefs.RiderSlot { Root = riderRoot, TorsoRenderer = torso });
        }

        private void EnsureRiderMeshes()
        {
            if (_riderTorsoMesh != null) return;
            var b = new AirMeshBuilder();
            b.AddBeveledBox(new Vector3(0f, 0.31f, 0f), new Vector3(0.46f, 0.58f, 0.28f), 0.04f, Quaternion.identity, AirAtlasRegions.Armor, AirAtlasRegions.Armor);
            b.AddBeveledBox(new Vector3(0f, 0.34f, 0f), new Vector3(0.48f, 0.34f, 0.31f), 0.02f, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear);
            _riderTorsoMesh = b.ToMesh("AirRider_Torso", recalculateTangents: false);
            _ownedAssets.Add(_riderTorsoMesh);

            b.Clear();
            b.AddCylinder(new Vector3(0f, 0.72f, 0f), 0.13f, 0.12f, 0.20f, 10, Quaternion.identity, AirAtlasRegions.Armor, AirAtlasRegions.Armor);
            b.AddCylinder(new Vector3(0f, 0.80f, 0f), 0.155f, 0.12f, 0.13f, 10, Quaternion.identity, AirAtlasRegions.EdgeWear, AirAtlasRegions.EdgeWear);
            _riderHeadHelmetMesh = b.ToMesh("AirRider_Head", recalculateTangents: false);
            _ownedAssets.Add(_riderHeadHelmetMesh);
        }

        private void BuildWreckFire(AirVisualRefs refs, float size, float top)
        {
            var wf = new GameObject("WreckFire");
            wf.transform.SetParent(refs.HullRoot, false);
            refs.WreckFireRoot = wf;

            refs.FlameTongues = new Transform[WreckTongueCount];
            refs.WreckSeeds = new float[WreckPuffCount];
            for (int i = 0; i < WreckPuffCount; i++)
            {
                refs.WreckSeeds[i] = Mathf.Abs(Mathf.Sin(i * 12.9898f + 78.233f)) * 10f;
            }
            refs.SmokePs = BuildWreckSmoke(wf.transform, refs);

            Mesh coneMesh = GetOrCreateConeMesh();
            for (int i = 0; i < WreckTongueCount; i++)
            {
                var go = new GameObject($"Flame_{i}");
                go.transform.SetParent(wf.transform, false);
                float a = (float)i / WreckTongueCount * Mathf.PI * 2f;
                go.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.45f * size, top - 0.1f, Mathf.Sin(a) * 0.45f * size);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = coneMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = (i % 2 == 0) ? _flameMat : _flameCoreMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                refs.FlameTongues[i] = go.transform;
            }

            wf.SetActive(false);
        }

        private static Renderer AddMeshPart(
            string name,
            Transform parent,
            Vector3 localPos,
            Quaternion localRot,
            Mesh mesh,
            Material mat,
            List<Renderer> list)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            list?.Add(mr);
            return mr;
        }

        private Renderer AddBox(string name, Transform parent, Vector3 localPos, Vector3 size, Quaternion localRot, Material mat, List<Renderer> list)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            list?.Add(r);
            return r;
        }

        private Renderer AddCylinder(string name, Transform parent, Vector3 localPos, float radius, float length, Quaternion localRot, Material mat, List<Renderer> list)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            list?.Add(r);
            return r;
        }

        private Material GetTeamMaterial(string team)
        {
            string key = team ?? "";
            if (_teamMaterials.TryGetValue(key, out Material cached) && cached != null) return cached;
            Material mat = AirTextureAtlas.CreateLitMaterial(_litShader, $"AirTeam_{key}", AirUtils.TeamColor(key), 0.35f, 0.12f);
            _ownedAssets.Add(mat);
            _teamMaterials[key] = mat;
            return mat;
        }

        private static void SetMaterial(List<Renderer> list, Material mat)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].sharedMaterial != mat) list[i].sharedMaterial = mat;
            }
        }

        private void EnsureMaterials()
        {
            if (_materialsReady) return;
            _materialsReady = true;
            // Sinh sẵn atlas mô hình chi viện (~0,2 s một lần) lúc nạp, tránh khựng khi UAV/TOW/thùng dù đầu tiên xuất hiện.
            StreakModelAtlas.Ensure();

            _litShader = ShaderLibrary.ResolveLit();
            _unlitShader = ShaderLibrary.ResolveUnlit();

            AirTextureAtlas.MaterialPack pack = AirTextureAtlas.CreateAll(_litShader, _ownedAssets);
            _bodyMat = pack.BodyMat;
            _glassMat = pack.GlassMat;
            _wreckMat = pack.WreckMat;
            _rotorDiscTex = pack.RotorDiscTex;

            _steelMat = CreateLitMaterial("Air_Steel", "#26282a", 0.50f, 0.70f);
            _skinMat = CreateLitMaterial("Air_Skin", "#c9a07a", 0.20f, 0f);


            _smokeLitMat = Resources.Load<Material>(SmokeResourceName);
            _flameMat = CreateUnlitTransparent("Air_Flame", new Color(1f, 0.48f, 0.10f, 0.85f));
            _flameCoreMat = CreateUnlitTransparent("Air_FlameCore", new Color(1f, 0.83f, 0.42f, 0.90f));
        }

        private Material CreateLitMaterial(string name, string hex, float smoothness, float metallic)
        {
            Color c = ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.gray;
            Material mat = AirTextureAtlas.CreateLitMaterial(_litShader, name, c, smoothness, metallic);
            _ownedAssets.Add(mat);
            return mat;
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

            _coneMesh = new Mesh { name = "AirWreckFlameCone" };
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
            _heliMeshes = null;
            _aaMeshes = null;
        }
    }
}
