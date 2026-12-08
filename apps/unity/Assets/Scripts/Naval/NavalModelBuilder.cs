using System;
using System.Collections.Generic;
using TenTides.Core;
using TenTides.Core.Naval;
using TenTides.Net.Schema;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.NavalView
{
    public sealed class ShipMountVisual
    {
        public ShipPart Part;
        public Transform YawPivot;
        public Transform BarrelsPivot;
        public float BaseBarrelsZ;
        public readonly List<Renderer> Renderers = new List<Renderer>();
        public readonly List<Material> OriginalMaterials = new List<Material>();
    }

    public sealed class NavalShipVisuals
    {
        public string ShipId;
        public string ClassId;
        public ShipClass ClassSpec;
        public GameObject Root;
        public Transform HullRoot;
        public Transform DeckCollidersRoot;
        public readonly List<BoxCollider> DeckColliders = new List<BoxCollider>();
        public readonly List<ShipMountVisual> Mounts = new List<ShipMountVisual>();
        public readonly Dictionary<string, List<(Renderer renderer, Material originalMat)>> PartRenderers =
            new Dictionary<string, List<(Renderer, Material)>>(StringComparer.Ordinal);
        public readonly List<UnityEngine.Object> OwnedAssets = new List<UnityEngine.Object>();

        public string LastBrokenKey = "";
        public string LastTeam = "__unset__";
        public ushort LastShots;
        public bool InitializedShots;
        public float RecoilKick;

        public void Dispose()
        {
            if (Root != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(Root);
                else UnityEngine.Object.DestroyImmediate(Root);
                Root = null;
            }
            for (int i = OwnedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = OwnedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                    else UnityEngine.Object.DestroyImmediate(obj);
                }
            }
            OwnedAssets.Clear();
            DeckColliders.Clear();
            Mounts.Clear();
            PartRenderers.Clear();
        }
    }

    /// <summary>
    /// Dựng mô hình thủ tục cho 5 lớp chiến hạm (battleship, destroyer, cruiser, carrier, submarine)
    /// đúng kích thước NavalShips / shipModel.ts, gộp mesh theo (vật liệu, bộ phận) và sinh toàn bộ
    /// BoxCollider đi lại trên boong ở layer World.
    /// </summary>
    public sealed class NavalModelBuilder : IDisposable
    {
        private readonly List<UnityEngine.Object> _sharedAssets = new List<UnityEngine.Object>();
        private readonly Dictionary<string, Material> _sharedMats = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly Dictionary<string, Material> _teamMats = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly Dictionary<string, Material> _hullLoftMats = new Dictionary<string, Material>(StringComparer.Ordinal);
        private readonly int _worldLayer;

        private Shader _litShader;
        private Shader _unlitShader;
        private Material _burntMat;
        private Material _turretMat;
        private Material _stationRingMat;
        private Texture2D _woodDeckTex;
        private Texture2D _steelDeckTex;
        private bool _initialized;
        private bool _disposed;

        private static readonly Color HullRed = Hex("#7b2a22");
        private static readonly Color HullBoot = Hex("#141516");
        private static readonly Color HullGrey = Hex("#5d646c");
        private static readonly Color HullSub = Hex("#26292c");

        public NavalModelBuilder()
        {
            _worldLayer = LayerMask.NameToLayer("World");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = _sharedAssets.Count - 1; i >= 0; i--)
            {
                UnityEngine.Object obj = _sharedAssets[i];
                if (obj != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
                    else UnityEngine.Object.DestroyImmediate(obj);
                }
            }
            _sharedAssets.Clear();
            _sharedMats.Clear();
            _teamMats.Clear();
            _hullLoftMats.Clear();
        }

        public NavalShipVisuals BuildShip(string id, string clsId, string team)
        {
            EnsureMaterials();
            string normCls = NavalUtils.NormalizeShipClass(clsId);
            ShipClass cls = NavalShips.Get(normCls);
            string safeTeam = string.IsNullOrEmpty(team) ? id : team;

            var root = new GameObject($"Ship_{normCls}_{id}");
            var hullRoot = new GameObject("HullRoot");
            hullRoot.transform.SetParent(root.transform, false);

            var collidersGo = new GameObject("DeckColliders");
            collidersGo.transform.SetParent(root.transform, false);
            if (_worldLayer >= 0) collidersGo.layer = _worldLayer;

            var vis = new NavalShipVisuals
            {
                ShipId = id,
                ClassId = normCls,
                ClassSpec = cls,
                Root = root,
                HullRoot = hullRoot.transform,
                DeckCollidersRoot = collidersGo.transform,
                LastTeam = safeTeam,
            };

            // 1. Vỏ + boong + thượng tầng + chi tiết gộp theo (mat, part).
            var bucket = new MeshBucket();
            BuildHullLoft(cls, bucket);
            string deckMatKey = cls.Hull.Deck >= 6 && cls.Id == "battleship" ? "wood" : "deck";
            BuildDeckSurface(cls, deckMatKey, bucket);

            foreach (ShipBox b in cls.Boxes)
            {
                if (b.Hidden) continue;
                if (b.Mat == "rail")
                {
                    AppendRailing(b, bucket);
                    continue;
                }
                if (NavalGeometry.Truthy(b.Pitch))
                {
                    AppendStaircase(b, bucket);
                    continue;
                }
                if (b.Mat == "accent" && !b.Solid)
                {
                    AppendBox(bucket, "dark", b.Part, b.X, b.Y, b.Z, b.W, b.H, b.D);
                    foreach (double s in new[] { -1.0, 1.0 })
                    {
                        AppendBox(bucket, "marking", b.Part, b.X + s * b.W * 0.5, b.Y, b.Z, 0.12, b.H + 0.01, b.D);
                    }
                    continue;
                }
                AppendBox(bucket, string.IsNullOrEmpty(b.Mat) ? "steel" : b.Mat, b.Part, b.X, b.Y, b.Z, b.W, b.H, b.D);
            }

            foreach (ShipDecor d in cls.Decor)
            {
                AppendDecor(d, bucket);
            }

            if (cls.Id == "carrier")
            {
                AppendCarrierFlightMarkings(cls, bucket);
            }

            List<BucketPart> parts = bucket.Build();
            Material loftMat = GetHullLoftMaterial(safeTeam);
            Material teamMat = GetTeamMaterial(safeTeam);

            for (int i = 0; i < parts.Count; i++)
            {
                BucketPart bp = parts[i];
                bp.Mesh.name = $"Ship_{normCls}_{bp.Mat}_{bp.Part}";
                vis.OwnedAssets.Add(bp.Mesh);

                var go = new GameObject(string.IsNullOrEmpty(bp.Part) ? $"Part_{bp.Mat}" : $"Part_{bp.Part}_{bp.Mat}");
                go.transform.SetParent(hullRoot.transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = bp.Mesh;
                var mr = go.AddComponent<MeshRenderer>();

                Material mat = bp.Mat == "loft" ? loftMat
                    : bp.Mat == "team" ? teamMat
                    : GetMaterial(bp.Mat);
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = bp.Mat == "marking" ? ShadowCastingMode.Off : ShadowCastingMode.On;

                if (!string.IsNullOrEmpty(bp.Part))
                {
                    RegisterPartRenderer(vis, bp.Part, mr, mat);
                }
            }

            // 2. Hộp va chạm trên layer World cho mọi khối Solid (bao gồm cầu thang dốc).
            BuildDeckColliders(cls, collidersGo, vis);

            // 3. Vòng sáng đánh dấu vị trí điều khiển trên boong.
            BuildStationMarkers(cls, hullRoot.transform, vis);

            // 4. Các ụ vũ khí (tháp pháo chính, ụ phòng không, bệ ngư lôi) xoay được theo hướng ngắm.
            BuildWeaponMounts(cls, hullRoot.transform, teamMat, vis);

            return vis;
        }

        public void ApplyDamagedParts(NavalShipVisuals vis, ShipState state)
        {
            if (vis == null || state == null) return;

            var sb = new System.Text.StringBuilder(64);
            if (state.parts != null)
            {
                foreach (KeyValuePair<string, byte> kv in state.parts)
                {
                    if (kv.Value == 0)
                    {
                        if (sb.Length > 0) sb.Append(',');
                        sb.Append(kv.Key);
                    }
                }
            }
            string key = sb.ToString();
            if (string.Equals(key, vis.LastBrokenKey, StringComparison.Ordinal)) return;
            vis.LastBrokenKey = key;

            var dead = new HashSet<string>(StringComparer.Ordinal);
            if (key.Length > 0)
            {
                foreach (string s in key.Split(',')) dead.Add(s);
            }

            foreach (var kv in vis.PartRenderers)
            {
                bool isDead = dead.Contains(kv.Key);
                List<(Renderer renderer, Material originalMat)> list = kv.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].renderer != null)
                    {
                        list[i].renderer.sharedMaterial = isDead ? _burntMat : list[i].originalMat;
                    }
                }
            }
        }

        private static void RegisterPartRenderer(NavalShipVisuals vis, string partId, Renderer r, Material originalMat)
        {
            if (!vis.PartRenderers.TryGetValue(partId, out var list))
            {
                list = new List<(Renderer, Material)>();
                vis.PartRenderers[partId] = list;
            }
            list.Add((r, originalMat));
        }

        // ------------------------------------------------------------------ Colliders & Stations

        private void BuildDeckColliders(ShipClass cls, GameObject collidersGo, NavalShipVisuals vis)
        {
            foreach (ShipBox b in cls.Boxes)
            {
                if (!b.Solid) continue;

                if (NavalGeometry.Truthy(b.Pitch))
                {
                    var stairGo = new GameObject("StairCollider");
                    stairGo.transform.SetParent(collidersGo.transform, false);
                    if (_worldLayer >= 0) stairGo.layer = _worldLayer;
                    stairGo.transform.localPosition = NavalUtils.WebToUnityPos(b.X, b.Y, b.Z);
                    stairGo.transform.localRotation = Quaternion.Euler((float)(b.Pitch.Value * Mathf.Rad2Deg), 0f, 0f);
                    var sc = stairGo.AddComponent<BoxCollider>();
                    sc.size = new Vector3((float)b.W, (float)b.H, (float)b.D);
                    vis.DeckColliders.Add(sc);
                }
                else
                {
                    var bc = collidersGo.AddComponent<BoxCollider>();
                    bc.center = NavalUtils.WebToUnityPos(b.X, b.Y, b.Z);
                    bc.size = new Vector3((float)b.W, (float)b.H, (float)b.D);
                    vis.DeckColliders.Add(bc);
                }
            }
        }

        private void BuildStationMarkers(ShipClass cls, Transform parent, NavalShipVisuals vis)
        {
            if (cls.Roles == null || cls.Roles.Length == 0) return;
            var mb = new MeshBuilder();
            foreach (ShipRole r in cls.Roles)
            {
                AppendRing(mb, r.Station.X, r.Station.Y + 0.06, r.Station.Z, 0.75, 0.95, 24);
            }
            Mesh ringMesh = mb.ToMesh("StationMarkers");
            vis.OwnedAssets.Add(ringMesh);

            var go = new GameObject("StationMarkers");
            go.transform.SetParent(parent, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = ringMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _stationRingMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        // ------------------------------------------------------------------ Weapon Mounts

        private struct TurretShape
        {
            public double W, H, D, Slope, R0, R1, Spread, Axis;
            public string Kind; // "turret", "aa", "tubes"
        }

        private static bool TryGetMountShape(string weapon, out TurretShape shape)
        {
            switch (weapon)
            {
                case "bbGun":
                    shape = new TurretShape { W = 10.5, H = 3.6, D = 12.5, Slope = 2.6, R0 = 0.55, R1 = 0.36, Spread = 2.7, Axis = 0.42, Kind = "turret" };
                    return true;
                case "ddGun":
                    shape = new TurretShape { W = 4.2, H = 2.5, D = 5.4, Slope = 1.1, R0 = 0.22, R1 = 0.15, Spread = 1.05, Axis = 0.42, Kind = "turret" };
                    return true;
                case "aa":
                    shape = new TurretShape { W = 2.6, H = 1.0, D = 2.4, Slope = 0, R0 = 0.09, R1 = 0.07, Spread = 0.42, Axis = 0.85, Kind = "aa" };
                    return true;
                case "torpedo":
                case "gtorpedo":
                    shape = new TurretShape { W = 2.4, H = 0.35, D = 2.4, Slope = 0, R0 = 0.3, R1 = 0.3, Spread = 0.68, Axis = 0.6, Kind = "tubes" };
                    return true;
                default:
                    shape = default;
                    return false;
            }
        }

        private void BuildWeaponMounts(ShipClass cls, Transform parent, Material teamMat, NavalShipVisuals vis)
        {
            Material darkMat = GetMaterial("dark");
            foreach (ShipPart p in cls.Parts)
            {
                if (p.Mount == null) continue;
                ShipMount m = p.Mount;
                if (m.Pivot.Y < 0 || !TryGetMountShape(m.Weapon, out TurretShape shape))
                {
                    continue;
                }

                var yawGo = new GameObject($"Mount_{p.Id}");
                yawGo.transform.SetParent(parent, false);
                yawGo.transform.localPosition = NavalUtils.WebToUnityPos(m.Pivot);
                yawGo.transform.localRotation = NavalUtils.WebToUnityRot(m.Rest);

                // Body mesh
                var bodyMb = new MeshBuilder();
                if (shape.Kind == "turret")
                {
                    AppendSlopedBox(bodyMb, 0, shape.H * 0.5, -shape.D * 0.12, shape.W, shape.H, shape.D, shape.Slope, shape.Slope * 0.2);
                    if (m.Weapon == "bbGun")
                    {
                        AppendBox(bodyMb, 0, shape.H * 0.62, -shape.D * 0.38, shape.W + 3.6, 0.9, 1.1);
                        foreach (double sx in new[] { -2.6, 2.6 })
                        {
                            AppendCylinder(bodyMb, sx, shape.H + 0.3, -shape.D * 0.15, 0.6, 0.7, 0.6, 10);
                        }
                    }
                }
                else if (shape.Kind == "aa")
                {
                    AppendCylinder(bodyMb, 0, 0.18, 0, shape.W * 0.5, shape.W * 0.55, 0.35, 16);
                    AppendBox(bodyMb, 0, 0.35 + shape.H * 0.5, shape.D * 0.28, shape.W * 0.95, shape.H, 0.08);
                    foreach (double sx in new[] { -0.85, 0.85 })
                    {
                        AppendBox(bodyMb, sx * shape.W * 0.4, 0.6, -0.4, 0.4, 0.5, 0.4);
                    }
                }
                else
                {
                    AppendCylinder(bodyMb, 0, shape.H * 0.5, 0, shape.W * 0.5, shape.W * 0.5, shape.H, 16);
                }

                Mesh bodyMesh = bodyMb.ToMesh($"MountBody_{p.Id}");
                vis.OwnedAssets.Add(bodyMesh);
                var bodyGo = new GameObject("Body");
                bodyGo.transform.SetParent(yawGo.transform, false);
                bodyGo.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
                var bodyMr = bodyGo.AddComponent<MeshRenderer>();
                bodyMr.sharedMaterial = _turretMat;
                RegisterPartRenderer(vis, p.Id, bodyMr, _turretMat);

                if (m.Weapon == "bbGun")
                {
                    var stripeMb = new MeshBuilder();
                    AppendBox(stripeMb, 0, shape.H + 0.03, -shape.D * 0.2, shape.W * 0.55, 0.06, shape.D * 0.4);
                    Mesh stripeMesh = stripeMb.ToMesh($"MountStripe_{p.Id}");
                    vis.OwnedAssets.Add(stripeMesh);
                    var stripeGo = new GameObject("Stripe");
                    stripeGo.transform.SetParent(yawGo.transform, false);
                    stripeGo.AddComponent<MeshFilter>().sharedMesh = stripeMesh;
                    var stripeMr = stripeGo.AddComponent<MeshRenderer>();
                    stripeMr.sharedMaterial = teamMat;
                    RegisterPartRenderer(vis, p.Id, stripeMr, teamMat);
                }

                // Barrels pivot
                double axisY = shape.Kind == "turret" ? shape.H * shape.Axis : shape.Axis;
                double front = shape.Kind == "turret" ? shape.D * 0.3 : shape.Kind == "aa" ? 0.0 : -m.Barrel * 0.5;

                var barrelsGo = new GameObject("Barrels");
                barrelsGo.transform.SetParent(yawGo.transform, false);
                barrelsGo.transform.localPosition = new Vector3(0f, (float)axisY, (float)front);

                var barrelMb = new MeshBuilder();
                double len = m.Barrel;
                for (int k = 0; k < m.Barrels; k++)
                {
                    double bx = (k - (m.Barrels - 1) * 0.5) * shape.Spread;
                    AppendCylinder(barrelMb, bx, 0, len * 0.5, shape.R1, shape.R0, len, 10, rotX: Math.PI * 0.5);
                    AppendCylinder(barrelMb, bx, 0, len, shape.R1 * 1.25, shape.R1 * 1.1, Math.Max(0.2, len * 0.04), 10, rotX: Math.PI * 0.5);
                    AppendCylinder(barrelMb, bx, 0, Math.Max(0.15, len * 0.035), shape.R0 * 1.5, shape.R0 * 1.5, Math.Max(0.3, len * 0.07), 10, rotX: Math.PI * 0.5);
                }
                Mesh barrelMesh = barrelMb.ToMesh($"MountBarrels_{p.Id}");
                vis.OwnedAssets.Add(barrelMesh);
                var barrelMeshGo = new GameObject("BarrelMeshes");
                barrelMeshGo.transform.SetParent(barrelsGo.transform, false);
                barrelMeshGo.AddComponent<MeshFilter>().sharedMesh = barrelMesh;
                var barrelMr = barrelMeshGo.AddComponent<MeshRenderer>();
                barrelMr.sharedMaterial = darkMat;
                RegisterPartRenderer(vis, p.Id, barrelMr, darkMat);

                var mountVis = new ShipMountVisual
                {
                    Part = p,
                    YawPivot = yawGo.transform,
                    BarrelsPivot = barrelsGo.transform,
                    BaseBarrelsZ = (float)front,
                };
                mountVis.Renderers.Add(bodyMr);
                mountVis.Renderers.Add(barrelMr);
                vis.Mounts.Add(mountVis);
            }
        }

        // ------------------------------------------------------------------ Hull Loft & Deck (matches shipModel.ts)

        private static double SmoothStep(double a, double b, double x)
        {
            double t = Math.Min(1.0, Math.Max(0.0, (x - a) / (b - a)));
            return t * t * (3.0 - 2.0 * t);
        }

        private static void BuildHullLoft(ShipClass cls, MeshBucket bucket)
        {
            HullSpec h = cls.Hull;
            double L = h.L;
            var zs = new List<double>(160);
            for (int i = 0; i <= 120; i++)
            {
                double t = i / 120.0;
                zs.Add(-L * 0.5 + L * t);
            }
            for (double z = L * 0.2; z < L * 0.5; z += 0.6) zs.Add(z);
            zs.Sort();

            // Palette UV centers: 0=RED, 1=BOOT, 2=GREY, 3=SUB, 4=TEAM (8x1 texture -> (idx + 0.5)/8)
            float PaletteU(int idx) => (idx + 0.5f) / 8f;

            List<(double x, double y, float u)> Ring(double z)
            {
                double hw = NavalShips.HalfBeamAt(h, z);
                double top = NavalShips.DeckAt(h, z);
                double bow = SmoothStep(0, L * 0.08, L * 0.5 - z);
                double stern = 0.5 + 0.5 * SmoothStep(0, L * 0.1, z + L * 0.5);
                double keel = -h.Draft * Math.Pow(bow, 0.55) * stern;
                var pts = new List<(double x, double y, float u)>();

                if (h.Round)
                {
                    double r = Math.Max(0.05, hw);
                    double yc = top - r * 1.05 + 0.05;
                    float subU = PaletteU(3);
                    for (int k = 0; k <= 16; k++)
                    {
                        double a = -Math.PI * 0.5 + (k / 16.0) * Math.PI;
                        pts.Add((Math.Cos(a) * r, yc + Math.Sin(a) * r * 1.05, subU));
                    }
                    return pts;
                }

                double Under(double y)
                {
                    double f = 0.97 * Math.Pow(Math.Max(0, 1.0 - Math.Pow(Math.Min(1.0, y / keel), 4.0)), 0.25);
                    return f * (0.35 + 0.65 * Math.Pow(bow, 0.7));
                }

                double[] ys = { keel, keel * 0.97, keel * 0.88, keel * 0.7, keel * 0.45, keel * 0.2, -0.45, -0.38, 0.32, 0.4, top - 1.7, top - 1.6, top - 1.15, top - 1.05, top };
                foreach (double y in ys)
                {
                    double f = y <= 0 ? (y <= keel + 1e-6 ? 0.0 : Under(y)) : 0.97 + 0.03 * Math.Min(1.0, y / Math.Max(0.1, top));
                    int colorIdx = y < -0.4 ? 0 : y < 0.36 ? 1 : (y > top - 1.65 && y < top - 1.1) ? 4 : 2;
                    pts.Add((hw * f, y, PaletteU(colorIdx)));
                }
                return pts;
            }

            MeshBuilder mb = bucket.Get("loft", "");

            void PushMirroredTri(Vector3 a, Vector2 uva, Vector3 b, Vector2 uvb, Vector3 c, Vector2 uvc)
            {
                // Web (x,y,z) -> Unity (-x,y,z), đảo thứ tự (a, c, b) để giữ pháp tuyến hướng ra ngoài.
                Vector3 ua = new Vector3(-a.x, a.y, a.z);
                Vector3 ub = new Vector3(-b.x, b.y, b.z);
                Vector3 uc = new Vector3(-c.x, c.y, c.z);
                Vector3 cross = Vector3.Cross(uc - ua, ub - ua);
                if (cross.magnitude > 1e-6f)
                {
                    mb.AddTriangle(ua, uva, uc, uvc, ub, uvb, cross.normalized);
                }
            }

            var prev = Ring(zs[0]);
            double tz = zs[0];
            for (int k = 0; k < prev.Count - 1; k++)
            {
                var a = prev[k];
                var b = prev[k + 1];
                foreach (double s in new[] { -1.0, 1.0 })
                {
                    var p0 = new Vector3(0f, (float)a.y, (float)tz);
                    var p1 = new Vector3((float)(s * a.x), (float)a.y, (float)tz);
                    var p2 = new Vector3((float)(s * b.x), (float)b.y, (float)tz);
                    var p3 = new Vector3(0f, (float)b.y, (float)tz);
                    var ua = new Vector2(a.u, 0.5f);
                    var ub = new Vector2(b.u, 0.5f);
                    // Giữ đúng hướng tam giác cả hai bên s = -1 và s = +1 (trong shipModel.ts: s=+1 ngược lại nhưng Loft dùng DoubleSide; ở đây chỉnh hướng chuẩn).
                    if (s > 0)
                    {
                        PushMirroredTri(p0, ua, p1, ua, p2, ub);
                        PushMirroredTri(p0, ua, p2, ub, p3, ub);
                    }
                    else
                    {
                        PushMirroredTri(p0, ua, p2, ub, p1, ua);
                        PushMirroredTri(p0, ua, p3, ub, p2, ub);
                    }
                }
            }

            double pz = zs[0];
            for (int i = 1; i < zs.Count; i++)
            {
                double z = zs[i];
                var cur = Ring(z);
                for (int k = 0; k < cur.Count - 1; k++)
                {
                    var a0 = prev[k];
                    var a1 = prev[k + 1];
                    var b0 = cur[k];
                    var b1 = cur[k + 1];
                    foreach (double s in new[] { -1.0, 1.0 })
                    {
                        var va0 = new Vector3((float)(s * a0.x), (float)a0.y, (float)pz);
                        var vb0 = new Vector3((float)(s * b0.x), (float)b0.y, (float)z);
                        var vb1 = new Vector3((float)(s * b1.x), (float)b1.y, (float)z);
                        var va1 = new Vector3((float)(s * a1.x), (float)a1.y, (float)pz);
                        var ua0 = new Vector2(a0.u, 0.5f);
                        var ub0 = new Vector2(b0.u, 0.5f);
                        var ub1 = new Vector2(b1.u, 0.5f);
                        var ua1 = new Vector2(a1.u, 0.5f);
                        if (s > 0)
                        {
                            PushMirroredTri(va0, ua0, vb0, ub0, vb1, ub1);
                            PushMirroredTri(va0, ua0, vb1, ub1, va1, ua1);
                        }
                        else
                        {
                            PushMirroredTri(va0, ua0, vb1, ub1, vb0, ub0);
                            PushMirroredTri(va0, ua0, va1, ua1, vb1, ub1);
                        }
                    }
                }
                prev = cur;
                pz = z;
            }
        }

        private static void BuildDeckSurface(ShipClass cls, string matKey, MeshBucket bucket)
        {
            HullSpec h = cls.Hull;
            MeshBuilder mb = bucket.Get(matKey, "");
            double WidthAt(double z) => h.Round ? Math.Min(NavalShips.HalfBeamAt(h, z), 2.6) : NavalShips.HalfBeamAt(h, z) * 0.995;
            const double step = 0.8;
            for (double z = -h.L * 0.5; z < h.L * 0.5 - 0.01; z += step)
            {
                double z1 = Math.Min(h.L * 0.5, z + step);
                double w0 = WidthAt(z);
                double w1 = WidthAt(z1);
                double y0 = NavalShips.DeckAt(h, z) + 0.015;
                double y1 = NavalShips.DeckAt(h, z1) + 0.015;

                // Đổi sang Unity X = -x (pL = +w, pR = -w).
                var bl = new Vector3((float)w0, (float)y0, (float)z);
                var br = new Vector3((float)-w0, (float)y0, (float)z);
                var fl = new Vector3((float)w1, (float)y1, (float)z1);
                var fr = new Vector3((float)-w1, (float)y1, (float)z1);

                var ubl = new Vector2(bl.x / 3f, bl.z / 3f);
                var ubr = new Vector2(br.x / 3f, br.z / 3f);
                var ufl = new Vector2(fl.x / 3f, fl.z / 3f);
                var ufr = new Vector2(fr.x / 3f, fr.z / 3f);

                // CW từ +Y: bl -> fl -> br, br -> fl -> fr
                mb.AddTriangle(bl, ubl, fl, ufl, br, ubr, Vector3.up);
                mb.AddTriangle(br, ubr, fl, ufl, fr, ufr, Vector3.up);
            }
        }

        // ------------------------------------------------------------------ Railings, Stairs, Decor, Carrier Markings

        private static void AppendRailing(ShipBox b, MeshBucket bucket)
        {
            bool along = b.D >= b.W;
            double len = along ? b.D : b.W;
            double top = b.Y + b.H * 0.5;
            double bottom = b.Y - b.H * 0.5;
            foreach (double y in new[] { top - 0.03, bottom + b.H * 0.5 })
            {
                if (along) AppendBox(bucket, "rail", b.Part, b.X, y, b.Z, 0.05, 0.05, len);
                else AppendBox(bucket, "rail", b.Part, b.X, y, b.Z, len, 0.05, 0.05);
            }
            int n = Math.Max(1, (int)JsMath.Round(len / 1.5));
            for (int i = 0; i <= n; i++)
            {
                double t = -len * 0.5 + (len * i) / n;
                if (along) AppendBox(bucket, "rail", b.Part, b.X, b.Y, b.Z + t, 0.05, b.H, 0.05);
                else AppendBox(bucket, "rail", b.Part, b.X + t, b.Y, b.Z, 0.05, b.H, 0.05);
            }
        }

        private static void AppendStaircase(ShipBox b, MeshBucket bucket)
        {
            double pitch = b.Pitch ?? 0.0;
            double run = b.D * Math.Cos(pitch);
            double rise = -b.D * Math.Sin(pitch);
            int n = Math.Max(2, (int)JsMath.Round(Math.Abs(rise) / 0.25));
            double y0 = b.Y + 0.1 - rise * 0.5;
            double z0 = b.Z - run * 0.5;
            for (int i = 0; i < n; i++)
            {
                double t = (i + 0.5) / n;
                AppendBox(bucket, "steel", b.Part, b.X, y0 + rise * t - 0.03, z0 + run * t, b.W, 0.07, (run / n) * 1.05);
            }
            foreach (double s in new[] { -1.0, 1.0 })
            {
                AppendBox(bucket, "steel", b.Part, b.X + s * b.W * 0.5, b.Y + 0.12, b.Z, 0.08, 0.35, b.D, rotX: pitch);
                AppendBox(bucket, "rail", b.Part, b.X + s * b.W * 0.5, b.Y + 1.05, b.Z, 0.05, 0.05, b.D, rotX: pitch);
            }
        }

        private static void AppendDecor(ShipDecor d, MeshBucket bucket)
        {
            double x = d.X, y = d.Y, z = d.Z;
            double rot = d.Rot ?? 0.0;
            string part = d.Part;
            string mat = string.IsNullOrEmpty(d.Mat) ? "steel" : d.Mat;

            switch (d.Kind)
            {
                case "box":
                    AppendBox(bucket, mat, part, x, y + (d.H ?? 1.0) * 0.5, z, d.W ?? 1.0, d.H ?? 1.0, d.D ?? 1.0, rotY: rot);
                    return;
                case "window":
                    AppendBox(bucket, "glass", part, x, y, z, d.W ?? 1.0, d.H ?? 1.0, d.D ?? 1.0);
                    return;
                case "strut":
                    AppendBox(bucket, string.IsNullOrEmpty(d.Mat) ? "dark" : d.Mat, part, x, y, z, d.W ?? 1.0, d.H ?? 1.0, d.D ?? 1.0, rotZ: rot);
                    return;
                case "fin":
                    AppendBox(bucket, string.IsNullOrEmpty(d.Mat) ? "hull" : d.Mat, part, x, y, z, d.W ?? 1.0, d.H ?? 1.0, d.D ?? 1.0);
                    return;
                case "cyl":
                {
                    double r = d.R ?? 0.3;
                    double hh = d.H ?? 1.0;
                    MeshBuilder mb = bucket.Get(mat, part);
                    if (Math.Abs(rot - 1.0) < 1e-6)
                        AppendCylinder(mb, -x, y, z, r, r, hh, 10, rotX: Math.PI * 0.5);
                    else
                        AppendCylinder(mb, -x, y + hh * 0.5, z, r, r, hh, 10);
                    return;
                }
                case "funnel":
                {
                    double hh = d.H ?? 8.0;
                    double w = d.W ?? 4.0;
                    double dd = d.D ?? 5.0;
                    AppendCylinder(bucket.Get("steel", part), -x, y, z, 0.5, 0.53, hh, 16, scaleX: w, scaleZ: dd, yOffsetBeforeRot: hh * 0.5, rotX: -rot);
                    AppendCylinder(bucket.Get("funnelCap", part), -x, y, z, 0.52, 0.52, 1.4, 16, scaleX: w, scaleZ: dd, yOffsetBeforeRot: hh - 0.7, rotX: -rot);
                    AppendCylinder(bucket.Get("dark", part), -x, y, z, 0.5, 0.5, 0.1, 16, scaleX: w * 0.94, scaleZ: dd * 0.94, yOffsetBeforeRot: hh - 0.3, rotX: -rot);
                    return;
                }
                case "mast":
                {
                    double hh = d.H ?? 10.0;
                    double r = d.R ?? 0.3;
                    AppendCylinder(bucket.Get("steel", part), -x, y + hh * 0.5, z, r * 0.55, r, hh, 8);
                    AppendBox(bucket, "steel", part, x, y + hh * 0.72, z, hh * 0.38, 0.14, 0.14);
                    AppendBox(bucket, "steel", part, x, y + hh * 0.88, z, hh * 0.24, 0.14, 0.14);
                    AppendBox(bucket, "steel", part, x, y + hh * 0.55, z, hh * 0.16, 0.12, hh * 0.16);
                    foreach (double s in new[] { -1.0, 1.0 })
                    {
                        AppendBox(bucket, "dark", part, x - s * hh * 0.07, y + hh * 0.4, z, 0.04, hh * 0.8, 0.04, rotZ: s * 0.18);
                    }
                    return;
                }
                case "radar":
                {
                    double w = d.W ?? 4.0;
                    AppendCylinder(bucket.Get("steel", part), -x, y + 0.4, z, 0.18, 0.25, 0.8, 8);
                    AppendBox(bucket, "dark", part, x, y + 1.1, z, w, 0.7, 0.18);
                    for (int i = 0; i < 6; i++)
                    {
                        AppendBox(bucket, "steel", part, x - w * 0.5 + (w * (i + 0.5)) / 6.0, y + 1.1, z, 0.05, 0.75, 0.22);
                    }
                    return;
                }
                case "dish":
                {
                    double r = d.R ?? 1.0;
                    AppendCylinder(bucket.Get("accent", part), -x, y + r, z, r, r * 0.35, r * 0.55, 12, rotX: Math.PI * 0.5 - rot);
                    AppendCylinder(bucket.Get("steel", part), -x, y + r * 0.5, z, 0.12, 0.18, r, 6);
                    return;
                }
                case "boat":
                {
                    double w = d.W ?? 2.0;
                    double len = d.D ?? 7.0;
                    AppendBox(bucket, "boat", part, x, y - 0.15, z, w * 0.9, 0.85, len * 0.85);
                    AppendBox(bucket, "accent", part, x, y + 0.35, z, w * 0.8, 0.35, len * 0.75);
                    foreach (double s in new[] { -0.35, 0.35 })
                    {
                        AppendBox(bucket, "steel", part, x - Math.Sign(x == 0 ? 1 : x) * (w * 0.6), y - 0.4, z + s * len, 0.12, 1.8, 0.12);
                    }
                    return;
                }
                case "gun":
                {
                    double w = d.W ?? 3.0;
                    double hh = d.H ?? 1.6;
                    double dd = d.D ?? 3.5;
                    double len = d.R ?? 5.0;
                    int n = (int)(d.N ?? 2.0);
                    MeshBuilder mb = bucket.Get("steel", part);
                    var sub = new MeshBuilder();
                    AppendCylinder(sub, 0, 0.2, 0, w * 0.55, w * 0.6, 0.4, 12);
                    AppendSlopedBox(sub, 0, 0.4 + hh * 0.5, 0, w, hh, dd, dd * 0.25, 0);
                    for (int i = 0; i < n; i++)
                    {
                        double bx = (i - (n - 1) * 0.5) * 0.55;
                        AppendCylinder(sub, -bx, 0.4 + hh * 0.45, dd * 0.3 + len * 0.5, 0.12, 0.16, len, 8, rotX: Math.PI * 0.5);
                    }
                    sub.AppendTransformedTo(mb, NavalUtils.WebToUnityPos(x, y, z), NavalUtils.WebToUnityRot(rot));
                    return;
                }
                case "cells":
                {
                    double w = d.W ?? 6.0;
                    double dd = d.D ?? 8.0;
                    int n = (int)(d.N ?? 8.0);
                    const int cols = 4;
                    for (int i = 0; i < n; i++)
                    {
                        for (int j = 0; j < cols; j++)
                        {
                            AppendBox(bucket, "steel", part,
                                x - w * 0.5 + (w * (j + 0.5)) / cols,
                                y + 0.03,
                                z - dd * 0.5 + (dd * (i + 0.5)) / n,
                                (w / cols) * 0.82, 0.06, (dd / n) * 0.82);
                        }
                    }
                    return;
                }
                case "jet":
                {
                    double k = d.R ?? 1.0;
                    Quaternion uRot = NavalUtils.WebToUnityRot(rot);
                    Vector3 uPos = NavalUtils.WebToUnityPos(x, y, z);
                    void JetPart(string pm, double lx, double ly, double lz, double w, double h, double dd)
                    {
                        var sub = new MeshBuilder();
                        AppendBox(sub, -lx * k, ly * k, lz * k, w * k, h * k, dd * k);
                        sub.AppendTransformedTo(bucket.Get(pm, part), uPos, uRot);
                    }
                    JetPart("steel", 0, 1.6, 0, 1.2, 1.2, 11);
                    var nose = new MeshBuilder();
                    AppendCylinder(nose, 0, 1.6 * k, 6.4 * k, 0.02 * k, 0.6 * k, 2 * k, 8, rotX: Math.PI * 0.5);
                    nose.AppendTransformedTo(bucket.Get("steel", part), uPos, uRot);
                    foreach (double s in new[] { -1.0, 1.0 })
                    {
                        JetPart("team", s * 1.9, 1.5, 0.2, 2.6, 0.16, 3.0);
                        JetPart("team", s * 3.2, 2.5, 0.2, 0.16, 2.2, 2.4);
                        JetPart("team", s * 1.3, 1.7, -4.6, 1.8, 0.12, 1.5);
                    }
                    JetPart("steel", 0, 2.8, -4.6, 0.14, 2.0, 1.8);
                    JetPart("glass", 0, 2.3, 3.0, 0.9, 0.7, 2.0);
                    return;
                }
                case "pad":
                {
                    double r = d.R ?? 6.0;
                    MeshBuilder mb = bucket.Get("marking", part);
                    AppendRing(mb, x, y, z, r - 0.35, r, 32);
                    AppendQuadXZ(mb, x - 1.4, y, z, 0.5, 4.0);
                    AppendQuadXZ(mb, x + 1.4, y, z, 0.5, 4.0);
                    AppendQuadXZ(mb, x, y, z, 2.8, 0.5);
                    return;
                }
                case "crane":
                {
                    double hh = d.H ?? 8.0;
                    double len = d.D ?? 12.0;
                    AppendCylinder(bucket.Get("steel", part), -x, y + hh * 0.5, z, 0.5, 0.7, hh, 10);
                    var sub = new MeshBuilder();
                    AppendBox(sub, 0, 0, len * 0.5, 0.5, 0.5, len);
                    Quaternion q = NavalUtils.WebToUnityRot(rot) * Quaternion.Euler(-0.5f * Mathf.Rad2Deg, 0f, 0f);
                    sub.AppendTransformedTo(bucket.Get("accent", part), NavalUtils.WebToUnityPos(x, y + hh - 0.5, z), q);
                    return;
                }
                case "panel":
                {
                    double r = d.R ?? 2.4;
                    AppendBox(bucket, "dark", part, x, y, z, r * 1.8, r * 1.6, 0.25, rotY: rot, rotX: -0.25);
                    return;
                }
                case "prop":
                {
                    double r = d.R ?? 2.0;
                    MeshBuilder mb = bucket.Get("bronze", part);
                    AppendCylinder(mb, -x, y, z, r * 0.18, r * 0.22, r * 0.5, 10, rotX: Math.PI * 0.5);
                    for (int i = 0; i < 4; i++)
                    {
                        var sub = new MeshBuilder();
                        AppendBox(sub, 0, r * 0.5, 0, r * 0.38, r, 0.12, rotY: 0.5);
                        sub.AppendTransformedTo(mb, NavalUtils.WebToUnityPos(x, y, z), Quaternion.Euler(0f, 0f, -(float)(i * 90.0)));
                    }
                    return;
                }
                case "anchor":
                {
                    double r = d.R ?? 1.0;
                    double s = rot == 0 ? 1.0 : Math.Sign(rot);
                    AppendCylinder(bucket.Get("dark", part), -(x + s * 0.05), y, z, r * 0.55, r * 0.55, 0.2, 12, rotZ: Math.PI * 0.5);
                    AppendBox(bucket, "dark", part, x + s * 0.15, y - r * 0.4, z, 0.18, r * 1.4, 0.2);
                    AppendBox(bucket, "dark", part, x + s * 0.15, y - r * 1.05, z, 0.2, 0.22, r * 1.3);
                    return;
                }
                case "light":
                {
                    double r = d.R ?? 0.6;
                    AppendCylinder(bucket.Get("steel", part), -x, y + 0.4, z, 0.12, 0.15, 0.8, 8);
                    AppendCylinder(bucket.Get("steel", part), -x, y + 0.8 + r, z, r, r * 0.8, r * 1.4, 10, rotX: Math.PI * 0.5);
                    AppendCylinder(bucket.Get("glass", part), -x, y + 0.8 + r, z + r * 0.72, r * 0.85, r * 0.85, 0.05, 10, rotX: Math.PI * 0.5);
                    return;
                }
                case "flag":
                {
                    double hh = d.H ?? 2.0;
                    AppendBox(bucket, "team", part, x, y - hh * 0.5, z + hh * 0.75, 0.04, hh, hh * 1.5);
                    return;
                }
                case "wire":
                    AppendBox(bucket, "dark", part, x, y, z, d.W ?? 20.0, 0.05, 0.08, rotY: rot);
                    return;
            }
        }

        private static void AppendCarrierFlightMarkings(ShipClass cls, MeshBucket bucket)
        {
            var decks = cls.Boxes.FindAll(b => b.Mat == "flight");
            foreach (ShipBox b in decks)
            {
                double top = b.Y + b.H * 0.5 + 0.02;
                foreach (double s in new[] { -1.0, 1.0 })
                {
                    AppendQuadXZ(bucket.Get("marking", ""), b.X + s * (b.W * 0.5 - 1.0), top, b.Z, 0.3, b.D - 2.0);
                }
            }
            if (decks.Count == 0) return;
            ShipBox main = decks[0];
            double mTop = main.Y + main.H * 0.5 + 0.025;
            for (double z = main.Z - main.D * 0.5 + 30; z < main.Z + main.D * 0.5 - 8; z += 9.0)
            {
                AppendQuadXZ(bucket.Get("accent", ""), main.X - 4.0, mTop, z, 0.5, 5.0);
            }

            const double angle = 0.16;
            const double cx = 13.0;
            const double cz = -42.0;
            (double px, double pz) Along(double t, double side) =>
                (cx + Math.Sin(angle) * t + side * Math.Cos(angle), cz + Math.Cos(angle) * t - side * Math.Sin(angle));

            for (double t = -56; t <= 46; t += 8.0)
            {
                var (px, pz) = Along(t, 0.0);
                AppendQuadXZ(bucket.Get("marking", ""), px, mTop + 0.005, pz, 0.45, 5.0, rotY: angle);
            }
            foreach (double s in new[] { -1.0, 1.0 })
            {
                var (px, pz) = Along(-5.0, s * 9.0);
                AppendQuadXZ(bucket.Get("marking", ""), px, mTop + 0.004, pz, 0.4, 106.0, rotY: angle);
            }

            // Số hiệu hai chữ số trên mũi sàn bay.
            var segMap = new Dictionary<char, (double sx, double sz, double w, double d)>
            {
                ['a'] = (0, 3, 3, 0.6),
                ['b'] = (1.5, 1.5, 0.6, 3),
                ['c'] = (1.5, -1.5, 0.6, 3),
                ['d'] = (0, -3, 3, 0.6),
                ['e'] = (-1.5, -1.5, 0.6, 3),
                ['f'] = (-1.5, 1.5, 0.6, 3),
                ['g'] = (0, 0, 3, 0.6),
            };
            void Digit(double dcx, double dcz, string segs)
            {
                foreach (char ch in segs)
                {
                    var s = segMap[ch];
                    AppendQuadXZ(bucket.Get("marking", ""), dcx - s.sx, mTop + 0.006, dcz + s.sz, s.w, s.d);
                }
            }
            Digit(4.0, main.Z + main.D * 0.5 - 22.0, "abdeg");
            Digit(-2.0, main.Z + main.D * 0.5 - 22.0, "abcdfg");
        }

        // ------------------------------------------------------------------ Mesh Primitives (Unity LH)

        private static readonly Vector3[] CubeNormals = { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        private static readonly Vector3[,] CubeCorners =
        {
            { new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(-0.5f,  0.5f,  0.5f), new Vector3( 0.5f,  0.5f,  0.5f), new Vector3( 0.5f,  0.5f, -0.5f) },
            { new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(-0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f,  0.5f) },
            { new Vector3( 0.5f, -0.5f,  0.5f), new Vector3( 0.5f,  0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(-0.5f, -0.5f,  0.5f) },
            { new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(-0.5f,  0.5f, -0.5f), new Vector3( 0.5f,  0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f) },
            { new Vector3( 0.5f, -0.5f, -0.5f), new Vector3( 0.5f,  0.5f, -0.5f), new Vector3( 0.5f,  0.5f,  0.5f), new Vector3( 0.5f, -0.5f,  0.5f) },
            { new Vector3(-0.5f, -0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f), new Vector3(-0.5f,  0.5f, -0.5f), new Vector3(-0.5f, -0.5f, -0.5f) },
        };

        private static void AppendBox(MeshBucket bucket, string mat, string part, double wx, double wy, double wz, double w, double h, double d,
            double rotY = 0.0, double rotX = 0.0, double rotZ = 0.0)
        {
            AppendBox(bucket.Get(mat, part), wx, wy, wz, w, h, d, rotY, rotX, rotZ);
        }

        private static void AppendBox(MeshBuilder mb, double wx, double wy, double wz, double w, double h, double d,
            double rotY = 0.0, double rotX = 0.0, double rotZ = 0.0)
        {
            Vector3 center = NavalUtils.WebToUnityPos(wx, wy, wz);
            Vector3 size = new Vector3((float)w, (float)h, (float)d);
            Quaternion rot = Quaternion.Euler((float)(rotX * Mathf.Rad2Deg), (float)(-rotY * Mathf.Rad2Deg), (float)(-rotZ * Mathf.Rad2Deg));

            for (int f = 0; f < 6; f++)
            {
                Vector3 n = rot * CubeNormals[f];
                Vector3 v0 = center + rot * Vector3.Scale(CubeCorners[f, 0], size);
                Vector3 v1 = center + rot * Vector3.Scale(CubeCorners[f, 1], size);
                Vector3 v2 = center + rot * Vector3.Scale(CubeCorners[f, 2], size);
                Vector3 v3 = center + rot * Vector3.Scale(CubeCorners[f, 3], size);
                mb.AddQuad(v0, new Vector2(0, 0), v1, new Vector2(0, 1), v2, new Vector2(1, 1), v3, new Vector2(1, 0), n);
            }
        }

        private static void AppendSlopedBox(MeshBuilder mb, double wx, double wy, double wz, double w, double h, double d, double slope, double back)
        {
            Vector3 center = NavalUtils.WebToUnityPos(wx, wy, wz);
            Vector3 size = new Vector3((float)w, (float)h, (float)d);

            Vector3 SlopePt(Vector3 c)
            {
                Vector3 p = Vector3.Scale(c, size);
                if (p.y > 0f)
                {
                    if (p.z > 0f) p.z -= (float)slope;
                    else p.z += (float)back;
                }
                return center + p;
            }

            for (int f = 0; f < 6; f++)
            {
                Vector3 v0 = SlopePt(CubeCorners[f, 0]);
                Vector3 v1 = SlopePt(CubeCorners[f, 1]);
                Vector3 v2 = SlopePt(CubeCorners[f, 2]);
                Vector3 v3 = SlopePt(CubeCorners[f, 3]);
                Vector3 n = Vector3.Cross(v1 - v0, v2 - v0).normalized;
                if (n.sqrMagnitude < 1e-6f) n = Vector3.up;
                mb.AddQuad(v0, new Vector2(0, 0), v1, new Vector2(0, 1), v2, new Vector2(1, 1), v3, new Vector2(1, 0), n);
            }
        }

        private static void AppendQuadXZ(MeshBuilder mb, double wx, double wy, double wz, double w, double d, double rotY = 0.0)
        {
            Vector3 center = NavalUtils.WebToUnityPos(wx, wy, wz);
            Quaternion rot = NavalUtils.WebToUnityRot(rotY);
            float hw = (float)(w * 0.5);
            float hd = (float)(d * 0.5);
            Vector3 v0 = center + rot * new Vector3(-hw, 0f, -hd);
            Vector3 v1 = center + rot * new Vector3(-hw, 0f,  hd);
            Vector3 v2 = center + rot * new Vector3( hw, 0f,  hd);
            Vector3 v3 = center + rot * new Vector3( hw, 0f, -hd);
            mb.AddQuad(v0, new Vector2(0, 0), v1, new Vector2(0, 1), v2, new Vector2(1, 1), v3, new Vector2(1, 0), Vector3.up);
        }

        private static void AppendRing(MeshBuilder mb, double wx, double wy, double wz, double rIn, double rOut, int segs)
        {
            Vector3 center = NavalUtils.WebToUnityPos(wx, wy, wz);
            for (int i = 0; i < segs; i++)
            {
                float a0 = (float)(i * Math.PI * 2.0 / segs);
                float a1 = (float)((i + 1) * Math.PI * 2.0 / segs);
                Vector3 i0 = center + new Vector3(Mathf.Sin(a0) * (float)rIn, 0f, Mathf.Cos(a0) * (float)rIn);
                Vector3 o0 = center + new Vector3(Mathf.Sin(a0) * (float)rOut, 0f, Mathf.Cos(a0) * (float)rOut);
                Vector3 o1 = center + new Vector3(Mathf.Sin(a1) * (float)rOut, 0f, Mathf.Cos(a1) * (float)rOut);
                Vector3 i1 = center + new Vector3(Mathf.Sin(a1) * (float)rIn, 0f, Mathf.Cos(a1) * (float)rIn);
                mb.AddQuad(i0, Vector2.zero, o0, Vector2.up, o1, Vector2.one, i1, Vector2.right, Vector3.up);
            }
        }

        private static void AppendCylinder(MeshBuilder mb, double ux, double uy, double uz, double rTop, double rBot, double height, int segs,
            double rotX = 0.0, double rotZ = 0.0, double scaleX = 1.0, double scaleZ = 1.0, double yOffsetBeforeRot = 0.0)
        {
            Vector3 center = new Vector3((float)ux, (float)uy, (float)uz);
            Quaternion rot = Quaternion.Euler((float)(rotX * Mathf.Rad2Deg), 0f, (float)(-rotZ * Mathf.Rad2Deg));
            float hh = (float)(height * 0.5);

            Vector3 Xform(float lx, float ly, float lz)
            {
                Vector3 p = new Vector3(lx * (float)scaleX, ly + (float)yOffsetBeforeRot, lz * (float)scaleZ);
                return center + rot * p;
            }

            Vector3 topCenter = Xform(0f, hh, 0f);
            Vector3 botCenter = Xform(0f, -hh, 0f);
            Vector3 upN = rot * Vector3.up;
            Vector3 downN = -upN;

            for (int i = 0; i < segs; i++)
            {
                float a0 = (float)(i * Math.PI * 2.0 / segs);
                float a1 = (float)((i + 1) * Math.PI * 2.0 / segs);
                float s0 = Mathf.Sin(a0), c0 = Mathf.Cos(a0);
                float s1 = Mathf.Sin(a1), c1 = Mathf.Cos(a1);

                Vector3 t0 = Xform(s0 * (float)rTop, hh, c0 * (float)rTop);
                Vector3 t1 = Xform(s1 * (float)rTop, hh, c1 * (float)rTop);
                Vector3 b0 = Xform(s0 * (float)rBot, -hh, c0 * (float)rBot);
                Vector3 b1 = Xform(s1 * (float)rBot, -hh, c1 * (float)rBot);

                Vector3 n0 = (rot * new Vector3(s0, 0f, c0)).normalized;
                Vector3 n1 = (rot * new Vector3(s1, 0f, c1)).normalized;

                // Mặt bên (CW nhìn từ ngoài): b0 -> t0 -> t1 -> b1
                mb.AddTriangle(b0, Vector2.zero, t0, Vector2.up, t1, Vector2.one, n0);
                mb.AddTriangle(b0, Vector2.zero, t1, Vector2.one, b1, Vector2.right, n1);

                // Nắp trên & đáy
                if (rTop > 1e-4) mb.AddTriangle(topCenter, Vector2.zero, t1, Vector2.one, t0, Vector2.up, upN);
                if (rBot > 1e-4) mb.AddTriangle(botCenter, Vector2.zero, b0, Vector2.right, b1, Vector2.one, downN);
            }
        }

        // ------------------------------------------------------------------ Materials & Textures

        private void EnsureMaterials()
        {
            if (_initialized) return;
            _initialized = true;

            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? _litShader;

            _woodDeckTex = CreateWoodDeckTexture();
            _steelDeckTex = CreateSteelDeckTexture();
            _sharedAssets.Add(_woodDeckTex);
            _sharedAssets.Add(_steelDeckTex);

            _burntMat = CreateLitMat("Naval_Burnt", "#1d1b1a", 0.0f, 0.0f);
            _turretMat = CreateLitMat("Naval_Turret", "#6b737b", 0.30f, 0.30f);

            _stationRingMat = new Material(_unlitShader) { name = "Naval_StationRing" };
            SetColorProp(_stationRingMat, new Color(1.0f, 0.82f, 0.48f, 0.85f));
            _sharedAssets.Add(_stationRingMat);
        }

        private Material GetMaterial(string key)
        {
            if (_sharedMats.TryGetValue(key, out Material m)) return m;

            switch (key)
            {
                case "hull": m = CreateLitMat("Naval_hull", "#4f565d", 0.22f, 0.15f); break;
                case "deck": m = CreateLitMat("Naval_deck", "#ffffff", 0.22f, 0.05f, _steelDeckTex); break;
                case "wood": m = CreateLitMat("Naval_wood", "#ffffff", 0.22f, 0.05f, _woodDeckTex); break;
                case "steel": m = CreateLitMat("Naval_steel", "#9aa0a6", 0.22f, 0.15f); break;
                case "dark": m = CreateLitMat("Naval_dark", "#3a3e43", 0.22f, 0.15f); break;
                case "glass":
                    m = CreateLitMat("Naval_glass", "#22394a", 0.80f, 0.50f);
                    if (m.HasProperty("_EmissionColor"))
                    {
                        m.EnableKeyword("_EMISSION");
                        m.SetColor("_EmissionColor", Hex("#10222e"));
                    }
                    break;
                case "accent": m = CreateLitMat("Naval_accent", "#d9d6cc", 0.22f, 0.05f); break;
                case "flight": m = CreateLitMat("Naval_flight", "#3d4045", 0.22f, 0.05f); break;
                case "rail": m = CreateLitMat("Naval_rail", "#c4c8cc", 0.22f, 0.05f); break;
                case "boat": m = CreateLitMat("Naval_boat", "#ede7d8", 0.22f, 0.05f); break;
                case "marking": m = CreateLitMat("Naval_marking", "#ecebe4", 0.10f, 0.05f); break;
                case "bronze": m = CreateLitMat("Naval_bronze", "#a8834d", 0.35f, 0.40f); break;
                case "funnelCap": m = CreateLitMat("Naval_funnelCap", "#1a1b1d", 0.15f, 0.05f); break;
                default: m = CreateLitMat($"Naval_{key}", "#9aa0a6", 0.22f, 0.10f); break;
            }
            _sharedMats[key] = m;
            return m;
        }

        private Material GetTeamMaterial(string team)
        {
            string key = string.IsNullOrEmpty(team) ? "neutral" : team;
            if (_teamMats.TryGetValue(key, out Material m)) return m;
            Color c = NavalUtils.TeamColor(team);
            m = new Material(_litShader) { name = $"Naval_Team_{key}" };
            SetColorProp(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.4f);
            _sharedAssets.Add(m);
            _teamMats[key] = m;
            return m;
        }

        private Material GetHullLoftMaterial(string team)
        {
            string key = string.IsNullOrEmpty(team) ? "neutral" : team;
            if (_hullLoftMats.TryGetValue(key, out Material m)) return m;

            var tex = new Texture2D(8, 1, TextureFormat.RGBA32, false)
            {
                name = $"HullPalette_{key}",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            Color teamC = NavalUtils.TeamColor(team);
            Color[] cols = { HullRed, HullBoot, HullGrey, HullSub, teamC, HullGrey, HullGrey, HullGrey };
            tex.SetPixels(cols);
            tex.Apply(false, true);
            _sharedAssets.Add(tex);

            m = CreateLitMat($"Naval_Loft_{key}", "#ffffff", 0.38f, 0.15f, tex);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)CullMode.Off);
            _hullLoftMats[key] = m;
            return m;
        }

        private Material CreateLitMat(string name, string hex, float smoothness, float metallic, Texture2D map = null)
        {
            var m = new Material(_litShader) { name = name };
            SetColorProp(m, Hex(hex));
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (map != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", map);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", map);
            }
            _sharedAssets.Add(m);
            return m;
        }

        private static void SetColorProp(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.grey;

        private static Texture2D CreateWoodDeckTexture()
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true)
            {
                name = "Naval_WoodDeck",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            var px = new Color32[n * n];
            uint seed = 7;
            float Rnd() { seed = (uint)((seed * 16807UL) % 2147483647UL); return seed / 2147483647f; }

            var plankTone = new float[15];
            var seamY = new int[15];
            for (int p = 0; p < 15; p++)
            {
                plankTone[p] = 0.85f + Rnd() * 0.25f;
                seamY[p] = (p * 97) % n;
            }
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    int p = Mathf.Clamp((x * 15) / n, 0, 14);
                    int localX = x - (p * n) / 15;
                    bool seam = localX <= 1 || Math.Abs(y - seamY[p]) <= 1;
                    float tone = plankTone[p];
                    byte r = seam ? (byte)40 : (byte)Mathf.Clamp(Mathf.RoundToInt(176f * tone), 0, 255);
                    byte g = seam ? (byte)28 : (byte)Mathf.Clamp(Mathf.RoundToInt(146f * tone), 0, 255);
                    byte b = seam ? (byte)18 : (byte)Mathf.Clamp(Mathf.RoundToInt(108f * tone), 0, 255);
                    px[y * n + x] = new Color32(r, g, b, 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private static Texture2D CreateSteelDeckTexture()
        {
            const int n = 256;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true)
            {
                name = "Naval_SteelDeck",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            var px = new Color32[n * n];
            uint seed = 17;
            float Rnd() { seed = (uint)((seed * 16807UL) % 2147483647UL); return seed / 2147483647f; }

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    bool border = x == 0 || x == n - 1 || y == 0 || y == 127 || y == 128 || y == n - 1;
                    float grain = (Rnd() - 0.5f) * 14f;
                    byte baseV = border ? (byte)52 : (byte)Mathf.Clamp(Mathf.RoundToInt(115f + grain), 70, 160);
                    px[y * n + x] = new Color32(baseV, (byte)Mathf.Min(255, baseV + 2), (byte)Mathf.Min(255, baseV + 5), 255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // ------------------------------------------------------------------ Mesh Accumulation Helpers

        private struct BucketPart
        {
            public string Mat;
            public string Part;
            public Mesh Mesh;
        }

        private sealed class MeshBucket
        {
            private readonly Dictionary<string, MeshBuilder> _groups = new Dictionary<string, MeshBuilder>(StringComparer.Ordinal);
            private readonly List<(string key, string mat, string part, MeshBuilder mb)> _order = new List<(string, string, string, MeshBuilder)>();

            public MeshBuilder Get(string mat, string part)
            {
                string safeMat = mat ?? "steel";
                string safePart = part ?? "";
                string key = safeMat + "|" + safePart;
                if (!_groups.TryGetValue(key, out MeshBuilder mb))
                {
                    mb = new MeshBuilder();
                    _groups[key] = mb;
                    _order.Add((key, safeMat, safePart, mb));
                }
                return mb;
            }

            public List<BucketPart> Build()
            {
                var result = new List<BucketPart>(_order.Count);
                for (int i = 0; i < _order.Count; i++)
                {
                    var item = _order[i];
                    if (item.mb.VertexCount == 0) continue;
                    result.Add(new BucketPart
                    {
                        Mat = item.mat,
                        Part = item.part,
                        Mesh = item.mb.ToMesh(item.key),
                    });
                }
                return result;
            }
        }

        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>(256);
            private readonly List<Vector3> _norms = new List<Vector3>(256);
            private readonly List<Vector2> _uvs = new List<Vector2>(256);
            private readonly List<int> _tris = new List<int>(384);

            public int VertexCount => _verts.Count;

            public void AddTriangle(Vector3 a, Vector2 ua, Vector3 b, Vector2 ub, Vector3 c, Vector2 uc, Vector3 n)
            {
                int i = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c);
                _norms.Add(n); _norms.Add(n); _norms.Add(n);
                _uvs.Add(ua); _uvs.Add(ub); _uvs.Add(uc);
                _tris.Add(i); _tris.Add(i + 1); _tris.Add(i + 2);
            }

            public void AddQuad(Vector3 a, Vector2 ua, Vector3 b, Vector2 ub, Vector3 c, Vector2 uc, Vector3 d, Vector2 ud, Vector3 n)
            {
                int i = _verts.Count;
                _verts.Add(a); _verts.Add(b); _verts.Add(c); _verts.Add(d);
                _norms.Add(n); _norms.Add(n); _norms.Add(n); _norms.Add(n);
                _uvs.Add(ua); _uvs.Add(ub); _uvs.Add(uc); _uvs.Add(ud);
                _tris.Add(i); _tris.Add(i + 1); _tris.Add(i + 2);
                _tris.Add(i); _tris.Add(i + 2); _tris.Add(i + 3);
            }

            public void AppendTransformedTo(MeshBuilder target, Vector3 pos, Quaternion rot)
            {
                int baseIdx = target._verts.Count;
                for (int i = 0; i < _verts.Count; i++)
                {
                    target._verts.Add(pos + rot * _verts[i]);
                    target._norms.Add(rot * _norms[i]);
                    target._uvs.Add(_uvs[i]);
                }
                for (int i = 0; i < _tris.Count; i++)
                {
                    target._tris.Add(baseIdx + _tris[i]);
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (_verts.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(_verts);
                mesh.SetNormals(_norms);
                mesh.SetUVs(0, _uvs);
                mesh.SetTriangles(_tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
