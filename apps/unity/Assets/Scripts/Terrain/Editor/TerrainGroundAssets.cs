using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TenTides.TerrainView.Editor
{
    /// <summary>
    /// Dựng 18 TerrainLayer từ ảnh CC0 Poly Haven (2k) trong Assets/Textures/Ground. Mask của URP Terrain Lit
    /// (R = kim loại, G = AO, B = độ cao, A = độ bóng) được bake một lần từ ORM (arm) và độ sáng màu, lưu thành
    /// &lt;tên&gt;_mask.png. Chạy menu TenTides/Terrain/Rebuild Ground Masks and Layers khi đổi ảnh nguồn.
    /// </summary>
    public static class TerrainGroundAssets
    {
        private const string Root = "Assets/Textures/Ground";
        private const string LayerDir = "Assets/Terrain/Layers";

        // Mã vân (trùng tên trong TerrainBiomeSets), thư mục Poly Haven, mét cho một ô vân (tileSize).
        private static readonly (string Id, string Folder, float Tile)[] Table =
        {
            ("terrain_sand", "sand_03", 8f),
            ("terrain_grass", "sparse_grass", 10f),
            ("terrain_rock", "rock_face_03", 12f),
            ("terrain_dirt", "dirt", 8f),
            ("terrain_sandstone", "sandstone_cracks", 12f),
            ("terrain_snow", "snow_02", 10f),
            ("terrain_mud", "brown_mud_03", 8f),
            ("terrain_mud_leaves", "brown_mud_leaves_01", 8f),
            ("terrain_forest_ground", "forest_ground_04", 8f),
            ("terrain_forest_leaves", "forest_leaves_02", 6f),
            ("terrain_mud_rocks", "brown_mud_rocks_01", 8f),
            ("terrain_burned", "burned_ground_01", 10f),
            ("terrain_dry_rocks", "dry_ground_rocks", 10f),
            ("terrain_forest_floor", "forest_floor", 8f),
            ("terrain_leaf_litter", "dry_decay_leaves", 8f),
            ("terrain_path", "grass_path_2", 6f),
            ("terrain_meadow", "aerial_grass_rock", 10f),
            ("terrain_gravel", "gravel", 6f),
        };

        [MenuItem("TenTides/Terrain/Rebuild Ground Masks and Layers")]
        public static void Rebuild()
        {
            AssetDatabase.Refresh();
            EnsureFolder("Assets/Terrain");
            EnsureFolder(LayerDir);
            int done = 0;
            foreach (var e in Table)
            {
                string dir = $"{Root}/{e.Folder}";
                string diff = FindDiffuse(dir, e.Folder);
                string nor = $"{dir}/{e.Folder}_nor_gl_2k.png";
                string mask = $"{dir}/{e.Folder}_mask.png";
                BakeMask($"{dir}/{e.Folder}_arm_2k.jpg", diff, mask);
                MakeLayer(e.Id, diff, nor, mask, e.Tile);
                done++;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Terrain] {done} TerrainLayer dựng xong trong {LayerDir}.");
        }

        private static string FindDiffuse(string dir, string folder)
        {
            string a = $"{dir}/{folder}_diff_2k.jpg";
            return File.Exists(a) ? a : $"{dir}/{folder}_diffuse_2k.jpg";
        }

        private static void BakeMask(string armPath, string diffPath, string maskPath)
        {
            Texture2D diff = LoadJpg(diffPath);
            Texture2D arm = LoadJpg(armPath);
            Color32[] d = diff.GetPixels32();
            Color32[] a = arm.GetPixels32();
            if (d.Length != a.Length) throw new InvalidDataException($"Ảnh {armPath} khác cỡ {diffPath}.");
            var m = new Color32[d.Length];
            for (int k = 0; k < d.Length; k++)
            {
                byte lum = (byte)(0.299f * d[k].r + 0.587f * d[k].g + 0.114f * d[k].b);
                // arm: R = AO, G = nhám, B = kim loại. Mask: R = kim loại, G = AO, B = độ cao (sáng màu), A = 1 − nhám.
                m[k] = new Color32(a[k].b, a[k].r, lum, (byte)(255 - a[k].g));
            }
            var outTex = new Texture2D(diff.width, diff.height, TextureFormat.RGBA32, false);
            outTex.SetPixels32(m);
            File.WriteAllBytes(maskPath, outTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(diff);
            UnityEngine.Object.DestroyImmediate(arm);
            UnityEngine.Object.DestroyImmediate(outTex);
            AssetDatabase.ImportAsset(maskPath, ImportAssetOptions.ForceUpdate);
        }

        private static void MakeLayer(string id, string diffPath, string norPath, string maskPath, float tile)
        {
            string path = $"{LayerDir}/{id}.terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(diffPath);
            layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(norPath);
            layer.maskMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);
            layer.tileSize = new Vector2(tile, tile);
            layer.normalScale = 1f;
            EditorUtility.SetDirty(layer);
        }

        private static Texture2D LoadJpg(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!t.LoadImage(File.ReadAllBytes(path))) throw new InvalidDataException($"Không đọc được {path}.");
            return t;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>Cài nhập khẩu cho ảnh vân đất: màu sRGB, normal theo chuẩn OpenGL (đã là nor_gl), mask và ORM tuyến tính.</summary>
    public sealed class TerrainGroundImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Textures/Ground/", StringComparison.Ordinal)) return;
            var imp = (TextureImporter)assetImporter;
            string file = Path.GetFileName(assetPath);
            imp.maxTextureSize = 2048;
            imp.mipmapEnabled = true;
            imp.wrapMode = TextureWrapMode.Repeat;
            imp.filterMode = FilterMode.Trilinear;
            imp.anisoLevel = 8;
            if (file.Contains("_nor_gl_"))
            {
                imp.textureType = TextureImporterType.NormalMap;
            }
            else
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = !(file.EndsWith("_mask.png", StringComparison.Ordinal) || file.Contains("_arm_"));
            }
        }
    }
}
