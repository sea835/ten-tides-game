using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using TenTides.AirView;
using TenTides.VehiclesView;
using TenTides.Weapons;

namespace TenTides.VFX.Editor
{
    /// <summary>
    /// Sinh texture flipbook, mesh hạt (debris/splinter/casing) và material URP Particles tối ưu
    /// (GPU instancing, soft particles, flipbook blending) cho G4 VFX, rồi gắn tham chiếu vào P2_Battle.
    /// </summary>
    public static class FxAssetGenerator
    {
        private const string TexDir = "Assets/Textures/Fx";
        private const string MatDir = "Assets/Materials/Fx";
        private const string MeshDir = "Assets/VFX/Meshes";

        private const string SmokeTexPath = TexDir + "/fx_smoke_flipbook.png";
        private const string FireTexPath = TexDir + "/fx_fire_flipbook.png";
        private const string MuzzleTexPath = TexDir + "/fx_muzzle_flash.png";
        private const string SparkTexPath = TexDir + "/fx_spark.png";
        private const string SplashTexPath = TexDir + "/fx_splash_flipbook.png";
        private const string BloodTexPath = TexDir + "/fx_blood_flipbook.png";
        private const string ShockwaveTexPath = TexDir + "/fx_shockwave_ring.png";
        private const string LegacyMuzzleTexPath = MatDir + "/Fx_MuzzleFlash.png";

        private const string SmokeMatPath = MatDir + "/Mat_Fx_Smoke.mat";
        private const string DustMatPath = MatDir + "/Mat_Fx_Dust.mat";
        private const string FireMatPath = MatDir + "/Mat_Fx_Fire.mat";
        private const string MuzzleStarMatPath = MatDir + "/Mat_Fx_MuzzleStar.mat";
        private const string SparkMatPath = MatDir + "/Mat_Fx_Spark.mat";
        private const string SplashMatPath = MatDir + "/Mat_Fx_Splash.mat";
        private const string BloodMistMatPath = MatDir + "/Mat_Fx_BloodMist.mat";
        private const string ShockwaveMatPath = MatDir + "/Mat_Fx_Shockwave.mat";
        private const string DebrisLitMatPath = MatDir + "/Mat_Fx_DebrisLit.mat";
        private const string VehicleTracerMatPath = MatDir + "/Mat_Fx_VehicleTracer.mat";

        private const string LegacyMuzzleMatPath = MatDir + "/Fx_MuzzleFlash.mat";
        private const string LegacyTracerMatPath = MatDir + "/Fx_Tracer.mat";
        private const string LegacyBloodMatPath = MatDir + "/Fx_Blood.mat";

        private const string DebrisMeshPath = MeshDir + "/Mesh_DebrisChunk.asset";
        private const string SplinterMeshPath = MeshDir + "/Mesh_WoodSplinter.asset";
        private const string CasingMeshPath = MeshDir + "/Mesh_Casing.asset";

        [MenuItem("TenTides/VFX/Generate FX Assets")]
        public static void GenerateAllAssets()
        {
            EnsureFolder("Assets", "Textures");
            EnsureFolder("Assets/Textures", "Fx");
            EnsureFolder("Assets", "Materials");
            EnsureFolder("Assets/Materials", "Fx");
            EnsureFolder("Assets", "VFX");
            EnsureFolder("Assets/VFX", "Meshes");

            // 1. Sinh ảnh PNG nhỏ gọn (<= 512x512 mỗi sheet).
            WritePng(SmokeTexPath, GenerateSmokeFlipbook(512, 4));
            WritePng(FireTexPath, GenerateFireFlipbook(512, 4));
            WritePng(MuzzleTexPath, GenerateMuzzleFlipbook(512, 2));
            WritePng(SparkTexPath, GenerateSparkTexture(128));
            WritePng(SplashTexPath, GenerateSplashFlipbook(512, 4));
            WritePng(BloodTexPath, GenerateBloodFlipbook(256, 2));
            WritePng(ShockwaveTexPath, GenerateShockwaveTexture(256));
            WritePng(LegacyMuzzleTexPath, GenerateSingleMuzzleStar(256));

            AssetDatabase.Refresh();

            ConfigureTextureImporter(SmokeTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(FireTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(MuzzleTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(SparkTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(SplashTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(BloodTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(ShockwaveTexPath, srgb: true, clamp: true);
            ConfigureTextureImporter(LegacyMuzzleTexPath, srgb: true, clamp: true);

            AssetDatabase.Refresh();

            // 2. Sinh mesh tối ưu (GPU instanced particle mesh).
            Mesh debrisMesh = SaveOrUpdateMesh(DebrisMeshPath, BuildDebrisChunkMesh());
            Mesh splinterMesh = SaveOrUpdateMesh(SplinterMeshPath, BuildWoodSplinterMesh());
            Mesh casingMesh = SaveOrUpdateMesh(CasingMeshPath, BuildCasingMesh());

            // 3. Tạo/cập nhật Material URP Particles.
            Texture2D smokeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexPath);
            Texture2D fireTex = AssetDatabase.LoadAssetAtPath<Texture2D>(FireTexPath);
            Texture2D muzzleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(MuzzleTexPath);
            Texture2D sparkTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SparkTexPath);
            Texture2D splashTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SplashTexPath);
            Texture2D bloodTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BloodTexPath);
            Texture2D shockTex = AssetDatabase.LoadAssetAtPath<Texture2D>(ShockwaveTexPath);
            Texture2D legacyMuzzleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(LegacyMuzzleTexPath);

            // B-VIS-10: khói và bụi dùng Particles/Lit (nhận nắng, bóng, ánh môi trường) thay Unlit.
            UpdateSmokeMatKeepingSoft(SmokeMatPath, smokeTex, Color.white);
            UpdateSmokeMatKeepingSoft(DustMatPath, smokeTex, new Color(0.95f, 0.92f, 0.86f, 1f));
            CreateOrUpdateParticleMat(FireMatPath, "Universal Render Pipeline/Particles/Unlit", fireTex, new Color(2.4f, 1.55f, 0.85f, 1f), additive: true, flipbook: true, softParticles: true, doubleSided: true);
            CreateOrUpdateParticleMat(MuzzleStarMatPath, "Universal Render Pipeline/Particles/Unlit", muzzleTex, new Color(2.8f, 1.85f, 0.9f, 1f), additive: true, flipbook: false, softParticles: false, doubleSided: true);
            CreateOrUpdateParticleMat(SparkMatPath, "Universal Render Pipeline/Particles/Unlit", sparkTex, new Color(3.6f, 2.2f, 0.95f, 1f), additive: true, flipbook: false, softParticles: false, doubleSided: true);
            CreateOrUpdateParticleMat(SplashMatPath, "Universal Render Pipeline/Particles/Unlit", splashTex, new Color(0.92f, 0.96f, 1f, 0.92f), additive: false, flipbook: true, softParticles: true, doubleSided: true);
            CreateOrUpdateParticleMat(BloodMistMatPath, "Universal Render Pipeline/Particles/Unlit", bloodTex, new Color(0.65f, 0.04f, 0.04f, 0.95f), additive: false, flipbook: false, softParticles: true, doubleSided: true);
            CreateOrUpdateParticleMat(ShockwaveMatPath, "Universal Render Pipeline/Particles/Unlit", shockTex, new Color(1.8f, 1.35f, 0.85f, 0.72f), additive: true, flipbook: false, softParticles: true, doubleSided: true);
            CreateOrUpdateParticleMat(VehicleTracerMatPath, "Universal Render Pipeline/Particles/Unlit", sparkTex, new Color(2.8f, 1.8f, 0.75f, 1f), additive: true, flipbook: false, softParticles: false, doubleSided: true);
            CreateOrUpdateDebrisLitMat(DebrisLitMatPath);

            // Nâng cấp material cũ (giữ nguyên GUID) cho ViewModel & Tracer.
            UpdateLegacyMaterial(LegacyMuzzleMatPath, legacyMuzzleTex, new Color(2.2f, 1.5f, 0.75f, 1f), additive: true);
            UpdateLegacyMaterial(LegacyTracerMatPath, sparkTex, new Color(2.4f, 1.65f, 0.7f, 0.95f), additive: true);
            UpdateLegacyMaterial(LegacyBloodMatPath, bloodTex, new Color(0.62f, 0.03f, 0.03f, 0.95f), additive: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[VFX] Generated all FX textures, meshes, and materials.");
        }

        private const string LitParticleShader = "Universal Render Pipeline/Particles/Lit";

        /// <summary>Texture khói mềm (atlas 4×4 mép trong suốt) do <c>SmokeLitGenerator</c> sinh; trùng <c>SmokeLitGenerator.TexPath</c> (có test đối chiếu).</summary>
        public const string SoftSmokeTexPath = TexDir + "/fx_smoke_billow.png";
        /// <summary>Normal map đi kèm khói mềm; trùng <c>SmokeLitGenerator.NormalPath</c>.</summary>
        public const string SoftSmokeNormalPath = TexDir + "/fx_smoke_billow_n.png";

        /// <summary>
        /// Vật liệu đã là khói mềm (B-VIS-10): _BaseMap là atlas fx_smoke_billow và có normal map. Generator này không được
        /// ghi đè lên vật liệu như vậy (sẽ trả texture về flipbook cũ mép cứng và mất normal map).
        /// </summary>
        public static bool IsSoftSmokeMaterial(Material m)
        {
            if (m == null || !m.HasProperty("_BaseMap") || !m.HasProperty("_BumpMap")) return false;
            Texture baseMap = m.GetTexture("_BaseMap");
            Texture bump = m.GetTexture("_BumpMap");
            if (baseMap == null || bump == null) return false;
            return AssetDatabase.GetAssetPath(baseMap) == SoftSmokeTexPath && AssetDatabase.GetAssetPath(bump) == SoftSmokeNormalPath;
        }

        /// <summary>Cập nhật Mat_Fx_Smoke/Dust về Particles/Lit với flipbook cũ, trừ khi vật liệu đã là khói mềm (giữ nguyên).</summary>
        private static void UpdateSmokeMatKeepingSoft(string path, Texture2D flipbookTex, Color tint)
        {
            if (IsSoftSmokeMaterial(AssetDatabase.LoadAssetAtPath<Material>(path))) return;
            CreateOrUpdateParticleMat(path, LitParticleShader, flipbookTex, tint, additive: false, flipbook: true, softParticles: true, doubleSided: true);
        }

        /// <summary>
        /// Chỉ chuyển Mat_Fx_Smoke và Mat_Fx_Dust sang Particles/Lit (giữ GUID, texture cũ), không sinh lại ảnh khác.
        /// Vật liệu đã là khói mềm (<see cref="IsSoftSmokeMaterial"/>) được bỏ qua nên chạy lại hàm này không làm mất atlas/normal/soft particles.
        /// Các pool súng/xe/trực thăng đã có luồng Normal trong vertex stream nên khói được chiếu sáng đúng.
        /// </summary>
        public static void UpgradeSmokeMaterialsToLit()
        {
            Texture2D smokeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexPath);
            UpdateSmokeMatKeepingSoft(SmokeMatPath, smokeTex, Color.white);
            UpdateSmokeMatKeepingSoft(DustMatPath, smokeTex, new Color(0.95f, 0.92f, 0.86f, 1f));
            AssetDatabase.SaveAssets();
        }

        [MenuItem("TenTides/VFX/Wire P2_Battle FX")]
        public static void WireP2BattleScene()
        {
            const string scenePath = "Assets/Scenes/P2_Battle.unity";
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != scenePath)
            {
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            }

            Material smokeMat = AssetDatabase.LoadAssetAtPath<Material>(SmokeMatPath);
            Material dustMat = AssetDatabase.LoadAssetAtPath<Material>(DustMatPath);
            Material fireMat = AssetDatabase.LoadAssetAtPath<Material>(FireMatPath);
            Material muzzleStarMat = AssetDatabase.LoadAssetAtPath<Material>(MuzzleStarMatPath);
            Material sparkMat = AssetDatabase.LoadAssetAtPath<Material>(SparkMatPath);
            Material splashMat = AssetDatabase.LoadAssetAtPath<Material>(SplashMatPath);
            Material bloodMistMat = AssetDatabase.LoadAssetAtPath<Material>(BloodMistMatPath);
            Material shockwaveMat = AssetDatabase.LoadAssetAtPath<Material>(ShockwaveMatPath);
            Material debrisLitMat = AssetDatabase.LoadAssetAtPath<Material>(DebrisLitMatPath);
            Material vehTracerMat = AssetDatabase.LoadAssetAtPath<Material>(VehicleTracerMatPath);
            Mesh debrisMesh = AssetDatabase.LoadAssetAtPath<Mesh>(DebrisMeshPath);
            Mesh splinterMesh = AssetDatabase.LoadAssetAtPath<Mesh>(SplinterMeshPath);
            Mesh casingMesh = AssetDatabase.LoadAssetAtPath<Mesh>(CasingMeshPath);

            var wfx = UnityEngine.Object.FindFirstObjectByType<WeaponFxPool>();
            if (wfx != null)
            {
                var so = new SerializedObject(wfx);
                AssignProp(so, "smokeMat", smokeMat);
                AssignProp(so, "dustMat", dustMat);
                AssignProp(so, "sparkMat", sparkMat);
                AssignProp(so, "muzzleStarMat", muzzleStarMat);
                AssignProp(so, "splashMat", splashMat);
                AssignProp(so, "bloodMistMat", bloodMistMat);
                AssignProp(so, "debrisLitMat", debrisLitMat);
                AssignProp(so, "debrisMesh", debrisMesh);
                AssignProp(so, "splinterMesh", splinterMesh);
                AssignProp(so, "casingMeshAsset", casingMesh);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(wfx);
            }

            var vfx = UnityEngine.Object.FindFirstObjectByType<VehicleFxPool>();
            if (vfx != null)
            {
                var so = new SerializedObject(vfx);
                AssignProp(so, "smokeMat", smokeMat);
                AssignProp(so, "dustMat", dustMat);
                AssignProp(so, "fireMat", fireMat);
                AssignProp(so, "sparkMat", sparkMat);
                AssignProp(so, "muzzleStarMat", muzzleStarMat);
                AssignProp(so, "shockwaveMat", shockwaveMat);
                AssignProp(so, "debrisLitMat", debrisLitMat);
                AssignProp(so, "tracerMatAsset", vehTracerMat);
                AssignProp(so, "debrisMesh", debrisMesh);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(vfx);
            }

            var afx = UnityEngine.Object.FindFirstObjectByType<AirFxPool>();
            if (afx != null)
            {
                var so = new SerializedObject(afx);
                AssignProp(so, "smokeMat", smokeMat);
                AssignProp(so, "fireMat", fireMat);
                AssignProp(so, "sparkMat", sparkMat);
                AssignProp(so, "muzzleStarMat", muzzleStarMat);
                AssignProp(so, "shockwaveMat", shockwaveMat);
                AssignProp(so, "debrisLitMat", debrisLitMat);
                AssignProp(so, "tracerMatAsset", vehTracerMat);
                AssignProp(so, "debrisMesh", debrisMesh);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(afx);
            }

            EditorSceneManager.SaveScene(scene);
            Debug.Log("[VFX] Wired and saved P2_Battle FX references.");
        }

        private static void AssignProp(SerializedObject so, string name, UnityEngine.Object value)
        {
            var prop = so.FindProperty(name);
            if (prop != null && value != null)
            {
                prop.objectReferenceValue = value;
            }
        }

        // ------------------------------------------------------------------ Material Helpers

        private static void CreateOrUpdateParticleMat(
            string path,
            string shaderName,
            Texture2D tex,
            Color baseColor,
            bool additive,
            bool flipbook,
            bool softParticles,
            bool doubleSided)
        {
            Shader shader = Shader.Find(shaderName);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.enableInstancing = true;
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_BlendOp", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.SetFloat("_ColorMode", 0f); // Multiply
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.renderQueue = (int)RenderQueue.Transparent;

            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
            if (mat.HasProperty("_ReceiveShadows"))
            {
                mat.SetFloat("_ReceiveShadows", 1f);
                mat.DisableKeyword("_RECEIVE_SHADOWS_OFF");
            }

            if (softParticles)
            {
                mat.SetFloat("_SoftParticlesEnabled", 1f);
                mat.SetFloat("_SoftParticlesNearFadeDistance", 0.05f);
                mat.SetFloat("_SoftParticlesFarFadeDistance", 0.85f);
                mat.SetVector("_SoftParticleFadeParams", new Vector4(0.05f, 1f / 0.80f, 0f, 0f));
                mat.EnableKeyword("_SOFTPARTICLES_ON");
            }
            else
            {
                mat.SetFloat("_SoftParticlesEnabled", 0f);
                mat.DisableKeyword("_SOFTPARTICLES_ON");
            }

            if (flipbook)
            {
                mat.SetFloat("_FlipbookBlending", 1f);
                mat.SetFloat("_FlipbookMode", 1f);
                mat.EnableKeyword("_FLIPBOOKBLENDING_ON");
            }
            else
            {
                mat.SetFloat("_FlipbookBlending", 0f);
                mat.DisableKeyword("_FLIPBOOKBLENDING_ON");
            }

            EditorUtility.SetDirty(mat);
        }

        private static void CreateOrUpdateDebrisLitMat(string path)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.enableInstancing = true;
            mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_ZWrite", 1f);
            mat.SetFloat("_Cull", 2f);
            mat.SetFloat("_Smoothness", 0.18f);
            mat.SetFloat("_Metallic", 0.0f);
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f);
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Geometry;
            EditorUtility.SetDirty(mat);
        }

        private static void UpdateLegacyMaterial(string path, Texture2D tex, Color baseColor, bool additive)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) return;
            mat.enableInstancing = true;
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
        }

        // ------------------------------------------------------------------ Mesh Builders

        private static Mesh SaveOrUpdateMesh(string path, Mesh generated)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, path);
                return generated;
            }
            existing.Clear();
            existing.vertices = generated.vertices;
            existing.normals = generated.normals;
            existing.uv = generated.uv;
            existing.triangles = generated.triangles;
            existing.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh BuildDebrisChunkMesh()
        {
            // Khối đa diện 12 đỉnh gồ ghề (low-poly faceted stone/concrete chunk).
            float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
            Vector3[] baseVerts =
            {
                new Vector3(-1,  t,  0), new Vector3( 1,  t,  0), new Vector3(-1, -t,  0), new Vector3( 1, -t,  0),
                new Vector3( 0, -1,  t), new Vector3( 0,  1,  t), new Vector3( 0, -1, -t), new Vector3( 0,  1, -t),
                new Vector3( t,  0, -1), new Vector3( t,  0,  1), new Vector3(-t,  0, -1), new Vector3(-t,  0,  1)
            };
            int[] idx =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11,
                1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9,
                4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            var rng = new System.Random(1337);
            for (int i = 0; i < baseVerts.Length; i++)
            {
                Vector3 v = baseVerts[i].normalized;
                float s = 0.35f + (float)rng.NextDouble() * 0.30f;
                baseVerts[i] = new Vector3(v.x * s * 1.15f, v.y * s * 0.78f, v.z * s);
            }

            // Flat-shaded triangles so facets catch directional sun light crisply.
            var verts = new Vector3[idx.Length];
            var uvs = new Vector2[idx.Length];
            var tris = new int[idx.Length];
            for (int i = 0; i < idx.Length; i++)
            {
                verts[i] = baseVerts[idx[i]];
                uvs[i] = new Vector2((i % 3) == 1 ? 1f : 0f, (i % 3) == 2 ? 1f : 0f);
                tris[i] = i;
            }

            var mesh = new Mesh { name = "Mesh_DebrisChunk" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildWoodSplinterMesh()
        {
            // Thanh dăm gỗ mảnh vát nhọn hai đầu.
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Mesh src = go.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] v = src.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                float taper = Mathf.Abs(v[i].z) > 0.2f ? 0.55f : 1f;
                v[i] = new Vector3(v[i].x * 0.22f * taper, v[i].y * 0.09f * taper, v[i].z * 1.35f);
            }
            var mesh = new Mesh { name = "Mesh_WoodSplinter" };
            mesh.vertices = v;
            mesh.normals = src.normals;
            mesh.uv = src.uv;
            mesh.triangles = src.triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(go);
            return mesh;
        }

        private static Mesh BuildCasingMesh()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Mesh src = go.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] v = src.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = new Vector3(v[i].x * 0.009f, v[i].y * 0.0225f, v[i].z * 0.009f);
            }
            var mesh = new Mesh { name = "Mesh_Casing" };
            mesh.vertices = v;
            mesh.normals = src.normals;
            mesh.uv = src.uv;
            mesh.triangles = src.triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            UnityEngine.Object.DestroyImmediate(go);
            return mesh;
        }

        // ------------------------------------------------------------------ Procedural Flipbook Generators

        private static Texture2D GenerateSmokeFlipbook(int size, int grid)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];
            int cell = size / grid;

            for (int gy = 0; gy < grid; gy++)
            {
                for (int gx = 0; gx < grid; gx++)
                {
                    int frame = (grid - 1 - gy) * grid + gx;
                    float phase = frame * 0.37f;
                    float ox = (frame * 13.7f) % 97f;
                    float oy = (frame * 29.3f) % 89f;

                    for (int py = 0; py < cell; py++)
                    {
                        float v = (py + 0.5f) / cell;
                        float dy = (v - 0.5f) * 2f;
                        for (int px = 0; px < cell; px++)
                        {
                            float u = (px + 0.5f) / cell;
                            float dx = (u - 0.5f) * 2f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);

                            float n1 = Fbm(u * 3.8f + ox, v * 3.8f + oy, 4);
                            float n2 = Fbm(u * 7.5f - oy * 0.4f + phase, v * 7.5f + ox * 0.4f, 3);
                            float billow = n1 * 0.68f + n2 * 0.32f;

                            // Đám khói nở dần theo frame (từ gọn chặt ở frame 0 sang tơi ở frame 15).
                            float expand = Mathf.Lerp(0.76f, 0.94f, frame / 15f);
                            float edge = expand * (0.62f + billow * 0.44f);
                            float alpha = 1f - Smoothstep(edge * 0.32f, edge, r);
                            alpha *= 1f - Smoothstep(0.84f, 0.98f, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
                            alpha = Mathf.Clamp01(alpha * (0.65f + billow * 0.45f));

                            // Bóng đổ nhẹ bên trong cụm khói (trên sáng, dưới/lõi hơi sẫm).
                            float shade = Mathf.Clamp01(0.76f + 0.24f * dy + (billow - 0.5f) * 0.26f);
                            byte c = (byte)Mathf.RoundToInt(shade * 255f);
                            byte a = (byte)Mathf.RoundToInt(alpha * 255f);

                            int ix = gx * cell + px;
                            int iy = gy * cell + py;
                            pixels[iy * size + ix] = new Color32(c, c, c, a);
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D GenerateFireFlipbook(int size, int grid)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];
            int cell = size / grid;

            for (int gy = 0; gy < grid; gy++)
            {
                for (int gx = 0; gx < grid; gx++)
                {
                    int frame = (grid - 1 - gy) * grid + gx;
                    float t = frame / 15f;
                    float ox = (frame * 19.1f) % 101f;
                    float oy = (frame * 31.7f) % 83f;

                    for (int py = 0; py < cell; py++)
                    {
                        float v = (py + 0.5f) / cell;
                        float dy = (v - 0.5f) * 2f;
                        for (int px = 0; px < cell; px++)
                        {
                            float u = (px + 0.5f) / cell;
                            float dx = (u - 0.5f) * 2f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);

                            // Lưỡi lửa cuộn xoáy và bốc lên theo frame.
                            float swirlX = dx + Mathf.Sin(dy * 4f + t * 5f) * 0.14f;
                            float swirlY = dy - t * 0.65f;
                            float turb = Fbm(swirlX * 2.6f + ox, swirlY * 2.6f + oy, 4);
                            float detail = Fbm(u * 9f - oy, v * 9f + ox, 3);

                            float edge = (0.58f + turb * 0.46f) * Mathf.Lerp(0.86f, 0.96f, t);
                            float body = 1f - Smoothstep(edge * 0.25f, edge, r);
                            body *= 1f - Smoothstep(0.82f, 0.97f, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));

                            float heat = Mathf.Clamp01((1.12f - r * 0.85f) * (1f - t * 0.45f) + (turb - 0.45f) * 0.6f + (detail - 0.5f) * 0.25f);
                            float alpha = Mathf.Clamp01(body * (0.75f + turb * 0.5f) * (1f - t * 0.28f));
                            // Vùng nguội (đỏ sẫm) trong suốt: trộn alpha nếu không sẽ hiện đốm tròn đỏ, không ra lưỡi lửa.
                            alpha *= Smoothstep(0.15f, 0.6f, heat);

                            // Dải màu lửa: lõi trắng vàng -> cam rực -> đỏ sẫm ở rìa.
                            Color col;
                            if (heat > 0.72f)
                            {
                                col = Color.Lerp(new Color(1f, 0.78f, 0.26f), new Color(1f, 0.98f, 0.85f), (heat - 0.72f) / 0.28f);
                            }
                            else if (heat > 0.35f)
                            {
                                col = Color.Lerp(new Color(0.95f, 0.28f, 0.04f), new Color(1f, 0.78f, 0.26f), (heat - 0.35f) / 0.37f);
                            }
                            else
                            {
                                col = Color.Lerp(new Color(0.35f, 0.05f, 0.01f), new Color(0.95f, 0.28f, 0.04f), heat / 0.35f);
                            }

                            int ix = gx * cell + px;
                            int iy = gy * cell + py;
                            pixels[iy * size + ix] = new Color32(
                                (byte)Mathf.Clamp(Mathf.RoundToInt(col.r * 255f), 0, 255),
                                (byte)Mathf.Clamp(Mathf.RoundToInt(col.g * 255f), 0, 255),
                                (byte)Mathf.Clamp(Mathf.RoundToInt(col.b * 255f), 0, 255),
                                (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D GenerateMuzzleFlipbook(int size, int grid)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];
            int cell = size / grid;

            for (int gy = 0; gy < grid; gy++)
            {
                for (int gx = 0; gx < grid; gx++)
                {
                    int frame = (grid - 1 - gy) * grid + gx;
                    float rot = frame * 0.78f;
                    int prongs = 5 + (frame % 3);
                    DrawMuzzleStarCell(pixels, size, gx * cell, gy * cell, cell, prongs, rot, frame * 17.3f);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D GenerateSingleMuzzleStar(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];
            DrawMuzzleStarCell(pixels, size, 0, 0, size, 6, 0.25f, 11.1f);
            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static void DrawMuzzleStarCell(Color32[] pixels, int texWidth, int ox, int oy, int cell, int prongs, float rot, float seed)
        {
            for (int py = 0; py < cell; py++)
            {
                float dy = ((py + 0.5f) / cell - 0.5f) * 2f;
                for (int px = 0; px < cell; px++)
                {
                    float dx = ((px + 0.5f) / cell - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx) + rot;

                    float rays = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * prongs * 0.5f)), 4f);
                    float rays2 = Mathf.Pow(Mathf.Abs(Mathf.Cos((a + 0.45f) * (prongs + 2) * 0.5f)), 8f) * 0.7f;
                    float n = Fbm(Mathf.Cos(a) * 2.5f + r * 4f + seed, Mathf.Sin(a) * 2.5f + r * 4f, 3);
                    float reach = 0.28f + Mathf.Max(rays, rays2) * (0.48f + n * 0.26f);

                    float spike = 1f - Smoothstep(0.06f, reach, r);
                    float core = 1f - Smoothstep(0.0f, 0.28f, r);
                    float intensity = Mathf.Clamp01(Mathf.Max(spike, core));
                    intensity *= 1f - Smoothstep(0.82f, 0.97f, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));

                    Color col = Color.Lerp(new Color(1f, 0.46f, 0.08f), new Color(1f, 0.98f, 0.86f), Mathf.Clamp01(core * 1.15f + (1f - r) * 0.25f));
                    pixels[(oy + py) * texWidth + (ox + px)] = new Color32(
                        (byte)Mathf.RoundToInt(col.r * 255f),
                        (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f),
                        (byte)Mathf.RoundToInt(intensity * 255f));
                }
            }
        }

        private static Texture2D GenerateSparkTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float dy = ((y + 0.5f) / size - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float core = Mathf.Pow(Mathf.Clamp01(1f - r), 2.4f);
                    float hot = Mathf.Pow(Mathf.Clamp01(1f - r * 2.1f), 2f);
                    Color col = Color.Lerp(new Color(1f, 0.58f, 0.14f), new Color(1f, 0.98f, 0.85f), hot);
                    pixels[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt(col.r * 255f),
                        (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f),
                        (byte)Mathf.RoundToInt(core * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D GenerateSplashFlipbook(int size, int grid)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];
            int cell = size / grid;

            for (int gy = 0; gy < grid; gy++)
            {
                for (int gx = 0; gx < grid; gx++)
                {
                    int frame = (grid - 1 - gy) * grid + gx;
                    float t = frame / 15f;
                    float ox = (frame * 23.1f) % 97f;
                    float oy = (frame * 17.9f) % 79f;

                    for (int py = 0; py < cell; py++)
                    {
                        float v = (py + 0.5f) / cell;
                        float dy = (v - 0.5f) * 2f;
                        for (int px = 0; px < cell; px++)
                        {
                            float u = (px + 0.5f) / cell;
                            float dx = (u - 0.5f) * 2f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);

                            // Bọt nước vỡ thành giọt li ti theo frame.
                            float foam = Fbm(u * 9.5f + ox, v * 9.5f + oy, 3);
                            float mist = Fbm(u * 4.2f - oy, v * 4.2f + ox, 3);
                            float breakup = foam * 0.65f + mist * 0.35f;

                            float thresh = Mathf.Lerp(0.32f, 0.56f, t);
                            float edge = Mathf.Lerp(0.75f, 0.95f, t) * (0.55f + mist * 0.45f);
                            float mask = (1f - Smoothstep(edge * 0.25f, edge, r)) * Smoothstep(thresh - 0.12f, thresh + 0.22f, breakup);
                            mask *= 1f - Smoothstep(0.84f, 0.97f, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));

                            float shade = Mathf.Clamp01(0.85f + breakup * 0.15f);
                            byte cr = (byte)Mathf.RoundToInt(shade * 235f);
                            byte cg = (byte)Mathf.RoundToInt(shade * 246f);
                            byte cb = (byte)Mathf.RoundToInt(shade * 255f);
                            byte ca = (byte)Mathf.RoundToInt(Mathf.Clamp01(mask * 1.15f) * 255f);

                            pixels[(gy * cell + py) * size + (gx * cell + px)] = new Color32(cr, cg, cb, ca);
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D GenerateBloodFlipbook(int size, int grid)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];
            int cell = size / grid;

            for (int gy = 0; gy < grid; gy++)
            {
                for (int gx = 0; gx < grid; gx++)
                {
                    int frame = (grid - 1 - gy) * grid + gx;
                    float ox = (frame * 31.3f) % 73f;
                    float oy = (frame * 19.7f) % 61f;

                    for (int py = 0; py < cell; py++)
                    {
                        float v = (py + 0.5f) / cell;
                        float dy = (v - 0.5f) * 2f;
                        for (int px = 0; px < cell; px++)
                        {
                            float u = (px + 0.5f) / cell;
                            float dx = (u - 0.5f) * 2f;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);

                            float n = Fbm(u * 5.2f + ox, v * 5.2f + oy, 4);
                            float droplets = Fbm(u * 12f - oy, v * 12f + ox, 2);
                            float edge = 0.52f + n * 0.45f;
                            float a = (1f - Smoothstep(edge * 0.25f, edge, r)) * (0.7f + droplets * 0.4f);
                            a *= 1f - Smoothstep(0.82f, 0.96f, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));

                            float dark = 0.55f + (1f - r) * 0.45f;
                            pixels[(gy * cell + py) * size + (gx * cell + px)] = new Color32(
                                (byte)Mathf.RoundToInt(dark * 210f),
                                (byte)Mathf.RoundToInt(dark * 22f),
                                (byte)Mathf.RoundToInt(dark * 22f),
                                (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        private static Texture2D GenerateShockwaveTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true, linear: false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float dy = ((y + 0.5f) / size - 0.5f) * 2f;
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float aAngle = Mathf.Atan2(dy, dx);
                    float turb = Fbm(Mathf.Cos(aAngle) * 3f + 5f, Mathf.Sin(aAngle) * 3f + 9f, 3);
                    float ringCenter = 0.78f + (turb - 0.5f) * 0.06f;
                    float band = Smoothstep(ringCenter - 0.16f, ringCenter, r) * (1f - Smoothstep(ringCenter, ringCenter + 0.12f, r));
                    band *= 1f - Smoothstep(0.86f, 0.99f, r);
                    byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(band * (0.75f + turb * 0.35f) * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 224, 180, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            return tex;
        }

        // ------------------------------------------------------------------ Noise & IO

        private static float Fbm(float x, float y, int octaves)
        {
            float sum = 0f;
            float amp = 0.5f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise(x * freq, y * freq) * amp;
                norm += amp;
                freq *= 2.03f;
                amp *= 0.5f;
            }
            return sum / Mathf.Max(1e-5f, norm);
        }

        private static float ValueNoise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float a = Hash(ix, iy);
            float b = Hash(ix + 1, iy);
            float c = Hash(ix, iy + 1);
            float d = Hash(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, ux), Mathf.Lerp(c, d, ux), uy);
        }

        private static float Hash(int x, int y)
        {
            int n = x * 374761393 + y * 668265263;
            n = (n ^ (n >> 13)) * 1274126177;
            return ((n ^ (n >> 16)) & 0x7fffffff) / (float)0x7fffffff;
        }

        private static float Smoothstep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / Mathf.Max(1e-5f, e1 - e0));
            return t * t * (3f - 2f * t);
        }

        private static void WritePng(string assetPath, Texture2D tex)
        {
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            string fullPath = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, png);
        }

        private static void ConfigureTextureImporter(string assetPath, bool srgb, bool clamp)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (importer.sRGBTexture != srgb) { importer.sRGBTexture = srgb; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.wrapMode != (clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat)) { importer.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; dirty = true; }
            if (importer.mipmapEnabled != true) { importer.mipmapEnabled = true; dirty = true; }
            if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }

        private static void EnsureFolder(string parent, string name)
        {
            string combined = parent + "/" + name;
            if (!AssetDatabase.IsValidFolder(combined))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
