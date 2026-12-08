using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Vehicles;
using TenTides.Net.Schema;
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
        public readonly List<Renderer> SandbagRenderers = new List<Renderer>();
        public readonly List<Renderer> SandbagDarkRenderers = new List<Renderer>();
        public readonly List<Renderer> TeamStripeRenderers = new List<Renderer>();

        public GameObject WreckFireRoot;
        public Transform SmokeGroup;
        public Transform FlameGroup;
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

    /// <summary>
    /// Xây dựng mô hình thủ tục cho xe tăng, jeep, thuyền, xuồng RHIB, ổ đại liên và cối 82mm
    /// theo kích thước từ VehicleConst/VehicleGeometry và tạo BoxCollider đúng footprint trên layer World.
    /// </summary>
    public sealed class VehicleModelBuilder : IDisposable
    {
        private const int WreckPuffCount = 11;
        private const int WreckTongueCount = 5;

        private readonly List<UnityEngine.Object> _ownedAssets = new List<UnityEngine.Object>();
        private readonly Dictionary<string, Material> _teamMaterials = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly int _worldLayer;

        private Shader _litShader;
        private Shader _unlitShader;
        private Material _oliveMat;
        private Material _oliveDarkMat;
        private Material _trackMat;
        private Material _wheelMat;
        private Material _tireMat;
        private Material _steelMat;
        private Material _glassMat;
        private Material _greyMat;
        private Material _greyDarkMat;
        private Material _deckMat;
        private Material _tubeMat;
        private Material _sandbagMat;
        private Material _sandbagDarkMat;
        private Material _skinMat;
        private Material _wreckMat;
        private Material _smokeMat;
        private Material _smokeLightMat;
        private Material _flameMat;
        private Material _flameCoreMat;
        private Mesh _coneMesh;
        private bool _materialsReady;
        private bool _disposed;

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
            Material darkMat = wreck ? _wreckMat : GetDarkMaterial(refs.Kind);
            Material steelMat = wreck ? _wreckMat : _steelMat;
            Material sandMat = wreck ? _wreckMat : _sandbagMat;
            Material sandDarkMat = wreck ? _wreckMat : _sandbagDarkMat;
            Material teamMat = GetTeamMaterial(safeTeam);

            SetMaterial(refs.BodyRenderers, bodyMat);
            SetMaterial(refs.DarkRenderers, darkMat);
            SetMaterial(refs.SteelRenderers, steelMat);
            SetMaterial(refs.SandbagRenderers, sandMat);
            SetMaterial(refs.SandbagDarkRenderers, sandDarkMat);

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

        private void BuildTank(VehicleVisualRefs refs)
        {
            Transform parent = refs.HullRoot;
            float[] wheelZs = { -2.4f, -1.45f, -0.5f, 0.5f, 1.45f, 2.4f };

            for (int side = -1; side <= 1; side += 2)
            {
                AddBox("Track", parent, new Vector3(side * 1.35f, 0.48f, 0f), new Vector3(0.72f, 0.95f, 6.2f), Quaternion.identity, _trackMat, null);
                for (int i = 0; i < wheelZs.Length; i++)
                {
                    AddCylinder("Wheel", parent, new Vector3(side * 1.37f, 0.42f, wheelZs[i]), 0.36f, 0.76f, Quaternion.Euler(0f, 0f, 90f), _wheelMat, null);
                }
            }

            AddBox("Hull", parent, new Vector3(0f, 1.1f, -0.1f), new Vector3(2.9f, 0.9f, 5.8f), Quaternion.identity, _oliveMat, refs.BodyRenderers);
            AddBox("Glacis", parent, new Vector3(0f, 1.0f, 2.9f), new Vector3(2.9f, 0.7f, 1.4f), Quaternion.Euler(0.5f * Mathf.Rad2Deg, 0f, 0f), _oliveDarkMat, refs.DarkRenderers);

            var turret = new GameObject("TurretPivot").transform;
            turret.SetParent(parent, false);
            turret.localPosition = new Vector3(0f, 1.55f, -0.3f);
            refs.TurretPivot = turret;

            AddBox("TurretBody", turret, new Vector3(0f, 0.36f, 0f), new Vector3(2.1f, 0.72f, 2.7f), Quaternion.identity, _oliveMat, refs.BodyRenderers);
            AddBox("TurretTop", turret, new Vector3(0f, 0.8f, -0.15f), new Vector3(1.7f, 0.2f, 2.1f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
            AddCylinder("Hatch", turret, VehicleUtils.WebToUnityLocal(0.45, 0.93, -0.5), 0.34f, 0.14f, Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
            AddBox("TeamStripe", turret, new Vector3(0f, 0.3f, -0.4f), new Vector3(2.14f, 0.14f, 1.2f), Quaternion.identity, _oliveMat, refs.TeamStripeRenderers);

            var gun = new GameObject("GunPivot").transform;
            gun.SetParent(turret, false);
            gun.localPosition = new Vector3(0f, (float)TankSpec.GunY - 1.55f, 1.2f);
            refs.GunPivot = gun;

            AddBox("Mantlet", gun, Vector3.zero, new Vector3(0.8f, 0.5f, 0.5f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);

            var recoil = new GameObject("RecoilGroup").transform;
            recoil.SetParent(gun, false);
            refs.RecoilGroup = recoil;

            float barrelLen = (float)TankSpec.Barrel;
            AddCylinder("Barrel", recoil, new Vector3(0f, 0f, barrelLen * 0.5f), 0.11f, barrelLen, Quaternion.Euler(90f, 0f, 0f), _oliveDarkMat, refs.DarkRenderers);
            AddCylinder("MuzzleBrake", recoil, new Vector3(0f, 0f, barrelLen - 0.15f), 0.16f, 0.35f, Quaternion.Euler(90f, 0f, 0f), _oliveDarkMat, refs.DarkRenderers);
        }

        private void BuildJeep(VehicleVisualRefs refs)
        {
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
                AddCylinder("Tire", wp, Vector3.zero, 0.45f, 0.34f, Quaternion.Euler(0f, 0f, 90f), _tireMat, null);
                AddCylinder("Hub", wp, Vector3.zero, 0.2f, 0.36f, Quaternion.Euler(0f, 0f, 90f), _oliveDarkMat, refs.DarkRenderers);
            }

            AddBox("Chassis", parent, new Vector3(0f, 0.8f, 0f), new Vector3(2.0f, 0.5f, 4.5f), Quaternion.identity, _oliveMat, refs.BodyRenderers);
            AddBox("Hood", parent, new Vector3(0f, 1.24f, 1.45f), new Vector3(1.9f, 0.38f, 1.45f), Quaternion.identity, _oliveMat, refs.BodyRenderers);
            AddBox("WindshieldFrame", parent, new Vector3(0f, 1.36f, 0.72f), new Vector3(1.9f, 0.62f, 0.12f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
            AddBox("WindshieldGlass", parent, new Vector3(0f, 1.42f, 0.73f), new Vector3(1.5f, 0.16f, 0.13f), Quaternion.identity, _glassMat, null);

            for (int side = -1; side <= 1; side += 2)
            {
                AddBox("Door", parent, new Vector3(side * 0.98f, 1.28f, 0.05f), new Vector3(0.08f, 0.55f, 1.35f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
                AddBox("BedSide", parent, new Vector3(side * 0.98f, 1.3f, -1.3f), new Vector3(0.08f, 0.5f, 1.95f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
                AddBox("RollPost", parent, new Vector3(side * 0.9f, 1.75f, -0.35f), new Vector3(0.08f, 0.7f, 0.08f), Quaternion.identity, _steelMat, refs.SteelRenderers);
            }

            AddBox("RollBar", parent, new Vector3(0f, 2.08f, -0.35f), new Vector3(1.9f, 0.08f, 0.08f), Quaternion.identity, _steelMat, refs.SteelRenderers);
            AddBox("Tailgate", parent, new Vector3(0f, 1.3f, -2.25f), new Vector3(1.9f, 0.5f, 0.08f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
            AddBox("Bumper", parent, new Vector3(0f, 0.72f, 2.3f), new Vector3(2.05f, 0.22f, 0.22f), Quaternion.identity, _steelMat, refs.SteelRenderers);
            AddBox("TeamStripe", parent, new Vector3(0f, 1.44f, 1.45f), new Vector3(1.0f, 0.02f, 0.4f), Quaternion.identity, _oliveMat, refs.TeamStripeRenderers);

            V3 mount = VehicleGeometry.SeatsOf("jeep").Mount;
            BuildMountedGun(refs, parent, mount, (float)mount.Y - 1.05f);
        }

        private void BuildBoat(VehicleVisualRefs refs)
        {
            Transform parent = refs.HullRoot;
            AddBox("Hull", parent, new Vector3(0f, 0.15f, -0.4f), new Vector3(2.6f, 0.95f, 6.6f), Quaternion.identity, _greyMat, refs.BodyRenderers);
            AddBox("Bow", parent, new Vector3(0f, 0.15f, 2.9f), new Vector3(1.76f, 0.95f, 2.51f), Quaternion.Euler(0f, 45f, 0f), _greyMat, refs.BodyRenderers);
            AddBox("Deck", parent, new Vector3(0f, 0.65f, -0.3f), new Vector3(2.42f, 0.08f, 6.4f), Quaternion.identity, _deckMat, null);

            for (int side = -1; side <= 1; side += 2)
            {
                AddBox("Rail", parent, new Vector3(side * 1.26f, 0.82f, -0.6f), new Vector3(0.1f, 0.32f, 6.0f), Quaternion.identity, _greyDarkMat, refs.DarkRenderers);
                AddBox("Motor", parent, new Vector3(side * 0.5f, 0.25f, -3.85f), new Vector3(0.36f, 1.0f, 0.42f), Quaternion.identity, _steelMat, refs.SteelRenderers);
                AddBox("TeamStripe", parent, new Vector3(side * 0.64f, 1.15f, -1.8f), new Vector3(0.02f, 0.28f, 0.9f), Quaternion.identity, _greyMat, refs.TeamStripeRenderers);
            }

            AddBox("Cabin", parent, new Vector3(0f, 1.15f, -1.8f), new Vector3(1.25f, 0.95f, 1.05f), Quaternion.identity, _greyDarkMat, refs.DarkRenderers);
            AddBox("Windshield", parent, new Vector3(0f, 1.78f, -1.32f), new Vector3(1.3f, 0.42f, 0.06f), Quaternion.Euler(-0.5f * Mathf.Rad2Deg, 0f, 0f), _glassMat, null);

            V3 mount = VehicleGeometry.SeatsOf("boat").Mount;
            BuildMountedGun(refs, parent, mount, (float)mount.Y - 0.7f);
        }

        private void BuildRhib(VehicleVisualRefs refs)
        {
            Transform parent = refs.HullRoot;
            AddBox("Hull", parent, new Vector3(0f, 0.05f, -0.1f), new Vector3(1.7f, 0.5f, 6.2f), Quaternion.identity, _greyDarkMat, refs.DarkRenderers);
            AddBox("Deck", parent, new Vector3(0f, 0.36f, -0.3f), new Vector3(1.6f, 0.06f, 5.4f), Quaternion.identity, _deckMat, null);

            for (int side = -1; side <= 1; side += 2)
            {
                AddCylinder("SideTube", parent, new Vector3(side * 0.95f, 0.42f, -0.4f), 0.36f, 5.6f, Quaternion.Euler(90f, 0f, 0f), _tubeMat, refs.BodyRenderers);
                AddSphere("BowTube", parent, new Vector3(side * 0.62f, 0.48f, 2.55f), new Vector3(0.72f, 0.72f, 1.15f), _tubeMat, refs.BodyRenderers);
                AddBox("TeamStripe", parent, new Vector3(side * 1.32f, 0.5f, 0.4f), new Vector3(0.02f, 0.18f, 1.2f), Quaternion.identity, _tubeMat, refs.TeamStripeRenderers);
            }

            AddBox("Console", parent, new Vector3(0f, 0.8f, -1.05f), new Vector3(0.8f, 0.85f, 0.65f), Quaternion.identity, _greyDarkMat, refs.DarkRenderers);
            AddBox("Windshield", parent, new Vector3(0f, 1.36f, -0.78f), new Vector3(0.85f, 0.32f, 0.05f), Quaternion.Euler(-0.45f * Mathf.Rad2Deg, 0f, 0f), _glassMat, null);
            AddBox("Motor", parent, new Vector3(0f, 0.35f, -3.35f), new Vector3(0.42f, 1.0f, 0.5f), Quaternion.identity, _steelMat, refs.SteelRenderers);

            V3 mount = VehicleGeometry.SeatsOf("rhib").Mount;
            BuildMountedGun(refs, parent, mount, (float)mount.Y - 0.4f);
        }

        private void BuildMountedGun(VehicleVisualRefs refs, Transform parent, V3 mount, float pedestalHeight)
        {
            Vector3 mPos = VehicleUtils.WebToUnityLocal(mount.X, mount.Y, mount.Z);
            if (pedestalHeight > 0.05f)
            {
                AddCylinder("Pedestal", parent, new Vector3(mPos.x, mPos.y - pedestalHeight * 0.5f, mPos.z), 0.085f, pedestalHeight, Quaternion.identity, _steelMat, refs.SteelRenderers);
            }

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

            float barrelLen = (float)MountSpec.Barrel;
            AddBox("GunBody", recoil, new Vector3(0f, 0f, 0.1f), new Vector3(0.2f, 0.22f, 0.62f), Quaternion.identity, _steelMat, refs.SteelRenderers);
            AddCylinder("GunBarrel", recoil, new Vector3(0f, 0f, barrelLen * 0.5f), 0.048f, barrelLen, Quaternion.Euler(90f, 0f, 0f), _steelMat, refs.SteelRenderers);
            AddBox("GunShield", recoil, new Vector3(0f, 0.05f, 0.42f), new Vector3(0.8f, 0.5f, 0.04f), Quaternion.identity, _oliveDarkMat, refs.DarkRenderers);
        }

        private void BuildHmgNest(VehicleVisualRefs refs)
        {
            Transform parent = refs.HullRoot;
            BuildSandbags(refs, parent, 1.2f, 3, 1.1f, front: 1);

            V3 m = NestSpec.Mount;
            Vector3 mPos = VehicleUtils.WebToUnityLocal(m.X, m.Y, m.Z);
            float legLen = (float)m.Y - 0.05f;
            for (int i = 0; i < 3; i++)
            {
                float a = i * (Mathf.PI * 2f / 3f);
                var legPivot = new GameObject($"TripodLeg_{i}").transform;
                legPivot.SetParent(parent, false);
                legPivot.localPosition = new Vector3(mPos.x, mPos.y - 0.1f, mPos.z);
                legPivot.localRotation = Quaternion.Euler(Mathf.Cos(a) * 0.45f * Mathf.Rad2Deg, 0f, Mathf.Sin(a) * 0.45f * Mathf.Rad2Deg);
                AddCylinder("Leg", legPivot, new Vector3(0f, -legLen * 0.5f, 0f), 0.028f, legLen, Quaternion.identity, _steelMat, refs.SteelRenderers);
            }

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

            float barrelLen = (float)MountSpec.Barrel;
            AddBox("Receiver", recoil, new Vector3(0f, 0.02f, 0.05f), new Vector3(0.18f, 0.2f, 0.55f), Quaternion.identity, _steelMat, refs.SteelRenderers);
            AddCylinder("Jacket", recoil, new Vector3(0f, 0f, 0.45f), 0.065f, 0.5f, Quaternion.Euler(90f, 0f, 0f), _steelMat, refs.SteelRenderers);
            AddCylinder("Barrel", recoil, new Vector3(0f, 0f, barrelLen * 0.5f), 0.045f, barrelLen, Quaternion.Euler(90f, 0f, 0f), _steelMat, refs.SteelRenderers);
            AddBox("AmmoBox", recoil, VehicleUtils.WebToUnityLocal(-0.17, -0.02, 0.05), new Vector3(0.16f, 0.16f, 0.26f), Quaternion.identity, _oliveMat, refs.BodyRenderers);
            AddBox("Shield", recoil, new Vector3(0f, 0.06f, 0.42f), new Vector3(0.62f, 0.42f, 0.03f), Quaternion.identity, _oliveMat, refs.BodyRenderers);
            AddBox("Grip", recoil, new Vector3(0f, -0.05f, -0.28f), new Vector3(0.05f, 0.14f, 0.05f), Quaternion.identity, _steelMat, refs.SteelRenderers);
        }

        private void BuildMortar(VehicleVisualRefs refs)
        {
            Transform parent = refs.HullRoot;
            BuildSandbags(refs, parent, 1.05f, 2, 2.2f, front: 0);

            AddBox("AmmoCrate", parent, VehicleUtils.WebToUnityLocal(0.75, 0.13, -0.55), new Vector3(0.5f, 0.26f, 0.34f), Quaternion.Euler(0f, -0.4f * Mathf.Rad2Deg, 0f), _oliveMat, refs.BodyRenderers);
            AddCylinder("BasePlate", parent, new Vector3(0f, 0.03f, 0f), 0.36f, 0.06f, Quaternion.identity, _steelMat, refs.SteelRenderers);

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

            float tubeLen = (float)MortarSpec.Tube;
            AddCylinder("Tube", recoil, new Vector3(0f, 0f, tubeLen * 0.5f), 0.052f, tubeLen, Quaternion.Euler(90f, 0f, 0f), _steelMat, refs.SteelRenderers);
            AddCylinder("Muzzle", recoil, new Vector3(0f, 0f, tubeLen), 0.063f, 0.08f, Quaternion.Euler(90f, 0f, 0f), _steelMat, refs.SteelRenderers);

            var bipod = new GameObject("BipodPivot").transform;
            bipod.SetParent(pitch, false);
            bipod.localPosition = new Vector3(0f, 0f, tubeLen * 0.62f);
            refs.BipodPivot = bipod;

            var legL = new GameObject("BipodL").transform;
            legL.SetParent(bipod, false);
            legL.localPosition = new Vector3(0.02f, 0f, 0f);
            legL.localRotation = Quaternion.Euler(0f, 0f, 0.32f * Mathf.Rad2Deg);
            AddCylinder("LegMesh", legL, new Vector3(0f, -0.5f, 0f), 0.021f, 1f, Quaternion.identity, _steelMat, refs.SteelRenderers);

            var legR = new GameObject("BipodR").transform;
            legR.SetParent(bipod, false);
            legR.localPosition = new Vector3(-0.02f, 0f, 0f);
            legR.localRotation = Quaternion.Euler(0f, 0f, -0.32f * Mathf.Rad2Deg);
            AddCylinder("LegMesh", legR, new Vector3(0f, -0.5f, 0f), 0.021f, 1f, Quaternion.identity, _steelMat, refs.SteelRenderers);
        }

        private void BuildSandbags(VehicleVisualRefs refs, Transform parent, float r, int rows, float gap, int front)
        {
            for (int row = 0; row < rows; row++)
            {
                int n = Mathf.Max(6, Mathf.RoundToInt(Mathf.PI * 2f * r / 0.74f));
                for (int k = 0; k < n; k++)
                {
                    float a = ((k + (row % 2) * 0.5f) / n) * Mathf.PI * 2f;
                    if (Mathf.Abs(Mathf.Atan2(Mathf.Sin(a - Mathf.PI), Mathf.Cos(a - Mathf.PI))) < gap * 0.5f)
                    {
                        continue;
                    }
                    if (row >= rows - front && Mathf.Cos(a) < 0.3f)
                    {
                        continue;
                    }

                    bool dark = (k + row) % 3 == 0;
                    Vector3 pos = VehicleUtils.WebToUnityLocal(Mathf.Sin(a) * r, 0.18f + row * 0.33f, Mathf.Cos(a) * r);
                    Quaternion rot = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                    AddBox(
                        $"Sandbag_{row}_{k}",
                        parent,
                        pos,
                        new Vector3(0.78f, 0.36f, 0.44f),
                        rot,
                        dark ? _sandbagDarkMat : _sandbagMat,
                        dark ? refs.SandbagDarkRenderers : refs.SandbagRenderers);
                }
            }
        }

        private void BuildRiders(VehicleVisualRefs refs, string kind)
        {
            V3[] seats = VehicleGeometry.SeatsOf(kind).Seats;
            for (int i = 0; i < seats.Length; i++)
            {
                var slotGo = new GameObject($"Rider_{i}");
                slotGo.transform.SetParent(refs.HullRoot, false);
                slotGo.transform.localPosition = VehicleUtils.WebToUnityLocal(seats[i].X, seats[i].Y - 0.35, seats[i].Z);
                slotGo.SetActive(false);

                Renderer torso = AddBox("Torso", slotGo.transform, new Vector3(0f, 0.3f, 0f), new Vector3(0.46f, 0.62f, 0.3f), Quaternion.identity, _oliveMat, null);
                AddSphere("Head", slotGo.transform, new Vector3(0f, 0.76f, 0f), new Vector3(0.28f, 0.28f, 0.28f), _skinMat, null);

                refs.RiderSlots.Add(new VehicleVisualRefs.RiderSlot
                {
                    Root = slotGo,
                    TorsoRenderer = torso,
                });
            }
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
            refs.SmokePuffs = new Transform[WreckPuffCount];
            for (int i = 0; i < WreckPuffCount; i++)
            {
                var puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                puff.name = $"Smoke_{i}";
                DestroyCollider(puff.GetComponent<Collider>());
                puff.transform.SetParent(smokeGroup, false);
                var mr = puff.GetComponent<MeshRenderer>();
                mr.sharedMaterial = i % 3 == 2 ? _smokeLightMat : _smokeMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                refs.SmokePuffs[i] = puff.transform;
            }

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

        private Renderer AddBox(string name, Transform parent, Vector3 localPos, Vector3 size, Quaternion localRot, Material mat, List<Renderer> bucket)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = size;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            bucket?.Add(mr);
            return mr;
        }

        private Renderer AddCylinder(string name, Transform parent, Vector3 localPos, float radius, float length, Quaternion localRot, Material mat, List<Renderer> bucket)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            // Unity primitive cylinder height = 2, radius = 0.5.
            go.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            bucket?.Add(mr);
            return mr;
        }

        private Renderer AddSphere(string name, Transform parent, Vector3 localPos, Vector3 diameterScale, Material mat, List<Renderer> bucket)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            DestroyCollider(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = diameterScale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            bucket?.Add(mr);
            return mr;
        }

        private Material GetBodyMaterial(string kind)
        {
            switch (kind)
            {
                case "boat": return _greyMat;
                case "rhib": return _tubeMat;
                case "hmg_nest":
                case "mortar": return _oliveMat;
                default: return _oliveMat;
            }
        }

        private Material GetDarkMaterial(string kind)
        {
            switch (kind)
            {
                case "boat":
                case "rhib": return _greyDarkMat;
                default: return _oliveDarkMat;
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
            Material mat = CreateLitMaterial($"Team_{key}", c, 0.4f, 0.1f);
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

            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? _litShader;

            _oliveMat = CreateLitMaterial("Veh_Olive", "#56603f", 0.16f, 0.06f);
            _oliveDarkMat = CreateLitMaterial("Veh_OliveDark", "#3f4730", 0.12f, 0.05f);
            _trackMat = CreateLitMaterial("Veh_Track", "#1d1d1b", 0.05f, 0f);
            _wheelMat = CreateLitMaterial("Veh_Wheel", "#2e3226", 0.14f, 0.1f);
            _tireMat = CreateLitMaterial("Veh_Tire", "#191919", 0.05f, 0f);
            _steelMat = CreateLitMaterial("Veh_Steel", "#2b2d2b", 0.45f, 0.6f);
            _glassMat = CreateLitMaterial("Veh_Glass", "#1d2a33", 0.8f, 0.5f);
            _greyMat = CreateLitMaterial("Veh_Grey", "#6f777b", 0.22f, 0.08f);
            _greyDarkMat = CreateLitMaterial("Veh_GreyDark", "#454b4f", 0.20f, 0.08f);
            _deckMat = CreateLitMaterial("Veh_Deck", "#8b8a7c", 0.10f, 0f);
            _tubeMat = CreateLitMaterial("Veh_Tube", "#2c2f30", 0.15f, 0.05f);
            _sandbagMat = CreateLitMaterial("Veh_Sandbag", "#a8996f", 0f, 0f);
            _sandbagDarkMat = CreateLitMaterial("Veh_SandbagDark", "#8c7f5a", 0f, 0f);
            _skinMat = CreateLitMaterial("Veh_Skin", "#c9a07a", 0.2f, 0f);
            _wreckMat = CreateLitMaterial("Veh_Wreck", "#1c1a18", 0f, 0f);

            _smokeMat = CreateUnlitTransparent("Veh_Smoke", new Color(0.09f, 0.09f, 0.09f, 0.5f));
            _smokeLightMat = CreateUnlitTransparent("Veh_SmokeLight", new Color(0.23f, 0.22f, 0.20f, 0.32f));
            _flameMat = CreateUnlitTransparent("Veh_Flame", new Color(1f, 0.48f, 0.10f, 0.85f));
            _flameCoreMat = CreateUnlitTransparent("Veh_FlameCore", new Color(1f, 0.83f, 0.42f, 0.90f));
        }

        private Material CreateLitMaterial(string name, string hex, float smoothness, float metallic)
        {
            Color c = ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.gray;
            return CreateLitMaterial(name, c, smoothness, metallic);
        }

        private Material CreateLitMaterial(string name, Color color, float smoothness, float metallic)
        {
            var mat = new Material(_litShader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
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
            verts[0] = new Vector3(0f, height, 0f); // tip
            verts[1] = Vector3.zero;                // base center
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
        }
    }
}
