using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons.Editor
{
    /// <summary>
    /// Sinh bộ vân PBR 512×512 liền mạch (kim loại phay xước, thép sáng, polymer nhám, gỗ óc chó) và
    /// các vật liệu URP Lit trong Assets/Materials/Guns/, đồng thời gắn đủ gun_akm, gun_p92, gun_att_x4
    /// và gearMaterials vào WeaponDatabase.asset cho cả Editor và bản build.
    /// </summary>
    public static class GunMaterialBuilder
    {
        private const string MatRoot = "Assets/Materials/Guns";
        private const string TexRoot = "Assets/Materials/Guns/Textures";
        private const string DbPath = "Assets/Prefabs/Weapons/WeaponDatabase.asset";
        private const int TexSize = 512;

        private readonly struct TexSet
        {
            public readonly Texture2D Diff;
            public readonly Texture2D Nor;
            public readonly Texture2D Mask;
            public TexSet(Texture2D diff, Texture2D nor, Texture2D mask) { Diff = diff; Nor = nor; Mask = mask; }
        }

        [MenuItem("TenTides/Weapons/Build Gun PBR Materials")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/Materials", "Guns");
            EnsureFolder(MatRoot, "Textures");

            BuildBrushedMetalSet("gun_metal", baseLum: 0.78f, metallic: 0.84f, smoothBase: 0.56f, streakContrast: 0.16f, normalStrength: 1.6f, seed: 101);
            BuildBrushedMetalSet("gun_steel", baseLum: 0.90f, metallic: 0.92f, smoothBase: 0.70f, streakContrast: 0.12f, normalStrength: 1.2f, seed: 202);
            BuildPolymerStippleSet("gun_poly", metallic: 0.06f, smoothBase: 0.36f, normalStrength: 2.0f, seed: 303);
            BuildWoodGrainSet("gun_wood", smoothBase: 0.44f, normalStrength: 1.4f, seed: 404);

            AssetDatabase.Refresh();
            TexSet metalTex = LoadAndConfigureTexSet("gun_metal");
            TexSet steelTex = LoadAndConfigureTexSet("gun_steel");
            TexSet polyTex = LoadAndConfigureTexSet("gun_poly");
            TexSet woodTex = LoadAndConfigureTexSet("gun_wood");

            var entries = new List<MaterialAssetEntry>();
            entries.Add(CreateEntry("metal", CreateLitMat("gear_metal", new Color(0.20f, 0.21f, 0.23f, 1f), metalTex, metallic: 0.84f, smoothness: 0.58f, bumpScale: 0.55f)));
            entries.Add(CreateEntry("steel", CreateLitMat("gear_steel", new Color(0.62f, 0.64f, 0.67f, 1f), steelTex, metallic: 0.92f, smoothness: 0.72f, bumpScale: 0.45f)));
            entries.Add(CreateEntry("poly", CreateLitMat("gear_poly", new Color(0.11f, 0.115f, 0.125f, 1f), polyTex, metallic: 0.06f, smoothness: 0.36f, bumpScale: 0.75f)));
            entries.Add(CreateEntry("tan", CreateLitMat("gear_tan", new Color(0.64f, 0.55f, 0.40f, 1f), polyTex, metallic: 0.10f, smoothness: 0.40f, bumpScale: 0.60f)));
            entries.Add(CreateEntry("olive", CreateLitMat("gear_olive", new Color(0.30f, 0.36f, 0.22f, 1f), polyTex, metallic: 0.06f, smoothness: 0.36f, bumpScale: 0.65f)));
            entries.Add(CreateEntry("wood", CreateLitMat("gear_wood", Color.white, woodTex, metallic: 0.0f, smoothness: 0.44f, bumpScale: 0.55f)));
            entries.Add(CreateEntry("darkwood", CreateLitMat("gear_darkwood", new Color(0.68f, 0.60f, 0.54f, 1f), woodTex, metallic: 0.0f, smoothness: 0.40f, bumpScale: 0.55f)));
            entries.Add(CreateEntry("bakelite", CreateLitMat("gear_bakelite", new Color(0.42f, 0.17f, 0.10f, 1f), polyTex, metallic: 0.04f, smoothness: 0.46f, bumpScale: 0.35f)));
            entries.Add(CreateEntry("rubber", CreateLitMat("gear_rubber", new Color(0.055f, 0.055f, 0.06f, 1f), polyTex, metallic: 0.0f, smoothness: 0.20f, bumpScale: 0.90f)));
            entries.Add(CreateEntry("brass", CreateLitMat("gear_brass", new Color(0.80f, 0.62f, 0.28f, 1f), steelTex, metallic: 0.90f, smoothness: 0.68f, bumpScale: 0.30f)));
            entries.Add(CreateEntry("reflex", CreateGlassMat("gear_reflex", new Color(0.68f, 0.52f, 0.26f, 0.18f))));
            entries.Add(CreateEntry("glass", CreateGlassMat("gear_glass", new Color(0.18f, 0.42f, 0.62f, 0.22f))));
            entries.Add(CreateEntry("lens", CreateGlassMat("gear_lens", new Color(0.24f, 0.48f, 0.72f, 0.26f))));

            UpdateWeaponDatabase(entries);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static MaterialAssetEntry CreateEntry(string id, Material mat) => new MaterialAssetEntry { id = id, material = mat };

        private static void UpdateWeaponDatabase(List<MaterialAssetEntry> gearEntries)
        {
            var db = AssetDatabase.LoadAssetAtPath<WeaponDatabase>(DbPath);
            if (db == null)
            {
                Debug.LogWarning($"[Weapons] WeaponDatabase not found at {DbPath}");
                return;
            }

            EnsurePrefabEntry(db.gunPrefabs, "akm", "Assets/Models/Guns/gun_akm.glb");
            EnsurePrefabEntry(db.gunPrefabs, "p92", "Assets/Models/Guns/gun_p92.glb");
            EnsurePrefabEntry(db.sightPrefabs, "x4", "Assets/Models/Guns/gun_att_x4.glb");
            db.gearMaterials = gearEntries;
            if (db.proceduralGunMaterial != null)
            {
                // Giữ tham chiếu cũ không gãy, đồng thời gắn vân kim loại nhẹ.
                Material metalMat = gearEntries[0].material;
                if (metalMat != null)
                {
                    db.proceduralGunMaterial.SetTexture("_BumpMap", metalMat.GetTexture("_BumpMap"));
                    db.proceduralGunMaterial.SetFloat("_BumpScale", 0.45f);
                    db.proceduralGunMaterial.EnableKeyword("_NORMALMAP");
                    EditorUtility.SetDirty(db.proceduralGunMaterial);
                }
            }

            EditorUtility.SetDirty(db);
        }

        private static void EnsurePrefabEntry(List<PrefabAssetEntry> list, string id, string assetPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[Weapons] Missing GLB prefab at {assetPath}");
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].id, id, StringComparison.Ordinal))
                {
                    list[i] = new PrefabAssetEntry { id = id, prefab = prefab };
                    return;
                }
            }
            list.Add(new PrefabAssetEntry { id = id, prefab = prefab });
        }

        private static Material CreateLitMat(string name, Color baseColor, TexSet tex, float metallic, float smoothness, float bumpScale)
        {
            string path = $"{MatRoot}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(lit) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != lit)
            {
                mat.shader = lit;
            }

            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_WorkflowMode", 1f);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetTexture("_BaseMap", tex.Diff);
            mat.SetTexture("_BumpMap", tex.Nor);
            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetTexture("_MetallicGlossMap", tex.Mask);
            mat.SetTexture("_OcclusionMap", tex.Mask);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_SmoothnessTextureChannel", 0f);
            mat.SetFloat("_OcclusionStrength", 0.65f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.EnableKeyword("_OCCLUSIONMAP");
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = -1;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateGlassMat(string name, Color tint)
        {
            string path = $"{MatRoot}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (mat == null)
            {
                mat = new Material(lit) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != lit)
            {
                mat.shader = lit;
            }

            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.SetFloat("_Metallic", 0.25f);
            mat.SetFloat("_Smoothness", 0.94f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------- Sinh ảnh PBR 512x512 liền mạch ----------

        private static TexSet BuildBrushedMetalSet(string prefix, float baseLum, float metallic, float smoothBase, float streakContrast, float normalStrength, int seed)
        {
            int n = TexSize;
            var height = new float[n * n];
            var diff = new Color32[n * n];
            var mask = new Color32[n * n];

            for (int y = 0; y < n; y++)
            {
                float v = y / (float)n;
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n;
                    // Thớ phay xước chạy theo trục U (dọc thân súng) + đốm mòn cầm nắm mượt.
                    float brush = TileFbm(u * 4f, v * 96f, 4, 96, 3, seed);
                    float fine = TileFbm(u * 16f, v * 192f, 16, 192, 2, seed + 17);
                    float wear = TileFbm(u * 6f, v * 6f, 6, 6, 3, seed + 53);
                    float h = 0.5f + (brush - 0.5f) * 0.55f + (fine - 0.5f) * 0.25f + (wear - 0.5f) * 0.35f;
                    height[y * n + x] = h;

                    float lum = Mathf.Clamp01(baseLum + (brush - 0.5f) * streakContrast + (wear - 0.5f) * 0.14f);
                    byte lb = ToByte(lum);
                    diff[y * n + x] = new Color32(lb, lb, lb, 255);

                    float met = Mathf.Clamp01(metallic + (wear - 0.5f) * 0.14f);
                    float ao = Mathf.Clamp01(0.78f + h * 0.22f);
                    float sm = Mathf.Clamp01(smoothBase + (wear - 0.5f) * 0.22f + (brush - 0.5f) * 0.10f);
                    mask[y * n + x] = new Color32(ToByte(met), ToByte(ao), 0, ToByte(sm));
                }
            }

            return SaveTexSet(prefix, diff, height, mask, normalStrength);
        }

        private static TexSet BuildPolymerStippleSet(string prefix, float metallic, float smoothBase, float normalStrength, int seed)
        {
            int n = TexSize;
            var height = new float[n * n];
            var diff = new Color32[n * n];
            var mask = new Color32[n * n];

            for (int y = 0; y < n; y++)
            {
                float v = y / (float)n;
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n;
                    float stipple = TileFbm(u * 64f, v * 64f, 64, 64, 2, seed);
                    float macro = TileFbm(u * 6f, v * 6f, 6, 6, 3, seed + 31);
                    float h = 0.5f + (stipple - 0.5f) * 0.7f + (macro - 0.5f) * 0.3f;
                    height[y * n + x] = h;

                    float lum = Mathf.Clamp01(0.88f + (stipple - 0.5f) * 0.12f + (macro - 0.5f) * 0.10f);
                    byte lb = ToByte(lum);
                    diff[y * n + x] = new Color32(lb, lb, lb, 255);

                    float ao = Mathf.Clamp01(0.75f + stipple * 0.25f);
                    float sm = Mathf.Clamp01(smoothBase + (macro - 0.5f) * 0.16f + (stipple - 0.5f) * 0.10f);
                    mask[y * n + x] = new Color32(ToByte(metallic), ToByte(ao), 0, ToByte(sm));
                }
            }

            return SaveTexSet(prefix, diff, height, mask, normalStrength);
        }

        private static TexSet BuildWoodGrainSet(string prefix, float smoothBase, float normalStrength, int seed)
        {
            int n = TexSize;
            var height = new float[n * n];
            var diff = new Color32[n * n];
            var mask = new Color32[n * n];

            Color darkGrain = new Color(0.20f, 0.10f, 0.045f);
            Color midWood = new Color(0.40f, 0.21f, 0.095f);
            Color warmHigh = new Color(0.54f, 0.30f, 0.14f);

            for (int y = 0; y < n; y++)
            {
                float v = y / (float)n;
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n;
                    float warp = TileFbm(u * 4f, v * 8f, 4, 8, 3, seed);
                    float rings = 0.5f + 0.5f * Mathf.Sin((v * 14f + warp * 2.4f) * Mathf.PI * 2f);
                    float pores = TileFbm(u * 48f, v * 16f, 48, 16, 2, seed + 19);
                    float grain = Mathf.Clamp01(rings * 0.72f + pores * 0.28f);
                    height[y * n + x] = grain;

                    Color c = grain < 0.5f
                        ? Color.Lerp(darkGrain, midWood, grain * 2f)
                        : Color.Lerp(midWood, warmHigh, (grain - 0.5f) * 2f);
                    diff[y * n + x] = new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), 255);

                    float ao = Mathf.Clamp01(0.75f + grain * 0.25f);
                    float sm = Mathf.Clamp01(smoothBase + (grain - 0.5f) * 0.18f);
                    mask[y * n + x] = new Color32(0, ToByte(ao), 0, ToByte(sm));
                }
            }

            return SaveTexSet(prefix, diff, height, mask, normalStrength);
        }

        private static TexSet SaveTexSet(string prefix, Color32[] diff, float[] height, Color32[] mask, float normalStrength)
        {
            int n = TexSize;
            var nor = new Color32[n * n];
            for (int y = 0; y < n; y++)
            {
                int ym = (y - 1 + n) % n, yp = (y + 1) % n;
                for (int x = 0; x < n; x++)
                {
                    int xm = (x - 1 + n) % n, xp = (x + 1) % n;
                    float dx = (height[y * n + xp] - height[y * n + xm]) * normalStrength;
                    float dy = (height[yp * n + x] - height[ym * n + x]) * normalStrength;
                    var vn = new Vector3(-dx, -dy, 1f).normalized;
                    nor[y * n + x] = new Color32(
                        ToByte(vn.x * 0.5f + 0.5f),
                        ToByte(vn.y * 0.5f + 0.5f),
                        ToByte(vn.z * 0.5f + 0.5f),
                        255);
                }
            }

            string diffPath = $"{TexRoot}/{prefix}_diff.png";
            string norPath = $"{TexRoot}/{prefix}_nor.png";
            string maskPath = $"{TexRoot}/{prefix}_mask.png";
            WritePng(diffPath, diff, linear: false);
            WritePng(norPath, nor, linear: true);
            WritePng(maskPath, mask, linear: true);

            return new TexSet(
                AssetDatabase.LoadAssetAtPath<Texture2D>(diffPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(norPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
        }

        private static void WritePng(string assetPath, Color32[] pixels, bool linear)
        {
            var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, mipChain: false, linear: linear);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static TexSet LoadAndConfigureTexSet(string prefix)
        {
            string diffPath = $"{TexRoot}/{prefix}_diff.png";
            string norPath = $"{TexRoot}/{prefix}_nor.png";
            string maskPath = $"{TexRoot}/{prefix}_mask.png";
            ConfigureImporter(diffPath, isNormal: false, sRgb: true);
            ConfigureImporter(norPath, isNormal: true, sRgb: false);
            ConfigureImporter(maskPath, isNormal: false, sRgb: false);
            return new TexSet(
                AssetDatabase.LoadAssetAtPath<Texture2D>(diffPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(norPath),
                AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath));
        }

        private static void ConfigureImporter(string path, bool isNormal, bool sRgb)
        {
            if (string.IsNullOrEmpty(path)) return;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = sRgb;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.maxTextureSize = 512;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        private static void EnsureFolder(string parent, string name)
        {
            string full = $"{parent}/{name}";
            if (!AssetDatabase.IsValidFolder(full))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static float TileFbm(float x, float y, int px, int py, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int fx = px, fy = py;
            for (int o = 0; o < octaves; o++)
            {
                sum += TileNoise(x, y, fx, fy, seed + o * 97) * amp;
                norm += amp;
                x *= 2f; y *= 2f; fx *= 2; fy *= 2; amp *= 0.5f;
            }
            return sum / Mathf.Max(norm, 1e-5f);
        }

        private static float TileNoise(float x, float y, int px, int py, int seed)
        {
            int xi = Mathf.FloorToInt(x);
            int yi = Mathf.FloorToInt(y);
            float tx = x - xi; tx = tx * tx * (3f - 2f * tx);
            float ty = y - yi; ty = ty * ty * (3f - 2f * ty);
            int x0 = Mod(xi, px), x1 = Mod(xi + 1, px);
            int y0 = Mod(yi, py), y1 = Mod(yi + 1, py);
            float c00 = Hash01(x0, y0, seed), c10 = Hash01(x1, y0, seed);
            float c01 = Hash01(x0, y1, seed), c11 = Hash01(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(c00, c10, tx), Mathf.Lerp(c01, c11, tx), ty);
        }

        private static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        private static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1440662683);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777216f;
            }
        }

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
