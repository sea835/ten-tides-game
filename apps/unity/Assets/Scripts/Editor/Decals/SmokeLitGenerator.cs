using System.IO;
using TenTides.DestructionView;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.FxEditor
{
    /// <summary>
    /// Sinh khói lit cho phá huỷ: flipbook 4×4 (1024²) cắt từ 16 khung khói CC0 Unity Labs Cloud01 + normal map dựng từ alpha, vật liệu URP Particles/Lit (soft particles,
    /// flipbook blending, nhận bóng) và DestructionFxLibrary trong Resources. Cũng chuyển Mat_Fx_Smoke/Mat_Fx_Dust
    /// (khói súng, xe, trực thăng) sang Particles/Lit qua FxAssetGenerator.
    /// </summary>
    public static class SmokeLitGenerator
    {
        private const int Size = 1024;
        private const int Grid = 4;
        public const string TexPath = "Assets/Textures/Fx/fx_smoke_billow.png";
        public const string NormalPath = "Assets/Textures/Fx/fx_smoke_billow_n.png";
        /// <summary>Đường cũ (trước khi dời vào Resources để Gadget/Naval nạp được mà không cần tham chiếu asmdef).</summary>
        public const string OldMatPath = "Assets/Materials/Fx/Mat_Fx_SmokeLit.mat";
        /// <summary>Tên Resources.Load của khói lit dùng chung (Gadget, Naval, bụi DebrisPool).</summary>
        public const string ResourceName = "Mat_Fx_SmokeLit";
        public const string MatPath = "Assets/Materials/Fx/Resources/" + ResourceName + ".mat";
        public const string SmokeMatPath = "Assets/Materials/Fx/Mat_Fx_Smoke.mat";
        public const string DustMatPath = "Assets/Materials/Fx/Mat_Fx_Dust.mat";
        /// <summary>Ô flipbook 4×4 (16 khung nguồn, mỗi khung đã có mép trong suốt).</summary>
        public const int GridCells = Grid;
        public const int AtlasSize = Size;
        /// <summary>
        /// Mờ khi sát camera (m) của khói lớn (bom khói, nổ, sập nhà, bụi to): alpha 0 ở 0,8 m, đầy ở 3 m. Trước đây 0,35–1,6 m nên đứng trong
        /// đám khói vẫn bị các hạt rộng 3–10 m ở 1,6–5 m phủ trắng 50–80% màn hình (FX-BLACK-FIX, mục C).
        /// </summary>
        public const float BigSmokeCameraNear = 0.8f;
        public const float BigSmokeCameraFar = 3.0f;
        /// <summary>Mờ sát camera của khói súng/bụi nhỏ (hạt 0,3–1,5 m, đứng gần là chuyện thường).</summary>
        public const float SmallSmokeCameraNear = 0.35f;
        public const float SmallSmokeCameraFar = 1.6f;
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
            if (AssetDatabase.LoadAssetAtPath<Material>(MatPath) == null && AssetDatabase.LoadAssetAtPath<Material>(OldMatPath) != null)
            {
                string err = AssetDatabase.MoveAsset(OldMatPath, MatPath); // giữ GUID, thư viện/cảnh vẫn trỏ đúng
                if (!string.IsNullOrEmpty(err)) Debug.LogError("[SmokeLit] dời vật liệu: " + err);
            }
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, MatPath);
            }
            mat.shader = shader;
            SetupLitSmoke(mat, AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath), AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath), BigSmokeCameraNear, BigSmokeCameraFar);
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
            ApplySoftToWeaponMaterials();
            AssetDatabase.SaveAssets();
            Debug.Log("[SmokeLit] sinh " + MatPath + " + " + LibraryPath);
        }

        /// <summary>
        /// Đưa Mat_Fx_Smoke (khói súng, xe, máy bay) và Mat_Fx_Dust (bụi) về cùng texture khói mềm + normal map + cách vẽ
        /// với Mat_Fx_SmokeLit. Hạt nhỏ sát đất nên vùng soft particle ngắn hơn khói bom (0,7 m / 0,45 m so với 1,6 m).
        /// Chạy sau <c>FxAssetGenerator.UpgradeSmokeMaterialsToLit</c>: lần đầu hàm đó đưa vật liệu về flipbook cũ mép cứng, còn khi vật liệu
        /// đã là khói mềm thì nó bỏ qua (<c>FxAssetGenerator.IsSoftSmokeMaterial</c>), nên chạy lại không làm mất atlas/normal/soft particles.
        /// </summary>
        public static void ApplySoftToWeaponMaterials()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
            ApplyOne(SmokeMatPath, tex, nrm, Color.white, 0.7f);
            ApplyOne(DustMatPath, tex, nrm, new Color(0.95f, 0.92f, 0.86f, 1f), 0.45f);
        }

        private static void ApplyOne(string path, Texture2D tex, Texture2D nrm, Color tint, float softFar)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null || tex == null) return;
            SetupLitSmoke(m, tex, nrm);
            m.SetColor("_BaseColor", tint);
            SetSoft(m, 0.02f, softFar);
            EditorUtility.SetDirty(m);
        }

        /// <summary>Khoảng soft particle (làm mờ khi cắt mặt đất/tường), mét.</summary>
        public static void SetSoft(Material mat, float near, float far)
        {
            mat.SetFloat("_SoftParticlesEnabled", 1f);
            mat.SetFloat("_SoftParticlesNearFadeDistance", near);
            mat.SetFloat("_SoftParticlesFarFadeDistance", far);
            mat.SetVector("_SoftParticleFadeParams", new Vector4(near, 1f / Mathf.Max(0.01f, far - near), 0f, 0f));
            mat.EnableKeyword("_SOFTPARTICLES_ON");
        }

        /// <summary>Thông số vật liệu khói lit (dùng chung với ảnh chụp).</summary>
        public static void SetupLitSmoke(Material mat, Texture2D tex, Texture2D normal) =>
            SetupLitSmoke(mat, tex, normal, SmallSmokeCameraNear, SmallSmokeCameraFar);

        /// <summary>
        /// Như trên, kèm khoảng mờ sát camera. Luôn tắt premultiply/preserve-specular/modulate: khói dùng alpha thường (SrcAlpha, OneMinusSrcAlpha);
        /// vật liệu từng bị bật premultiply (wave L: ô vuông) thì sinh lại không được bật lại.
        /// </summary>
        public static void SetupLitSmoke(Material mat, Texture2D tex, Texture2D normal, float cameraNear, float cameraFar)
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
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.SetFloat("_BlendModePreserveSpecular", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            SetSoft(mat, 0.05f, 1.6f);
            // Mờ dần khi hạt sát camera (không đập vào mặt thành tấm xám).
            mat.SetFloat("_CameraFadingEnabled", 1f);
            mat.SetFloat("_CameraNearFadeDistance", cameraNear);
            mat.SetFloat("_CameraFarFadeDistance", cameraFar);
            mat.SetVector("_CameraFadeParams", new Vector4(cameraNear, 1f / Mathf.Max(0.01f, cameraFar - cameraNear), 0f, 0f));
            mat.EnableKeyword("_FADING_ON");
            mat.SetFloat("_FlipbookBlending", 1f);
            mat.SetFloat("_FlipbookMode", 1f);
            mat.EnableKeyword("_FLIPBOOKBLENDING_ON");
        }

        /// <summary>Thư mục 16 khung khói nguồn (CC0, Unity Labs Cloud01 đã cắt và làm phẳng), commit trong repo.</summary>
        public const string SourceDir = "Assets/Textures/Fx/SmokeSource";

        /// <summary>Sinh atlas 1024² (RGBA) + normal map từ 16 khung nguồn; khung f nằm ở ô f (cùng thứ tự flipbook).</summary>
        public static void PaintAtlas(out Color32[] basePx, out Color32[] normalPx) => Paint(out basePx, out normalPx);

        private static void Paint(out Color32[] basePx, out Color32[] normalPx)
        {
            int cell = Size / Grid;
            basePx = new Color32[Size * Size];
            normalPx = new Color32[Size * Size];
            var fin = new float[cell * cell];
            for (int frame = 0; frame < Grid * Grid; frame++)
            {
                Color32[] src = LoadSource(frame, cell);
                for (int i = 0; i < fin.Length; i++) fin[i] = src[i].a / 255f;
                Color32[] rgb = DilateRgb(src, fin, cell);
                Soften(fin, cell);
                // Hàng flipbook: khung 0 ở trên cùng bên trái (thứ tự TextureSheetAnimation).
                int gx = frame % Grid;
                int gy = Grid - 1 - frame / Grid;
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        Color32 c = rgb[y * cell + x];
                        c.a = (byte)Mathf.RoundToInt(fin[y * cell + x] * 255f);
                        basePx[(gy * cell + y) * Size + gx * cell + x] = c;
                    }
                }
                // Pháp tuyến theo alpha (theo hình khói), để sáng/tối đi theo hình.
                for (int y = 0; y < cell; y++)
                {
                    for (int x = 0; x < cell; x++)
                    {
                        float hl = H(fin, cell, x - 2, y), hr = H(fin, cell, x + 2, y);
                        float hd = H(fin, cell, x, y - 2), hu = H(fin, cell, x, y + 2);
                        // Hệ số 0,6 (trước 2,2): viền nghiêng mạnh tạo vệt sáng/tối thẳng khi ngược sáng.
                        var nrm = new Vector3((hl - hr) * 0.6f, (hd - hu) * 0.6f, 1f).normalized;
                        normalPx[(gy * cell + y) * Size + gx * cell + x] = new Color32(
                            (byte)Mathf.RoundToInt((nrm.x * 0.5f + 0.5f) * 255f),
                            (byte)Mathf.RoundToInt((nrm.y * 0.5f + 0.5f) * 255f),
                            (byte)Mathf.RoundToInt((nrm.z * 0.5f + 0.5f) * 255f), 255);
                    }
                }
            }
        }

        private static Color32[] LoadSource(int frame, int cell)
        {
            string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", SourceDir, $"smoke_cloud01_{frame:00}.png"));
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!tex.LoadImage(File.ReadAllBytes(full)) || tex.width != cell || tex.height != cell)
                throw new System.InvalidOperationException($"[SmokeLit] khung nguồn sai: {full} (cần {cell}²)");
            Color32[] px = tex.GetPixels32();
            Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>
        /// Viền mờ và lõi loãng: hộp 17 px hai lượt, nhân 0,68 (lõi vẫn đặc, mép mỏng dần), cắt đuôi dưới 0,03 để mép ngoài bằng 0 đúng.
        /// </summary>
        private static void Soften(float[] a, int n)
        {
            const float Gain = 0.68f, Floor = 0.03f;
            float[] b = Blur2(a, n);
            for (int i = 0; i < a.Length; i++) a[i] = Mathf.Clamp01((Gain * b[i] - Floor) / (1f - Floor));
        }

        /// <summary>
        /// RGB dưới alpha 0 của nguồn là 0 (đen) hoặc 240 tuỳ khung; lọc kéo màu đó vào viền. Texel đặc (alpha ≥ 0,5) giữ màu
        /// gốc; còn lại lấy màu trung bình theo alpha lan từ vùng đặc, không có thì về nền trắng 240.
        /// </summary>
        private static Color32[] DilateRgb(Color32[] src, float[] a, int n)
        {
            const float Eps = 0.02f, White = 240f / 255f;
            float[] den = Blur2(a, n);
            float[] nr = Blur2(Weighted(src, a, c => c.r), n);
            float[] ng = Blur2(Weighted(src, a, c => c.g), n);
            float[] nb = Blur2(Weighted(src, a, c => c.b), n);
            var outC = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                if (a[i] >= 0.5f) { outC[i] = src[i]; continue; }
                float d = den[i] + Eps;
                outC[i] = new Color32(To8((nr[i] + Eps * White) / d), To8((ng[i] + Eps * White) / d), To8((nb[i] + Eps * White) / d), 255);
            }
            return outC;
        }

        private static float[] Weighted(Color32[] src, float[] a, System.Func<Color32, byte> channel)
        {
            var p = new float[src.Length];
            for (int i = 0; i < p.Length; i++) p[i] = channel(src[i]) / 255f * a[i];
            return p;
        }

        private static float[] Blur2(float[] x, int n)
        {
            const int R = 8;
            var tmp = new float[x.Length];
            var dst = new float[x.Length];
            BoxBlur(x, tmp, n, R, horizontal: true);
            BoxBlur(tmp, dst, n, R, horizontal: false);
            return dst;
        }

        private static byte To8(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        private static void BoxBlur(float[] src, float[] dst, int n, int r, bool horizontal)
        {
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float sum = 0f;
                    for (int k = -r; k <= r; k++)
                    {
                        int sx = horizontal ? x + k : x, sy = horizontal ? y : y + k;
                        if (sx >= 0 && sx < n && sy >= 0 && sy < n) sum += src[sy * n + sx];
                    }
                    dst[y * n + x] = sum / (2 * r + 1);
                }
        }

        // Độ cao tuyến tính theo alpha: sqrt(alpha) có độ dốc vô hạn ở mép, làm viền sáng/tối thành vệt thẳng khi ngược sáng.
        private static float H(float[] d, int n, int x, int y)
        {
            x = Mathf.Clamp(x, 0, n - 1);
            y = Mathf.Clamp(y, 0, n - 1);
            return Mathf.Max(0f, d[y * n + x]);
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
    }
}
