using System;
using TenTides.Core.MapGen;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.CommsView
{
    /// <summary>
    /// Vẽ vùng an toàn trong thế giới cho solo/squad: tường trụ trong suốt có shader (TenTides/ZoneWall) quanh vùng hiện tại
    /// và đường trắng vòng kế tiếp bám mặt đất (LineRenderer, TenTides/ZoneLine). Đọc IslandState.zone mỗi khung,
    /// làm mượt bán kính bằng <see cref="ZoneSmoother"/>. Đặt ở Comms vì asmdef Map không tham chiếu ColyseusSDK (cần cho IslandState). Minimap giữ vòng riêng (MinimapElement), không đụng ở đây.
    /// TS: apps/client/src/game/battle/Effects.tsx dòng 94–145 (ZoneWall, NextZone).
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class ZoneWallView : MonoBehaviour
    {
        private const string WallShaderName = "TenTides/ZoneWall";
        private const string LineShaderName = "TenTides/ZoneLine";
        private const string WallShaderResource = "TenTidesZoneWall";
        private const string LineShaderResource = "TenTidesZoneLine";

        [Header("References")]
        [SerializeField] private NetClient netClient;
        [SerializeField] private RoomMapLoader roomMapLoader;

        [Header("Shaders (để trống thì nạp từ Resources)")]
        [SerializeField] private Shader wallShader;
        [SerializeField] private Shader lineShader;

        [Header("Vòng kế tiếp")]
        [SerializeField, Min(0.05f)] private float ringWidth = 0.6f;

        private readonly ZoneSmoother _smoother = new ZoneSmoother();
        private readonly Vector3[] _ringPoints = new Vector3[ZoneMath.RingSegments];

        private GameObject _wallObject;
        private Mesh _wallMesh;
        private Material _wallMaterial;
        private LineRenderer _line;
        private Material _lineMaterial;
        private string _ringKey = "";
        private LoadedMap _heightMap;
        private Func<double, double, double> _heightLookup;
        private bool _built;
        private bool _warnedShader;

        /// <summary>Tường đang hiện (sau lần Step gần nhất).</summary>
        public bool WallActive => _wallObject != null && _wallObject.activeSelf;

        /// <summary>Vòng kế tiếp đang hiện.</summary>
        public bool RingActive => _line != null && _line.gameObject.activeSelf;

        /// <summary>Transform của tường (vị trí = tâm vùng, scale = bán kính × bán kính × chiều cao).</summary>
        public Transform WallTransform => _wallObject != null ? _wallObject.transform : null;

        public Transform RingTransform => _line != null ? _line.transform : null;

        public int RingPointCount => _line != null ? _line.positionCount : 0;

        /// <summary>Điểm thứ i của vòng kế (toạ độ thế giới Unity). Dùng cho test và ảnh kiểm.</summary>
        public Vector3 GetRingPoint(int i) => _line.GetPosition(i);

        public Material WallMaterial => _wallMaterial;

        /// <summary>Gắn ZoneWallView vào host nếu chưa có trong cảnh (chỉ khi đang chạy game).</summary>
        public static ZoneWallView EnsureExists(GameObject host)
        {
            if (!Application.isPlaying || host == null) return null;
            ZoneWallView existing = FindFirstObjectByType<ZoneWallView>();
            return existing != null ? existing : host.AddComponent<ZoneWallView>();
        }

        private void Awake()
        {
            if (netClient == null) netClient = FindFirstObjectByType<NetClient>();
            if (roomMapLoader == null) roomMapLoader = FindFirstObjectByType<RoomMapLoader>();
        }

        private void OnDestroy()
        {
            DestroyUnityObject(_wallMesh);
            DestroyUnityObject(_wallMaterial);
            DestroyUnityObject(_lineMaterial);
            DestroyUnityObject(_wallObject);
            _wallObject = null;
            _line = null;
            _built = false;
        }

        private void Update()
        {
            IslandState state = netClient != null && netClient.Room != null ? netClient.Room.State : null;
            LoadedMap map = roomMapLoader != null ? roomMapLoader.CurrentMap : null;
            Step(state, Time.unscaledDeltaTime, ResolveHeight(map));
        }

        /// <summary>
        /// Một khung: cập nhật tường và vòng kế theo state.zone. heightAtWeb(x, z) trả độ cao đất ở toạ độ web
        /// (null thì coi như 0). Gọi trực tiếp được trong EditMode (test, ảnh kiểm).
        /// </summary>
        public void Step(IslandState state, double dt, Func<double, double, double> heightAtWeb)
        {
            EnsureBuilt();
            ZoneState z = state != null ? state.zone : null;
            if (!_built || z == null)
            {
                SetActive(false, false);
                _smoother.Reset();
                return;
            }

            bool wallOn = ZoneMath.WallVisible(state.phase, state.battleMode, z.r);
            bool ringOn = ZoneMath.RingVisible(state.phase, z.r, z.nr);

            if (wallOn)
            {
                _smoother.Step(z.x, z.z, z.r, dt);
                Transform t = _wallObject.transform;
                t.position = ZoneMath.WebToUnity(_smoother.X, ZoneMath.WallBaseY, _smoother.Z);
                t.localScale = new Vector3((float)_smoother.R, ZoneMath.WallHeight, (float)_smoother.R);
            }
            else
            {
                _smoother.Reset();
            }

            if (ringOn)
            {
                UpdateRing(z, heightAtWeb);
            }

            SetActive(wallOn, ringOn);
        }

        private void SetActive(bool wall, bool ring)
        {
            if (_wallObject != null && _wallObject.activeSelf != wall) _wallObject.SetActive(wall);
            if (_line != null && _line.gameObject.activeSelf != ring) _line.gameObject.SetActive(ring);
        }

        private void UpdateRing(ZoneState z, Func<double, double, double> heightAtWeb)
        {
            string key = ZoneMath.RingKey(z.nx, z.nz, z.nr) + (heightAtWeb != null ? "h" : "0") + (_heightMap != null ? _heightMap.GetHashCode().ToString() : "");
            if (key == _ringKey) return;
            _ringKey = key;
            for (int i = 0; i < ZoneMath.RingSegments; i++)
            {
                ZoneMath.RingPoint(i, ZoneMath.RingSegments, z.nx, z.nz, z.nr, out double x, out double zz);
                double h = heightAtWeb != null ? heightAtWeb(x, zz) : 0.0;
                _ringPoints[i] = ZoneMath.WebToUnity(x, Math.Max(h, 0.0) + ZoneMath.RingLift, zz);
            }
            _line.positionCount = ZoneMath.RingSegments;
            _line.SetPositions(_ringPoints);
        }

        private Func<double, double, double> ResolveHeight(LoadedMap map)
        {
            if (ReferenceEquals(map, _heightMap) && _heightLookup != null) return _heightLookup;
            _heightMap = map;
            _heightLookup = BuildHeightLookup(map);
            _ringKey = "";
            return _heightLookup;
        }

        /// <summary>Hàm độ cao đất theo toạ độ web từ Terrain đã nạp, hoặc địa hình giải tích của bản đồ war.</summary>
        public static Func<double, double, double> BuildHeightLookup(LoadedMap map)
        {
            if (map == null) return null;
            Terrain terrain = map.Terrain;
            if (terrain != null)
            {
                return (wx, wz) => terrain.SampleHeight(new Vector3((float)-wx, 0f, (float)wz)) + terrain.transform.position.y;
            }
            if (!string.IsNullOrEmpty(map.MapId))
            {
                try
                {
                    ITerrain analytic = WarMaps.TerrainOf(map.MapId);
                    if (analytic != null) return analytic.HeightAt;
                }
                catch (ArgumentException)
                {
                    // Bản đồ solo/naval không thuộc WarMaps.
                }
            }
            return null;
        }

        private void EnsureBuilt()
        {
            if (_built) return;
            Shader ws = wallShader != null ? wallShader : (Resources.Load<Shader>(WallShaderResource) ?? ShaderLibrary.Find(WallShaderName));
            Shader ls = lineShader != null ? lineShader : (Resources.Load<Shader>(LineShaderResource) ?? ShaderLibrary.Find(LineShaderName));
            if (ws == null || ls == null)
            {
                if (!_warnedShader)
                {
                    _warnedShader = true;
                    Debug.LogWarning("[Zone] Không nạp được shader TenTides/ZoneWall hoặc TenTides/ZoneLine; không vẽ vùng an toàn.");
                }
                return;
            }

            _wallMesh = BuildWallMesh(ZoneMath.WallSegments);
            _wallMaterial = new Material(ws) { name = "ZoneWall (runtime)", renderQueue = (int)RenderQueue.Transparent + 4 };
            _wallObject = new GameObject("ZoneWall");
            _wallObject.transform.SetParent(transform, false);
            var mf = _wallObject.AddComponent<MeshFilter>();
            mf.sharedMesh = _wallMesh;
            var mr = _wallObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _wallMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.allowOcclusionWhenDynamic = false;
            _wallObject.SetActive(false);

            _lineMaterial = new Material(ls) { name = "ZoneLine (runtime)", renderQueue = (int)RenderQueue.Transparent + 3 };
            var lineGo = new GameObject("NextZoneRing");
            lineGo.transform.SetParent(transform, false);
            _line = lineGo.AddComponent<LineRenderer>();
            _line.sharedMaterial = _lineMaterial;
            _line.useWorldSpace = true;
            _line.loop = true;
            _line.positionCount = ZoneMath.RingSegments;
            _line.widthMultiplier = ringWidth;
            _line.numCapVertices = 0;
            _line.numCornerVertices = 0;
            _line.alignment = LineAlignment.View;
            _line.textureMode = LineTextureMode.Stretch;
            _line.shadowCastingMode = ShadowCastingMode.Off;
            _line.receiveShadows = false;
            _line.lightProbeUsage = LightProbeUsage.Off;
            _line.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _line.startColor = Color.white;
            _line.endColor = Color.white;
            lineGo.SetActive(false);

            _built = true;
        }

        /// <summary>
        /// Trụ hở hai đầu bán kính 1, cao 0..1 (uv.y = độ cao chuẩn hoá). Giống CylinderGeometry(1, 1, 1, n, 1, true).translate(0, 0.5, 0).
        /// </summary>
        public static Mesh BuildWallMesh(int segments)
        {
            int n = Mathf.Max(3, segments);
            var verts = new Vector3[(n + 1) * 2];
            var uvs = new Vector2[verts.Length];
            var tris = new int[n * 6];
            for (int i = 0; i <= n; i++)
            {
                float a = (float)i / n * Mathf.PI * 2f;
                float cx = Mathf.Cos(a);
                float cz = Mathf.Sin(a);
                verts[i * 2] = new Vector3(cx, 0f, cz);
                verts[i * 2 + 1] = new Vector3(cx, 1f, cz);
                uvs[i * 2] = new Vector2((float)i / n, 0f);
                uvs[i * 2 + 1] = new Vector2((float)i / n, 1f);
            }
            for (int i = 0; i < n; i++)
            {
                int b = i * 2;
                int t = i * 6;
                tris[t] = b;
                tris[t + 1] = b + 1;
                tris[t + 2] = b + 2;
                tris[t + 3] = b + 2;
                tris[t + 4] = b + 1;
                tris[t + 5] = b + 3;
            }
            var mesh = new Mesh { name = "ZoneWallCylinder" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
