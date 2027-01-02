using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.VFX.Editor
{
    /// <summary>
    /// VIS-FX-COMBAT (wave L): sinh thủ tục toàn bộ texture/mesh/vật liệu của hiệu ứng khói lửa &amp; bom đạn mới.
    ///  - Texture (Assets/Textures/Fx/Combat): khói mềm 4×4 + normal map (mép alpha = 0), atlas lửa nòng 2×2 (lõi, lõi 3 cánh,
    ///    cánh hoa lửa, nón lửa), quầng sáng tròn, mặt cắt tracer (lõi trắng + viền), tia lửa; và Fx_MuzzleFlash.png của viewmodel
    ///    (quầng mềm thay ngôi sao gai).
    ///  - Mesh vỏ đạn (Resources/CombatFx): vỏ súng trường thắt cổ có gờ, vỏ súng ngắn thẳng, vỏ shotgun 2 vật liệu (nhựa đỏ + đế đồng).
    ///  - Vật liệu (Assets/Materials/Fx/Resources/CombatFx, nạp bằng Resources lúc chạy nên có trong bản build).
    /// Sửa luôn cờ pha trộn của khói cũ (Mat_Fx_Smoke/Dust/SmokeLit): tắt premultiply + "preserve specular" — nguyên nhân các
    /// ô vuông sáng (phản xạ specular không nhân alpha nên phủ cả quad).
    /// Chạy: menu TenTides/VFX/Generate Combat FX, hoặc unity_exec.sh &lt;worktree&gt; TenTides.VFX.Editor.CombatFxGenerator.Generate
    /// </summary>
    public static class CombatFxGenerator
    {
        public const string TexDir = "Assets/Textures/Fx/Combat";
        public const string ResDir = "Assets/Materials/Fx/Resources/CombatFx";

        public const string SmokeTex = TexDir + "/cfx_smoke.png";
        public const string SmokeNormal = TexDir + "/cfx_smoke_n.png";
        public const string FlashTex = TexDir + "/cfx_flash.png";
        public const string GlowTex = TexDir + "/cfx_glow.png";
        public const string TracerTex = TexDir + "/cfx_tracer.png";
        public const string SparkTex = TexDir + "/cfx_spark.png";
        /// <summary>Mờ khi khói lớn sát camera (m): 0 ở 0,8 m, đầy ở 3 m. Trùng <c>SmokeLitGenerator.BigSmokeCameraNear/Far</c> (có test đối chiếu).</summary>
        public const float BigSmokeCameraNear = 0.8f;
        public const float BigSmokeCameraFar = 3.0f;
        public const string ViewmodelFlashTex = "Assets/Materials/Fx/Fx_MuzzleFlash.png";
        private const string FireTex = "Assets/Textures/Fx/fx_fire_flipbook.png";
        // Ít đỏ: tint đỏ đậm đẩy hạt cuối đời thành đỏ thuần.
        public static readonly Color FireTint = new Color(2.2f, 1.95f, 1.4f, 1f);
        private const string RingTex = "Assets/Textures/Fx/fx_shockwave_ring.png";

        private const string LitP = "Universal Render Pipeline/Particles/Lit";
        private const string SmokeP = "TenTides/Fx/SmokeLit"; // Particles/Lit quá đắt khi khói chồng lớp
        private const string UnlitP = "Universal Render Pipeline/Particles/Unlit";
        private const string Lit = "Universal Render Pipeline/Lit";

        [MenuItem("TenTides/VFX/Generate Combat FX")]
        public static void Generate()
        {
            Directory.CreateDirectory(Path.GetFullPath(TexDir));
            Directory.CreateDirectory(Path.GetFullPath(ResDir));

            WritePng(SmokeTex, SmokeAtlas(1024, out Texture2D normal));
            WritePng(SmokeNormal, normal);
            WritePng(FlashTex, FlashAtlas(512));
            WritePng(GlowTex, Glow(128));
            WritePng(TracerTex, Tracer(128, 32));
            WritePng(SparkTex, Spark(64));
            WritePng(ViewmodelFlashTex, ViewmodelFlash(256));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            Import(SmokeTex, false, 1024);
            Import(SmokeNormal, true, 1024);
            Import(FlashTex, false, 512);
            Import(GlowTex, false, 128);
            Import(TracerTex, false, 128);
            Import(SparkTex, false, 64);
            Import(ViewmodelFlashTex, false, 256);

            var smoke = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTex);
            var smokeN = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeNormal);
            var flash = AssetDatabase.LoadAssetAtPath<Texture2D>(FlashTex);
            var glow = AssetDatabase.LoadAssetAtPath<Texture2D>(GlowTex);
            var tracer = AssetDatabase.LoadAssetAtPath<Texture2D>(TracerTex);
            var spark = AssetDatabase.LoadAssetAtPath<Texture2D>(SparkTex);
            var fire = AssetDatabase.LoadAssetAtPath<Texture2D>(FireTex);
            var ring = AssetDatabase.LoadAssetAtPath<Texture2D>(RingTex);

            // Khói lit: alpha thường (không premultiply), soft particles, mờ khi sát camera, nhận nắng + bóng.
            ParticleMat("Mat_Cfx_SmokeLit", SmokeP, smoke, Color.white, additive: false, soft: 1.2f, camFade: new Vector2(BigSmokeCameraNear, BigSmokeCameraFar), normal: smokeN);
            ParticleMat("Mat_Cfx_SmokeNear", SmokeP, smoke, Color.white, additive: false, soft: 0.35f, camFade: new Vector2(0.12f, 0.45f), normal: smokeN);
            // Trộn alpha, không cộng sáng: lửa cộng lên trời xanh thành hồng tím.
            ParticleMat("Mat_Cfx_Fire", UnlitP, fire, FireTint, additive: false, soft: 0.6f, camFade: Vector2.zero, flipbook: true);
            ParticleMat("Mat_Cfx_FlashWorld", UnlitP, flash, new Color(3.2f, 2.3f, 1.4f, 1f), additive: true, soft: 0.08f, camFade: Vector2.zero);
            // Lớp viewmodel: camera overlay không có depth riêng → tắt soft particles.
            ParticleMat("Mat_Cfx_FlashView", UnlitP, flash, new Color(2.6f, 1.9f, 1.15f, 1f), additive: true, soft: 0f, camFade: Vector2.zero);
            ParticleMat("Mat_Cfx_Glow", UnlitP, glow, new Color(4.5f, 3.2f, 2.0f, 1f), additive: true, soft: 0.5f, camFade: Vector2.zero);
            ParticleMat("Mat_Cfx_GlowView", UnlitP, glow, new Color(2.2f, 1.6f, 1.0f, 1f), additive: true, soft: 0f, camFade: Vector2.zero);
            ParticleMat("Mat_Cfx_Spark", UnlitP, spark, new Color(3.5f, 2.4f, 1.2f, 1f), additive: true, soft: 0f, camFade: Vector2.zero);
            ParticleMat("Mat_Cfx_Tracer", UnlitP, tracer, new Color(5.0f, 3.8f, 2.4f, 1f), additive: true, soft: 0f, camFade: Vector2.zero);
            ParticleMat("Mat_Cfx_Ring", LitP, ring, new Color(0.62f, 0.56f, 0.48f, 1f), additive: false, soft: 0.4f, camFade: Vector2.zero);
            OpaqueMat("Mat_Cfx_Debris", new Color(0.30f, 0.26f, 0.22f), 0f, 0.15f, particle: true);
            OpaqueMat("Mat_Cfx_Brass", new Color(0.78f, 0.60f, 0.32f), 1f, 0.62f, particle: false);
            OpaqueMat("Mat_Cfx_ShellHull", new Color(0.52f, 0.06f, 0.05f), 0f, 0.42f, particle: false);

            SaveMesh(CasingMesh(bottleneck: true), "Mesh_Cfx_CasingRifle");
            SaveMesh(CasingMesh(bottleneck: false), "Mesh_Cfx_CasingPistol");
            SaveMesh(ShellMesh(), "Mesh_Cfx_Shell");
            SaveMesh(ChunkMesh(), "Mesh_Cfx_Chunk");

            FixLegacySmoke("Assets/Materials/Fx/Mat_Fx_Smoke.mat");
            FixLegacySmoke("Assets/Materials/Fx/Mat_Fx_Dust.mat");
            FixLegacySmoke("Assets/Materials/Fx/Resources/Mat_Fx_SmokeLit.mat");
            // 3 quad lửa của viewmodel (Star + 2 lưỡi) giờ chỉ là quầng nền dưới các lớp lửa hạt → dịu hơn.
            var vmFlash = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Fx/Fx_MuzzleFlash.mat");
            if (vmFlash != null)
            {
                vmFlash.SetColor("_BaseColor", new Color(1.7f, 1.2f, 0.65f, 1f));
                if (vmFlash.HasProperty("_Color")) vmFlash.SetColor("_Color", new Color(1.7f, 1.2f, 0.65f, 1f));
                EditorUtility.SetDirty(vmFlash);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[CombatFxGenerator] xong: texture " + TexDir + ", vật liệu/mesh " + ResDir);
        }

        // ------------------------------------------------------------------ nhiễu

        private static float Hash(int x, int y, int s)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + s * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / 16777215f;
            }
        }

        /// <summary>Value noise tuần hoàn chu kỳ <paramref name="period"/>.</summary>
        private static float Noise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Fbm(float u, float v, int seed, int octaves = 5, int basePeriod = 4)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int p = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Noise(u * p, v * p, p, seed + o * 31);
                norm += amp;
                amp *= 0.5f;
                p *= 2;
            }

            return sum / norm;
        }

        // ------------------------------------------------------------------ texture

        /// <summary>
        /// Atlas khói 4×4: mỗi ô một cụm tròn mềm, mép bị nhiễu fBm ăn mòn, alpha về 0 trước mép ô (cửa sổ cứng ở r = 0,47)
        /// nên billboard không bao giờ lộ cạnh quad. Normal map lấy từ độ cao = vòm cầu × mật độ.
        /// </summary>
        public static Texture2D SmokeAtlas(int size, out Texture2D normalTex)
        {
            const int n = 4;
            int tile = size / n;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            normalTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            var height = new float[size * size];
            var px = new Color[size * size];
            for (int ty = 0; ty < n; ty++)
            for (int tx = 0; tx < n; tx++)
            {
                int seed = 11 + ty * n + tx;
                float stretch = 0.85f + 0.3f * Hash(tx, ty, 3);
                for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                {
                    float u = (x + 0.5f) / tile, v = (y + 0.5f) / tile;
                    float dx = (u - 0.5f) * stretch, dy = (v - 0.5f) / stretch;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float f = Fbm(u + tx * 0.37f, v + ty * 0.61f, seed);
                    float f2 = Fbm(u * 1.3f + 0.3f, v * 1.3f + 0.9f, seed + 100, 3, 4);
                    float edge = 0.43f + 0.10f * (f - 0.5f) * 2f;
                    float d = Mathf.Clamp01((edge - r) / 0.22f);
                    d = d * d * (3f - 2f * d);
                    float window = Mathf.Clamp01((0.47f - Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f))) / 0.05f);
                    float a = d * (0.7f + 0.3f * f2) * window;
                    float dome = Mathf.Sqrt(Mathf.Max(0f, 1f - (r / 0.45f) * (r / 0.45f)));
                    int gx = tx * tile + x, gy = ty * tile + y;
                    height[gy * size + gx] = (dome * 0.7f + f2 * 0.3f) * d;
                    float shade = 0.86f + 0.14f * f2;
                    px[gy * size + gx] = new Color(shade, shade, shade, a);
                }
            }

            var npx = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int tx = x / tile, ty = y / tile;
                int xl = Mathf.Max(tx * tile, x - 1), xr = Mathf.Min(tx * tile + tile - 1, x + 1);
                int yd = Mathf.Max(ty * tile, y - 1), yu = Mathf.Min(ty * tile + tile - 1, y + 1);
                float hx = (height[y * size + xr] - height[y * size + xl]) * 6f;
                float hy = (height[yu * size + x] - height[yd * size + x]) * 6f;
                var nrm = new Vector3(-hx, -hy, 1f).normalized;
                npx[y * size + x] = new Color(nrm.x * 0.5f + 0.5f, nrm.y * 0.5f + 0.5f, nrm.z * 0.5f + 0.5f, 1f);
            }

            tex.SetPixels(px);
            tex.Apply(true);
            normalTex.SetPixels(npx);
            normalTex.Apply(true);
            return tex;
        }

        /// <summary>
        /// Atlas lửa nòng 2×2. Ô 0: lõi nhìn thẳng (quầng + 4 cánh mềm); ô 1: lõi 3 cánh; ô 2: cánh hoa lửa (thon hai đầu, dài theo trục u);
        /// ô 3: nón lửa (rộng, dài theo u). Màu trắng ở lõi ngả cam ở mép; alpha mép ô = 0.
        /// </summary>
        public static Texture2D FlashAtlas(int size)
        {
            int tile = size / 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            var px = new Color[size * size];
            for (int t = 0; t < 4; t++)
            {
                int ox = (t % 2) * tile, oy = (t / 2) * tile;
                for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                {
                    float u = (x + 0.5f) / tile - 0.5f, v = (y + 0.5f) / tile - 0.5f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float th = Mathf.Atan2(v, u);
                    float nz = Fbm(u + 0.5f + t * 0.3f, v + 0.5f, 40 + t, 4, 4);
                    float a;
                    if (t <= 1)
                    {
                        float lobes = t == 0 ? 4f : 3f;
                        float petal = Mathf.Pow(Mathf.Abs(Mathf.Cos(th * lobes * 0.5f)), 2f);
                        float reach = 0.2f + 0.22f * petal * (0.7f + 0.6f * nz);
                        float core = Mathf.Exp(-r * r / (2f * 0.06f * 0.06f));
                        float body = Mathf.Clamp01(1f - r / reach);
                        a = Mathf.Max(core, body * body * (0.65f + 0.35f * nz));
                    }
                    else
                    {
                        // Dài theo u: thon về hai đầu (cánh hoa) hoặc nở rộng (nón).
                        float len = Mathf.Abs(u) / 0.48f;
                        float width = t == 2 ? 0.12f * (1f - len * len) : 0.20f * (1f - len * len * len);
                        float across = width > 1e-4f ? Mathf.Abs(v) / width : 9f;
                        float body = Mathf.Clamp01(1f - across) * Mathf.Clamp01(1f - len);
                        a = Mathf.Pow(body, 0.8f) * (0.6f + 0.4f * nz);
                        r = Mathf.Abs(v) / 0.2f + len * 0.35f;
                    }

                    float window = Mathf.Clamp01((0.49f - Mathf.Max(Mathf.Abs(u), Mathf.Abs(v))) / 0.03f);
                    a = Mathf.Clamp01(a) * window;
                    float hot = Mathf.Clamp01(1f - r * 2.4f);
                    var c = Color.Lerp(new Color(1f, 0.55f, 0.18f), new Color(1f, 0.96f, 0.82f), hot);
                    px[(oy + y) * size + ox + x] = new Color(c.r, c.g, c.b, a);
                }
            }

            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        public static Texture2D Glow(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                float r = Mathf.Sqrt(u * u + v * v) / 0.5f;
                float a = Mathf.Clamp01(Mathf.Exp(-r * r * 5f) - Mathf.Exp(-5f)) / (1f - Mathf.Exp(-5f));
                px[y * size + x] = new Color(1f, 1f, 1f, r >= 1f ? 0f : a);
            }

            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Mặt cắt tracer: ngang (v) là lõi trắng hẹp + quầng màu rộng; dọc (u: đuôi 0 → đầu 1) mờ dần về đuôi.</summary>
        public static Texture2D Tracer(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h - 0.5f;
                float core = Mathf.Exp(-v * v / (2f * 0.12f * 0.12f));
                float halo = Mathf.Exp(-v * v / (2f * 0.28f * 0.28f)) * 0.5f;
                float along = Mathf.Pow(u, 1.6f) * Mathf.Clamp01((1f - u) / 0.04f);
                float a = Mathf.Clamp01(core + halo) * along * Mathf.Clamp01((0.5f - Mathf.Abs(v)) / 0.06f);
                var c = Color.Lerp(new Color(1f, 0.62f, 0.25f), Color.white, core);
                px[y * w + x] = new Color(c.r, c.g, c.b, a);
            }

            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        public static Texture2D Spark(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                float r = Mathf.Sqrt(u * u * 0.6f + v * v * 2.2f) / 0.5f;
                float a = r >= 1f ? 0f : Mathf.Pow(1f - r, 1.8f);
                var c = Color.Lerp(new Color(1f, 0.6f, 0.2f), Color.white, Mathf.Clamp01(1f - r * 1.6f));
                px[y * size + x] = new Color(c.r, c.g, c.b, a);
            }

            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Texture của 3 quad lửa trên viewmodel (Star + 2 lưỡi): quầng mềm có nhiễu, không gai (thay ngôi sao 8 gai cũ).</summary>
        public static Texture2D ViewmodelFlash(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f, v = (y + 0.5f) / size - 0.5f;
                float r = Mathf.Sqrt(u * u + v * v) / 0.5f;
                float nz = Fbm(u + 0.5f, v + 0.5f, 77, 4, 4);
                float a = r >= 1f ? 0f : Mathf.Pow(Mathf.Clamp01(1f - r * (0.9f + 0.35f * nz)), 2.2f);
                var c = Color.Lerp(new Color(1f, 0.6f, 0.22f), new Color(1f, 0.95f, 0.8f), Mathf.Clamp01(1f - r * 1.8f));
                px[y * size + x] = new Color(c.r, c.g, c.b, a * 0.85f);
            }

            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }

        // ------------------------------------------------------------------ mesh

        /// <summary>
        /// Vỏ đạn đơn vị: trục Y, đáy ở y = 0, dài 1, đường kính thân 1 (scale theo cỡ thật lúc chạy: (đk, dài, đk) mét).
        /// Súng trường: gờ đáy, thân hơi thuôn, vai, cổ 0,6. Súng ngắn: trụ thẳng có gờ.
        /// </summary>
        public static Mesh CasingMesh(bool bottleneck)
        {
            float[] ys, rs;
            if (bottleneck)
            {
                ys = new[] { 0f, 0f, 0.05f, 0.07f, 0.10f, 0.72f, 0.80f, 1f, 1f };
                rs = new[] { 0f, 0.48f, 0.48f, 0.40f, 0.50f, 0.47f, 0.31f, 0.30f, 0.24f };
            }
            else
            {
                ys = new[] { 0f, 0f, 0.07f, 0.10f, 0.13f, 1f, 1f };
                rs = new[] { 0f, 0.50f, 0.50f, 0.44f, 0.50f, 0.49f, 0.42f };
            }

            return Lathe(ys, rs, 12, "Casing");
        }

        /// <summary>Vỏ shotgun: submesh 0 = đế đồng (0–0,22), submesh 1 = thân nhựa đỏ.</summary>
        public static Mesh ShellMesh()
        {
            Mesh brass = Lathe(new[] { 0f, 0f, 0.04f, 0.04f, 0.22f }, new[] { 0f, 0.54f, 0.54f, 0.5f, 0.5f }, 14, "ShellBase");
            Mesh hull = Lathe(new[] { 0.22f, 0.98f, 1f, 1f }, new[] { 0.49f, 0.49f, 0.40f, 0f }, 14, "ShellHull");
            var combine = new[] { new CombineInstance { mesh = brass }, new CombineInstance { mesh = hull } };
            var m = new Mesh { name = "Shell" };
            m.CombineMeshes(combine, false, false);
            m.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(brass);
            UnityEngine.Object.DestroyImmediate(hull);
            return m;
        }

        private static Mesh Lathe(float[] ys, float[] rs, int seg, string name)
        {
            int rings = ys.Length;
            var verts = new Vector3[rings * (seg + 1)];
            var norms = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            for (int i = 0; i < rings; i++)
            {
                int iPrev = Mathf.Max(0, i - 1), iNext = Mathf.Min(rings - 1, i + 1);
                float dy = ys[iNext] - ys[iPrev], dr = rs[iNext] - rs[iPrev];
                var n2 = new Vector2(dy, -dr);
                if (n2.sqrMagnitude < 1e-8f) n2 = new Vector2(0f, i == 0 ? -1f : 1f);
                n2.Normalize();
                for (int s = 0; s <= seg; s++)
                {
                    float a = s / (float)seg * Mathf.PI * 2f;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    int k = i * (seg + 1) + s;
                    verts[k] = new Vector3(c * rs[i], ys[i], sn * rs[i]);
                    norms[k] = new Vector3(c * n2.x, n2.y, sn * n2.x).normalized;
                    uvs[k] = new Vector2(s / (float)seg, ys[i]);
                }
            }

            var tris = new int[(rings - 1) * seg * 6];
            int ti = 0;
            for (int i = 0; i < rings - 1; i++)
            for (int s = 0; s < seg; s++)
            {
                int a = i * (seg + 1) + s, b = a + 1, c = a + seg + 1, d = c + 1;
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
            }

            var m = new Mesh { name = name, vertices = verts, normals = norms, uv = uvs, triangles = tris };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Mảnh văng: khối 8 đỉnh méo (đá/đất), mặt phẳng flat-shaded.</summary>
        public static Mesh ChunkMesh()
        {
            Vector3[] c =
            {
                new Vector3(-0.5f, -0.35f, -0.45f), new Vector3(0.45f, -0.5f, -0.4f), new Vector3(0.5f, -0.4f, 0.5f), new Vector3(-0.4f, -0.45f, 0.45f),
                new Vector3(-0.42f, 0.4f, -0.5f), new Vector3(0.5f, 0.32f, -0.35f), new Vector3(0.3f, 0.5f, 0.42f), new Vector3(-0.5f, 0.35f, 0.3f),
            };
            int[][] faces = { new[] { 0, 1, 2, 3 }, new[] { 7, 6, 5, 4 }, new[] { 0, 4, 5, 1 }, new[] { 1, 5, 6, 2 }, new[] { 2, 6, 7, 3 }, new[] { 3, 7, 4, 0 } };
            var verts = new Vector3[24];
            var tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                for (int k = 0; k < 4; k++) verts[f * 4 + k] = c[faces[f][k]];
                tris[f * 6] = f * 4; tris[f * 6 + 1] = f * 4 + 2; tris[f * 6 + 2] = f * 4 + 1;
                tris[f * 6 + 3] = f * 4; tris[f * 6 + 4] = f * 4 + 3; tris[f * 6 + 5] = f * 4 + 2;
            }

            var m = new Mesh { name = "Chunk", vertices = verts, triangles = tris };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ vật liệu

        private static Material LoadOrCreate(string name, string shaderName)
        {
            string path = ResDir + "/" + name + ".mat";
            Shader sh = Shader.Find(shaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(sh) { name = name };
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != sh)
            {
                m.shader = sh;
            }

            m.enableInstancing = true;
            return m;
        }

        private static void ParticleMat(string name, string shader, Texture2D tex, Color baseColor, bool additive, float soft, Vector2 camFade, Texture2D normal = null, bool flipbook = false)
        {
            Material m = LoadOrCreate(name, shader);
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", baseColor);
            if (m.HasProperty("_Color")) m.SetColor("_Color", baseColor);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_BlendModePreserveSpecular", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_ColorMode", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_ALPHAMODULATE_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_ReceiveShadows")) m.SetFloat("_ReceiveShadows", 1f);
            m.DisableKeyword("_RECEIVE_SHADOWS_OFF");

            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            else if (m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", null);
                m.DisableKeyword("_NORMALMAP");
            }

            if (soft > 0f)
            {
                m.SetFloat("_SoftParticlesEnabled", 1f);
                m.SetFloat("_SoftParticlesNearFadeDistance", 0f);
                m.SetFloat("_SoftParticlesFarFadeDistance", soft);
                m.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / soft, 0f, 0f));
                m.EnableKeyword("_SOFTPARTICLES_ON");
            }
            else
            {
                m.SetFloat("_SoftParticlesEnabled", 0f);
                m.DisableKeyword("_SOFTPARTICLES_ON");
            }

            if (camFade.y > camFade.x)
            {
                m.SetFloat("_CameraFadingEnabled", 1f);
                m.SetFloat("_CameraNearFadeDistance", camFade.x);
                m.SetFloat("_CameraFarFadeDistance", camFade.y);
                m.SetVector("_CameraFadeParams", new Vector4(camFade.x, 1f / (camFade.y - camFade.x), 0f, 0f));
                m.EnableKeyword("_FADING_ON");
            }
            else
            {
                m.SetFloat("_CameraFadingEnabled", 0f);
                m.DisableKeyword("_FADING_ON");
            }

            m.SetFloat("_FlipbookBlending", flipbook ? 1f : 0f);
            m.SetFloat("_FlipbookMode", flipbook ? 1f : 0f);
            if (flipbook) m.EnableKeyword("_FLIPBOOKBLENDING_ON");
            else m.DisableKeyword("_FLIPBOOKBLENDING_ON");
            EditorUtility.SetDirty(m);
        }

        private static void OpaqueMat(string name, Color c, float metallic, float smooth, bool particle)
        {
            Material m = LoadOrCreate(name, particle ? LitP : Lit);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_ZWrite", 1f);
            m.SetFloat("_Cull", 2f);
            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_ColorMode")) m.SetFloat("_ColorMode", 0f);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(m);
        }

        /// <summary>Khói cũ: bỏ premultiply + preserve specular (specular không nhân alpha → ô vuông sáng quanh đèn chớp/đêm).</summary>
        public static void FixLegacySmoke(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) return;
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_BlendModePreserveSpecular", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0f);
            EditorUtility.SetDirty(m);
        }

        private static void SaveMesh(Mesh mesh, string name)
        {
            string path = ResDir + "/" + name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            mesh.name = name;
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
            }
            else
            {
                EditorUtility.CopySerialized(mesh, existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
            }
        }

        private static void WritePng(string assetPath, Texture2D tex)
        {
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(Path.GetFullPath(assetPath), png);
        }

        private static void Import(string path, bool normalMap, int maxSize)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normalMap;
            imp.alphaIsTransparency = !normalMap;
            imp.alphaSource = normalMap ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.maxTextureSize = maxSize;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
        }
    }
}
