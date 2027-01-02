using System;
using System.Collections.Generic;
using TenTides.Core.Combat;
using TenTides.Core.MapGen;
using TenTides.FxGuards;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Map
{
    /// <summary>
    /// Cây, cỏ cao và đồ vặt của bản đồ. Ma trận dựng một lần lúc nạp; mỗi khung chỉ gọi Graphics.RenderMeshInstanced
    /// cho các lô còn trong tầm (không cấp phát). Cỏ cao chia ô để cắt theo khoảng cách; thân cây có CapsuleCollider.
    /// </summary>
    public sealed partial class MapVegetation : IDisposable
    {
        /// <summary>Tên shader gió/instancing (Assets/Shaders/Vegetation). Phải có trong bản build (xem báo cáo).</summary>
        public const string ShaderName = "TenTides/Vegetation/Instanced";

        /// <summary>
        /// Vân vỏ, atlas lá và shader của cây (ScriptableObject trong cảnh, không AssetDatabase). Đặt trước khi nạp bản đồ
        /// (Grass.GrassField.Awake làm việc này). Null thì cây vẫn vẽ bằng màu, không vân.
        /// </summary>
        public static VegetationArt Art { get; set; }

        private const int MaxPerCall = 1023;
        /// <summary>Cỏ cao ngoài tầm này không vẽ (sương mù che phần xa, như web Vegetation far()).</summary>
        public const float GrassDrawDistance = 90f;
        private const float GrassCell = 24f;
        private const float TreeCell = 150f;
        private const float CanopyLodDistance = 115f;
        /// <summary>Mật độ cỏ cao theo m² (web Vegetation.tsx: fillPatches(world.tallGrass, 3.4, 16)).</summary>
        private const float GrassPerSquareMetre = 3.4f;
        private const float BoundsMargin = 8f;
        /// <summary>Cây cao tới ~17 m nên khung bao lô cây phải rộng hơn đồ sát đất.</summary>
        private const float TreeBoundsMargin = 20f;
        /// <summary>Cây sau lưng camera quá ngần này thì không gửi (vẫn giữ cây gần để bóng không mất).</summary>
        private const float BehindMargin = 40f;
        /// <summary>Gió tán cây rừng/dừa (m) và tốc độ; vỏ dùng cùng tốc độ để thân và tán lắc đồng pha.</summary>
        public const float TreeCrownWind = 0.30f;
        public const float TreeCrownSpeed = 1.2f;
        public const float PalmCrownWind = 0.30f;
        public const float PalmCrownSpeed = 1.4f;
        /// <summary>Phần _WindStrength của tán dời theo cả khối như thân (shader _TrunkShare); phần còn lại là cành lay riêng.</summary>
        public const float TreeTrunkShare = 0.35f;
        /// <summary>
        /// Vật liệu tán/dừa: Material.SetColor đổi sRGB → tuyến tính thêm một lần sau ToShaderColour nên lá ra rất tối (dừa gần đen).
        /// Hai hằng này đưa lá cũ về cùng dải albedo với tre/chuối (lục tuyến tính ~0,05–0,08 sau khi nhân atlas).
        /// </summary>
        public const float CanopyGain = 1.8f;
        public static readonly Color PalmFrondAlbedo = new Color(0.07f, 0.105f, 0.03f, 1f);
        private const float TwoPi = Mathf.PI * 2f;
        private const float Deg = Mathf.Rad2Deg;

        private sealed class Batch
        {
            public Mesh Mesh;
            public Matrix4x4[] Matrices;
            public RenderParams Params;
            public Vector3 Centre;
            public float Radius;
            public float MinDistance;
            public float CullDistance;
            /// <summary>Lô cây: Min/Cull xét theo từng cây, nên mỗi cây chỉ vẽ đúng một tầng.</summary>
            public bool PerTree;
            /// <summary>Lô khác cùng ma trận và tầng (vỏ cho lá) đã lọc cây: dùng lại kết quả.</summary>
            public Batch Source;
            public Matrix4x4[] Selected;
            public int SelectedCount;
        }

        private static readonly Plane[] Frustum = new Plane[6];

        private readonly List<Batch> _batches = new List<Batch>();
        private bool _subscribed;

        public int TreeCount { get; private set; }
        public int TreeColliderCount { get; private set; }
        public int TallGrassCount { get; private set; }
        public int ClutterCount { get; private set; }
        public int InstanceCount { get; private set; }
        public int DrawBatchCount => _batches.Count;
        public int VisibleBatchesLastCamera { get; private set; }

        private sealed class Ctx
        {
            public Terrain Terrain;
            public float SeaLevel;
            public LoadedMap Loaded;
            public Shader Shader;
            public string Biome;
            public VegetationArt Art;
            public BoxPlacement[] Boxes;
            public List<PavedAreas.Rect> Paved;
        }

        private static readonly Matrix4x4 Mirror = Matrix4x4.Scale(new Vector3(-1f, 1f, 1f));

        /// <summary>Dựng toàn bộ cây, cỏ, đồ vặt và collider thân cây. Trả về null nếu thiếu shader.</summary>
        public static MapVegetation Build(
            Transform parent,
            ScatterResult scatter,
            MapMeta meta,
            Terrain terrain,
            uint seed,
            LoadedMap loaded,
            Shader shader,
            BoxPlacement[] boxes = null)
        {
            VegetationArt art = Art;
            Shader use = art != null && art.vegetationShader != null ? art.vegetationShader : shader;
            if (use == null)
            {
                Debug.LogError($"[Map] Shader '{ShaderName}' not found; vegetation skipped.");
                return null;
            }

            var veg = new MapVegetation();
            var ctx = new Ctx
            {
                Terrain = terrain,
                SeaLevel = meta != null ? meta.seaLevel : 0f,
                Loaded = loaded,
                Shader = use,
                Biome = meta != null ? meta.biome : null,
                Art = art,
                Boxes = boxes,
                Paved = PavedAreas.Of(loaded.MapId, loaded.Placements),
            };

            veg.AddTrees(ctx, scatter.Trees, parent);
            veg.AddTallGrass(ctx, scatter.TallGrass, seed);
            veg.AddClutter(ctx, scatter.Clutter);
            veg.AddBattleDressing(ctx, scatter.Trees, meta != null ? meta.half : terrain.terrainData.size.x * 0.5f);
            veg.Subscribe();
            return veg;
        }

        /// <summary>Lớp vẽ của mọi lô (RenderParams.layer mặc định 0 = Default).</summary>
        public const int DrawLayer = 0;
        /// <summary>Số byte ma trận mỗi instance đẩy lên bộ đệm vòng GPU (Matrix4x4 = 16 float).</summary>
        public const int BytesPerInstance = 64;

        /// <summary>Tổng số lần Submit thực sự vẽ (đã qua bộ lọc camera) từ lúc khởi động; dùng cho probe/test.</summary>
        public static int SubmitCount { get; private set; }
        /// <summary>Số lần bỏ qua camera không thấy lớp Default (ViewModelCamera, camera xem trước…).</summary>
        public static int SkippedCameraCount { get; private set; }
        /// <summary>Số instance đã gửi cho camera vừa vẽ gần nhất (nhân 64 B = byte ma trận mỗi camera mỗi khung).</summary>
        public int InstancesLastCamera { get; private set; }
        /// <summary>Tổng instance gửi trong khung hiện tại (mọi camera), tự về 0 khi sang khung mới.</summary>
        public int InstancesThisFrame => _frameStamp == Time.frameCount ? _frameInstances : 0;
        private int _frameStamp = -1;
        private int _frameInstances;

        /// <summary>
        /// Camera có vẽ lớp Default không. ViewModelCamera (chỉ lớp súng), camera xem trước/phản chiếu thì không cần ma trận cây:
        /// trước đây mỗi camera đó vẫn nhận ~72 KB ma trận mỗi khung qua bộ đệm vòng GPU (Alamein: 1124 instance × 64 B).
        /// </summary>
        public static bool CameraSeesVegetation(Camera camera)
        {
            if (camera == null) return false;
            if (camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection) return false;
            return (camera.cullingMask & (1 << DrawLayer)) != 0;
        }

        /// <summary>Vẽ các lô trong tầm camera, chỉ khi camera thấy lớp Default (xem <see cref="CameraSeesVegetation"/>).</summary>
        public void Submit(Camera camera)
        {
            if (!CameraSeesVegetation(camera))
            {
                SkippedCameraCount++;
                VisibleBatchesLastCamera = 0;
                InstancesLastCamera = 0;
                return;
            }
            GeometryUtility.CalculateFrustumPlanes(camera, Frustum);
            Submit(camera.transform.position, camera.transform.forward, Frustum);
        }

        /// <summary>Vẽ các lô trong tầm camera. Gọi từ RenderPipelineManager.beginCameraRendering (cũng chạy ở Edit mode).</summary>
        public void Submit(Vector3 camera, Vector3 forward = default, Plane[] frustum = null)
        {
            SetAmbientGlobal();
            int visible = 0;
            int instances = 0;
            for (int i = 0; i < _batches.Count; i++)
            {
                Batch b = _batches[i];
                Matrix4x4[] data = b.Matrices;
                int count = data.Length;
                if (b.PerTree)
                {
                    Batch s = b.Source ?? b;
                    // Tầng xa không đổ bóng nên cây ngoài khung hình bỏ được; tầng gần giữ lại vì bóng của nó vẫn vào khung.
                    if (s == b) b.SelectedCount = SelectTrees(data, camera, forward, b.MinDistance, b.CullDistance, b.Selected, b.MinDistance > 0f ? frustum : null);
                    count = s.SelectedCount;
                    if (count == 0) continue;
                    data = s.Selected;
                }
                else
                {
                    float dist = Vector3.Distance(camera, b.Centre);
                    if (dist - b.Radius > b.CullDistance) continue;
                    if (b.MinDistance > 0f && dist + b.Radius <= b.MinDistance) continue;
                }
                Graphics.RenderMeshInstanced(b.Params, b.Mesh, 0, data, count);
                visible++;
                instances += count;
            }
            VisibleBatchesLastCamera = visible;
            InstancesLastCamera = instances;
            SubmitCount++;
            int frame = Time.frameCount;
            if (_frameStamp != frame)
            {
                _frameStamp = frame;
                _frameInstances = 0;
            }
            _frameInstances += instances;
        }

        private static readonly int AmbientShId = Shader.PropertyToID("_TTAmbientSH");
        private static readonly Vector4[] AmbientSh = new Vector4[7];

        private static void SetAmbientGlobal()
        {
            PackSh(RenderSettings.ambientProbe, AmbientSh);
            Shader.SetGlobalVectorArray(AmbientShId, AmbientSh);
        }

        /// <summary>SH L2 → 7 vector đúng thứ tự unity_SHAr..unity_SHC mà SampleSH9 đọc.</summary>
        public static void PackSh(in SphericalHarmonicsL2 sh, Vector4[] into)
        {
            for (int c = 0; c < 3; c++)
            {
                into[c] = new Vector4(sh[c, 3], sh[c, 1], sh[c, 2], sh[c, 0] - sh[c, 6]);
                into[3 + c] = new Vector4(sh[c, 4], sh[c, 5], sh[c, 6] * 3f, sh[c, 7]);
            }
            into[6] = new Vector4(sh[0, 8], sh[1, 8], sh[2, 8], 1f);
        }

        /// <summary>Chép vào <paramref name="into"/> các cây trong [min, max) mét quanh camera; trả về số cây.</summary>
        public static int SelectTrees(Matrix4x4[] all, Vector3 camera, Vector3 forward, float min, float max, Matrix4x4[] into, Plane[] frustum = null)
        {
            int n = 0;
            float min2 = min * min, max2 = max * max;
            for (int i = 0; i < all.Length; i++)
            {
                var d = new Vector3(all[i].m03 - camera.x, all[i].m13 - camera.y, all[i].m23 - camera.z);
                float d2 = d.sqrMagnitude;
                if (d2 < min2 || d2 >= max2 || Vector3.Dot(d, forward) < -BehindMargin) continue;
                if (frustum != null && !InSidePlanes(frustum, new Vector3(all[i].m03, all[i].m13, all[i].m23))) continue;
                into[n++] = all[i];
            }
            return n;
        }

        // Chỉ 4 mặt bên; quả cầu TreeBoundsMargin quanh gốc trùm cả cây cao nhất.
        private static bool InSidePlanes(Plane[] planes, Vector3 p)
        {
            for (int i = 0; i < 4; i++)
            {
                if (planes[i].GetDistanceToPoint(p) < -TreeBoundsMargin) return false;
            }
            return true;
        }

        /// <summary>Dáng, xoay (độ), hệ số cao và độ nghiêng của một cây, chỉ phụ thuộc vị trí nên giống nhau trên mọi máy.</summary>
        public static (int arch, float yaw, float height, Quaternion tilt) TreeLook(double x, double z)
        {
            unchecked
            {
                var rng = new Mulberry32((uint)(int)Math.Round(x * 10) * 73856093u ^ (uint)(int)Math.Round(z * 10) * 19349663u);
                int arch = Math.Min(TreeCanopyMeshes.ArchCount - 1, (int)(rng.Next() * TreeCanopyMeshes.ArchCount));
                float yaw = rng.Next() * 360f;
                float height = 0.8f + 0.45f * rng.Next();
                float dir = rng.Next() * TwoPi;
                // ≤ 3°: ở tầm ngực lệch dưới 10 cm so với collider thẳng đứng.
                Quaternion tilt = Quaternion.AngleAxis(rng.Next() * 3f, new Vector3(Mathf.Cos(dir), 0f, Mathf.Sin(dir)));
                return (arch, yaw, height, tilt);
            }
        }

        /// <summary>Hai tầng của một lưới cây: gần (có bóng) và xa.</summary>
        private void AddTreeLod(Mesh near, Mesh far, Material material, List<Matrix4x4> list, int shareFrom = -1)
        {
            int start = _batches.Count;
            AddBatches(near, material, list, castShadows: true, cull: CanopyLodDistance, perTree: true);
            AddBatches(far, material, list, castShadows: false, cull: float.MaxValue, minDist: CanopyLodDistance, perTree: true);
            int n = _batches.Count - start;
            if (shareFrom < 0 || start - shareFrom != n) return;
            for (int k = 0; k < n; k++)
            {
                if (_batches[start + k].Matrices.Length != _batches[shareFrom + k].Matrices.Length) continue;
                _batches[start + k].Source = _batches[shareFrom + k];
                _batches[start + k].Selected = null;
            }
        }

        public void Dispose()
        {
            if (_subscribed)
            {
                RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
                _subscribed = false;
            }
            _batches.Clear();
        }

        private void Subscribe()
        {
            if (_subscribed) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            _subscribed = true;
        }

        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType == CameraType.Preview) return;
            Submit(camera);
        }

        // ---------- Cây ----------

        private void AddTrees(Ctx c, List<MapTree> trees, Transform parent)
        {
            TreeCount = trees.Count;
            if (trees.Count == 0) return;

            Mesh palmTrunk = Track(c, VegetationMeshes.PalmTrunk());
            Mesh palmTrunkLod = Track(c, VegetationMeshes.PalmTrunk(far: true));
            Mesh palmCrown = Track(c, VegetationMeshes.PalmCrown());
            Mesh palmCrownLod = Track(c, VegetationMeshes.PalmCrown(far: true));

            // Thân và tán lắc cùng nhịp (cùng tốc độ/pha): tán dời đúng bằng ngọn thân (độ cao² của vỏ × TrunkSway = _WindStrength tán × TreeTrunkShare).
            Material barkMat = Mat(c, "VegBroadBark", Color.white, 0.10f, TreeCrownWind * TreeTrunkShare, TreeCrownSpeed);
            Bind(barkMat, c.Art?.barkAlbedo, c.Art?.barkNormal, c.Art?.barkArm, cutoff: 0f, translucency: 0f, barkMapping: true, shadowStrength: 1f, foliage: false);
            // Lá: xanh ô liu đã giảm bão hoà, mỗi thẻ một chùm lá nhỏ vẽ lúc nạp (LeafSprigAtlas, không lặp ô), tối ở lõi tán (_CrownAO), xuyên sáng mép, rung từng thẻ.
            Material leafMat = Mat(c, "VegBroadLeaf", CanopyColour(c.Biome), 0.22f, TreeCrownWind, TreeCrownSpeed);
            Texture2D sprigs = LeafSprigAtlas.Build();
            c.Loaded.TrackAsset(sprigs);
            SetCanopyColour(leafMat, CanopyColour(c.Biome));
            Bind(leafMat, sprigs, null, null, cutoff: LeafSprigAtlas.Cutoff, translucency: 0.35f, barkMapping: false, shadowStrength: 0.30f, foliage: true, bumpScale: 0.75f,
                trunkShare: TreeTrunkShare, leafFlutter: 0.22f, crownAo: 0.30f, leafTiles: 1f);
            Material palmBarkMat = Mat(c, "VegPalmBark", Color.white, 0.08f, PalmCrownWind * TreeTrunkShare, PalmCrownSpeed);
            Bind(palmBarkMat, c.Art?.barkAlbedo, c.Art?.barkNormal, c.Art?.barkArm, cutoff: 0f, translucency: 0f, barkMapping: true, shadowStrength: 1f, foliage: false);
            Material frondMat = Mat(c, "VegPalmFrond", Srgb("#6b7438"), 0.18f, PalmCrownWind, PalmCrownSpeed);
            SetLinearBase(frondMat, PalmFrondAlbedo);
            Bind(frondMat, c.Art?.palmFrond, null, null, cutoff: c.Art?.palmFrond != null ? 0.38f : 0f, translucency: 0.3f, barkMapping: false, shadowStrength: 0.45f, foliage: true,
                trunkShare: TreeTrunkShare, leafFlutter: 0.25f);

            var broad = new List<Matrix4x4>[TreeCanopyMeshes.ArchCount];
            for (int a = 0; a < broad.Length; a++) broad[a] = new List<Matrix4x4>();
            var palmTrunkM = new List<Matrix4x4>();
            var palmCrownM = new List<Matrix4x4>();
            var bamboo = new List<Matrix4x4>[TropicalMeshes.Shapes];
            var banana = new List<Matrix4x4>[TropicalMeshes.Shapes];
            for (int s = 0; s < TropicalMeshes.Shapes; s++)
            {
                bamboo[s] = new List<Matrix4x4>();
                banana[s] = new List<Matrix4x4>();
            }
            var forest = new List<MapTree>();
            bool jungle = c.Biome == "jungle";
            if (c.Biome == "snow")
            {
                // Tuyết đọng trên mặt ngửa thay cho nhuộm trắng cả tán.
                SetCanopyColour(leafMat, Color.Lerp(CanopyColour(null), CanopyColour(c.Biome), 0.35f));
                foreach (Material m in new[] { leafMat, frondMat, barkMat, palmBarkMat }) m.SetFloat("_Snow", 0.85f);
            }

            foreach (MapTree t in trees)
            {
                float gy = GroundY(c, t.X, t.Z);
                float lean = (float)t.Lean;
                var basePos = new Vector3((float)t.X, gy - 0.2f, (float)t.Z);

                TreeSpecies species = SpeciesFor(t.Kind, t.X, t.Z, t.Height, jungle, jungle && NearVillageOrWater(c, t.X, t.Z));
                if (species == TreeSpecies.Bamboo || species == TreeSpecies.Banana)
                {
                    var pose2 = TropicalPose(t, species, gy);
                    (species == TreeSpecies.Bamboo ? bamboo : banana)[pose2.shape].Add(pose2.matrix);
                }
                else if (species == TreeSpecies.Palm)
                {
                    float yaw = PalmYaw(t.Id, t.X, t.Z);
                    float xz = 1f + (lean + 0.25f) * 0.3f;
                    Matrix4x4 trunk = Matrix4x4.TRS(basePos, Quaternion.Euler(0f, yaw * Deg, 0f), new Vector3(xz, (float)t.Height, xz));
                    Vector3 top = trunk.MultiplyPoint3x4(new Vector3(0.9f, 1f, 0f));
                    TreePose pose = PoseOf(t.Id);
                    float crownScale = 0.85f + ((float)t.Height - 6f) / 10f;
                    Matrix4x4 crown = Matrix4x4.Translate(top) * EulerXyz(pose.Tilt) * Matrix4x4.Scale(Vector3.one * crownScale);
                    palmTrunkM.Add(Mirror * trunk);
                    palmCrownM.Add(Mirror * crown);
                }
                else
                {
                    forest.Add(t);
                    var look = TreeLook(t.X, t.Z);
                    var scale = new Vector3(lean, (float)t.Height * look.height + 0.2f, lean);
                    broad[look.arch].Add(Mirror * Matrix4x4.TRS(basePos, look.tilt * Quaternion.Euler(0f, look.yaw, 0f), scale));
                }
            }

            for (int a = 0; a < broad.Length; a++)
            {
                if (broad[a].Count == 0) continue;
                int bark = _batches.Count;
                AddTreeLod(Track(c, TreeCanopyMeshes.Bark(a)), Track(c, TreeCanopyMeshes.BarkLod(a)), barkMat, broad[a]);
                AddTreeLod(Track(c, TreeCanopyMeshes.Canopy(a)), Track(c, TreeCanopyMeshes.CanopyLod(a)), leafMat, broad[a], bark);
            }
            AddTreeLod(palmTrunk, palmTrunkLod, palmBarkMat, palmTrunkM);
            AddTreeLod(palmCrown, palmCrownLod, frondMat, palmCrownM);
            AddTropicalTrees(c, bamboo, banana);
            AddTreeFoot(c, forest, barkMat);
            AddTreeColliders(c, trees, parent);
        }

        /// <summary>Albedo tuyến tính của tán rừng cho một màu sRGB (bằng đường cũ × <see cref="CanopyGain"/>).</summary>
        public static Vector4 CanopyAlbedo(Color srgb)
        {
            Color c = ToShaderColour(srgb).linear * CanopyGain;
            return new Vector4(c.r, c.g, c.b, 1f);
        }

        /// <summary>_BaseColor khai kiểu Color nên Unity luôn đổi sang tuyến tính, kể cả khi đặt bằng SetVector (lá ra đen): đưa vào dạng gamma.</summary>
        public static void SetLinearBase(Material m, Color linear) => m.SetColor("_BaseColor", linear.gamma);

        private static void SetCanopyColour(Material m, Color srgb) => SetLinearBase(m, CanopyAlbedo(srgb));

        private static Mesh Track(Ctx c, Mesh mesh)
        {
            c.Loaded.TrackAsset(mesh);
            return mesh;
        }

        private static void AddCellMatrix(Dictionary<long, List<Matrix4x4>> cells, long key, Matrix4x4 m)
        {
            if (!cells.TryGetValue(key, out List<Matrix4x4> list))
            {
                list = new List<Matrix4x4>();
                cells[key] = list;
            }
            list.Add(m);
        }

        private void AddTreeColliders(Ctx c, List<MapTree> trees, Transform parent)
        {
            int world = LayerMask.NameToLayer("World");
            var root = new GameObject("TreeColliders");
            root.transform.SetParent(parent, false);
            if (world >= 0) root.layer = world;

            foreach (MapTree t in trees)
            {
                float radius = (float)WarKit.TrunkRadius(t);
                float height = Mathf.Max(2f * radius, (float)t.Height * (t.Kind == "palm" ? 1f : 0.95f));

                var go = new GameObject($"Trunk_{t.Id}");
                if (world >= 0) go.layer = world;
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(-(float)t.X, GroundY(c, t.X, t.Z), (float)t.Z);

                var cap = go.AddComponent<CapsuleCollider>();
                cap.direction = 1;
                cap.radius = radius;
                cap.height = height;
                cap.center = new Vector3(0f, height * 0.5f, 0f);
                TreeColliderCount++;
            }
        }

        // ---------- Cỏ cao ----------

        private void AddTallGrass(Ctx c, List<GrassPatch> patches, uint seed)
        {
            var rng = new System.Random(unchecked((int)seed) ^ 0x5A17);
            var cells = new Dictionary<long, List<Matrix4x4>>();
            int count = 0;
            Mesh tuft = VegetationMeshes.GrassTuft();
            c.Loaded.TrackAsset(tuft);
            Material grassMat = Mat(c, "VegTallGrass", TallGrassColour(c.Biome), 0.20f, 0.35f, 1.6f);
            if (c.Biome == "snow") grassMat.SetFloat("_Snow", 0.85f);
            Bind(grassMat, c.Art?.tallGrassAtlas, null, null, cutoff: c.Art?.tallGrassAtlas != null ? 0.35f : 0f, translucency: 0.7f, barkMapping: false, shadowStrength: 0.32f, foliage: true, leafFlutter: 0.12f);

            foreach (GrassPatch p in patches)
            {
                float radius = (float)p.Radius;
                int n = Mathf.RoundToInt(Mathf.PI * radius * radius * GrassPerSquareMetre);
                for (int i = 0; i < n; i++)
                {
                    double d = Math.Sqrt(rng.NextDouble()) * radius * 1.12;
                    double a = rng.NextDouble() * Math.PI * 2;
                    float x = (float)(p.X + Math.Cos(a) * d);
                    float z = (float)(p.Z + Math.Sin(a) * d);
                    double edge = d / radius;
                    if (edge > 0.8 && rng.NextDouble() < (edge - 0.8) * 3) continue;
                    float gy = GroundY(c, x, z);
                    if (gy < c.SeaLevel + 0.1f) continue;
                    float keep = PavedAreas.Keep(c.Paved, -x, z); // patch theo toạ độ web, Mirror lật x
                    if (keep < 1f && rng.NextDouble() >= keep) continue;

                    float height = (float)((1.5 + rng.NextDouble() * 0.6) * (1 - Math.Max(0, edge - 0.6) * 0.9));
                    float width = (float)(0.9 + rng.NextDouble() * 0.5);
                    float rot = (float)(rng.NextDouble() * TwoPi);
                    Matrix4x4 m = Mirror * Matrix4x4.TRS(new Vector3(x, gy - 0.05f, z), Quaternion.Euler(0f, rot * Deg, 0f), new Vector3(width, height, width));

                    long key = CellKey((int)Math.Floor(x / GrassCell), (int)Math.Floor(z / GrassCell));
                    if (!cells.TryGetValue(key, out List<Matrix4x4> list))
                    {
                        list = new List<Matrix4x4>();
                        cells[key] = list;
                    }
                    list.Add(m);
                    count++;
                }
            }

            foreach (List<Matrix4x4> list in cells.Values)
            {
                AddBatches(tuft, grassMat, list, castShadows: false, cull: GrassDrawDistance);
            }
            TallGrassCount = count;
        }

        // ---------- Đồ vặt ----------

        private void AddClutter(Ctx c, List<ClutterItem> items)
        {
            ClutterCount = items.Count;
            if (items.Count == 0) return;

            var kinds = new Dictionary<string, (Mesh mesh, Material mat, Vector3[] verts, List<Matrix4x4> list)>();
            foreach (ClutterItem it in items)
            {
                if (!kinds.TryGetValue(it.Prop, out var entry))
                {
                    entry = KindMesh(c, it.Prop);
                    kinds[it.Prop] = entry;
                }

                // Quay (yaw · nghiêng) · co giãn, rồi nâng để điểm thấp nhất của hình chạm đúng mặt đất (như web Clutter.tsx).
                Matrix4x4 rot = Matrix4x4.Rotate(Quaternion.Euler(0f, (float)it.Yaw * Deg, 0f)) * Matrix4x4.Rotate(Quaternion.Euler((float)it.Tilt * Deg, 0f, 0f));
                Matrix4x4 rs = rot * Matrix4x4.Scale(Vector3.one * (float)it.Scale);
                float low = float.MaxValue;
                foreach (Vector3 v in entry.verts) low = Mathf.Min(low, rs.MultiplyPoint3x4(v).y);
                Matrix4x4 m = Mirror * Matrix4x4.Translate(new Vector3((float)it.X, (float)it.Y - low, (float)it.Z)) * rs;
                entry.list.Add(m);
            }

            foreach (var kv in kinds)
            {
                AddBatches(kv.Value.mesh, kv.Value.mat, kv.Value.list, castShadows: true, cull: float.MaxValue);
            }
        }

        private (Mesh mesh, Material mat, Vector3[] verts, List<Matrix4x4> list) KindMesh(Ctx c, string prop)
        {
            Mesh mesh;
            Material mat;
            switch (prop)
            {
                case "tire":
                    mesh = VegetationMeshes.Tire();
                    mat = Mat(c, "VegTire", Srgb("#1f1d1b"), 0.05f, 0f, 1f, unityConvertsColour: true);
                    break;
                case "jerrycan":
                    mesh = VegetationMeshes.Jerrycan();
                    mat = Mat(c, "VegJerrycan", Srgb("#6b4a2e"), 0.08f, 0f, 1f, unityConvertsColour: true);
                    break;
                default:
                    mesh = VegetationMeshes.AmmoBox();
                    mat = Mat(c, "VegAmmoBox", Srgb("#5c6240"), 0.08f, 0f, 1f, unityConvertsColour: true);
                    break;
            }
            c.Loaded.TrackAsset(mesh);
            return (mesh, mat, mesh.vertices, new List<Matrix4x4>());
        }

        // ---------- Tiện ích ----------

        private void AddBatches(Mesh mesh, Material material, List<Matrix4x4> all, bool castShadows, float cull, float minDist = 0f, bool perTree = false)
        {
            var valid = new List<Matrix4x4>(all.Count);
            foreach (Matrix4x4 matrix in all)
            {
                if (FxRenderGuard.IsValidVegetationMatrix(matrix, mesh.bounds.extents)) valid.Add(matrix);
            }

            for (int start = 0; start < valid.Count; start += MaxPerCall)
            {
                int n = Mathf.Min(MaxPerCall, valid.Count - start);
                var arr = new Matrix4x4[n];
                Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int i = 0; i < n; i++)
                {
                    Matrix4x4 m = valid[start + i];
                    arr[i] = m;
                    Vector3 p = m.GetColumn(3);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }

                var bounds = new Bounds((min + max) * 0.5f, (max - min) + Vector3.one * (perTree ? TreeBoundsMargin : BoundsMargin) * 2f);
                var rp = new RenderParams(material)
                {
                    worldBounds = bounds,
                    shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    // Ambient lấy từ _TTAmbientSH toàn cục; BlendProbes bắt CPU tính probe cho từng instance.
                    lightProbeUsage = LightProbeUsage.Off,
                };
                _batches.Add(new Batch
                {
                    Mesh = mesh,
                    Matrices = arr,
                    Params = rp,
                    Centre = bounds.center,
                    Radius = bounds.extents.magnitude,
                    MinDistance = minDist,
                    CullDistance = cull,
                    PerTree = perTree,
                    Selected = perTree ? new Matrix4x4[n] : null,
                });
                InstanceCount += n;
            }
        }

        /// <summary>Gắn vân vỏ/lá cho vật liệu cây (null thì dùng mặc định của shader: trắng, không bump).</summary>
        private static void Bind(Material m, Texture2D albedo, Texture2D normal, Texture2D arm, float cutoff, float translucency, bool barkMapping, float shadowStrength = 1f, bool foliage = false, float bumpScale = 1f,
            float trunkShare = 0f, float leafFlutter = 0f, float crownAo = 0f, float leafTiles = 1f, float rigidSway = 0f)
        {
            m.SetTexture("_MainTex", albedo);
            m.SetTexture("_BumpMap", normal);
            m.SetTexture("_ARM", arm);
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_Translucency", translucency);
            m.SetFloat("_BarkMapping", barkMapping ? 1f : 0f);
            m.SetFloat("_UVTile", 0.5f);
            m.SetFloat("_ShadowStrength", shadowStrength);
            m.SetFloat("_Foliage", foliage ? 1f : 0f);
            m.SetFloat("_BumpScale", bumpScale);
            m.SetFloat("_TrunkShare", trunkShare);
            m.SetFloat("_LeafFlutter", leafFlutter);
            m.SetFloat("_CrownAO", crownAo);
            m.SetFloat("_LeafTiles", leafTiles);
            m.SetFloat("_RigidSway", rigidSway);
        }

        /// <summary>
        /// unityConvertsColour: Material.SetColor trên thuộc tính Color (không HDR) đã tự đổi sRGB → tuyến tính ở không gian Linear,
        /// nên đồ vặt phải truyền thẳng màu sRGB. Truyền .linear thêm lần nữa (ToShaderColour) làm màu bị bình phương: lốp #1f1d1b
        /// thành đen tuyệt đối (0,0,0), hộp đạn #5c6240 thành (17,17,1). Cây/cỏ giữ đường cũ vì màu của chúng đã chỉnh bằng mắt theo đó.
        /// </summary>
        private static Material Mat(Ctx c, string name, Color colour, float variation, float wind, float windSpeed, bool unityConvertsColour = false)
        {
            var m = new Material(c.Shader)
            {
                name = name,
                enableInstancing = true,
            };
            m.SetColor("_BaseColor", unityConvertsColour ? colour : ToShaderColour(colour));
            m.SetFloat("_Variation", variation);
            m.SetFloat("_WindStrength", wind);
            m.SetFloat("_WindSpeed", windSpeed);
            c.Loaded.TrackAsset(m);
            return m;
        }

        /// <summary>Độ cao mặt đất (world y) tại toạ độ web (x, z); Unity lật X nên đọc tại -x.</summary>
        private static float GroundY(Ctx c, double x, double z)
        {
            return c.Terrain.SampleHeight(new Vector3(-(float)x, 0f, (float)z)) + c.Terrain.transform.position.y;
        }

        private static long CellKey(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        /// <summary>Cỏ cao: tuyết phủ thì là cỏ khô màu rơm (giữ nguyên chỗ nấp, chỉ đổi màu).</summary>
        public static Color TallGrassColour(string biome) => biome == "snow" ? new Color(0.68f, 0.58f, 0.42f) : Hsl(0.21f, 0.38f, 0.48f);

        public static Color LeafColour(string biome)
        {
            Color leaf = Hsl(0.26f, 0.44f, 0.47f);
            switch (biome)
            {
                case "snow": return Color.Lerp(leaf, Srgb("#e4eaf0"), 0.62f);
                case "mud": return Color.Lerp(leaf, Srgb("#857050"), 0.55f);
                case "desert": return Color.Lerp(leaf, Srgb("#b0ad6c"), 0.45f);
                case "jungle": return Hsl(0.29f, 0.48f, 0.42f);
                default: return leaf;
            }
        }

        /// <summary>
        /// Màu nền vật liệu tán: LeafColour kéo về xám 30 % và tối 8 % (lá thật xanh ô liu xám-vàng, không neon); atlas lá vốn nhạt
        /// nên albedo cuối rơi khoảng G 60–90/255.
        /// </summary>
        public static Color CanopyColour(string biome)
        {
            Color leaf = LeafColour(biome);
            float g = leaf.grayscale;
            Color c = Color.Lerp(new Color(g, g, g, 1f), leaf, 0.7f) * 0.92f;
            c = Color.Lerp(c, new Color(0.57f, 0.56f, 0.32f), 0.45f); // ngả ô-liu
            c.a = 1f;
            return c;
        }

        private static Color Srgb(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out Color c);
            return c;
        }

        /// <summary>HSL → sRGB như three.js setHSL (màu web), trả về giá trị sRGB.</summary>
        private static Color Hsl(float h, float s, float l)
        {
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s;
            float p = 2f * l - q;
            return new Color(HueChannel(p, q, h + 1f / 3f), HueChannel(p, q, h), HueChannel(p, q, h - 1f / 3f), 1f);
        }

        private static float HueChannel(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }

        private static Color ToShaderColour(Color srgb)
        {
            return QualitySettings.activeColorSpace == ColorSpace.Linear ? srgb.linear : srgb;
        }

        private static Matrix4x4 EulerXyz(Vector3 radians)
        {
            return Matrix4x4.Rotate(Quaternion.Euler(radians.x * Deg, 0f, 0f))
                * Matrix4x4.Rotate(Quaternion.Euler(0f, radians.y * Deg, 0f))
                * Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, radians.z * Deg));
        }

        // ---------- Random theo id (cùng thuật toán với web nature.ts / battle.ts) ----------

        private struct TreePose
        {
            public float Draw;
            public Vector3 Tilt;
        }

        private static TreePose PoseOf(string id)
        {
            var rng = new Mulberry32(HashId(id));
            var pose = new TreePose { Draw = rng.Next() };
            float t0 = (rng.Next() - 0.5f) * 0.25f;
            float t1 = rng.Next() * TwoPi;
            float t2 = (rng.Next() - 0.5f) * 0.25f;
            pose.Tilt = new Vector3(t0, t1, t2);
            return pose;
        }

        /// <summary>Hướng cong của thân dừa (battle.ts palmYaw).</summary>
        private static float PalmYaw(string id, double x, double z)
        {
            float r = new Mulberry32(HashId(id)).Next();
            return (float)(-Math.Atan2(z, x)) + (r - 0.5f) * 0.8f;
        }

        private static uint HashId(string id)
        {
            uint h = 2166136261u;
            foreach (char ch in id) h = unchecked((h ^ ch) * 16777619u);
            return h;
        }

        private struct Mulberry32
        {
            private uint _state;

            public Mulberry32(uint seed) => _state = seed;

            public float Next()
            {
                unchecked
                {
                    uint t = _state += 0x6D2B79F5u;
                    t = (t ^ (t >> 15)) * (t | 1u);
                    t ^= t + (t ^ (t >> 7)) * (t | 61u);
                    return (t ^ (t >> 14)) / 4294967296f;
                }
            }
        }
    }
}
