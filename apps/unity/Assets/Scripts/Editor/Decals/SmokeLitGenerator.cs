using System.IO;
using TenTides.DestructionView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.FxEditor
{
    /// <summary>
    /// Sinh khói lit cho phá huỷ: flipbook 4×4 cụm khói cuộn (1024²) + normal map dựng từ mật độ (mép cụm nghiêng ra
    /// ngoài nên ngược sáng vẫn có viền sáng, không phải tấm phẳng), vật liệu URP Particles/Lit (soft particles,
    /// flipbook blending, nhận bóng) và DestructionFxLibrary trong Resources. Cũng chuyển Mat_Fx_Smoke/Mat_Fx_Dust
    /// (khói súng, xe, trực thăng) sang Particles/Lit qua FxAssetGenerator.
    /// </summary>
    public static class SmokeLitGenerator
    {
        private const int Size = 1024;
        private const int Grid = 4;
        public const string TexPath = "Assets/Textures/Fx/fx_smoke_billow.png";
        public const string NormalPath = "Assets/Textures/Fx/fx_smoke_billow_n.png";
        public const string MatPath = "Assets/Materials/Fx/Mat_Fx_SmokeLit.mat";
        public const string LibraryPath = "Assets/Materials/Fx/Resources/" + DestructionFxLibrary.ResourcePath + ".asset";

        [MenuItem("TenTides/Decals/Generate Smoke Lit")]
        public static void Generate()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials/Fx/Resources")) AssetDatabase.CreateFolder("Assets/Materials/Fx", "Resources");

            Paint(out Color32[] basePx, out Color32[] normalPx);
            Write(Path.GetFullPath(TexPath), basePx);
            Write(Path.GetFullPath(NormalPath), normalPx);
            AssetDatabase.Refresh();
            Configure(TexPath, normal: false);
            Configure(NormalPath, normal: true);

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Lit");
            if (shader == null)
            {
                Debug.LogError("[SmokeLit] thiếu shader Particles/Lit");
                return;
            }
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, MatPath);
            }
            mat.shader = shader;
            SetupLitSmoke(mat, AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath), AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath));
            EditorUtility.SetDirty(mat);

            DestructionFxLibrary lib = AssetDatabase.LoadAssetAtPath<DestructionFxLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<DestructionFxLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }
            lib.EditorSet(mat);
            EditorUtility.SetDirty(lib);

            TenTides.VFX.Editor.FxAssetGenerator.UpgradeSmokeMaterialsToLit();
            AssetDatabase.SaveAssets();
            Debug.Log("[SmokeLit] sinh " + MatPath + " + " + LibraryPath);
        }

        /// <summary>Thông số vật liệu khói lit (dùng chung với ảnh chụp).</summary>
        public static void SetupLitSmoke(Material mat, Texture2D tex, Texture2D normal)
        {
            mat.enableInstancing = true;
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", 0f);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_ReceiveShadows", 1f);
            mat.DisableKeyword("_RECEIVE_SHADOWS_OFF");
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetFloat("_ColorMode", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.SetFloat("_SoftParticlesEnabled", 1f);
            mat.SetFloat("_SoftParticlesNearFadeDistance", 0.05f);
            mat.SetFloat("_SoftParticlesFarFadeDistance", 1.6f);
            mat.SetVector("_SoftParticleFadeParams", new Vector4(0.05f, 1f / 1.55f, 0f, 0f));
            mat.EnableKeyword("_SOFTPARTICLES_ON");
            mat.SetFloat("_FlipbookBlending", 1f);
            mat.SetFloat("_FlipbookMode", 1f);
            mat.EnableKeyword("_FLIPBOOKBLENDING_ON");
        }

        private static void Paint(out Color32[] basePx, out Color32[] normalPx)
        {
            int cell = Size / Grid;
            basePx = new Color32[Size * Size];
            normalPx = new Color32[Size * Size];
            var dens = new float[cell * cell];
            for (int frame = 0; frame < Grid * Grid; frame++)
            {
                var rng = new System.Random(500 + frame);
                // Cụm khói: 7–10 khối cầu mềm chồng nhau, nở dần qua các khung (khung sau lệch nhẹ).
                int blobs = 7 + rng.Next(4);
                var bx = new float[blobs]; var by = new float[blobs]; var br = new float[blobs];
                for (int b = 0; b < blobs; b++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float d = (float)rng.NextDouble() * 0.38f;
                    bx[b] = Mathf.Cos(a) * d;
                    by[b] = Mathf.Sin(a) * d * 0.85f;
                    br[b] = 0.22f + (float)rng.NextDouble() * 0.2f;
                }
                float ph = frame * 0.61f;
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        float u = (x + 0.5f) / cell * 2f - 1f;
                        float v = (y + 0.5f) / cell * 2f - 1f;
                        float d = 0f;
                        for (int b = 0; b < blobs; b++)
                        {
                            float dx = (u - bx[b]) / br[b], dy = (v - by[b]) / br[b];
                            float q = dx * dx + dy * dy;
                            if (q < 4f) d += Mathf.Exp(-q * 1.6f);
                        }
                        float n = Fbm(u * 3.2f + ph, v * 3.2f - ph * 0.7f, frame) * 0.65f + Fbm(u * 9f - ph, v * 9f, frame + 50) * 0.35f;
                        // Nhiễu ăn mòn mép cụm (không còn hình tròn): mật độ trừ đi phần nhiễu thấp, rồi nhân nhiễu mịn.
                        float erode = Fbm(u * 5.5f - ph * 0.5f, v * 5.5f + ph, frame + 90);
                        d = Mathf.Max(0f, d * (0.5f + 0.8f * n) - (1f - erode) * 0.75f) * 1.6f;
                        float r = Mathf.Sqrt(u * u + v * v);
                        d *= 1f - Smooth(0.55f, 0.95f, r);
                        dens[y * cell + x] = d;
                    }
                }
                // Hàng flipbook: khung 0 ở trên cùng bên trái (thứ tự TextureSheetAnimation).
                int gx = frame % Grid;
                int gy = Grid - 1 - frame / Grid;
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        float d = dens[y * cell + x];
                        float a = Smooth(0.08f, 0.85f, d);
                        float shade = Mathf.Lerp(0.82f, 1f, Mathf.Clamp01(d * 0.9f)); // lõi dày hơi sáng (tán xạ), mép mỏng xám
                        int o = (gy * cell + y) * Size + gx * cell + x;
                        byte c = (byte)Mathf.Clamp(Mathf.RoundToInt(shade * 255f), 0, 255);
                        basePx[o] = new Color32(c, c, c, (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));

                        float hl = H(dens, cell, x - 2, y), hr = H(dens, cell, x + 2, y);
                        float hd = H(dens, cell, x, y - 2), hu = H(dens, cell, x, y + 2);
                        var nrm = new Vector3((hl - hr) * 2.2f, (hd - hu) * 2.2f, 1f).normalized;
                        normalPx[o] = new Color32(
                            (byte)Mathf.RoundToInt((nrm.x * 0.5f + 0.5f) * 255f),
                            (byte)Mathf.RoundToInt((nrm.y * 0.5f + 0.5f) * 255f),
                            (byte)Mathf.RoundToInt((nrm.z * 0.5f + 0.5f) * 255f), 255);
                    }
                }
            }
        }

        private static float H(float[] d, int n, int x, int y)
        {
            x = Mathf.Clamp(x, 0, n - 1);
            y = Mathf.Clamp(y, 0, n - 1);
            return Mathf.Sqrt(Mathf.Max(0f, d[y * n + x]));
        }

        private static void Write(string full, Color32[] px)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(px);
            tex.Apply(false);
            File.WriteAllBytes(full, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void Configure(string path, bool normal)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normal;
            imp.alphaIsTransparency = !normal;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = Size;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }

        private static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static float Hash(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777216f;
            }
        }

        private static float VNoise(float x, float y, int s)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(ix, iy, s), Hash(ix + 1, iy, s), fx), Mathf.Lerp(Hash(ix, iy + 1, s), Hash(ix + 1, iy + 1, s), fx), fy);
        }

        private static float Fbm(float x, float y, int s)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += VNoise(x, y, s + o * 97) * amp;
                norm += amp;
                x *= 2.1f;
                y *= 2.1f;
                amp *= 0.5f;
            }
            return sum / norm;
        }
    }
}
