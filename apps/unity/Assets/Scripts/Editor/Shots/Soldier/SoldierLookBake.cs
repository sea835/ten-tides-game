using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using TenTides.Character;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.Shots
{
    /// <summary>
    /// Sinh texture + vật liệu PBR cho lính (VIS-SOLDIER), chạy nền:
    /// <c>unity_exec.sh $PWD TenTides.EditorTools.Shots.SoldierLookBake.Bake</c>.
    /// - Áo: lấy độ sáng chi tiết (nếp, đường may, túi) từ texture gốc male_casualsuit05 trong soldier.glb, nhân với camo thủ tục
    ///   theo phe (Xanh = woodland lục-nâu-xám xanh, Đỏ = sa mạc nâu đỏ); normal gốc + vân vải ripstop.
    /// - Atlas trang bị 4×4 (GearTile) cho mỗi phe + normal + mặt nạ metallic/smoothness dùng chung.
    /// - Găng, bốt: chi tiết gốc nhân màu chiến thuật; da người bớt bóng.
    /// Không tải gì ngoài; mọi ảnh ≤ 1024². Không có TS tương ứng (Unity thuần).
    /// </summary>
    public static partial class SoldierLookBake
    {
        private const string GlbPath = "Assets/Models/Soldier/soldier.glb";
        private const string TexDir = "Assets/Textures/Soldier";
        private const string MatDir = "Assets/Materials/Soldier";
        private const string ResDir = "Assets/Materials/Soldier/Resources";
        private const int Size = 1024;

        // ------------------------------------------------------------------ bảng màu (sRGB)

        public sealed class Palette
        {
            public Color Base, A, B, C, D;
            public float DCut = 2f;
            public Color Nylon, Team, Knee;
            public bool Pixel;
        }

        private static Color Hex(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);

        public static readonly Palette Blue = new Palette
        {
            Base = new Color(0.30f, 0.34f, 0.30f),
            A = new Color(0.17f, 0.24f, 0.17f),
            B = new Color(0.26f, 0.21f, 0.16f),
            C = new Color(0.07f, 0.08f, 0.08f),
            D = new Color(0.20f, 0.27f, 0.33f),
            DCut = 0.60f,
            Nylon = new Color(0.20f, 0.24f, 0.21f),
            Team = new Color(0.10f, 0.34f, 0.96f),
            Knee = new Color(0.15f, 0.18f, 0.16f),
        };

        public static readonly Palette Red = new Palette
        {
            Base = new Color(0.72f, 0.58f, 0.42f),
            A = new Color(0.62f, 0.40f, 0.27f),
            B = new Color(0.50f, 0.29f, 0.19f),
            C = new Color(0.34f, 0.22f, 0.15f),
            Nylon = new Color(0.58f, 0.45f, 0.31f),
            Team = new Color(0.94f, 0.14f, 0.08f),
            Knee = new Color(0.42f, 0.32f, 0.22f),
        };

        public static readonly Palette Desert = new Palette
        {
            Base = Hex(0xcd, 0xb8, 0x8c),
            A = Hex(0xb3, 0x94, 0x68),
            B = Hex(0x8f, 0x72, 0x53),
            C = Hex(0xe2, 0xd3, 0xae),
            Nylon = Hex(0x8a, 0x76, 0x58),
            Team = new Color(0.55f, 0.52f, 0.45f),
            Knee = Hex(0x72, 0x5e, 0x45),
        };

        public static readonly Palette Urban = new Palette
        {
            Base = Hex(0x8e, 0x91, 0x96),
            A = Hex(0xb9, 0xbb, 0xbd),
            B = Hex(0x5f, 0x63, 0x68),
            C = Hex(0x2f, 0x32, 0x36),
            Nylon = Hex(0x2e, 0x30, 0x32),
            Team = new Color(0.55f, 0.56f, 0.58f),
            Knee = Hex(0x2a, 0x2c, 0x2f),
        };

        public static readonly Palette Digital = new Palette
        {
            Base = Hex(0x7b, 0x7a, 0x52),
            A = Hex(0x56, 0x5c, 0x38),
            B = Hex(0x6d, 0x5a, 0x3e),
            C = Hex(0x2c, 0x2f, 0x22),
            Pixel = true,
            Nylon = Hex(0x5b, 0x5c, 0x42),
            Team = new Color(0.45f, 0.46f, 0.35f),
            Knee = Hex(0x3b, 0x3d, 0x2c),
        };

        public static readonly Palette Snow = new Palette
        {
            Base = Hex(0xe9, 0xec, 0xef),
            A = Hex(0xc3, 0xc8, 0xcd),
            B = Hex(0x8f, 0x95, 0x9b),
            C = Hex(0xf7, 0xf9, 0xfa),
            Nylon = Hex(0xc9, 0xcd, 0xcc),
            Team = new Color(0.76f, 0.78f, 0.80f),
            Knee = Hex(0x8f, 0x95, 0x9b),
        };

        public static readonly Palette Ghillie = new Palette
        {
            Base = new Color(0.33f, 0.36f, 0.22f),
            A = new Color(0.24f, 0.30f, 0.15f),
            B = new Color(0.38f, 0.32f, 0.20f),
            C = new Color(0.16f, 0.18f, 0.11f),
            Nylon = Hex(0x3f, 0x44, 0x30),
            Team = new Color(0.30f, 0.34f, 0.22f),
            Knee = Hex(0x28, 0x2c, 0x1e),
        };

        private static readonly (string key, Palette palette)[] OutfitPalettes =
        {
            ("desert", Desert),
            ("urban", Urban),
            ("digital", Digital),
            ("snow", Snow),
            ("ghillie", Ghillie),
        };

        private static readonly (string key, Palette palette)[] SleevePalettes =
        {
            ("blue", Blue),
            ("red", Red),
            ("desert", Desert),
            ("urban", Urban),
            ("digital", Digital),
            ("snow", Snow),
            ("ghillie", Ghillie),
        };

        public static void Bake()
        {
            Directory.CreateDirectory(TexDir);
            Directory.CreateDirectory(ResDir);
            Dictionary<string, byte[]> img = GlbImages(GlbPath);
            Texture2D suitD = Load(img["male_casualsuit05_diffuse"]);
            Texture2D suitN = Load(img["male_casualsuit05_normal"]);
            Texture2D glovesD = Load(img["Gloves03UV"]);
            Texture2D bootsD = Load(img["BootsAnkleM"]);
            Texture2D bootsN = Load(img["BootsAnkle-norm"]);

            var log = new StringBuilder();
            WritePng(TexDir + "/suit_blue_albedo.png", WearSuit(SuitAlbedo(suitD, Blue, 11f)), Size);
            WritePng(TexDir + "/suit_red_albedo.png", WearSuit(SuitAlbedo(suitD, Red, 11f)), Size);
            WritePng(TexDir + "/suit_normal.png", SuitNormal(suitN), Size);
            foreach ((string key, Palette palette) in OutfitPalettes)
            {
                WritePng($"{TexDir}/suit_{key}_albedo.png", WearSuit(SuitAlbedo(suitD, palette, 11f)), Size);
            }
            // Tay góc 1 (soldier_arms.glb): UV ống tay rải từng mặt khắp atlas, camo mảng to thành ô chắp vá →
            // camo mảng nhỏ (64 ô, ~4 cm trên ống tay) đều về thống kê nên các mặt liền nhau trông liền mạch.
            foreach ((string key, Palette palette) in SleevePalettes)
            {
                WritePng($"{TexDir}/sleeve_{key}_albedo.png", Downsample2x(SuitAlbedo(suitD, palette, 64f), Size), Size / 2);
            }
            WritePng(TexDir + "/gear_blue_albedo.png", GearAlbedo(Blue), Size);
            WritePng(TexDir + "/gear_red_albedo.png", GearAlbedo(Red), Size);
            WritePng(TexDir + "/gear_normal.png", GearNormal(), Size);
            WritePng(TexDir + "/gear_mask.png", GearMask(), Size);
            WritePng(TexDir + "/gloves_albedo.png", Tinted(glovesD, new Color(0.44f, 0.37f, 0.28f), 512), 512);
            WritePng(TexDir + "/gloves_normal.png", HeightNormal(glovesD, 512, 2.5f), 512);
            WritePng(TexDir + "/boots_albedo.png", BootsAlbedo(bootsD), 1024);
            WritePng(TexDir + "/boots_normal.png", Resample(bootsN, 1024), 1024);
            foreach (Texture2D t in new[] { suitD, suitN, glovesD, bootsD, bootsN }) Object.DestroyImmediate(t);
            AssetDatabase.Refresh();

            ImportAs(TexDir + "/suit_blue_albedo.png", Kind.Albedo, true);
            ImportAs(TexDir + "/suit_red_albedo.png", Kind.Albedo, true);
            ImportAs(TexDir + "/suit_normal.png", Kind.Normal, true);
            foreach ((string key, Palette _) in OutfitPalettes)
            {
                ImportAs($"{TexDir}/suit_{key}_albedo.png", Kind.Albedo, true);
            }
            foreach ((string key, Palette _) in SleevePalettes)
            {
                ImportAs($"{TexDir}/sleeve_{key}_albedo.png", Kind.Albedo, true);
            }
            ImportAs(TexDir + "/gear_blue_albedo.png", Kind.Albedo, false);
            ImportAs(TexDir + "/gear_red_albedo.png", Kind.Albedo, false);
            ImportAs(TexDir + "/gear_normal.png", Kind.Normal, false);
            ImportAs(TexDir + "/gear_mask.png", Kind.Mask, false);
            ImportAs(TexDir + "/gloves_albedo.png", Kind.Albedo, true);
            ImportAs(TexDir + "/gloves_normal.png", Kind.Normal, true);
            ImportAs(TexDir + "/boots_albedo.png", Kind.Albedo, true);
            ImportAs(TexDir + "/boots_normal.png", Kind.Normal, true);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Material suitBlue = LitInto(MatDir + "/Soldier_Suit_Blue.mat", lit, "suit_blue_albedo", "suit_normal", null, 0.14f, 1f);
            Material suitRed = LitInto(MatDir + "/Soldier_Suit_Red.mat", lit, "suit_red_albedo", "suit_normal", null, 0.14f, 1f);
            foreach ((string key, Palette _) in OutfitPalettes)
            {
                LitInto($"{ResDir}/Soldier_Suit_{key}.mat", lit, $"suit_{key}_albedo", "suit_normal", null, 0.14f, 1f);
            }
            foreach ((string key, Palette _) in SleevePalettes)
            {
                LitInto($"{ResDir}/Soldier_Sleeve_{key}.mat", lit, $"sleeve_{key}_albedo", "suit_normal", null, 0.14f, 1f);
            }
            Material gearBlue = LitInto(MatDir + "/Soldier_Gear_Blue.mat", lit, "gear_blue_albedo", "gear_normal", "gear_mask", 1f, 1f);
            Material gearRed = LitInto(MatDir + "/Soldier_Gear_Red.mat", lit, "gear_red_albedo", "gear_normal", "gear_mask", 1f, 1f);
            Material gloves = LitInto(MatDir + "/Human_toigo_gloves_short.mat", lit, "gloves_albedo", "gloves_normal", null, 0.22f, 1f);
            LitInto(MatDir + "/Human_toigo_ankle_boots_male.mat", lit, "boots_albedo", "boots_normal", null, 0.28f, 1f);

            // Da người: glTF roughness 0,5 trông như sáp → SkinRoughness (0,6: smoothness 0,4).
            var skin = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Human_body.mat");
            if (skin != null && skin.HasProperty("roughnessFactor"))
            {
                skin.SetFloat("roughnessFactor", SkinRoughness);
                EditorUtility.SetDirty(skin);
            }

            string libPath = ResDir + "/" + SoldierGearLibrary.ResourceName + ".asset";
            var lib = AssetDatabase.LoadAssetAtPath<SoldierGearLibrary>(libPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<SoldierGearLibrary>();
                AssetDatabase.CreateAsset(lib, libPath);
            }
            lib.EditorSet(gearBlue, gearRed, suitBlue, suitRed, gloves);
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();

            Color mb = MeanColor(TexDir + "/suit_blue_albedo.png"), mr = MeanColor(TexDir + "/suit_red_albedo.png");
            log.AppendLine($"suit mean blue={mb} red={mr} dE76={DeltaE(mb, mr):F1}");
            Color gb = MeanColor(TexDir + "/gear_blue_albedo.png"), gr = MeanColor(TexDir + "/gear_red_albedo.png");
            log.AppendLine($"gear mean blue={gb} red={gr} dE76={DeltaE(gb, gr):F1}");
            Debug.Log("[SoldierLookBake] done\n" + log);
            try { BakeSkin(); }
            catch (Exception e) { Debug.LogWarning("[SoldierLookBake] BakeSkin lỗi, giữ da cũ: " + e); }
        }

        // ------------------------------------------------------------------ glb

        /// <summary>Ảnh PNG nhúng trong .glb theo tên (đọc JSON chunk bằng regex: images → bufferView → offset/length).</summary>
        public static Dictionary<string, byte[]> GlbImages(string path)
        {
            byte[] d = File.ReadAllBytes(path);
            int jsonLen = BitConverter.ToInt32(d, 12);
            string json = Encoding.UTF8.GetString(d, 20, jsonLen);
            int binStart = 20 + jsonLen + 8;
            List<string> views = Objects(json, "bufferViews");
            var result = new Dictionary<string, byte[]>();
            foreach (string im in Objects(json, "images"))
            {
                string name = Regex.Match(im, "\"name\"\\s*:\\s*\"([^\"]*)\"").Groups[1].Value;
                int bv = int.Parse(Regex.Match(im, "\"bufferView\"\\s*:\\s*(\\d+)").Groups[1].Value);
                string v = views[bv];
                Match off = Regex.Match(v, "\"byteOffset\"\\s*:\\s*(\\d+)");
                int o = off.Success ? int.Parse(off.Groups[1].Value) : 0;
                int len = int.Parse(Regex.Match(v, "\"byteLength\"\\s*:\\s*(\\d+)").Groups[1].Value);
                var bytes = new byte[len];
                Buffer.BlockCopy(d, binStart + o, bytes, 0, len);
                result[name] = bytes;
            }
            return result;
        }

        /// <summary>Các object phẳng (không lồng) trong mảng JSON tên key.</summary>
        private static List<string> Objects(string json, string key)
        {
            int k = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
            int start = json.IndexOf('[', k);
            int depth = 0, objStart = -1;
            var list = new List<string>();
            for (int i = start + 1; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == '{') { if (depth == 0) objStart = i; depth++; }
                else if (ch == '}') { depth--; if (depth == 0) list.Add(json.Substring(objStart, i - objStart + 1)); }
                else if (ch == ']' && depth == 0) break;
            }
            return list;
        }

        /// <summary>Chỉ nướng lại màu bốt (khi lưới giày đổi), không đụng texture khác.</summary>
        public static void BakeBootSoles()
        {
            Texture2D bootsD = Load(GlbImages(GlbPath)["BootsAnkleM"]);
            WritePng(TexDir + "/boots_albedo.png", BootsAlbedo(bootsD), 1024);
            Object.DestroyImmediate(bootsD);
            ImportAs(TexDir + "/boots_albedo.png", Kind.Albedo, true);
        }

        // Đế cao su sẫm tô thẳng lên các tam giác đáy của chính chiếc giày: không có tấm rời nên không bao giờ hở.
        private static Color[] BootsAlbedo(Texture2D source)
        {
            const int size = 1024;
            Color[] px = Tinted(source, new Color(0.40f, 0.31f, 0.22f), size);
            SkinnedMeshRenderer smr = AssetDatabase.LoadAssetAtPath<GameObject>(GlbPath).GetComponentInChildren<SkinnedMeshRenderer>(true);
            int sub = Array.FindIndex(smr.sharedMaterials, m => m.name.Contains("boots"));
            Vector3[] v = smr.sharedMesh.vertices;
            Vector2[] uv = smr.sharedMesh.uv;
            int[] t = smr.sharedMesh.GetTriangles(sub);
            var sole = new bool[px.Length];
            bool Low(int i) => v[i].y < 0.022f + Mathf.Max(0f, v[i].z - 0.15f) * 0.25f; // mũi giày hếch lên
            for (int k = 0; k < t.Length; k += 3)
            {
                if (!Low(t[k]) || !Low(t[k + 1]) || !Low(t[k + 2])) continue;
                Vector2 a = uv[t[k]] * size, b = uv[t[k + 1]] * size, c = uv[t[k + 2]] * size;
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (Mathf.Abs(area) < 1e-6f) continue;
                for (int y = Mathf.Max(0, (int)Mathf.Min(a.y, b.y, c.y)); y <= Mathf.Min(size - 1, (int)Mathf.Max(a.y, b.y, c.y) + 1); y++)
                    for (int x = Mathf.Max(0, (int)Mathf.Min(a.x, b.x, c.x)); x <= Mathf.Min(size - 1, (int)Mathf.Max(a.x, b.x, c.x) + 1); x++)
                    {
                        var p = new Vector2(x + 0.5f, y + 0.5f);
                        float w0 = ((b.x - p.x) * (c.y - p.y) - (b.y - p.y) * (c.x - p.x)) / area;
                        float w1 = ((c.x - p.x) * (a.y - p.y) - (c.y - p.y) * (a.x - p.x)) / area;
                        if (w0 >= -0.05f && w1 >= -0.05f && w0 + w1 <= 1.05f) sole[y * size + x] = true;
                    }
            }
            for (int i = 0; i < px.Length; i++)
                if (sole[i]) px[i] = new Color(px[i].r * 0.35f, px[i].g * 0.35f, px[i].b * 0.35f, px[i].a);
            return px;
        }

        private static Texture2D Load(byte[] png)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            t.LoadImage(png, false);
            return t;
        }

        // ------------------------------------------------------------------ nhiễu tuần hoàn

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Nhiễu giá trị lặp lại sau period ô (để texture liền mép).</summary>
        private static float VNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int Wrap(int a) => ((a % period) + period) % period;
            float a00 = Hash(Wrap(x0), Wrap(y0), seed), a10 = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float a01 = Hash(Wrap(x0), Wrap(y0 + 1), seed), a11 = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a00, a10, fx), Mathf.Lerp(a01, a11, fx), fy);
        }

        private static float Fbm(float u, float v, int period, int seed)
        {
            float s = 0f, amp = 0.55f, norm = 0f;
            for (int o = 0; o < 3; o++)
            {
                int p = period << o;
                s += amp * VNoise(u * p, v * p, p, seed + o * 31);
                norm += amp;
                amp *= 0.45f;
            }
            return s / norm;
        }

        /// <summary>Camo (sRGB) tại toạ độ tuần hoàn (u, v) ∈ [0,1), cells = số ô lớn trên một chu kỳ.</summary>
        public static Color Camo(Palette p, float u, float v, int cells)
        {
            if (p.Pixel)
            {
                float grid = Mathf.Max(1, cells * 4);
                u = (Mathf.Floor(u * grid) + 0.5f) / grid;
                v = (Mathf.Floor(v * grid) + 0.5f) / grid;
            }
            // Hai lớp uốn miền (thô + mịn) để mép mảng camo cong tự nhiên, không bám lưới nhiễu giá trị (mảng vuông).
            float wu = u + 0.07f * (Fbm(u, v, cells, 501) - 0.5f);
            float wv = v + 0.07f * (Fbm(u, v, cells, 733) - 0.5f);
            float wu2 = wu + 0.025f * (Fbm(wu, wv, cells * 4, 811) - 0.5f);
            float wv2 = wv + 0.025f * (Fbm(wu, wv, cells * 4, 919) - 0.5f);
            wu = wu2;
            wv = wv2;
            Color c = p.Base;
            c = Mix(c, p.A, Fbm(wu, wv, cells, 11), 0.53f);
            c = Mix(c, p.B, Fbm(wu, wv, cells, 37), 0.58f);
            if (p.DCut < 1f) c = Mix(c, p.D, Fbm(wu, wv, cells, 97), p.DCut);
            c = Mix(c, p.C, Fbm(wu, wv, cells * 2, 71), 0.66f);
            return c;
        }

        private static Color Mix(Color c, Color to, float f, float cut)
        {
            // Mép mềm 0,03 (≈ 2–3 px): mép cứng lộ bậc thang của lưới nhiễu khi tay góc 1 phóng to (2,5 mm mỗi điểm ảnh).
            float t = Mathf.Clamp01((f - cut) / 0.03f);
            t = t * t * (3f - 2f * t);
            return Color.Lerp(c, to, t);
        }

        // ------------------------------------------------------------------ áo

        private static Color[] Resized(Texture2D src, int size)
        {
            var o = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    o[y * size + x] = src.GetPixelBilinear((x + 0.5f) / size, (y + 0.5f) / size);
            return o;
        }

        private static Color[] Resample(Texture2D src, int size) => Resized(src, size);

        private static Color[] Downsample2x(Color[] src, int srcSize)
        {
            int dstSize = srcSize / 2;
            var dst = new Color[dstSize * dstSize];
            for (int y = 0; y < dstSize; y++)
            {
                for (int x = 0; x < dstSize; x++)
                {
                    int sy = y * 2, sx = x * 2;
                    Color c00 = src[sy * srcSize + sx];
                    Color c10 = src[sy * srcSize + sx + 1];
                    Color c01 = src[(sy + 1) * srcSize + sx];
                    Color c11 = src[(sy + 1) * srcSize + sx + 1];
                    Color lin = (c00.linear + c10.linear + c01.linear + c11.linear) * 0.25f;
                    Color c = lin.gamma;
                    c.a = (c00.a + c10.a + c01.a + c11.a) * 0.25f;
                    dst[y * dstSize + x] = c;
                }
            }
            return dst;
        }

        /// <summary>Trung bình khối (size/n) để lấy độ sáng nền, rồi nội suy song tuyến.</summary>
        private static float[] LumaMean(Color[] px, int size, int n)
        {
            var m = new float[n * n];
            int k = size / n;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    m[(y / k) * n + x / k] += Luma(px[y * size + x]);
            for (int i = 0; i < m.Length; i++) m[i] /= k * k;
            return m;
        }

        private static float SampleMean(float[] m, int n, float u, float v)
        {
            float x = u * n - 0.5f, y = v * n - 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(x), 0, n - 1), y0 = Mathf.Clamp(Mathf.FloorToInt(y), 0, n - 1);
            int x1 = Mathf.Min(n - 1, x0 + 1), y1 = Mathf.Min(n - 1, y0 + 1);
            float fx = Mathf.Clamp01(x - x0), fy = Mathf.Clamp01(y - y0);
            return Mathf.Lerp(Mathf.Lerp(m[y0 * n + x0], m[y0 * n + x1], fx), Mathf.Lerp(m[y1 * n + x0], m[y1 * n + x1], fx), fy);
        }

        private static float Luma(Color c) => Mathf.Max(1e-3f, 0.3f * c.linear.r + 0.59f * c.linear.g + 0.11f * c.linear.b);

        /// <summary>Camo × chi tiết gốc (độ sáng / trung bình vùng 32 px), giữ alpha gốc.</summary>
        private static Color[] SuitAlbedo(Texture2D src, Palette p, float cellsF)
        {
            Color[] px = Resized(src, Size);
            float[] mean = LumaMean(px, Size, 32);
            int cells = Mathf.RoundToInt(cellsF);
            var o = new Color[px.Length];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f) / Size, v = (y + 0.5f) / Size;
                    Color s = px[y * Size + x];
                    float detail = Mathf.Clamp(Luma(s) / SampleMean(mean, 32, u, v), 0.7f, 1.3f);
                    detail = Mathf.Lerp(1f, detail, 0.75f) * (0.94f + 0.12f * Weave(x, y));
                    Color c = Camo(p, u, v, cells).linear * detail;
                    c = c.gamma;
                    c.a = s.a;
                    o[y * Size + x] = c;
                }
            }
            return o;
        }

        /// <summary>
        /// Mặt vải (0..1): nhiễu mịn tuần hoàn thay cho lưới ripstop/twill. Atlas chỉ ~2–3 mm mỗi điểm ảnh nên vân dệt thật
        /// (≤ 1 mm) không vẽ được; vẽ sọc 4 px sẽ lộ thành sọc 1 cm ở cận cảnh (ảnh after_head lần 2).
        /// </summary>
        private static float Weave(int x, int y) => Fbm((x & (Size - 1)) / (float)Size, (y & (Size - 1)) / (float)Size, 32, 4242);

        private static float FineWeave(int x, int y) => Weave(x, y);

        private static Color[] SuitNormal(Texture2D src)
        {
            Color[] px = Resized(src, Size);
            var o = new Color[px.Length];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Color s = px[y * Size + x];
                    var n = new Vector3(s.r * 2f - 1f, s.g * 2f - 1f, s.b * 2f - 1f);
                    float hx = Weave(x + 1, y) - Weave(x - 1, y), hy = Weave(x, y + 1) - Weave(x, y - 1);
                    n = new Vector3(n.x - 0.8f * hx, n.y - 0.8f * hy, Mathf.Max(0.2f, n.z)).normalized;
                    o[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            return o;
        }

        // ------------------------------------------------------------------ atlas trang bị

        private static int TileOf(int x, int y, out float lu, out float lv)
        {
            int ts = Size / GearTile.Grid;
            lu = (x % ts + 0.5f) / ts;
            lv = (y % ts + 0.5f) / ts;
            return (y / ts) * GearTile.Grid + x / ts;
        }

        private static Color GearBase(Palette p, int tile, float lu, float lv, int x, int y) => Worn(GearBaseRaw(p, tile, lu, lv, x, y), tile, lu, lv, x, y);

        private static Color GearBaseRaw(Palette p, int tile, float lu, float lv, int x, int y)
        {
            float n = Fbm(lu, lv, 8, 1234 + tile) - 0.5f;
            switch (tile)
            {
                case GearTile.Camo: return Scale(Camo(p, lu, lv, 3), 0.96f + 0.08f * FineWeave(x, y));
                case GearTile.Nylon: return Scale(p.Nylon, (0.96f + 0.08f * FineWeave(x, y) + 0.15f * n) * (Molle(x, y) > 0.5f ? 0.9f : 1f));
                case GearTile.Polymer: return Scale(new Color(0.075f, 0.075f, 0.08f), 1f + 0.4f * n);
                case GearTile.Metal: return Scale(new Color(0.20f, 0.20f, 0.21f), 1f + 0.3f * n);
                case GearTile.Boot: return Scale(new Color(0.36f, 0.28f, 0.20f), 1f + 0.12f * n);
                case GearTile.Team: return Scale(p.Team, 0.98f + 0.04f * FineWeave(x, y));
                case GearTile.Lens: return new Color(0.09f, 0.075f, 0.05f);
                case GearTile.Strap: return Scale(new Color(0.08f, 0.08f, 0.075f), 0.95f + 0.1f * FineWeave(x, y));
                case GearTile.Knee: return Scale(p.Knee, 1f + 0.3f * n);
                case GearTile.Radio: return Scale(new Color(0.15f, 0.17f, 0.13f), 1f + 0.3f * n);
                default: return new Color(0.5f, 0.5f, 0.5f);
            }
        }

        private static float Molle(int x, int y) => (y % 12) < 2 ? 1f : 0f;

        private static Color Scale(Color c, float k) => new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), 1f);

        private static Color[] GearAlbedo(Palette p)
        {
            var o = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int t = TileOf(x, y, out float lu, out float lv);
                    o[y * Size + x] = GearBase(p, t, lu, lv, x, y);
                }
            return o;
        }

        private static float GearHeight(int tile, int x, int y)
        {
            switch (tile)
            {
                case GearTile.Camo:
                case GearTile.Team: return 0.6f * FineWeave(x, y);
                case GearTile.Nylon: return 0.5f * FineWeave(x, y) + 0.12f * Molle(x, y);
                case GearTile.Strap: return 0.4f * Weave(x, y);
                case GearTile.Polymer:
                case GearTile.Knee:
                case GearTile.Radio: return 0.3f * Weave(x, y);
                case GearTile.Boot: return 0.5f * Weave(x, y);
                default: return 0f;
            }
        }

        private static Color[] GearNormal()
        {
            var o = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    int t = TileOf(x, y, out _, out _);
                    float hx = GearHeight(t, x + 1, y) - GearHeight(t, x - 1, y);
                    float hy = GearHeight(t, x, y + 1) - GearHeight(t, x, y - 1);
                    Vector3 n = new Vector3(-0.6f * hx, -0.6f * hy, 1f).normalized;
                    o[y * Size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            return o;
        }

        /// <summary>Metallic (R) và smoothness (A) của từng ô.</summary>
        public static Vector2 TileMetalSmooth(int tile)
        {
            switch (tile)
            {
                case GearTile.Camo: return new Vector2(0f, 0.12f);
                case GearTile.Nylon: return new Vector2(0f, 0.18f);
                case GearTile.Polymer: return new Vector2(0f, 0.40f);
                case GearTile.Metal: return new Vector2(0.85f, 0.45f);
                case GearTile.Boot: return new Vector2(0f, 0.26f);
                case GearTile.Team: return new Vector2(0f, 0.22f);
                case GearTile.Lens: return new Vector2(0.1f, 0.90f);
                case GearTile.Strap: return new Vector2(0f, 0.15f);
                case GearTile.Knee: return new Vector2(0f, 0.34f);
                case GearTile.Radio: return new Vector2(0f, 0.30f);
                default: return new Vector2(0f, 0.2f);
            }
        }

        private static Color[] GearMask()
        {
            var o = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    Vector2 ms = TileMetalSmooth(TileOf(x, y, out _, out _));
                    o[y * Size + x] = new Color(ms.x, 1f, 0f, ms.y);
                }
            return o;
        }

        // ------------------------------------------------------------------ găng, bốt

        private static Color[] Tinted(Texture2D src, Color tint, int size)
        {
            Color[] px = Resized(src, size);
            float[] mean = LumaMean(px, size, 16);
            var o = new Color[px.Length];
            Color tl = tint.linear;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color s = px[y * size + x];
                    float d = Mathf.Clamp(Luma(s) / SampleMean(mean, 16, (x + 0.5f) / size, (y + 0.5f) / size), 0.5f, 1.5f);
                    Color c = (tl * d).gamma;
                    c.a = s.a;
                    o[y * size + x] = c;
                }
            return o;
        }

        private static Color[] HeightNormal(Texture2D src, int size, float k)
        {
            Color[] px = Resized(src, size);
            var o = new Color[px.Length];
            float L(int x, int y) => Luma(px[Mathf.Clamp(y, 0, size - 1) * size + Mathf.Clamp(x, 0, size - 1)]);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector3 n = new Vector3(-k * (L(x + 1, y) - L(x - 1, y)), -k * (L(x, y + 1) - L(x, y - 1)), 1f).normalized;
                    o[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            return o;
        }

        // ------------------------------------------------------------------ ghi tệp, nhập, vật liệu

        private static void WritePng(string path, Color[] px, int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        private enum Kind { Albedo, Normal, Mask }

        private static void ImportAs(string path, Kind kind, bool repeat)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = kind == Kind.Normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = kind == Kind.Albedo;
            ti.alphaSource = kind == Kind.Mask || kind == Kind.Albedo ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 1024;
            ti.anisoLevel = 4;
            ti.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.isReadable = false;
            ti.SaveAndReimport();
        }

        private static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/" + name + ".png");

        /// <summary>Ghi đè (giữ GUID) hoặc tạo vật liệu URP Lit mờ với albedo/normal/mặt nạ.</summary>
        private static Material LitInto(string path, Shader lit, string albedo, string normal, string mask, float smooth, float bump)
        {
            var fresh = new Material(lit);
            fresh.SetTexture("_BaseMap", Tex(albedo));
            fresh.SetColor("_BaseColor", Color.white);
            fresh.SetTexture("_BumpMap", Tex(normal));
            fresh.SetFloat("_BumpScale", bump);
            fresh.EnableKeyword("_NORMALMAP");
            fresh.SetFloat("_WorkflowMode", 1f);
            fresh.SetFloat("_Metallic", 0f);
            fresh.SetFloat("_Smoothness", smooth);
            if (mask != null)
            {
                fresh.SetTexture("_MetallicGlossMap", Tex(mask));
                fresh.SetFloat("_SmoothnessTextureChannel", 0f);
                fresh.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            fresh.enableInstancing = true;
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            string name = Path.GetFileNameWithoutExtension(path);
            if (existing == null)
            {
                fresh.name = name;
                AssetDatabase.CreateAsset(fresh, path);
                return fresh;
            }
            EditorUtility.CopySerialized(fresh, existing);
            existing.name = name;
            existing.shaderKeywords = fresh.shaderKeywords;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(fresh);
            return existing;
        }

        // ------------------------------------------------------------------ màu

        public static Color MeanColor(string path)
        {
            Texture2D t = Load(File.ReadAllBytes(path));
            Color[] px = t.GetPixels();
            Object.DestroyImmediate(t);
            Color s = Color.clear;
            int n = 0;
            foreach (Color c in px)
            {
                if (c.a < 0.5f) continue;
                s += c.linear;
                n++;
            }
            s /= Mathf.Max(1, n);
            return s.gamma;
        }

        /// <summary>CIE76 ΔE giữa hai màu sRGB.</summary>
        public static float DeltaE(Color a, Color b)
        {
            Vector3 la = Lab(a), lb = Lab(b);
            return (la - lb).magnitude;
        }

        public static Vector3 Lab(Color c)
        {
            Color l = c.linear;
            float x = (0.4124f * l.r + 0.3576f * l.g + 0.1805f * l.b) / 0.95047f;
            float y = 0.2126f * l.r + 0.7152f * l.g + 0.0722f * l.b;
            float z = (0.0193f * l.r + 0.1192f * l.g + 0.9505f * l.b) / 1.08883f;
            float F(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
            return new Vector3(116f * F(y) - 16f, 500f * (F(x) - F(y)), 200f * (F(y) - F(z)));
        }
    }
}
