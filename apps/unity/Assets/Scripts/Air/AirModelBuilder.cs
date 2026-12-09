using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Air;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.Rendering;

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
        public Transform[] SmokePuffs;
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

    public sealed class AirdropVisualRefs
    {
        public GameObject Root;
        public Transform CrateGroup;
        public Transform ChuteGroup;
        public GameObject LinesGroup;
        public BoxCollider CrateCollider;
        public float ChuteOpen = 1f;
        public bool? WasLanded;
    }

    public sealed class UavVisualRefs
    {
        public GameObject Root;
        public GameObject BlinkLight;
        public float Phase;
    }

    /// <summary>
    /// Xây dựng mô hình thủ tục chi tiết (mesh gộp theo vật liệu, vật liệu PBR atlas có cạnh mòn &amp; decal)
    /// cho trực thăng (HeliSpec), ụ AA (AaEmplacementSpec), UAV, thùng chi viện và tên lửa TOW.
    /// Mọi collider phụ trên primitive đều bị xoá, chỉ giữ một BoxCollider đúng kích thước trên layer World.
    /// </summary>
    public sealed class AirModelBuilder : IDisposable
    {
        private const int WreckPuffCount = 11;
        private const int WreckTongueCount = 5;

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
        private Material _uavGreyMat;
        private Material _uavBlinkMat;
        private Material _woodMat;
        private Material _redBandMat;
        private Material _canopyRedMat;
        private Material _canopyWhiteMat;
        private Material _lineMat;
        private Material _towMat;
        private Material _towFlameMat;
        private Material _smokeMat;
        private Material _smokeLightMat;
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

        public UavVisualRefs BuildUav(string id)
        {
            EnsureMaterials();
            var root = new GameObject($"Air_uav_{id}");
            AddCylinder("Body", root.transform, Vector3.zero, 0.28f, 5.0f, Quaternion.Euler(90f, 0f, 0f), _uavGreyMat, null);
            AddBox("Wing", root.transform, new Vector3(0f, 0.15f, 0.20f), new Vector3(9.0f, 0.10f, 0.90f), Quaternion.identity, _uavGreyMat, null);
            AddBox("Tail", root.transform, new Vector3(0f, 0.10f, -2.30f), new Vector3(2.60f, 0.08f, 0.50f), Quaternion.identity, _uavGreyMat, null);
            AddBox("Fin", root.transform, new Vector3(0f, 0.50f, -2.30f), new Vector3(0.08f, 1.00f, 0.50f), Quaternion.identity, _uavGreyMat, null);
            Renderer blink = AddSphere("Beacon", root.transform, new Vector3(0f, -0.40f, 0f), new Vector3(0.32f, 0.32f, 0.32f), Quaternion.identity, _uavBlinkMat, null);
            return new UavVisualRefs
            {
                Root = root,
                BlinkLight = blink.gameObject,
                Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
            };
        }

        public AirdropVisualRefs BuildAirdrop(string id)
        {
            EnsureMaterials();
            var root = new GameObject($"Air_airdrop_{id}");
            if (_worldLayer >= 0) root.layer = _worldLayer;

            BoxCollider col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(1.2f, 1.0f, 1.2f);
            col.center = new Vector3(0f, 0.5f, 0f);
            col.enabled = false;

            var crate = new GameObject("CrateGroup").transform;
            crate.SetParent(root.transform, false);
            crate.localPosition = new Vector3(0f, 0.5f, 0f);
            AddBox("Crate", crate, Vector3.zero, new Vector3(1.2f, 1.0f, 1.2f), Quaternion.identity, _woodMat, null);
            AddBox("EdgeTop", crate, new Vector3(0f, 0.46f, 0f), new Vector3(1.26f, 0.12f, 1.26f), Quaternion.identity, _steelMat, null);
            AddBox("EdgeBot", crate, new Vector3(0f, -0.46f, 0f), new Vector3(1.26f, 0.12f, 1.26f), Quaternion.identity, _steelMat, null);
            AddBox("Band", crate, Vector3.zero, new Vector3(1.22f, 0.22f, 1.22f), Quaternion.identity, _redBandMat, null);

            var chute = new GameObject("ChuteGroup").transform;
            chute.SetParent(root.transform, false);
            chute.localPosition = new Vector3(0f, 7.0f, 0f);
            AddSphere("Canopy", chute, Vector3.zero, new Vector3(6.8f, 2.6f, 6.8f), Quaternion.identity, _canopyRedMat, null);
            AddSphere("CanopyStripe", chute, new Vector3(0f, 0.05f, 0f), new Vector3(6.6f, 2.65f, 6.6f), Quaternion.Euler(0f, 22.5f, 0f), _canopyWhiteMat, null);

            var lines = new GameObject("LinesGroup");
            lines.transform.SetParent(root.transform, false);
            float[,] corners = { { 0.55f, 0.55f, 2.2f, 2.2f }, { -0.55f, 0.55f, -2.2f, 2.2f }, { 0.55f, -0.55f, 2.2f, -2.2f }, { -0.55f, -0.55f, -2.2f, -2.2f } };
            for (int i = 0; i < 4; i++)
            {
                Vector3 a = new Vector3(corners[i, 0], 1.0f, corners[i, 1]);
                Vector3 b = new Vector3(corners[i, 2], 7.0f, corners[i, 3]);
                Vector3 mid = (a + b) * 0.5f;
                Vector3 dir = b - a;
                AddCylinder($"Line_{i}", lines.transform, mid, 0.015f, dir.magnitude, Quaternion.FromToRotation(Vector3.up, dir.normalized), _lineMat, null);
            }

            return new AirdropVisualRefs
            {
                Root = root,
                CrateGroup = crate,
                ChuteGroup = chute,
                LinesGroup = lines,
                CrateCollider = col,
            };
        }

        public GameObject BuildTowMissile(string id)
        {
            EnsureMaterials();
            var root = new GameObject($"Air_tow_{id}");
            AddCylinder("MissileBody", root.transform, Vector3.zero, 0.075f, 1.1f, Quaternion.Euler(90f, 0f, 0f), _towMat, null);
            AddSphere("MissileFlame", root.transform, new Vector3(0f, 0f, -0.6f), new Vector3(0.28f, 0.28f, 0.28f), Quaternion.identity, _towFlameMat, null);
            return root;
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

            if (refs.SmokePuffs != null)
            {
                for (int i = 0; i < refs.SmokePuffs.Length; i++)
                {
                    Transform p = refs.SmokePuffs[i];
                    if (p == null) continue;
                    float seed = refs.WreckSeeds[i];
                    float u = (t * 0.18f + (float)i / refs.SmokePuffs.Length + seed * 0.05f) % 1f;
                    float drift = u * u * 4f;
                    p.localPosition = new Vector3(
                        Mathf.Sin(i * 2.1f + t * 0.3f) * (0.3f + u) * size + drift * 0.6f,
                        top + u * 14f * size,
                        Mathf.Cos(i * 1.7f + t * 0.2f) * (0.3f + u) * size + drift * 0.3f);
                    float s = (0.7f + u * 3.2f) * size * (0.6f + 0.4f * burn);
                    p.localScale = new Vector3(s, s, s);
                }
            }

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

            refs.SmokePuffs = new Transform[WreckPuffCount];
            refs.FlameTongues = new Transform[WreckTongueCount];
            refs.WreckSeeds = new float[WreckPuffCount];

            for (int i = 0; i < WreckPuffCount; i++)
            {
                refs.WreckSeeds[i] = Mathf.Abs(Mathf.Sin(i * 12.9898f + 78.233f)) * 10f;
                Material mat = (i % 3 == 0) ? _smokeLightMat : _smokeMat;
                Renderer r = AddSphere($"Smoke_{i}", wf.transform, new Vector3(0f, top, 0f), Vector3.one * size, Quaternion.identity, mat, null);
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                refs.SmokePuffs[i] = r.transform;
            }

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

        private Renderer AddSphere(string name, Transform parent, Vector3 localPos, Vector3 diameterScale, Quaternion localRot, Material mat, List<Renderer> list)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = diameterScale;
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

            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? _litShader;

            AirTextureAtlas.MaterialPack pack = AirTextureAtlas.CreateAll(_litShader, _ownedAssets);
            _bodyMat = pack.BodyMat;
            _glassMat = pack.GlassMat;
            _wreckMat = pack.WreckMat;
            _rotorDiscTex = pack.RotorDiscTex;

            _steelMat = CreateLitMaterial("Air_Steel", "#26282a", 0.50f, 0.70f);
            _skinMat = CreateLitMaterial("Air_Skin", "#c9a07a", 0.20f, 0f);

            _uavGreyMat = CreateLitMaterial("Air_UavGrey", "#4d555c", 0.40f, 0.30f);
            _uavBlinkMat = CreateUnlitOpaque("Air_UavBlink", new Color(1f, 0.16f, 0.10f, 1f));
            _woodMat = CreateLitMaterial("Air_Wood", "#7a5a32", 0.15f, 0f);
            _redBandMat = CreateLitMaterial("Air_RedBand", "#d8342a", 0.40f, 0.10f);
            _canopyRedMat = CreateLitMaterial("Air_CanopyRed", "#e84a3a", 0.15f, 0f);
            _canopyWhiteMat = CreateLitMaterial("Air_CanopyWhite", "#f2efe6", 0.15f, 0f);
            _lineMat = CreateLitMaterial("Air_Line", "#222222", 0f, 0f);
            _towMat = CreateLitMaterial("Air_Tow", "#5d6650", 0.40f, 0.40f);
            _towFlameMat = CreateUnlitOpaque("Air_TowFlame", new Color(1f, 0.70f, 0.28f, 1f));

            _smokeMat = CreateUnlitTransparent("Air_Smoke", new Color(0.09f, 0.09f, 0.09f, 0.5f));
            _smokeLightMat = CreateUnlitTransparent("Air_SmokeLight", new Color(0.23f, 0.22f, 0.20f, 0.32f));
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

        private Material CreateUnlitOpaque(string name, Color color)
        {
            var mat = new Material(_unlitShader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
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
