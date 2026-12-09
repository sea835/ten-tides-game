using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>Vùng UV trong bản đồ PBR 512x512 cho trực thăng và ụ phòng không AA.</summary>
    public readonly struct AirAtlasRect
    {
        public readonly float UMin, VMin, UMax, VMax;

        public AirAtlasRect(float uMin, float vMin, float uMax, float vMax)
        {
            UMin = uMin; VMin = vMin; UMax = uMax; VMax = vMax;
        }

        public Vector2 Map(float u, float v) => new Vector2(Mathf.Lerp(UMin, UMax, u), Mathf.Lerp(VMin, VMax, v));
    }

    public static class AirAtlasRegions
    {
        public static readonly AirAtlasRect Mud = new AirAtlasRect(0.02f, 0.015f, 0.98f, 0.165f);
        public static readonly AirAtlasRect Armor = new AirAtlasRect(0.02f, 0.21f, 0.98f, 0.54f);
        public static readonly AirAtlasRect EdgeWear = new AirAtlasRect(0.02f, 0.585f, 0.98f, 0.685f);
        public static readonly AirAtlasRect Steel = new AirAtlasRect(0.02f, 0.725f, 0.98f, 0.805f);
        public static readonly AirAtlasRect Rubber = new AirAtlasRect(0.02f, 0.845f, 0.98f, 0.900f);
        public static readonly AirAtlasRect SandbagLight = new AirAtlasRect(0.015f, 0.935f, 0.175f, 0.985f);
        public static readonly AirAtlasRect SandbagDark = new AirAtlasRect(0.195f, 0.935f, 0.355f, 0.985f);
        public static readonly AirAtlasRect BladeTip = new AirAtlasRect(0.375f, 0.935f, 0.675f, 0.985f);
        public static readonly AirAtlasRect DecalStar = new AirAtlasRect(0.705f, 0.932f, 0.835f, 0.988f);
        public static readonly AirAtlasRect DecalNumber = new AirAtlasRect(0.855f, 0.932f, 0.985f, 0.988f);
    }

    /// <summary>
    /// Sinh bộ texture PBR thủ tục cho trực thăng (sơn hàng không mờ, vết trầy mép, thép, bùn càng đáp, sao/số hiệu),
    /// đĩa cánh quạt quay mờ và kính buồng lái trong suốt; không phụ thuộc AssetDatabase khi build.
    /// </summary>
    public static class AirTextureAtlas
    {
        private const int Size = 512;

        public sealed class MaterialPack
        {
            public Material BodyMat;
            public Material GlassMat;
            public Material WreckMat;
            public Texture2D RotorDiscTex;
        }

        public static MaterialPack CreateAll(Shader litShader, List<Object> ownedAssets)
        {
            Texture2D albedo = BuildAlbedoMap();
            Texture2D normal = BuildNormalMap();
            Texture2D mask = BuildMaskMap();
            Texture2D detail = BuildDetailMap();
            Texture2D rotorDisc = BuildRotorDiscTexture();

            ownedAssets.Add(albedo);
            ownedAssets.Add(normal);
            ownedAssets.Add(mask);
            ownedAssets.Add(detail);
            ownedAssets.Add(rotorDisc);

            Material bodyMat = CreateAtlasMaterial(litShader, "Air_BodyAtlas", albedo, normal, mask, detail);
            Material wreckMat = CreateWreckMaterial(litShader, normal, mask);
            Material glassMat = CreateGlassMaterial(litShader);

            ownedAssets.Add(bodyMat);
            ownedAssets.Add(wreckMat);
            ownedAssets.Add(glassMat);

            return new MaterialPack
            {
                BodyMat = bodyMat,
                GlassMat = glassMat,
                WreckMat = wreckMat,
                RotorDiscTex = rotorDisc,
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

        private static Material CreateAtlasMaterial(Shader litShader, string name, Texture2D albedo, Texture2D normal, Texture2D mask, Texture2D detail)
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
            var mat = new Material(litShader) { name = "Air_Wreck", enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.11f, 0.10f, 0.095f, 1f));
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.12f);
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
            var mat = new Material(litShader) { name = "Air_Glass", enableInstancing = true };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;

            Color c = new Color(0.11f, 0.22f, 0.29f, 0.54f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.18f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.94f);
            return mat;
        }

        private static Texture2D BuildAlbedoMap()
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = "Air_Albedo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };

            Color paintBase = new Color(0.30f, 0.34f, 0.25f);
            Color paintDark = new Color(0.18f, 0.21f, 0.16f);
            Color mudColor = new Color(0.24f, 0.20f, 0.14f);
            Color chipMetal = new Color(0.50f, 0.52f, 0.50f);
            Color steelColor = new Color(0.18f, 0.19f, 0.21f);
            Color rubberColor = new Color(0.10f, 0.105f, 0.105f);
            Color sandLight = new Color(0.66f, 0.59f, 0.42f);
            Color sandDark = new Color(0.53f, 0.47f, 0.33f);
            Color tipYellow = new Color(0.84f, 0.66f, 0.18f);

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size;
                    float n1 = Fbm(u * 14f, v * 14f);
                    float n2 = Fbm(u * 48f + 3.1f, v * 48f + 2.4f);
                    Color c;

                    if (v < 0.185f)
                    {
                        float splash = Mathf.Clamp01((v - 0.06f) / 0.125f + (n1 - 0.5f) * 0.45f);
                        c = Color.Lerp(mudColor * (0.85f + 0.30f * n2), paintDark * (0.90f + 0.18f * n1), splash);
                    }
                    else if (v < 0.565f)
                    {
                        c = paintBase * (0.90f + 0.16f * n1);
                        if (IsPanelSeam(u, v)) c *= 0.66f;
                        else if (IsRivet(u, v) > 0.5f) c = Color.Lerp(c, c * 1.18f, 0.55f);
                    }
                    else if (v < 0.705f)
                    {
                        float scratch = Mathf.Clamp01((n2 - 0.60f) * 4.5f);
                        float edgeBand = Mathf.Abs(v - 0.64f) < 0.015f ? 0.55f : 0f;
                        c = Color.Lerp(paintDark * (0.90f + 0.15f * n1), chipMetal, Mathf.Clamp01(scratch * 0.55f + edgeBand * n1));
                    }
                    else if (v < 0.825f)
                    {
                        float brushed = Fbm(u * 90f, v * 12f);
                        c = steelColor * (0.85f + 0.32f * brushed);
                    }
                    else if (v < 0.915f)
                    {
                        c = rubberColor * (0.88f + 0.22f * n2);
                    }
                    else
                    {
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
                            // Dải vàng đầu cánh quạt trên nền thép đen.
                            bool stripe = u > 0.52f && u < 0.62f;
                            c = stripe ? tipYellow * (0.90f + 0.14f * n1) : steelColor * (0.90f + 0.16f * n2);
                        }
                        else if (u < 0.845f)
                        {
                            float lu = (u - 0.705f) / 0.130f;
                            float lv = (v - 0.932f) / 0.056f;
                            float star = StarMask(lu, lv);
                            c = Color.Lerp(paintBase * (0.92f + 0.12f * n1), new Color(0.86f, 0.85f, 0.79f), star * 0.85f);
                        }
                        else
                        {
                            float lu = (u - 0.855f) / 0.130f;
                            float lv = (v - 0.932f) / 0.056f;
                            float num = Number04Mask(lu, lv);
                            c = Color.Lerp(paintBase * (0.92f + 0.12f * n1), new Color(0.84f, 0.83f, 0.77f), num * 0.85f);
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
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: true)
            {
                name = "Air_MaskMap",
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
                    float n2 = Fbm(u * 48f + 3.1f, v * 48f + 2.4f);

                    float metallic = 0.25f;
                    float ao = 1.0f;
                    float smoothness = 0.34f;

                    if (v < 0.185f)
                    {
                        float splash = Mathf.Clamp01((v - 0.06f) / 0.125f + (n1 - 0.5f) * 0.45f);
                        metallic = Mathf.Lerp(0.02f, 0.20f, splash);
                        smoothness = Mathf.Lerp(0.08f, 0.24f, splash);
                    }
                    else if (v < 0.565f)
                    {
                        metallic = 0.26f;
                        smoothness = 0.34f + 0.08f * n1;
                        if (IsPanelSeam(u, v)) { ao = 0.48f; smoothness = 0.12f; }
                        else if (IsRivet(u, v) > 0.5f) { metallic = 0.45f; smoothness = 0.46f; }
                    }
                    else if (v < 0.705f)
                    {
                        float scratch = Mathf.Clamp01((n2 - 0.60f) * 4.5f);
                        float edgeBand = Mathf.Abs(v - 0.64f) < 0.015f ? 0.55f : 0f;
                        float wear = Mathf.Clamp01(scratch * 0.55f + edgeBand * n1);
                        metallic = Mathf.Lerp(0.24f, 0.80f, wear);
                        smoothness = Mathf.Lerp(0.28f, 0.56f, wear);
                    }
                    else if (v < 0.825f)
                    {
                        metallic = 0.82f;
                        smoothness = 0.52f + 0.12f * n2;
                    }
                    else if (v < 0.915f)
                    {
                        metallic = 0.02f;
                        smoothness = 0.12f;
                    }
                    else if (u < 0.365f)
                    {
                        metallic = 0.0f;
                        smoothness = 0.04f;
                        ao = 0.80f + 0.20f * BurlapWeavePx(x, y);
                    }
                    else
                    {
                        metallic = 0.35f;
                        smoothness = 0.40f;
                    }

                    pixels[y * Size + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(metallic * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(ao * 255f), 0, 255),
                        128,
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
                    float h = Fbm(u * 32f, v * 32f) * 0.10f;
                    if (v < 0.185f) h += Fbm(u * 65f, v * 65f) * 0.25f;
                    else if (v < 0.565f)
                    {
                        if (IsPanelSeam(u, v)) h -= 0.42f;
                        h += IsRivet(u, v) * 0.32f;
                    }
                    else if (v >= 0.915f && u < 0.365f)
                    {
                        h += BurlapWeavePx(x, y) * 0.22f;
                    }
                    height[y * Size + x] = h;
                }
            }

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: true)
            {
                name = "Air_NormalMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };

            var pixels = new Color32[Size * Size];
            const float strength = 2.4f;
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
                name = "Air_DetailNoise",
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

        private static Texture2D BuildRotorDiscTexture()
        {
            const int rSize = 256;
            var tex = new Texture2D(rSize, rSize, TextureFormat.RGBA32, mipChain: true, linear: false)
            {
                name = "Air_RotorDiscTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[rSize * rSize];
            for (int y = 0; y < rSize; y++)
            {
                float ny = ((y + 0.5f) / rSize) * 2f - 1f;
                for (int x = 0; x < rSize; x++)
                {
                    float nx = ((x + 0.5f) / rSize) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    if (r > 1f || r < 0.08f)
                    {
                        pixels[y * rSize + x] = new Color32(28, 30, 28, 0);
                        continue;
                    }
                    float ang = Mathf.Atan2(ny, nx);
                    float arc = 0.55f + 0.45f * Mathf.Cos(ang * 4f);
                    float edge = Mathf.SmoothStep(1f, 0.88f, r) * Mathf.SmoothStep(0.08f, 0.20f, r);
                    bool tipRing = r > 0.88f && r < 0.96f;
                    Color col = tipRing ? new Color(1.0f, 0.85f, 0.35f) : new Color(0.90f, 0.92f, 0.90f);
                    float alpha = edge * (0.45f + 0.55f * arc) * (tipRing ? 0.90f : 0.78f);
                    pixels[y * rSize + x] = new Color32(
                        (byte)Mathf.RoundToInt(col.r * 255f),
                        (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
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
            if (r > 0.36f && r < 0.42f) return 1f;
            float ang = Mathf.Atan2(cx, cy);
            float sector = (Mathf.PI * 2f) / 5f;
            float a = Mathf.Abs(((ang % sector) + sector) % sector - sector * 0.5f);
            float t = a / (sector * 0.5f);
            return r <= Mathf.Lerp(0.13f, 0.33f, Mathf.Pow(t, 1.45f)) ? 1f : 0f;
        }

        private static float Number04Mask(float u, float v)
        {
            if (u < 0.08f || u > 0.92f || v < 0.14f || v > 0.86f) return 0f;
            bool zeroOuter = u >= 0.14f && u <= 0.44f && v >= 0.20f && v <= 0.80f;
            bool zeroInner = u >= 0.22f && u <= 0.36f && v >= 0.31f && v <= 0.69f;
            if (zeroOuter && !zeroInner) return 1f;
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
            return Mathf.Lerp(
                Mathf.Lerp(Hash01(ix, iy), Hash01(ix + 1, iy), fx),
                Mathf.Lerp(Hash01(ix, iy + 1), Hash01(ix + 1, iy + 1), fx),
                fy);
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
