using System;
using System.Collections.Generic;
using TenTides.Core.MapGen;
using UnityEngine;

namespace TenTides.Map
{
    public enum TreeSpecies { Forest, Palm, Bamboo, Banana }

    /// <summary>
    /// Loài cây theo chỗ (chỉ đổi HÌNH: vị trí và collider vẫn theo dữ liệu bản đồ), lau mép nước và thân cháy quanh hố bom
    /// (trang trí, không collider). Tre, chuối, lau chỉ ở bản đồ rừng nhiệt đới (biome "jungle").
    /// </summary>
    public sealed partial class MapVegetation
    {
        public const float VillageRadius = 45f;
        public const float WaterRadius = 32f;
        public const float ReedCull = 70f;
        public const float StumpCull = 90f;
        public const int MaxStumps = 180;

        /// <summary>Loài tại một cây của dữ liệu bản đồ; chỉ phụ thuộc vị trí nên giống nhau trên mọi máy.</summary>
        public static TreeSpecies SpeciesFor(string kind, double x, double z, double height, bool jungle, bool nearVillageOrWater)
        {
            bool palm = kind == "palm";
            if (!jungle) return palm ? TreeSpecies.Palm : TreeSpecies.Forest;
            float r = Roll(x, z, 0x1C3u);
            // Collider dừa cao bằng cây: chỗ cao hơn chuối thật thì giữ dừa, không để đạn trúng khoảng không.
            if (palm) return height <= TropicalMeshes.BananaMaxHeight && (nearVillageOrWater || r < 0.55f) ? TreeSpecies.Banana : TreeSpecies.Palm;
            return nearVillageOrWater && r < 0.65f ? TreeSpecies.Bamboo : TreeSpecies.Forest;
        }

        private static float Roll(double x, double z, uint salt) =>
            new Mulberry32(unchecked((uint)(int)Math.Round(x * 10) * 73856093u ^ (uint)(int)Math.Round(z * 10) * 19349663u ^ salt)).Next();

        /// <summary>Dáng và ma trận của tre/chuối: gốc đúng vị trí dữ liệu (lật X).</summary>
        public static (int shape, Matrix4x4 matrix) TropicalPose(MapTree t, TreeSpecies species, float groundY)
        {
            var rng = new Mulberry32(HashId(t.Id) ^ 0xBA3B00u);
            int shape = Math.Min(TropicalMeshes.Shapes - 1, (int)(rng.Next() * TropicalMeshes.Shapes));
            float yaw = rng.Next() * 360f;
            float size = rng.Next();
            Vector3 scale;
            if (species == TreeSpecies.Bamboo)
            {
                // Cao thấp theo dữ liệu; bề ngang theo Lean như collider (0,35·Lean).
                float tall = Mathf.Max(TropicalMeshes.BambooMinHeight, (float)t.Height * (0.9f + 0.2f * size));
                scale = new Vector3((float)t.Lean, tall, (float)t.Lean);
            }
            else
            {
                // Lưới chuối cao đúng 1: ngọn tán = đỉnh collider. Bề ngang 3 cỡ, không hẹp hơn thân va chạm.
                float wide = size < 0.33f ? 1f : size < 0.66f ? 1.1f : 1.2f;
                scale = new Vector3(wide, (float)t.Height, wide);
            }
            var pos = new Vector3((float)t.X, groundY, (float)t.Z);
            return (shape, Mirror * Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), scale));
        }

        private bool NearVillageOrWater(Ctx c, double x, double z)
        {
            if (c.Boxes != null)
            {
                foreach (BoxPlacement b in c.Boxes)
                {
                    if (b.building <= 0) continue;
                    double dx = b.x - x, dz = b.z - z;
                    if (dx * dx + dz * dz < VillageRadius * VillageRadius) return true;
                }
            }
            for (int k = 0; k < 16; k++)
            {
                double a = k * Math.PI / 4, r = k < 8 ? WaterRadius * 0.5 : WaterRadius;
                if (GroundY(c, x + Math.Cos(a) * r, z + Math.Sin(a) * r) < c.SeaLevel - 0.2f) return true;
            }
            return false;
        }

        private void AddTropicalTrees(Ctx c, List<Matrix4x4>[] bamboo, List<Matrix4x4>[] banana)
        {
            Material bambooMat = null, bananaMat = null;
            for (int s = 0; s < TropicalMeshes.Shapes; s++)
            {
                if (bamboo[s].Count > 0)
                {
                    // Tre cong theo độ cao (_HeightBend), lá rung nhẹ.
                    if (bambooMat == null) bambooMat = Foliage(c, "VegBambooLeaf", TropicalArt.Bamboo(), 0.55f, 1.3f, 0.2f, trunkShare: 0.6f, flutter: 0.1f, heightBend: true, flap: 0f);
                    AddTreeLod(Track(c, TropicalMeshes.Bamboo(s, false)), Track(c, TropicalMeshes.Bamboo(s, true)), bambooMat, bamboo[s]);
                }
                if (banana[s].Count > 0)
                {
                    // Lá chuối to phất chậm lên xuống (_Flap), không rung tần số cao (rách lưới).
                    if (bananaMat == null) bananaMat = Foliage(c, "VegBananaLeaf", TropicalArt.Banana(), 0.22f, 1.5f, 0.25f, trunkShare: 0.1f, flutter: 0f, heightBend: false, flap: 0.7f);
                    AddTreeLod(Track(c, TropicalMeshes.Banana(s, false)), Track(c, TropicalMeshes.Banana(s, true)), bananaMat, banana[s]);
                }
            }
        }

        private Material Foliage(Ctx c, string name, Color32[] pixels, float wind, float speed, float translucency, float trunkShare, float flutter, bool heightBend, float flap)
        {
            var tex = new Texture2D(TropicalArt.Size, TropicalArt.Size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = 4, filterMode = FilterMode.Trilinear };
            LeafSprigAtlas.SetMips(tex, pixels);
            tex.Apply(false, true); // bỏ bản sao CPU
            c.Loaded.TrackAsset(tex);
            Material m = Mat(c, name, Color.white, 0.18f, wind, speed);
            Bind(m, tex, null, null, cutoff: LeafSprigAtlas.Cutoff, translucency: translucency, barkMapping: false, shadowStrength: 0.45f, foliage: true, trunkShare: trunkShare, leafFlutter: flutter);
            bool reed = name == "VegReed";
            SetLinearBase(m, TropicalArt.Tint(pixels, reed ? TropicalArt.Size : TropicalArt.Size * 3 / 4, reed ? TropicalArt.ReedGreen : TropicalArt.LeafGreen,
                name == "VegBananaLeaf" ? TropicalArt.Size / 2 : 0)); // chuối đo trên lá xanh, không tính lá khô
            m.SetFloat("_HeightBend", heightBend ? 1f : 0f);
            m.SetFloat("_Flap", flap);
            return m;
        }

        /// <summary>Điểm khóm lau: dải đất mép nước (−0,35..+0,55 m quanh mặt nước) sát chỗ sâu hơn.</summary>
        public static List<Vector2> ReedSpots(Func<double, double, float> height, float half, float sea)
        {
            var spots = new List<Vector2>();
            const float step = 2.2f;
            for (float gx = -half + 4f; gx < half - 4f; gx += step)
            {
                for (float gz = -half + 4f; gz < half - 4f; gz += step)
                {
                    float x = gx + (Roll(gx, gz, 0x5EEDu) - 0.5f) * step;
                    float z = gz + (Roll(gx, gz, 0xEEDu) - 0.5f) * step;
                    float h = height(x, z) - sea;
                    if (h < -0.35f || h > 0.55f) continue;
                    // Bỏ bớt để bờ còn chỗ trống nhìn qua và lội qua.
                    if (Roll(gx, gz, 0xD0u) > 0.6f) continue;
                    if (height(x + 4f, z) < sea - 0.5f || height(x - 4f, z) < sea - 0.5f || height(x, z + 4f) < sea - 0.5f || height(x, z - 4f) < sea - 0.5f)
                        spots.Add(new Vector2(x, z));
                }
            }
            return spots;
        }

        /// <summary>Tâm hố bom đọc từ địa hình: thấp hơn cả tám điểm quanh nó 3 m (hào chạy dài nên không lọt).</summary>
        public static List<Vector2> CraterCentres(Func<double, double, float> height, float half, float sea)
        {
            var found = new List<Vector2>();
            for (float x = -half + 6f; x < half - 6f; x += 2f)
            {
                for (float z = -half + 6f; z < half - 6f; z += 2f)
                {
                    float h = height(x, z);
                    if (h < sea + 0.2f) continue;
                    bool bowl = true;
                    for (int k = 0; k < 8 && bowl; k++)
                    {
                        float a = k * Mathf.PI / 4f;
                        bowl = height(x + Mathf.Cos(a) * 3f, z + Mathf.Sin(a) * 3f) - h > 0.3f;
                    }
                    if (!bowl) continue;
                    var p = new Vector2(x, z);
                    if (!found.Exists(q => (q - p).sqrMagnitude < 64f)) found.Add(p);
                }
            }
            return found;
        }

        private void AddBattleDressing(Ctx c, List<MapTree> trees, float half)
        {
            Func<double, double, float> height = (x, z) => GroundY(c, x, z);
            if (c.Biome == "jungle")
            {
                Material reedMat = Foliage(c, "VegReed", TropicalArt.Reed(), 0.3f, 2.1f, 0.15f, trunkShare: 0f, flutter: 0.06f, heightBend: false, flap: 0f);
                reedMat.SetFloat("_FadeFar", ReedCull);
                Scatter(c, ReedSpots(height, half, c.SeaLevel), TropicalMeshes.Reed, reedMat, ReedCull, 0x1EEDu, 0.8f, 1.1f);
            }

            var spots = new List<Vector2>();
            foreach (Vector2 crater in CraterCentres(height, half, c.SeaLevel))
            {
                if (spots.Count >= MaxStumps) break;
                if (Roll(crater.x, crater.y, 0xC4u) > 0.6f) continue;
                int n = 1 + (int)(Roll(crater.x, crater.y, 0xC5u) * 3f);
                for (int i = 0; i < n; i++)
                {
                    float a = Roll(crater.x, crater.y, 0xC6u + (uint)i) * TwoPi;
                    float r = 3.5f + 3f * Roll(crater.x, crater.y, 0xD6u + (uint)i);
                    var p = crater + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    if (height(p.x, p.y) > c.SeaLevel + 0.2f && !trees.Exists(t => Math.Abs(t.X - p.x) < 1.5 && Math.Abs(t.Z - p.y) < 1.5)) spots.Add(p);
                }
            }
            if (spots.Count == 0) return;
            Material charMat = Mat(c, "VegCharBark", new Color(0.42f, 0.37f, 0.33f, 1f), 0.15f, 0f, 1f, unityConvertsColour: true); // đổi .linear hai lần thành đen tuyền
            Bind(charMat, c.Art?.barkAlbedo, c.Art?.barkNormal, c.Art?.barkArm, cutoff: 0f, translucency: 0f, barkMapping: true, rigidSway: 1f);
            charMat.SetFloat("_FadeFar", StumpCull);
            Scatter(c, spots, TropicalMeshes.Stump, charMat, StumpCull, 0x57Au, 0.85f, 1.15f);
        }

        private void Scatter(Ctx c, List<Vector2> spots, Func<int, Mesh> shape, Material mat, float cull, uint salt, float min, float max)
        {
            var cells = new Dictionary<long, List<Matrix4x4>>[TropicalMeshes.Shapes];
            for (int s = 0; s < cells.Length; s++) cells[s] = new Dictionary<long, List<Matrix4x4>>();
            foreach (Vector2 p in spots)
            {
                var rng = new Mulberry32(unchecked((uint)(int)Math.Round(p.x * 10) * 73856093u ^ (uint)(int)Math.Round(p.y * 10) * 19349663u ^ salt));
                int s = Math.Min(cells.Length - 1, (int)(rng.Next() * cells.Length));
                float yaw = rng.Next() * 360f;
                float size = min + (max - min) * rng.Next();
                long key = CellKey((int)Math.Floor(p.x / TreeCell), (int)Math.Floor(p.y / TreeCell));
                AddCellMatrix(cells[s], key, Mirror * Matrix4x4.TRS(new Vector3(p.x, GroundY(c, p.x, p.y), p.y), Quaternion.Euler(0f, yaw, 0f), Vector3.one * size));
            }
            for (int s = 0; s < cells.Length; s++)
            {
                if (cells[s].Count == 0) continue;
                Mesh mesh = Track(c, shape(s));
                foreach (List<Matrix4x4> list in cells[s].Values) AddBatches(mesh, mat, list, castShadows: false, cull: cull);
            }
        }
    }
}
