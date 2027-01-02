using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TenTides.Core.MapGen;
using TenTides.Map;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.TerrainView
{
    /// <summary>
    /// Vành đồi núi chỉ để nhìn quanh bản đồ war trên đất liền, không va chạm. Gần mép dùng đúng độ cao giải tích mà
    /// server dùng ngoài bản đồ (tankGround); xa mới dâng thành núi rồi tan vào sương.
    /// </summary>
    public static class FarTerrain
    {
        public const string RootName = "FarTerrain";
        public const float OuterRadius = 2350f;
        /// <summary>Trong khoảng này ngoài mép không dâng núi và không cao hơn đất mép + NearRise.</summary>
        public const float NearBand = 150f;
        public const float NearRise = 24f;
        public const int ColumnsPerSide = 128;
        public const int TreeCount = 2200;
        private const int ControlRes = 160;

        private static readonly int ForestId = Shader.PropertyToID("_TT_FarForest");
        private static ITerrain _ground;
        private static float _half, _sea;

        /// <summary>Mặt núi (chỉ client biết) ở điểm web (x, z) ngoài bản đồ; âm vô cực nếu trong bản đồ hay không có vành.</summary>
        public static double Floor(double webX, double webZ) =>
            _ground == null || (Math.Abs(webX) <= _half && Math.Abs(webZ) <= _half)
                ? double.NegativeInfinity
                : Height(_ground, (float)-webX, (float)webZ, _half, _sea);

        internal static void Forget(ITerrain ground)
        {
            if (ReferenceEquals(_ground, ground)) _ground = null;
        }

        private static readonly float[] Rows =
            { 0, 4, 10, 18, 30, 45, 65, 90, 120, 150, 195, 250, 315, 390, 470, 560, 660, 780, 930, 1100, 1300, 1500, 1720, 1950, 2100 };

        /// <summary>Chỉ bản đồ đất liền; normandy/alamein/frontier/island/naval có biển thật nên giữ nguyên.</summary>
        public static bool Applies(string mapId) =>
            mapId == "dienbien" || mapId == "phadin" || mapId == "verdun" || mapId == "stalingrad";

        /// <summary>Độ cao (m) ở điểm Unity (x, z) ngoài hoặc trong bản đồ.</summary>
        public static float Height(ITerrain ground, float x, float z, float half, float seaLevel)
        {
            float cx = Mathf.Clamp(x, -half, half), cz = Mathf.Clamp(z, -half, half);
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
            float h = (float)ground.HeightAt(-x, z);
            if (d <= 0f) return h;
            h = Mathf.Min(h, (float)ground.HeightAt(-cx, cz) + NearRise);
            float land = Smooth(seaLevel + 0.5f, seaLevel + 4f, h); // lòng sông chạy tiếp ra xa, không bị núi bịt
            float a = Mathf.PerlinNoise(x / 190f + 11.3f, z / 190f + 5.7f);
            float b = Mathf.PerlinNoise(x / 420f + 3.1f, z / 420f + 17.9f);
            return h + land * (Smooth(NearBand, 600f, d) * (10f + 70f * a) + Smooth(600f, 1400f, d) * (10f + 140f * b));
        }

        public static GameObject Build(LoadedMap map)
        {
            if (map?.Root == null || map.Terrain == null || map.Meta == null) return null;
            Transform old = map.Root.transform.Find(RootName);
            if (old != null) Destroy(old.gameObject);
            _ground = null;
            Shader.SetGlobalVector(ForestId, Vector4.zero);
            if (!Applies(map.MapId)) return null;

            var watch = System.Diagnostics.Stopwatch.StartNew();
            ITerrain ground = WarMaps.TerrainOf(map.MapId);
            TerrainData td = map.TerrainData;
            Vector3 tp = map.Terrain.transform.position;
            float half = td.size.x * 0.5f, sea = map.Meta.seaLevel;

            _ground = ground;
            _half = half;
            _sea = sea;
            string biome = map.Meta.biome;
            if (biome == "jungle" || biome == "temperate") Shader.SetGlobalColor(ForestId, new Color(0.10f, 0.17f, 0.06f, 0.92f));

            var root = new GameObject(RootName);
            root.transform.SetParent(map.Root.transform, false);
            var owned = root.AddComponent<FarTerrainAssets>();
            owned.Ground = ground;
            Material groundMat = GroundMaterial(map, ground, half, owned);
            var treeMats = new[] { TreeMaterial(biome, 1f, owned), TreeMaterial(biome, 1.35f, owned) };

            // Lưới cột × hàng quanh chu vi; cột i nằm trên mép vuông, hàng cuối trên đường tròn OuterRadius.
            int cols = ColumnsPerSide * 4, rows = Rows.Length;
            var grid = new Vector3[cols, rows];
            // Độ cao giải tích thuần C# nên chia luồng; hàng mép lấy từ Terrain (chỉ luồng chính).
            Parallel.For(0, cols, c =>
            {
                Vector2 edge = Perimeter(c, half);
                Vector2 outer = edge.normalized * OuterRadius;
                for (int r = 0; r < rows; r++)
                {
                    Vector2 p = Vector2.Lerp(edge, outer, Rows[r] / Rows[rows - 1]);
                    grid[c, r] = new Vector3(p.x, r == 0 ? 0f : Height(ground, p.x, p.y, half, sea), p.y);
                }
            });
            for (int c = 0; c < cols; c++) grid[c, 0].y = map.Terrain.SampleHeight(new Vector3(grid[c, 0].x, 0f, grid[c, 0].z)) + tp.y;

            int tris = 0;
            for (int side = 0; side < 4; side++)
            {
                Mesh mesh = SideMesh(grid, side, half);
                tris += (int)mesh.GetIndexCount(0) / 3;
                Add(root.transform, "Ground" + side, mesh, groundMat, owned);
            }
            var rng = new System.Random(1954);
            for (int side = 0; side < 8; side++)
            {
                Mesh mesh = TreeMesh(ground, rng, side % 4, half, sea, TreeCount / 8);
                tris += (int)mesh.GetIndexCount(0) / 3;
                Add(root.transform, "Trees" + side, mesh, treeMats[side / 4], owned);
            }
            Debug.Log($"[FarTerrain] {map.MapId} tris={tris} draws=12 ms={watch.ElapsedMilliseconds}");
            return root;
        }

        /// <summary>Điểm thứ c (0..4·ColumnsPerSide) trên mép vuông.</summary>
        private static Vector2 Perimeter(int c, float half)
        {
            int side = c / ColumnsPerSide % 4;
            float t = Mathf.Lerp(-half, half, c % ColumnsPerSide / (float)ColumnsPerSide);
            switch (side)
            {
                case 0: return new Vector2(t, -half);
                case 1: return new Vector2(half, t);
                case 2: return new Vector2(-t, half);
                default: return new Vector2(-half, -t);
            }
        }

        private static Mesh SideMesh(Vector3[,] grid, int side, float half)
        {
            int cols = grid.GetLength(0), rows = grid.GetLength(1), w = ColumnsPerSide + 1, h = rows + 1;
            var v = new Vector3[w * h];
            var n = new Vector3[w * h];
            var uv = new Vector2[w * h];
            for (int i = 0; i < w; i++)
            {
                int c = (side * ColumnsPerSide + i) % cols;
                for (int j = 0; j < h; j++)
                {
                    int r = Mathf.Max(0, j - 1), k = j * w + i;
                    Vector3 p = grid[c, r];
                    Vector3 around = grid[(c + 1) % cols, r] - grid[(c + cols - 1) % cols, r];
                    Vector3 outward = grid[c, Mathf.Min(rows - 1, r + 1)] - grid[c, Mathf.Max(0, r - 1)];
                    Vector3 normal = Vector3.Cross(around, outward).normalized;
                    n[k] = normal.y < 0f ? -normal : normal;
                    // Hàng 0 là váy thụt vào trong và hạ xuống, che khe giữa lưới thô và LOD địa hình.
                    if (j == 0) p = new Vector3(p.x - Mathf.Sign(p.x) * 1.5f, p.y - 5f, p.z - Mathf.Sign(p.z) * 1.5f);
                    v[k] = p;
                    uv[k] = new Vector2(p.x, p.z) / (OuterRadius * 2f + 100f) + new Vector2(0.5f, 0.5f);
                }
            }
            var t = new List<int>((w - 1) * (h - 1) * 6);
            for (int j = 0; j < h - 1; j++)
            {
                for (int i = 0; i < w - 1; i++)
                {
                    int a = j * w + i, b = a + w;
                    bool up = Vector3.Cross(v[b + 1] - v[a], v[a + 1] - v[a]).y > 0f;
                    if (j == 0) up = Vector3.Cross(v[2 * w + i + 1] - v[w + i], v[w + i + 1] - v[w + i]).y > 0f;
                    t.Add(a); t.Add(up ? b + 1 : a + 1); t.Add(up ? a + 1 : b + 1);
                    t.Add(a); t.Add(up ? b : b + 1); t.Add(up ? b + 1 : b);
                }
            }
            var mesh = new Mesh { name = "FarGround" };
            mesh.vertices = v;
            mesh.normals = n;
            mesh.uv = uv;
            mesh.SetTriangles(t, 0);
            return mesh;
        }

        /// <summary>Tán rừng xa: từng mảng 5–11 vòm thấp mép sát đất, không cây lẻ hình thoi.</summary>
        private static Mesh TreeMesh(ITerrain ground, System.Random rng, int side, float half, float sea, int count)
        {
            const int Sides = 5;
            var v = new List<Vector3>(count * (Sides * 2 + 1));
            var t = new List<int>(count * Sides * 9);
            Vector2 centre = Vector2.zero;
            int left = 0;
            for (int made = 0, tries = 0; made < count && tries < count * 4; tries++)
            {
                if (left <= 0)
                {
                    Vector2 edge = Perimeter(side * ColumnsPerSide + rng.Next(ColumnsPerSide), half);
                    // Bình phương để dày gần mép, thưa dần ra xa.
                    double s = rng.NextDouble();
                    centre = Vector2.Lerp(edge, edge.normalized * OuterRadius, (float)(s * s) * 0.4f + 0.01f);
                    left = 5 + rng.Next(7);
                }
                left--;
                Vector2 p = centre + new Vector2((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f) * 38f;
                float outX = Mathf.Max(0f, Mathf.Abs(p.x) - half), outZ = Mathf.Max(0f, Mathf.Abs(p.y) - half);
                float d = Mathf.Sqrt(outX * outX + outZ * outZ);
                if (d < 4f) continue;
                float y = Height(ground, p.x, p.y, half, sea);
                if (y < sea + 1f) continue;
                // Sát mép cỡ một tán cây thật, xa thì một vòm là cả đám cây.
                float grow = Smooth(20f, 250f, d);
                float radius = Mathf.Lerp(3f, 7f, grow) * (0.8f + 0.5f * (float)rng.NextDouble());
                float height = Mathf.Lerp(6f, 8f, grow) * (0.75f + 0.5f * (float)rng.NextDouble());
                int first = v.Count;
                float turn = (float)rng.NextDouble() * Mathf.PI;
                for (int ring = 0; ring < 2; ring++)
                {
                    for (int i = 0; i < Sides; i++)
                    {
                        float a = turn + i * Mathf.PI * 2f / Sides + ring * 0.6f;
                        float r = radius * (ring == 0 ? 1f : 0.68f) * (0.75f + 0.5f * (float)rng.NextDouble());
                        float lift = ring == 0 ? 0.6f : height * (0.62f + 0.2f * (float)rng.NextDouble());
                        v.Add(new Vector3(p.x + Mathf.Cos(a) * r, y + lift - (ring == 0 ? 1.5f : 0f), p.y + Mathf.Sin(a) * r));
                    }
                }
                v.Add(new Vector3(p.x, y + height, p.y));
                for (int i = 0; i < Sides; i++)
                {
                    int j = (i + 1) % Sides;
                    t.Add(first + i); t.Add(first + Sides + i); t.Add(first + j);
                    t.Add(first + j); t.Add(first + Sides + i); t.Add(first + Sides + j);
                    t.Add(first + Sides + i); t.Add(first + Sides * 2); t.Add(first + Sides + j);
                }
                made++;
            }
            var mesh = new Mesh { name = "FarTrees" };
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        /// <summary>URP Terrain Lit trên lưới thường: cùng vân, cùng luật trộn và cùng pha lặp với địa hình chơi.</summary>
        private static Material GroundMaterial(LoadedMap map, ITerrain ground, float half, FarTerrainAssets owned)
        {
            float span = OuterRadius * 2f + 100f, sea = map.Meta.seaLevel;
            var heights = new float[ControlRes, ControlRes];
            Parallel.For(0, ControlRes, j =>
            {
                for (int i = 0; i < ControlRes; i++)
                {
                    float x = ((i + 0.5f) / ControlRes - 0.5f) * span, z = ((j + 0.5f) / ControlRes - 0.5f) * span;
                    heights[j, i] = Height(ground, x, z, half, sea) - sea;
                }
            });
            string biome = map.Meta.biome;
            float[,,] weights = TerrainSplatRules.Compute(heights, span / ControlRes, new List<TerrainHub>(), TerrainBiomeSets.RuleKindFor(biome));
            string[] slots = TerrainBiomeSets.For(biome);
            var pixels = new Color[ControlRes * ControlRes];
            for (int j = 0; j < ControlRes; j++)
            {
                for (int i = 0; i < ControlRes; i++)
                {
                    var c = new Color(0f, 0f, 0f, 0f);
                    for (int k = 0, layer = 0; k < TerrainBiomeSets.Channels; k++)
                    {
                        if (slots[k] != null) c[layer++] = weights[j, i, k];
                    }
                    pixels[j * ControlRes + i] = c;
                }
            }
            var control = new Texture2D(ControlRes, ControlRes, TextureFormat.RGBA32, false, true) { name = "FarControl", wrapMode = TextureWrapMode.Clamp };
            control.SetPixels(pixels);
            control.Apply();
            owned.Items.Add(control);

            var mat = new Material(ShaderLibrary.Find(ShaderLibrary.SnowLitName)) { name = "FarGround" };
            owned.Items.Add(mat);
            mat.SetTexture("_Control", control);
            TerrainLayer[] layers = map.TerrainData.terrainLayers;
            Vector3 tp = map.Terrain.transform.position;
            for (int i = 0; i < Mathf.Min(4, layers.Length); i++)
            {
                TerrainLayer l = layers[i];
                string splat = "_Splat" + i;
                mat.SetTexture(splat, l.diffuseTexture);
                mat.SetTextureScale(splat, new Vector2(span / l.tileSize.x, span / l.tileSize.y));
                mat.SetTextureOffset(splat, new Vector2(Mathf.Repeat((-span * 0.5f - tp.x) / l.tileSize.x, 1f), Mathf.Repeat((-span * 0.5f - tp.z) / l.tileSize.y, 1f)));
                mat.SetVector("_DiffuseRemapScale" + i, l.diffuseRemapMax - l.diffuseRemapMin);
                mat.SetFloat("_Smoothness" + i, 0f);
                mat.SetFloat("_Metallic" + i, 0f);
            }
            mat.SetFloat("_NumLayersCount", layers.Length);
            return mat;
        }

        private static Material TreeMaterial(string biome, float shade, FarTerrainAssets owned)
        {
            var mat = new Material(ShaderLibrary.ResolveLit()) { name = "FarTrees" };
            owned.Items.Add(mat);
            Color c = biome == "mud" ? new Color(0.24f, 0.2f, 0.15f)
                : biome == "snow" ? new Color(0.33f, 0.36f, 0.33f)
                : new Color(0.15f, 0.22f, 0.07f);
            c = new Color(c.r * shade, c.g * shade, c.b * shade);
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Smoothness", 0f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_SpecularHighlights", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            return mat;
        }

        private static void Add(Transform parent, string name, Mesh mesh, Material mat, FarTerrainAssets owned)
        {
            owned.Items.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private static void Destroy(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
