using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>
    /// Sinh bộ vật liệu PBR thủ tục cho hai phe Xanh (xám xanh) / Đỏ (cát), đường ghép tấm, đinh tán, vết ám khói đuôi,
    /// kính buồng lái và mặt đồng hồ khoang lái. Không dùng AssetDatabase lúc chạy.
    /// </summary>
    public static class JetTextureAtlas
    {
        private const int Size = 1024;

        private static MaterialPack _shared;

        public sealed class MaterialPack
        {
            public Material BlueBodyMat;
            public Material RedBodyMat;
            public Material BlueTeamMat;
            public Material RedTeamMat;
            public Material GlassMat;
            public Material CockpitBodyMat;
            public Material CockpitTrimMat;
            public Material CockpitGlassMat;
            public Material SpeedDialMat;
            public Material AltDialMat;
            public Material ThrottleDialMat;
        }

        /// <summary>Một bộ dùng chung cho mọi máy bay: sơn 1024² tốn vài trăm ms nên chỉ vẽ một lần.</summary>
        public static MaterialPack Shared(Shader litShader, Shader unlitShader)
        {
            if (_shared != null && _shared.BlueBodyMat != null) return _shared;

            BuildBodyMaps(out Texture2D blueAlbedo, out Texture2D redAlbedo, out Texture2D normal, out Texture2D mask);
            Texture2D speedDial = BuildDialTexture(12, 10, new Color(0.25f, 0.88f, 0.95f));
            Texture2D altDial = BuildDialTexture(10, 10, new Color(0.40f, 0.95f, 0.55f));
            Texture2D thrDial = BuildDialTexture(10, 8, new Color(1.00f, 0.72f, 0.25f));

            _shared = new MaterialPack
            {
                BlueBodyMat = CreateAtlasMaterial(litShader, "Jet_Body_Blue", blueAlbedo, normal, mask),
                RedBodyMat = CreateAtlasMaterial(litShader, "Jet_Body_Red", redAlbedo, normal, mask),
                BlueTeamMat = AirTextureAtlas.CreateLitMaterial(litShader, "Jet_Team_Blue", new Color(0.08f, 0.30f, 0.86f, 1f), 0.34f, 0.05f),
                RedTeamMat = AirTextureAtlas.CreateLitMaterial(litShader, "Jet_Team_Red", new Color(0.80f, 0.10f, 0.08f, 1f), 0.34f, 0.05f),
                GlassMat = CreateGlassMaterial(litShader, "Jet_Glass", new Color(0.20f, 0.24f, 0.22f, 0.38f)),
                CockpitBodyMat = AirTextureAtlas.CreateLitMaterial(litShader, "Jet_CockpitBody", new Color(0.20f, 0.215f, 0.23f, 1f), 0.22f, 0.10f),
                CockpitTrimMat = AirTextureAtlas.CreateLitMaterial(litShader, "Jet_CockpitTrim", new Color(0.075f, 0.08f, 0.09f, 1f), 0.18f, 0.05f),
                CockpitGlassMat = CreateGlassMaterial(litShader, "Jet_CockpitHudGlass", new Color(0.30f, 0.75f, 0.55f, 0.08f)),
                SpeedDialMat = CreateDialMaterial(unlitShader, "Jet_Dial_Speed", speedDial),
                AltDialMat = CreateDialMaterial(unlitShader, "Jet_Dial_Alt", altDial),
                ThrottleDialMat = CreateDialMaterial(unlitShader, "Jet_Dial_Thr", thrDial),
            };
            return _shared;
        }

        public static bool IsRedTeam(string team) => string.Equals(team, "red", System.StringComparison.OrdinalIgnoreCase);

        private static Material CreateAtlasMaterial(Shader litShader, string name, Texture2D albedo, Texture2D normal, Texture2D mask)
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
            return mat;
        }

        private static Material CreateGlassMaterial(Shader litShader, string name, Color c)
        {
            var mat = new Material(litShader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            else mat.color = c;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.15f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.94f);
            return mat;
        }

        private static Material CreateDialMaterial(Shader unlitShader, string name, Texture2D tex)
        {
            var mat = new Material(unlitShader) { name = name, enableInstancing = true };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            return mat;
        }

        // Đường ghép tấm, đơn vị mét. Khung ngang chung cho mọi mặt chiếu để không lệch ở chỗ giáp vùng.
        private static readonly float[] Frames = { -6.75f, -5.55f, -4.35f, -3.05f, -1.75f, -0.35f, 0.95f, 2.15f, 3.35f, 4.55f, 5.70f };
        private static readonly float[] LongTop = { 0.34f, 0.92f, 1.45f, 2.16f, 3.30f, 4.25f };
        private static readonly float[] LongSide = { -0.30f, 0.14f };

        /// <summary>
        /// Vẽ sơn theo toạ độ mét: mảng chuyển sắc, đường ghép tấm mảnh, đinh tán nhỏ, chóp mũi radar, ám khói mềm ở đuôi.
        /// </summary>
        private static void BuildBodyMaps(out Texture2D blue, out Texture2D red, out Texture2D normal, out Texture2D mask)
        {
            var cb = new Color32[Size * Size];
            var cr = new Color32[Size * Size];
            var cm = new Color32[Size * Size];
            var height = new float[Size * Size];
            const float pz = (JetSwatch.ZMax - JetSwatch.ZMin) / Size;

            for (int y = 0; y < Size; y++)
            {
                float v = (y + 0.5f) / Size;
                bool swatchRow = v >= JetSwatch.SideV1;
                bool side = v >= JetSwatch.BottomV1 && !swatchRow;
                bool bottom = v >= JetSwatch.TopV1 && v < JetSwatch.BottomV1;
                float cross = 0f, pc;
                if (side)
                {
                    cross = Mathf.Lerp(JetSwatch.YMin, JetSwatch.YMax, Mathf.InverseLerp(JetSwatch.BottomV1, JetSwatch.SideV1, v));
                    pc = (JetSwatch.YMax - JetSwatch.YMin) / (Size * (JetSwatch.SideV1 - JetSwatch.BottomV1));
                }
                else
                {
                    float t = bottom ? Mathf.InverseLerp(JetSwatch.TopV1, JetSwatch.BottomV1, v) : Mathf.InverseLerp(JetSwatch.TopV0, JetSwatch.TopV1, v);
                    cross = Mathf.Lerp(-JetSwatch.XHalf, JetSwatch.XHalf, t);
                    pc = 2f * JetSwatch.XHalf / (Size * (JetSwatch.TopV1 - JetSwatch.TopV0));
                }

                for (int x = 0; x < Size; x++)
                {
                    int i = y * Size + x;
                    float u = (x + 0.5f) / Size;
                    if (swatchRow)
                    {
                        Swatch((int)(u * JetSwatch.Count), out Color sb, out float metal, out float smooth);
                        cb[i] = cr[i] = sb;
                        cm[i] = new Color(metal, 1f, 0.5f, smooth);
                        continue;
                    }

                    float z = Mathf.Lerp(JetSwatch.ZMin, JetSwatch.ZMax, u);
                    float ax = Mathf.Abs(cross);
                    float seam = 0f, rivet = 0f;

                    for (int k = 0; k < Frames.Length; k++)
                    {
                        float d = Mathf.Abs(z - Frames[k]);
                        if (d < pz * 0.75f) seam = 1f;
                        else if (Mathf.Abs(d - 0.06f) < pz * 0.55f && Mathf.Repeat(cross, 0.11f) < pc) rivet = 1f;
                    }
                    float[] lines = side ? LongSide : LongTop;
                    for (int k = 0; k < lines.Length; k++)
                    {
                        float d = Mathf.Abs((side ? cross : ax) - lines[k]);
                        if (d < pc * 0.6f) seam = 1f;
                        else if (Mathf.Abs(d - 0.06f) < pc * 0.55f && Mathf.Repeat(z, 0.11f) < pz) rivet = 1f;
                    }

                    float mottle = Fbm(z * 0.9f + 11f, cross * 1.3f + (side ? 7f : bottom ? 23f : 41f)) - 0.5f;
                    float panelTone = Hash01(Mathf.FloorToInt(z / 1.25f), Mathf.FloorToInt(cross / 0.9f) + (side ? 50 : bottom ? 100 : 0)) - 0.5f;
                    float tone = 1f + mottle * 0.14f + panelTone * 0.045f;

                    // Chuyển sắc: lưng đậm, sườn nhạt dần xuống bụng.
                    float shade = side ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, -0.45f, cross)) : bottom ? 1f : 0f;
                    Color b = Color.Lerp(new Color(0.33f, 0.40f, 0.47f), new Color(0.55f, 0.61f, 0.66f), shade) * tone;
                    Color r = Color.Lerp(new Color(0.62f, 0.51f, 0.34f), new Color(0.76f, 0.68f, 0.52f), shade) * tone;

                    float smoothness = 0.38f + mottle * 0.12f;
                    if (z > 5.70f)
                    {
                        b = new Color(0.25f, 0.28f, 0.31f) * tone;
                        r = new Color(0.36f, 0.32f, 0.27f) * tone;
                        smoothness = 0.30f;
                    }

                    // Muội: đậm dần về ống xả, vệt kéo dọc theo luồng khí; đuôi đứng phía cao gần như sạch.
                    float soot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-3.9f, -7.0f, z));
                    soot *= 0.55f + 0.9f * Fbm(z * 0.7f, cross * 5.5f + 3f);
                    if (side) soot *= Mathf.InverseLerp(2.0f, 0.5f, cross);
                    else soot *= Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(2.4f, 0.8f, ax));
                    soot = Mathf.Clamp01(soot) * 0.72f;
                    var grime = new Color(0.10f, 0.095f, 0.09f);
                    b = Color.Lerp(b, grime, soot);
                    r = Color.Lerp(r, grime, soot);

                    float ink = seam > 0f ? 0.66f : rivet > 0f ? 0.84f : 1f;
                    b *= ink;
                    r *= ink;
                    b.a = r.a = 1f;
                    cb[i] = b;
                    cr[i] = r;
                    height[i] = -seam + rivet * 0.5f;
                    cm[i] = new Color(Mathf.Lerp(0.22f, 0.05f, soot), seam > 0f ? 0.75f : 1f, 0.5f, Mathf.Lerp(smoothness, 0.16f, soot));
                }
            }

            var cn = new Color32[Size * Size];
            const float strength = 0.55f;
            for (int y = 0; y < Size; y++)
            {
                int ym = Mathf.Max(0, y - 1), yp = Mathf.Min(Size - 1, y + 1);
                for (int x = 0; x < Size; x++)
                {
                    int xm = Mathf.Max(0, x - 1), xp = Mathf.Min(Size - 1, x + 1);
                    float dx = (height[y * Size + xp] - height[y * Size + xm]) * strength;
                    float dy = (height[yp * Size + x] - height[ym * Size + x]) * strength;
                    Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                    cn[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }

            blue = MakeTexture("Jet_Albedo_Blue", cb, linear: false);
            red = MakeTexture("Jet_Albedo_Red", cr, linear: false);
            normal = MakeTexture("Jet_NormalMap", cn, linear: true);
            mask = MakeTexture("Jet_MaskMap", cm, linear: true);
        }

        private static void Swatch(int index, out Color color, out float metallic, out float smoothness)
        {
            metallic = 0.05f;
            smoothness = 0.25f;
            switch (index)
            {
                case JetSwatch.Dark: color = new Color(0.045f, 0.05f, 0.055f); smoothness = 0.08f; break;
                case JetSwatch.Steel: color = new Color(0.36f, 0.36f, 0.37f); metallic = 0.85f; smoothness = 0.50f; break;
                case JetSwatch.Rubber: color = new Color(0.075f, 0.075f, 0.08f); smoothness = 0.12f; break;
                case JetSwatch.White: color = new Color(0.80f, 0.81f, 0.80f); smoothness = 0.40f; break;
                case JetSwatch.Olive: color = new Color(0.27f, 0.30f, 0.20f); break;
                case JetSwatch.Yellow: color = new Color(0.86f, 0.68f, 0.12f); break;
                case JetSwatch.Frame: color = new Color(0.16f, 0.17f, 0.18f); smoothness = 0.35f; break;
                case JetSwatch.Burnt: color = new Color(0.25f, 0.22f, 0.20f); metallic = 0.80f; smoothness = 0.44f; break;
                case JetSwatch.Bare: color = new Color(0.62f, 0.64f, 0.66f); metallic = 0.25f; smoothness = 0.40f; break;
                default: color = new Color(0.85f, 0.86f, 0.88f); metallic = 0.9f; smoothness = 0.80f; break;
            }
        }

        private static Texture2D MakeTexture(string name, Color32[] pixels, bool linear)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, mipChain: true, linear: linear)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
            };
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D BuildDialTexture(int majorTicks, int warnStartTick, Color accent)
        {
            const int dSize = 128;
            var tex = new Texture2D(dSize, dSize, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "Jet_Dial",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[dSize * dSize];
            for (int y = 0; y < dSize; y++)
            {
                float ny = ((y + 0.5f) / dSize) * 2f - 1f;
                for (int x = 0; x < dSize; x++)
                {
                    float nx = ((x + 0.5f) / dSize) * 2f - 1f;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    Color c = new Color(0.06f, 0.07f, 0.085f);

                    if (r > 0.92f)
                    {
                        c = new Color(0.18f, 0.20f, 0.22f);
                    }
                    else if (r > 0.87f)
                    {
                        c = accent * 0.55f;
                    }
                    else if (r >= 0.60f && r <= 0.84f)
                    {
                        // Góc từ -135° (trái dưới) đến +135° (phải dưới) quanh đỉnh +Y.
                        float angDeg = Mathf.Atan2(nx, ny) * Mathf.Rad2Deg;
                        if (angDeg >= -138f && angDeg <= 138f)
                        {
                            float norm = (angDeg + 135f) / 270f;
                            float tickPos = norm * majorTicks;
                            float frac = Mathf.Abs(tickPos - Mathf.Round(tickPos));
                            int tickIdx = Mathf.RoundToInt(tickPos);
                            bool isMajor = frac < 0.14f && (r > 0.64f);
                            if (isMajor)
                            {
                                c = tickIdx >= warnStartTick ? new Color(1.0f, 0.35f, 0.22f) : accent;
                            }
                        }
                    }
                    else if (r < 0.12f)
                    {
                        c = new Color(0.24f, 0.26f, 0.28f);
                    }

                    pixels[y * dSize + x] = (Color32)c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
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
