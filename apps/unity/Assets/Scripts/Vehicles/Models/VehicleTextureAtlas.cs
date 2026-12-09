using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VehiclesView
{
    /// <summary>
    /// Vùng UV trong bản đồ PBR 512x512 dùng chung cho xe cơ giới, thuyền và ụ súng.
    /// Giúp gộp nhiều bề mặt (bùn dưới gầm, sơn quân sự có vạch tấm &amp; đinh tán, cạnh mòn, thép nòng, cao su lốp, bao cát, decal)
    /// vào một vật liệu duy nhất để giữ draw call mỗi xe ở mức rất thấp.
    /// </summary>
    public readonly struct AtlasRect
    {
        public readonly float UMin;
        public readonly float VMin;
        public readonly float UMax;
        public readonly float VMax;

        public AtlasRect(float uMin, float vMin, float uMax, float vMax)
        {
            UMin = uMin;
            VMin = vMin;
            UMax = uMax;
            VMax = vMax;
        }

        public Vector2 Map(float u, float v)
        {
            return new Vector2(Mathf.Lerp(UMin, UMax, u), Mathf.Lerp(VMin, VMax, v));
        }
    }

    /// <summary>
    /// Bộ toạ độ các vùng vật liệu trong VehicleTextureAtlas.
    /// </summary>
    public static class VehicleAtlasRegions
    {
        // Dải 0 (0.01..0.17): Bùn đất khô bám gầm, bánh xích dưới, vè chắn bùn.
        public static readonly AtlasRect Mud = new AtlasRect(0.02f, 0.015f, 0.98f, 0.165f);

        // Dải 0 -> 1 (0.04..0.54): Chuyển tiếp bùn dưới gầm lên lớp sơn quân sự ở thân xe.
        public static readonly AtlasRect ArmorMudGradient = new AtlasRect(0.02f, 0.03f, 0.98f, 0.54f);

        // Dải 1 (0.20..0.55): Sơn quân sự chính (olive / xám hải quân) với khe ghép tấm & đinh tán.
        public static readonly AtlasRect Armor = new AtlasRect(0.02f, 0.21f, 0.98f, 0.54f);

        // Dải 2 (0.58..0.69): Sơn tối + cạnh vát mòn trầy sơn lộ thép.
        public static readonly AtlasRect EdgeWear = new AtlasRect(0.02f, 0.585f, 0.98f, 0.685f);

        // Dải 3 (0.72..0.81): Thép nòng pháo / thép súng xước mờ (metallic cao).
        public static readonly AtlasRect Steel = new AtlasRect(0.02f, 0.725f, 0.98f, 0.805f);

        // Dải 4 (0.84..0.905): Cao su lốp xe / guốc xích có rãnh gai sâu.
        public static readonly AtlasRect Rubber = new AtlasRect(0.02f, 0.845f, 0.98f, 0.900f);

        // Dải 5 (0.93..0.99): Chia ngang 4 ô nhỏ: bao cát sáng, bao cát tối, sàn gỗ/chống trượt, decal sao + số hiệu.
        public static readonly AtlasRect SandbagLight = new AtlasRect(0.015f, 0.935f, 0.175f, 0.985f);
        public static readonly AtlasRect SandbagDark = new AtlasRect(0.195f, 0.935f, 0.355f, 0.985f);
        public static readonly AtlasRect Deck = new AtlasRect(0.375f, 0.935f, 0.675f, 0.985f);
        public static readonly AtlasRect DecalStar = new AtlasRect(0.705f, 0.932f, 0.835f, 0.988f);
        public static readonly AtlasRect DecalNumber = new AtlasRect(0.855f, 0.932f, 0.985f, 0.988f);
    }

    /// <summary>
    /// Sinh bộ texture PBR thủ tục (Albedo, Normal, Metallic/AO/Smoothness, Detail) cho xe cơ giới &amp; tàu thuyền,
    /// hoạt động hoàn toàn độc lập với AssetDatabase nên chạy ổn định cả trong Editor lẫn bản build.
    /// </summary>
    public static class VehicleTextureAtlas
    {
        private const int Size = 512;

        public sealed class MaterialPack
        {
            public Material GroundMat;
            public Material NavalMat;
            public Material GlassMat;
            public Material WreckMat;
        }

        public static MaterialPack CreateAll(Shader litShader, List<Object> ownedAssets)
        {
            // Dùng chung Normal, Mask (R=Metallic, G=AO, A=Smoothness) và Detail cho cả bộ đất liền & hải quân.
            Texture2D normalTex = BuildNormalMap();
            Texture2D maskTex = BuildMaskMap();
            Texture2D detailTex = BuildDetailMap();

            Texture2D groundAlbedo = BuildAlbedoMap(isNaval: false);
            Texture2D navalAlbedo = BuildAlbedoMap(isNaval: true);

            ownedAssets.Add(normalTex);
            ownedAssets.Add(maskTex);
            ownedAssets.Add(detailTex);
            ownedAssets.Add(groundAlbedo);
            ownedAssets.Add(navalAlbedo);

            Material groundMat = CreateAtlasMaterial(litShader, "Veh_GroundAtlas", groundAlbedo, normalTex, maskTex, detailTex);
            Material navalMat = CreateAtlasMaterial(litShader, "Veh_NavalAtlas", navalAlbedo, normalTex, maskTex, detailTex);
            Material wreckMat = CreateWreckMaterial(litShader, normalTex, maskTex);
            Material glassMat = CreateGlassMaterial(litShader);

            ownedAssets.Add(groundMat);
            ownedAssets.Add(navalMat);
            ownedAssets.Add(wreckMat);
            ownedAssets.Add(glassMat);

            return new MaterialPack
            {
                GroundMat = groundMat,
                NavalMat = navalMat,
                GlassMat = glassMat,
                WreckMat = wreckMat,
            };
        }

        public static Material CreateLitMaterial(Shader litShader, string name, Color color, float smoothness, float metallic)
        {
            var mat = new Material(litShader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            else mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            return mat;
        }

        private static Material CreateAtlasMaterial(
            Shader litShader,
            string name,
            Texture2D albedo,
            Texture2D normal,
            Texture2D mask,
            Texture2D detail)
        {
            var mat = new Material(litShader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedo);

            if (mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (mat.HasProperty("_MetallicGlossMap"))
            {
                mat.SetTexture("_MetallicGlossMap", mask);
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 1.0f);
                mat.SetFloat("_SmoothnessTextureChannel", 0f);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }

            if (mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", mask);
                mat.SetFloat("_OcclusionStrength", 0.85f);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }

            if (mat.HasProperty("_DetailAlbedoMap"))
            {
                mat.SetTexture("_DetailAlbedoMap", detail);
                mat.SetTextureScale("_DetailAlbedoMap", new Vector2(6f, 6f));
                mat.SetFloat("_DetailAlbedoMapScale", 0.65f);
                mat.EnableKeyword("_DETAIL_MULX2");
            }

            return mat;
        }

        private static Material CreateWreckMaterial(Shader litShader, Texture2D normal, Texture2D mask)
        {
            var mat = new Material(litShader) { name = "Veh_Wreck", enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.11f, 0.10f, 0.095f, 1f));
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.10f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.08f);
            if (mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", 0.85f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", mask);
                mat.SetFloat("_OcclusionStrength", 1.0f);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            return mat;
        }

        private static Material CreateGlassMaterial(Shader litShader)
        {
            var mat = new Material(litShader) { name = "Veh_Glass", enableInstancing = true };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;

            Color c = new Color(0.12f, 0.24f, 0.31f, 0.56f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.15f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.92f);
            return mat;
        }

        private static Texture2D BuildAlbedoMap(bool isNaval)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = isNaval ? "Veh_NavalAlbedo" : "Veh_GroundAlbedo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };

            Color paintBase = isNaval ? new Color(0.42f, 0.46f, 0.49f) : new Color(0.34f, 0.39f, 0.25f);
            Color paintDark = isNaval ? new Color(0.26f, 0.29f, 0.32f) : new Color(0.22f, 0.26f, 0.17f);
            Color mudColor = isNaval ? new Color(0.20f, 0.24f, 0.22f) : new Color(0.27f, 0.22f, 0.15f);
            Color chipMetal = new Color(0.48f, 0.50f, 0.48f);
            Color steelColor = new Color(0.19f, 0.21f, 0.23f);
            Color rubberColor = isNaval ? new Color(0.16f, 0.18f, 0.19f) : new Color(0.10f, 0.105f, 0.10f);
            Color sandLight = new Color(0.66f, 0.59f, 0.42f);
            Color sandDark = new Color(0.53f, 0.47f, 0.33f);
            Color deckColor = new Color(0.51f, 0.50f, 0.44f);

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float n1 = Fbm(u * 14f, v * 14f);
                    float n2 = Fbm(u * 48f + 5.2f, v * 48f + 1.7f);
                    Color c;

                    if (v < 0.185f)
                    {
                        // Bùn/rêu bám gầm, chuyển mượt lên sơn chính khi gần v = 0.185.
                        float splash = Mathf.Clamp01((v - 0.06f) / 0.125f + (n1 - 0.5f) * 0.45f);
                        Color dirtyPaint = Color.Lerp(paintDark, paintBase, 0.65f);
                        c = Color.Lerp(mudColor * (0.85f + 0.30f * n2), dirtyPaint * (0.90f + 0.18f * n1), splash);
                    }
                    else if (v < 0.565f)
                    {
                        // Sơn quân sự: khe ghép tấm thép + đinh tán + vệt mưa bụi nhẹ.
                        float rainStreak = Fbm(u * 42f, v * 5f);
                        c = paintBase * (0.90f + 0.16f * n1 + 0.06f * (rainStreak - 0.5f));
                        if (IsPanelSeam(u, v))
                        {
                            c *= 0.68f;
                        }
                        else if (IsRivet(u, v) > 0.5f)
                        {
                            c = Color.Lerp(c, c * 1.18f, 0.55f);
                        }
                    }
                    else if (v < 0.705f)
                    {
                        // Sơn tối + cạnh mòn trầy xước lộ kim loại.
                        float scratch = Mathf.Clamp01((n2 - 0.60f) * 4.5f);
                        float edgeBand = Mathf.Abs(v - 0.64f) < 0.015f ? 0.55f : 0f;
                        c = Color.Lerp(paintDark * (0.90f + 0.15f * n1), chipMetal, Mathf.Clamp01(scratch * 0.55f + edgeBand * n1));
                    }
                    else if (v < 0.825f)
                    {
                        // Thép nòng pháo / thép súng xước dọc.
                        float brushed = Fbm(u * 90f, v * 12f);
                        c = steelColor * (0.85f + 0.32f * brushed);
                    }
                    else if (v < 0.915f)
                    {
                        // Cao su lốp / guốc xích (đất liền) hoặc phao cao su hypalon (hải quân).
                        if (isNaval)
                        {
                            float seam = Mathf.Abs(((u * 6f) % 1f) - 0.5f) > 0.48f ? 0.82f : 1f;
                            c = rubberColor * (0.90f + 0.16f * n2) * seam;
                        }
                        else
                        {
                            float tread = TreadPattern(u, v);
                            c = Color.Lerp(mudColor * 0.8f, rubberColor * (0.88f + 0.22f * n2), 0.55f + 0.45f * tread);
                        }
                    }
                    else
                    {
                        // Dải 5: Bao cát, sàn chống trượt, decal sao & số hiệu.
                        if (u < 0.185f)
                        {
                            float weave = BurlapWeavePx(x, y);
                            c = sandLight * (0.91f + 0.12f * weave + 0.10f * (n1 - 0.5f));
                        }
                        else if (u < 0.365f)
                        {
                            float weave = BurlapWeavePx(x, y);
                            c = sandDark * (0.91f + 0.12f * weave + 0.10f * (n1 - 0.5f));
                        }
                        else if (u < 0.690f)
                        {
                            float rib = 0.5f + 0.5f * Mathf.Sin(u * 260f) * Mathf.Sin(v * 260f);
                            c = deckColor * (0.88f + 0.14f * rib + 0.08f * (n1 - 0.5f));
                        }
                        else if (u < 0.845f)
                        {
                            // Sao quân sự trắng mờ nhẹ trên nền sơn.
                            float lu = (u - 0.705f) / 0.130f;
                            float lv = (v - 0.932f) / 0.056f;
                            float star = StarMask(lu, lv);
                            Color wornWhite = new Color(0.86f, 0.85f, 0.79f);
                            c = Color.Lerp(paintBase * (0.92f + 0.12f * n1), wornWhite, star * (0.75f + 0.25f * n2));
                        }
                        else
                        {
                            // Số hiệu chiến thuật "04" trên nền sơn.
                            float lu = (u - 0.855f) / 0.130f;
                            float lv = (v - 0.932f) / 0.056f;
                            float num = Number04Mask(lu, lv);
                            Color stencilWhite = new Color(0.84f, 0.83f, 0.77f);
                            c = Color.Lerp(paintBase * (0.92f + 0.12f * n1), stencilWhite, num * (0.78f + 0.22f * n2));
                        }
                    }

                    pixels[y * Size + x] = (Color32)c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D BuildMaskMap()
        {
            // URP Lit: R = Metallic, G = Occlusion, A = Smoothness.
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: true)
            {
                name = "Veh_MaskMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float n1 = Fbm(u * 14f, v * 14f);
                    float n2 = Fbm(u * 48f + 5.2f, v * 48f + 1.7f);

                    float metallic = 0.08f;
                    float ao = 1.0f;
                    float smoothness = 0.24f;

                    if (v < 0.185f)
                    {
                        float splash = Mathf.Clamp01((v - 0.06f) / 0.125f + (n1 - 0.5f) * 0.45f);
                        metallic = Mathf.Lerp(0.0f, 0.06f, splash);
                        smoothness = Mathf.Lerp(0.06f, 0.18f, splash);
                        ao = 0.85f + 0.15f * n2;
                    }
                    else if (v < 0.565f)
                    {
                        metallic = 0.10f;
                        smoothness = 0.24f + 0.10f * n1;
                        if (IsPanelSeam(u, v))
                        {
                            ao = 0.45f;
                            smoothness = 0.10f;
                        }
                        else if (IsRivet(u, v) > 0.5f)
                        {
                            metallic = 0.35f;
                            smoothness = 0.40f;
                        }
                    }
                    else if (v < 0.705f)
                    {
                        float scratch = Mathf.Clamp01((n2 - 0.60f) * 4.5f);
                        float edgeBand = Mathf.Abs(v - 0.64f) < 0.015f ? 0.55f : 0f;
                        float wear = Mathf.Clamp01(scratch * 0.55f + edgeBand * n1);
                        metallic = Mathf.Lerp(0.14f, 0.75f, wear);
                        smoothness = Mathf.Lerp(0.22f, 0.55f, wear);
                    }
                    else if (v < 0.825f)
                    {
                        metallic = 0.82f;
                        smoothness = 0.48f + 0.14f * n2;
                    }
                    else if (v < 0.915f)
                    {
                        float tread = TreadPattern(u, v);
                        metallic = 0.02f;
                        smoothness = 0.10f + 0.08f * tread;
                        ao = 0.65f + 0.35f * tread;
                    }
                    else if (u < 0.365f)
                    {
                        float weave = BurlapWeavePx(x, y);
                        metallic = 0.0f;
                        smoothness = 0.04f;
                        ao = 0.80f + 0.20f * weave;
                    }
                    else if (u < 0.690f)
                    {
                        metallic = 0.04f;
                        smoothness = 0.14f;
                    }
                    else
                    {
                        metallic = 0.08f;
                        smoothness = 0.22f;
                    }

                    pixels[y * Size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(metallic * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(ao * 255f), 0, 255),
                        (byte)128,
                        (byte)Mathf.Clamp(Mathf.RoundToInt(smoothness * 255f), 0, 255));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D BuildNormalMap()
        {
            var height = new float[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float h = Fbm(u * 32f, v * 32f) * 0.12f;

                    if (v < 0.185f)
                    {
                        h += Fbm(u * 70f, v * 70f) * 0.32f;
                    }
                    else if (v < 0.565f)
                    {
                        if (IsPanelSeam(u, v)) h -= 0.45f;
                        h += IsRivet(u, v) * 0.35f;
                    }
                    else if (v < 0.705f)
                    {
                        h += Fbm(u * 50f, v * 50f) * 0.18f;
                    }
                    else if (v < 0.825f)
                    {
                        h += Fbm(u * 120f, v * 12f) * 0.14f;
                    }
                    else if (v < 0.915f)
                    {
                        h += TreadPattern(u, v) * 0.55f;
                    }
                    else if (u < 0.365f)
                    {
                        h += BurlapWeavePx(x, y) * 0.22f;
                    }
                    else if (u < 0.690f)
                    {
                        h += (0.5f + 0.5f * Mathf.Sin(u * 260f) * Mathf.Sin(v * 260f)) * 0.25f;
                    }

                    height[y * Size + x] = h;
                }
            }

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: true)
            {
                name = "Veh_NormalMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };

            var pixels = new Color32[Size * Size];
            const float strength = 2.6f;
            for (int y = 0; y < Size; y++)
            {
                int ym = Mathf.Max(0, y - 1);
                int yp = Mathf.Min(Size - 1, y + 1);
                for (int x = 0; x < Size; x++)
                {
                    int xm = Mathf.Max(0, x - 1);
                    int xp = Mathf.Min(Size - 1, x + 1);
                    float dx = (height[y * Size + xp] - height[y * Size + xm]) * strength;
                    float dy = (height[yp * Size + x] - height[ym * Size + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    // A = 255 để tương thích cả UnpackNormalmapRGorAG lẫn RGB tangent-space chuẩn.
                    pixels[y * Size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.x * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.y * 0.5f + 0.5f) * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt((n.z * 0.5f + 0.5f) * 255f), 0, 255),
                        255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D BuildDetailMap()
        {
            const int dSize = 128;
            var tex = new Texture2D(dSize, dSize, TextureFormat.RGBA32, mipChain: true, linear: true)
            {
                name = "Veh_DetailNoise",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[dSize * dSize];
            for (int y = 0; y < dSize; y++)
            {
                for (int x = 0; x < dSize; x++)
                {
                    float n = Fbm(x * 0.25f, y * 0.25f);
                    byte v = (byte)Mathf.Clamp(Mathf.RoundToInt((0.46f + 0.14f * n) * 255f), 90, 165);
                    pixels[y * dSize + x] = new Color32(v, v, v, 255);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static bool IsPanelSeam(float u, float v)
        {
            float du = Mathf.Abs(((u * 4f) % 1f) - 0.5f);
            float dv = Mathf.Abs((((v - 0.20f) / 0.35f) * 2f % 1f) - 0.5f);
            return du > 0.486f || dv > 0.484f;
        }

        private static float IsRivet(float u, float v)
        {
            float cellU = (u * 32f) % 1f;
            float cellV = ((v - 0.20f) * 40f) % 1f;
            float d = Vector2.Distance(new Vector2(cellU, cellV), new Vector2(0.5f, 0.5f));
            bool nearSeam = Mathf.Abs(((u * 4f) % 1f) - 0.5f) > 0.43f || Mathf.Abs((((v - 0.20f) / 0.35f) * 2f % 1f) - 0.5f) > 0.40f;
            return nearSeam && d < 0.22f ? Mathf.Clamp01(1f - d / 0.22f) : 0f;
        }

        private static float TreadPattern(float u, float v)
        {
            float chevron = Mathf.Sin((u * 95f) + Mathf.Abs(v - 0.875f) * 160f);
            return chevron > 0.1f ? 1f : 0f;
        }

        private static float BurlapWeavePx(int px, int py)
        {
            float wx = (px & 1) == 0 ? 0.65f : 0.35f;
            float wy = (py & 1) == 0 ? 0.65f : 0.35f;
            return ((px + py) & 1) == 0 ? (wx + wy) * 0.5f : 0.42f;
        }

        private static float StarMask(float u, float v)
        {
            if (u < 0f || u > 1f || v < 0f || v > 1f) return 0f;
            float cx = u - 0.5f;
            float cy = v - 0.5f;
            float r = Mathf.Sqrt(cx * cx + cy * cy);
            if (r > 0.45f) return 0f;

            // Vòng tròn viền mảnh quanh ngôi sao.
            if (r > 0.36f && r < 0.42f) return 1f;

            float ang = Mathf.Atan2(cx, cy); // 0 tại đỉnh trên
            float sector = (Mathf.PI * 2f) / 5f;
            float a = Mathf.Abs(((ang % sector) + sector) % sector - sector * 0.5f);
            // Ngôi sao 5 cánh: bán kính ngoài 0.33, bán kính trong 0.13.
            float t = a / (sector * 0.5f);
            float maxR = Mathf.Lerp(0.13f, 0.33f, Mathf.Pow(t, 1.45f));
            return r <= maxR ? 1f : 0f;
        }

        private static float Number04Mask(float u, float v)
        {
            if (u < 0.08f || u > 0.92f || v < 0.14f || v > 0.86f) return 0f;
            // Chữ số '0' ở nửa trái (u: 0.14..0.44, v: 0.20..0.80).
            bool zeroOuter = u >= 0.14f && u <= 0.44f && v >= 0.20f && v <= 0.80f;
            bool zeroInner = u >= 0.22f && u <= 0.36f && v >= 0.31f && v <= 0.69f;
            if (zeroOuter && !zeroInner) return 1f;

            // Chữ số '4' ở nửa phải (u: 0.54..0.86, v: 0.20..0.80).
            bool fourVert = u >= 0.74f && u <= 0.83f && v >= 0.20f && v <= 0.80f;
            bool fourHoriz = u >= 0.54f && u <= 0.86f && v >= 0.40f && v <= 0.50f;
            bool fourDiag = u >= 0.54f && u <= 0.78f && v >= 0.46f && v <= 0.80f &&
                            Mathf.Abs((v - 0.48f) - (u - 0.54f) * 1.45f) < 0.085f;
            return (fourVert || fourHoriz || fourDiag) ? 1f : 0f;
        }

        private static float Fbm(float x, float y)
        {
            float v = 0f;
            float amp = 0.55f;
            for (int i = 0; i < 3; i++)
            {
                v += ValueNoise(x, y) * amp;
                x *= 2.07f;
                y *= 2.07f;
                amp *= 0.48f;
            }
            return Mathf.Clamp01(v);
        }

        private static float ValueNoise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float a = Hash01(ix, iy);
            float b = Hash01(ix + 1, iy);
            float c = Hash01(ix, iy + 1);
            float d = Hash01(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Hash01(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535f;
            }
        }
    }
}
