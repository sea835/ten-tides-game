using System;
using System.Collections.Generic;
using TenTides.Map;
using TenTides.Settings;
using TenTides.TerrainView;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.GrassView
{
    /// <summary>
    /// Thảm cỏ quanh camera: hai vòng (gần dày, xa thưa) vẽ bằng Graphics.RenderMeshIndirect với một lưới cố định trong
    /// shader (vị trí tính trên GPU từ chỉ số instance, không có bộ đệm điểm và không cấp phát mỗi khung). Bản đồ được
    /// nướng một lần sau khi nạp (GrassBake): mật độ theo vân cỏ của terrain, cấm trong khối/dưới nước/dốc đứng/đường.
    /// Cỏ rạp quanh lính và xe qua GrassTrampler. Khác web: không dùng lưới chụp 1024² mà nướng theo mét của bản đồ.
    /// </summary>
    // ExecuteAlways: Awake/OnEnable cũng chạy ở Edit mode (test EditMode, ảnh dựng bằng camera tạm).
    [ExecuteAlways]
    public sealed class GrassField : MonoBehaviour
    {
        [Tooltip("Vật liệu TenTides/Grass/Blades (Assets/Materials/Vegetation/Grass.mat)")]
        [SerializeField] private Material grassMaterial;
        [Tooltip("Vân vỏ và atlas lá cho cây; gán vào MapVegetation.Art khi thức")]
        [SerializeField] private VegetationArt vegetationArt;
        [SerializeField] private RoomMapLoader mapLoader;

        private static readonly int HeightId = Shader.PropertyToID("_GrassHeight");
        private static readonly int MaskId = Shader.PropertyToID("_GrassMask");
        private static readonly int GroundColorId = Shader.PropertyToID("_GrassGroundColor");
        private static readonly int OriginId = Shader.PropertyToID("_GrassOrigin");
        private static readonly int TileId = Shader.PropertyToID("_RingTile");
        private static readonly int GridId = Shader.PropertyToID("_RingGrid");
        private static readonly int FadeId = Shader.PropertyToID("_RingFade");
        private static readonly int BladesId = Shader.PropertyToID("_ClumpBlades");
        private static readonly int LushId = Shader.PropertyToID("_LushColor");
        private static readonly int DryId = Shader.PropertyToID("_DryColor");
        private static readonly int CameraId = Shader.PropertyToID("_GrassCam");
        private static readonly int WindId = Shader.PropertyToID("_GrassWind");
        private static readonly int TrampleId = Shader.PropertyToID("_GrassTrample");
        private static readonly int TrampleCountId = Shader.PropertyToID("_GrassTrampleCount");

        /// <summary>Gió cỏ mặc định: hướng (0,8; 0,5), biên độ 0,22, độ giật 0 (giá trị cũ trước B-VIS-5).</summary>
        public static readonly Vector4 DefaultWind = new Vector4(0.8f, 0.5f, 0.22f, 0f);

        private Material _nearMat;
        private Material _farMat;
        private Mesh _blade;
        private Mesh _bladeFar;
        private GrassTierLayout _layout = GrassLayout.Low;
        private GraphicsQuality _quality = GraphicsQuality.Low;
        private bool _qualityForced;
        private GraphicsBuffer _argsNear;
        private GraphicsBuffer _argsFar;
        private MaterialPropertyBlock _mpbNear;
        private MaterialPropertyBlock _mpbFar;
        private readonly Vector4[] _trample = new Vector4[GrassTrampler.MaxPoints];
        private int _trampleCount;
        private Texture2D _heightTex;
        private Texture2D _maskTex;
        private Texture2D _groundTex;
        private LoadedMap _pending;
        private LoadedMap _built;
        private bool _subscribed;

        /// <summary>Đã nướng xong bản đồ hiện tại và sẵn sàng vẽ.</summary>
        public bool Ready { get; private set; }

        /// <summary>Bật/tắt vẽ cỏ (tuỳ chọn đồ hoạ, hoặc so sánh trước/sau).</summary>
        public bool Visible { get; set; } = true;

        /// <summary>Số điểm (khóm) cỏ của vòng gần/xa theo mức chất lượng hiện tại (trần GrassLayout.MaxInstances).</summary>
        public int NearInstances => _layout.Near.Count;
        public int FarInstances => _layout.Far.Count;
        /// <summary>Bố trí đang vẽ (theo GameSettings.quality hoặc SetQuality).</summary>
        public GrassTierLayout Layout => _layout;
        /// <summary>Mức chất lượng đang dùng.</summary>
        public GraphicsQuality Quality => _quality;
        public GraphicsBuffer NearArgs => _argsNear;
        public GraphicsBuffer FarArgs => _argsFar;

        private void Awake()
        {
            // MaterialPropertyBlock chỉ tạo được trong Awake/OnEnable, không ở trình khởi tạo trường.
            _mpbNear = new MaterialPropertyBlock();
            _mpbFar = new MaterialPropertyBlock();
            if (vegetationArt != null) MapVegetation.Art = vegetationArt;
        }

        private void OnEnable()
        {
            if (mapLoader == null) mapLoader = FindFirstObjectByType<RoomMapLoader>();
            if (grassMaterial == null)
            {
                Debug.LogError("[Grass] Thiếu vật liệu TenTides/Grass/Blades; không vẽ cỏ.");
                return;
            }

            if (!_qualityForced) _quality = GameSettings.Current.quality;
            _layout = GrassLayout.For(_quality);
            if (_nearMat == null) CreateRings();
            if (_blade == null) _blade = CreateClumpMesh(_layout.NearBlades);
            if (_bladeFar == null) _bladeFar = CreateClumpMesh(_layout.FarBlades);
            if (_argsNear == null)
            {
                _argsNear = CreateArgs(_blade, _layout.Near.Count);
                _argsFar = CreateArgs(_bladeFar, _layout.Far.Count);
            }

            // Gió mặc định (trời quang, không giật) khi chưa có AtmosphereController; có rồi thì nó đặt _GrassWind mỗi khung
            // theo thời tiết (WindMath) và không bị ghi đè ở đây.
            if (Shader.GetGlobalVector(WindId).sqrMagnitude < 1e-8f) Shader.SetGlobalVector(WindId, DefaultWind);
            // Nướng sau khi TerrainTexturer áp splat xong (MapLoaded gọi từng listener mỗi khung nên GrassField từng nướng trước khi có vân cỏ).
            TerrainTexturer.Applied += OnTerrainApplied;
            if (mapLoader != null && mapLoader.CurrentMap != null && ReferenceEquals(TerrainTexturer.LastApplied, mapLoader.CurrentMap))
            {
                if (Application.isPlaying) _pending = mapLoader.CurrentMap;
                else Build(mapLoader.CurrentMap);
            }

            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            _subscribed = true;
        }

        private void OnDisable()
        {
            if (_subscribed)
            {
                RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
                _subscribed = false;
            }
            TerrainTexturer.Applied -= OnTerrainApplied;
            _qualityForced = false;
            ReleaseMap();
            // Giải phóng bộ đệm và vật liệu ở đây (OnDestroy không luôn chạy trong Editor, dễ rò bộ đệm).
            _argsNear?.Dispose();
            _argsFar?.Dispose();
            _argsNear = null;
            _argsFar = null;
            Release(_nearMat);
            Release(_farMat);
            Release(_blade);
            Release(_bladeFar);
            _nearMat = null;
            _farMat = null;
            _blade = null;
            _bladeFar = null;
        }

        /// <summary>
        /// Đổi mức chất lượng cỏ (Thấp: bố trí cũ 1 lá/khóm; Trung bình/Cao: khóm nhiều lá). Dựng lại lưới khóm, bộ đệm
        /// đối số và lưới vòng; giữ ảnh đã nướng. Gọi tay thì ghi đè GameSettings cho tới khi tắt component.
        /// </summary>
        public void SetQuality(GraphicsQuality quality)
        {
            _qualityForced = true;
            ApplyQuality(quality);
        }

        private void ApplyQuality(GraphicsQuality quality)
        {
            _quality = quality;
            GrassTierLayout next = GrassLayout.For(quality);
            if (_nearMat == null) { _layout = next; return; }
            _layout = next;
            Release(_blade);
            Release(_bladeFar);
            _blade = CreateClumpMesh(_layout.NearBlades);
            _bladeFar = CreateClumpMesh(_layout.FarBlades);
            _argsNear?.Dispose();
            _argsFar?.Dispose();
            _argsNear = CreateArgs(_blade, _layout.Near.Count);
            _argsFar = CreateArgs(_bladeFar, _layout.Far.Count);
            SetRing(_nearMat, _layout.Near, _layout.NearBlades);
            SetRing(_farMat, _layout.Far, _layout.FarBlades);
        }

        private void OnTerrainApplied(LoadedMap map)
        {
            // Nướng sau khi TerrainTexturer áp splat xong; EditMode không có vòng Update nên nướng ngay.
            if (map == null) return;
            if (Application.isPlaying) _pending = map;
            else BuildNow(map);
        }

        private void Update()
        {
            if (!_qualityForced && _nearMat != null && GameSettings.Current.quality != _quality) ApplyQuality(GameSettings.Current.quality);
            if (_pending != null)
            {
                LoadedMap map = _pending;
                _pending = null;
                Build(map);
            }

            if (Ready && (mapLoader == null || mapLoader.CurrentMap != _built))
            {
                ReleaseMap();
            }

            Camera main = Camera.main;
            _trampleCount = GrassTrampler.Pack(GrassTrampler.Active, _trample, main != null ? main.transform.position : (Vector3?)null);
            Shader.SetGlobalVectorArray(TrampleId, _trample);
            Shader.SetGlobalInt(TrampleCountId, _trampleCount);
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!Ready || !Visible || camera.cameraType == CameraType.Preview) return;
            Draw(camera.transform.position);
        }

        /// <summary>Vẽ hai vòng quanh điểm nhìn (gọi cho từng camera). Không cấp phát: MPB và RenderParams dùng lại.</summary>
        public void Draw(Vector3 camera)
        {
            DrawRing(_nearMat, _mpbNear, _argsNear, _blade, _layout.Near, camera);
            DrawRing(_farMat, _mpbFar, _argsFar, _bladeFar, _layout.Far, camera);
        }

        private void DrawRing(Material mat, MaterialPropertyBlock mpb, GraphicsBuffer args, Mesh mesh, GrassRing ring, Vector3 camera)
        {
            if (mat == null || args == null || mesh == null) return;
            mpb.SetVector(CameraId, new Vector4(camera.x, camera.z, 0f, 0f));
            var rp = new RenderParams(mat)
            {
                worldBounds = new Bounds(camera, new Vector3(ring.Tile * 1.2f, 400f, ring.Tile * 1.2f)),
                matProps = mpb,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                // Bật BlendProbes để SampleSH đọc ánh sáng môi trường/trời (không thì cỏ khuất bóng tối đen).
                lightProbeUsage = LightProbeUsage.BlendProbes,
                layer = gameObject.layer,
            };
            Graphics.RenderMeshIndirect(rp, mesh, args, 1);
        }

        private void CreateRings()
        {
            _nearMat = new Material(grassMaterial) { name = "GrassNear" };
            _farMat = new Material(grassMaterial) { name = "GrassFar" };
            SetRing(_nearMat, _layout.Near, _layout.NearBlades);
            SetRing(_farMat, _layout.Far, _layout.FarBlades);
        }

        private static void SetRing(Material m, GrassRing ring, int blades)
        {
            m.SetFloat(BladesId, blades);
            m.SetFloat(TileId, ring.Tile);
            m.SetFloat(GridId, ring.Grid);
            m.SetVector(FadeId, new Vector4(ring.FadeInFrom, ring.FadeInTo, ring.FadeOutFrom, ring.FadeOutTo));
        }

        /// <summary>Nướng ngay bản đồ cho trước (dựng ảnh/test ở Edit mode khi không có vòng Update).</summary>
        public void BuildNow(LoadedMap map)
        {
            _pending = null;
            if (map != null) Build(map);
        }

        /// <summary>Nướng bản đồ đã nạp: độ cao (1 texel ≈ 1 m), mặt nạ mật độ/độ khô, rồi gắn vào hai vật liệu.</summary>
        private void Build(LoadedMap map)
        {
            ReleaseMap();
            TerrainData td = map.TerrainData;
            Terrain terrain = map.Terrain;
            if (td == null || terrain == null || _nearMat == null) return;

            Vector3 tp = terrain.transform.position;
            int res = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(td.size.x, td.size.z)), 128, 1024);
            var height = new float[res * res];
            for (int iz = 0; iz < res; iz++)
            {
                for (int ix = 0; ix < res; ix++)
                {
                    height[iz * res + ix] = td.GetInterpolatedHeight((ix + 0.5f) / res, (iz + 0.5f) / res) + tp.y;
                }
            }

            string biome = map.Meta != null ? map.Meta.biome : null;
            string[] channels = TerrainBiomeSets.For(biome);
            float[] grass = null;
            float[] path = null;
            Color[] layerColors = null;
            float[][] layerWeights = null;
            TerrainLayer[] layers = td.terrainLayers;
            if (layers != null && layers.Length > 0)
            {
                int grassLayer = channels.Length > 1 ? IndexOfLayer(layers, channels[1]) : -1;
                int pathLayer = -1;
                for (int k = 0; k < channels.Length; k++)
                {
                    if (channels[k] != null && channels[k].EndsWith("path", StringComparison.Ordinal)) pathLayer = IndexOfLayer(layers, channels[k]);
                }
                int aw = td.alphamapWidth;
                int ah = td.alphamapHeight;
                float[,,] alpha = td.GetAlphamaps(0, 0, aw, ah);
                if (grassLayer >= 0) grass = SampleLayer(alpha, grassLayer, res, aw, ah);
                if (pathLayer >= 0) path = SampleLayer(alpha, pathLayer, res, aw, ah);

                layerColors = new Color[layers.Length];
                layerWeights = new float[layers.Length][];
                for (int l = 0; l < layers.Length; l++)
                {
                    TerrainLayer tl = layers[l];
                    if (tl == null) continue;
                    Color mean = GrassLayout.LayerMeanColor(tl.name);
                    Vector4 tint = tl.diffuseRemapMax;
                    if (tint.x <= 0.001f && tint.y <= 0.001f && tint.z <= 0.001f) tint = Vector4.one;
                    layerColors[l] = new Color(
                        Mathf.Clamp01(mean.r * tint.x),
                        Mathf.Clamp01(mean.g * tint.y),
                        Mathf.Clamp01(mean.b * tint.z),
                        1f);
                    layerWeights[l] = l == grassLayer ? grass : (l == pathLayer ? path : SampleLayer(alpha, l, res, aw, ah));
                }
            }

            float cellMeters = Mathf.Max(td.size.x, td.size.z) / res;
            float boxPad = Mathf.Max(0.35f, cellMeters * 0.65f);
            List<Footprint> boxes = GrassBake.BuildFootprints(map.Placements?.boxes, boxPad);

            GrassMapData data = GrassBake.Compute(new GrassBakeInput
            {
                Res = res,
                Origin = new Vector2(tp.x, tp.z),
                Size = new Vector2(td.size.x, td.size.z),
                Height = height,
                Grass = grass,
                Path = path,
                Boxes = boxes,
                Paved = PavedAreas.Of(map.MapId, map.Placements),
                SeaLevel = map.Meta != null ? map.Meta.seaLevel : 0f,
                DefaultDensity = GrassLayout.DefaultDensityFor(biome),
                Dryness = GrassLayout.DrynessFor(biome),
                Biome = biome,
                LayerColors = layerColors,
                LayerWeights = layerWeights,
            });

            _heightTex = new Texture2D(res, res, TextureFormat.RFloat, false, true) { name = "GrassHeight", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _heightTex.SetPixelData(data.Height, 0);
            _heightTex.Apply(false, false);
            _maskTex = new Texture2D(res, res, TextureFormat.RGBA32, false, true) { name = "GrassMask", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _maskTex.SetPixels32(data.Mask);
            _maskTex.Apply(false, false);
            _groundTex = new Texture2D(res, res, TextureFormat.RGBA32, false, false) { name = "GrassGroundColor", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            _groundTex.SetPixels32(data.GroundColor);
            _groundTex.Apply(false, false);

            GrassLayout.PaletteFor(biome, out Color lush, out Color dry);
            Vector4 origin = new Vector4(tp.x, tp.z, td.size.x, td.size.z);
            foreach (Material m in new[] { _nearMat, _farMat })
            {
                m.SetTexture(HeightId, _heightTex);
                m.SetTexture(MaskId, _maskTex);
                m.SetTexture(GroundColorId, _groundTex);
                m.SetVector(OriginId, origin);
                m.SetColor(LushId, Linear(lush));
                m.SetColor(DryId, Linear(dry));
            }
            _built = map;
            Ready = true;
        }

        private void ReleaseMap()
        {
            Ready = false;
            _built = null;
            DestroyTexture(ref _heightTex);
            DestroyTexture(ref _maskTex);
            DestroyTexture(ref _groundTex);
        }

        private static int IndexOfLayer(TerrainLayer[] layers, string name)
        {
            if (name == null) return -1;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] != null && layers[i].name == name) return i;
            }
            return -1;
        }

        /// <summary>Lấy trọng số một kênh vân lên lưới res×res (lấy mẫu gần nhất từ ảnh alpha).</summary>
        private static float[] SampleLayer(float[,,] alpha, int layer, int res, int aw, int ah)
        {
            var w = new float[res * res];
            for (int iz = 0; iz < res; iz++)
            {
                int ay = Mathf.Min(ah - 1, (int)((iz + 0.5f) / res * ah));
                for (int ix = 0; ix < res; ix++)
                {
                    int ax = Mathf.Min(aw - 1, (int)((ix + 0.5f) / res * aw));
                    w[iz * res + ix] = alpha[ay, ax, layer];
                }
            }
            return w;
        }

        private static Color Linear(Color srgb) => QualitySettings.activeColorSpace == ColorSpace.Linear ? srgb.linear : srgb;

        private static void DestroyTexture(ref Texture2D tex)
        {
            if (tex == null) return;
            Release(tex);
            tex = null;
        }

        private static void Release(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private static GraphicsBuffer CreateArgs(Mesh mesh, int instanceCount)
        {
            var buf = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            buf.SetData(new[]
            {
                new GraphicsBuffer.IndirectDrawIndexedArgs { indexCountPerInstance = mesh.GetIndexCount(0), instanceCount = (uint)instanceCount },
            });
            return buf;
        }

        /// <summary>Một lá cỏ: 2 cột × 4 hàng (8 đỉnh, 6 tam giác). Toạ độ: x ∈ [-0,5; 0,5], y ∈ [0; 1] (đơn vị = chiều cao).</summary>
        /// <summary>Số lá tối đa mỗi khóm (shader băm lá theo id × 16 + chỉ số lá, nên tối đa 15; giữ 12 cho gọn).</summary>
        public const int MaxBladesPerClump = 12;

        public static Mesh CreateBladeMesh() => CreateClumpMesh(1);

        /// <summary>
        /// Một khóm `blades` lá (mỗi lá 8 đỉnh, 6 tam giác); z của đỉnh = chỉ số lá trong khóm (shader dùng để lệch vị trí,
        /// hướng, chiều cao, dáng từng lá).
        /// </summary>
        public static Mesh CreateClumpMesh(int blades)
        {
            blades = Mathf.Clamp(blades, 1, MaxBladesPerClump);
            var v = new Vector3[8 * blades];
            var idx = new List<int>(18 * blades);
            for (int b = 0; b < blades; b++)
            {
                int o = b * 8;
                for (int row = 0; row < 4; row++)
                {
                    v[o + row * 2] = new Vector3(-0.5f, row / 3f, b);
                    v[o + row * 2 + 1] = new Vector3(0.5f, row / 3f, b);
                }
                for (int row = 0; row < 3; row++)
                {
                    int a = o + row * 2;
                    idx.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
                }
            }
            var mesh = new Mesh { name = blades == 1 ? "GrassBlade" : "GrassClump" + blades, indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(v);
            mesh.SetIndices(idx, MeshTopology.Triangles, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 0.5f, blades * 0.5f), new Vector3(1f, 1f, blades + 1f));
            return mesh;
        }
    }
}
