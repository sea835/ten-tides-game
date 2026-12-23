using System.IO;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;

namespace TenTides.FxEditor
{
    /// <summary>
    /// Sinh atlas lỗ đạn 4×4 (màu + normal) cho bê tông, gỗ, kim loại, đất, cát (DecalAtlasPainter), vật liệu URP Decal
    /// dùng chúng (bật instancing) và thư viện <see cref="DecalLibrary"/> trong Resources để pool decal tự tìm thấy kể cả
    /// trong bản build. Chạy lại bao nhiêu lần cũng ra đúng ảnh cũ (hạt giống cố định).
    /// </summary>
    public static class DecalAtlasGenerator
    {
        public const int AtlasSize = 1024;
        private const string TexDir = "Assets/Textures/Fx/Decals";
        private const string MatDir = "Assets/Materials/Fx/Decals";
        private const string ResDir = "Assets/Materials/Fx/Resources";
        public const string LibraryPath = ResDir + "/" + DecalLibrary.GeneratedResourcePath + ".asset";
        private const string DecalShaderName = "Shader Graphs/Decal";

        private static readonly DecalKind[] Kinds =
        {
            DecalKind.BulletConcrete, DecalKind.BulletWood, DecalKind.BulletMetal, DecalKind.BulletDirt, DecalKind.BulletSand, DecalKind.BulletMud,
        };

        public static string BaseTexPath(DecalKind k) => $"{TexDir}/decal_atlas_{Slug(k)}.png";
        public static string NormalTexPath(DecalKind k) => $"{TexDir}/decal_atlas_{Slug(k)}_n.png";
        public static string MaterialPath(DecalKind k) => $"{MatDir}/DecalAtlas_{Slug(k)}.mat";

        [MenuItem("TenTides/Decals/Generate Bullet Atlases")]
        public static void Generate()
        {
            EnsureFolder("Assets/Textures/Fx", "Decals");
            EnsureFolder("Assets/Materials/Fx", "Decals");
            EnsureFolder("Assets/Materials/Fx", "Resources");

            foreach (DecalKind k in Kinds)
            {
                DecalAtlasPainter.Paint(k, AtlasSize, out Color32[] basePx, out Color32[] normalPx);
                WritePng(BaseTexPath(k), basePx, AtlasSize);
                WritePng(NormalTexPath(k), normalPx, AtlasSize);
            }
            AssetDatabase.Refresh();

            foreach (DecalKind k in Kinds)
            {
                ConfigureImporter(BaseTexPath(k), normal: false);
                ConfigureImporter(NormalTexPath(k), normal: true);
            }

            Shader shader = Shader.Find(DecalShaderName);
            if (shader == null)
            {
                Debug.LogError("[Decals] Không thấy shader " + DecalShaderName);
                return;
            }

            var mats = new Material[Kinds.Length];
            for (int i = 0; i < Kinds.Length; i++)
            {
                DecalKind k = Kinds[i];
                string path = MaterialPath(k);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, path);
                }
                mat.shader = shader;
                mat.enableInstancing = true;
                mat.SetTexture("Base_Map", AssetDatabase.LoadAssetAtPath<Texture2D>(BaseTexPath(k)));
                mat.SetTexture("Normal_Map", AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath(k)));
                mat.SetFloat("Normal_Blend", 1f);
                mat.SetFloat("_DrawOrder", 0f);
                EditorUtility.SetDirty(mat);
                mats[i] = mat;
            }

            DecalLibrary lib = AssetDatabase.LoadAssetAtPath<DecalLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<DecalLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.EditorSetBullets(mats[0], mats[1], mats[2], mats[3], mats[4], mats[5], DecalAtlasPainter.Grid);
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Decals] Sinh {Kinds.Length} atlas {AtlasSize}² ({DecalAtlasPainter.Grid}×{DecalAtlasPainter.Grid}) và {LibraryPath}");
        }

        /// <summary>Ghi bản xem trước của atlas (màu trên nền xám) ra thư mục ngoài dự án để kiểm bằng mắt.</summary>
        public static void WritePreviews(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (DecalKind k in Kinds)
            {
                DecalAtlasPainter.Paint(k, AtlasSize, out Color32[] basePx, out Color32[] normalPx);
                var bg = new Color32[basePx.Length];
                for (int i = 0; i < basePx.Length; i++)
                {
                    float a = basePx[i].a / 255f;
                    byte g = 118;
                    bg[i] = new Color32(
                        (byte)(basePx[i].r * a + g * (1f - a)),
                        (byte)(basePx[i].g * a + g * (1f - a)),
                        (byte)(basePx[i].b * a + g * (1f - a)), 255);
                }
                WriteFile(Path.Combine(dir, $"atlas_{Slug(k)}.png"), bg, AtlasSize);
                WriteFile(Path.Combine(dir, $"atlas_{Slug(k)}_n.png"), normalPx, AtlasSize);
            }
        }

        private static string Slug(DecalKind k)
        {
            switch (k)
            {
                case DecalKind.BulletWood: return "wood";
                case DecalKind.BulletMetal: return "metal";
                case DecalKind.BulletDirt: return "dirt";
                case DecalKind.BulletSand: return "sand";
                case DecalKind.BulletMud: return "mud";
                default: return "concrete";
            }
        }

        private static void WritePng(string assetPath, Color32[] px, int size)
        {
            WriteFile(Path.GetFullPath(assetPath), px, size);
        }

        private static void WriteFile(string fullPath, Color32[] px, int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(px);
            tex.Apply(false);
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);
        }

        private static void ConfigureImporter(string path, bool normal)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normal;
            imp.alphaIsTransparency = !normal;
            imp.alphaSource = normal ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = AtlasSize;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
