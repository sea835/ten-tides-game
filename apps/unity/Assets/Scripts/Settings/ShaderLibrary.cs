using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace TenTides.Settings
{
    /// <summary>
    /// Giữ tham chiếu serialize tới shader dùng lúc chạy để chúng nằm trong bản build. Shader.Find chỉ thấy shader
    /// đã có trong bản build, mà URP Lit/Unlit không có trong Always Included, nên tên chuỗi không bảo đảm gì.
    /// Asset ở <see cref="AssetPath"/> được đưa vào Preloaded Assets (<see cref="ShaderLibrarySetup"/>) để luôn có mặt.
    /// Mẫu: Map/MapArtLibrary.cs. Không có TS tương ứng (Unity thuần).
    /// </summary>
    [CreateAssetMenu(menuName = "Ten Tides/Shader Library")]
    public sealed class ShaderLibrary : ScriptableObject
    {
        /// <summary>Đường dẫn asset trong project (chỉ Editor dùng).</summary>
        public const string AssetPath = "Assets/Settings/ShaderLibrary.asset";

        public const string LitName = "Universal Render Pipeline/Lit";
        public const string UnlitName = "Universal Render Pipeline/Unlit";
        public const string UnlitColorName = "Unlit/Color";
        public const string OceanWaterName = "TenTides/Naval/OceanWater";
        public const string ParticlesUnlitName = "Universal Render Pipeline/Particles/Unlit";
        public const string TerrainLitName = "Universal Render Pipeline/Terrain/Lit";
        public const string SnowLitName = "TenTides/Terrain/SnowLit";
        public const string LightningBoltName = "TenTides/LightningBolt";
        public const string SkyName = "TenTides/Sky";
        public const string SkyboxProceduralName = "Skybox/Procedural";
        public const string VegetationInstancedName = "TenTides/Vegetation/Instanced";
        public const string DecalName = "Shader Graphs/Decal";

        /// <summary>
        /// Shader phụ (ngoài 4 trường có tên ở dưới) mà code tra bằng <see cref="Find"/>. Thiếu trong URP package thì
        /// <see cref="ShaderLibrarySetup"/> bỏ qua (chỉ <see cref="DecalName"/> có thể vắng) thay vì báo lỗi.
        /// </summary>
        public static readonly string[] ExtraNames =
        {
            ParticlesUnlitName, TerrainLitName, SnowLitName, LightningBoltName, SkyName,
            SkyboxProceduralName, VegetationInstancedName, DecalName,
            "TenTides/Water/River", "Hidden/TenTides/HeightFog", "Sprites/Default", "Hidden/TenTides/RainGlass",
            "TenTides/Surfaces/PuddleLit", "Hidden/TenTides/Underwater", "Hidden/TenTides/RippleSim",
            "TenTides/Soldier/Wound",
        };

        [SerializeField] private Shader urpLit;
        [SerializeField] private Shader urpUnlit;
        [SerializeField] private Shader unlitColor;
        [SerializeField] private Shader oceanWater;
        [SerializeField] private Shader[] extraShaders = Array.Empty<Shader>();

        /// <summary>Shader URP Lit.</summary>
        public Shader Lit => urpLit;

        /// <summary>Shader URP Unlit.</summary>
        public Shader Unlit => urpUnlit;

        /// <summary>Shader Unlit/Color (dự phòng cho Unlit).</summary>
        public Shader UnlitColor => unlitColor;

        /// <summary>Shader mặt nước hải quân TenTides/Naval/OceanWater.</summary>
        public Shader OceanWater => oceanWater;

        /// <summary>Shader phụ, tra theo <see cref="Shader.name"/> bằng <see cref="Contains"/>.</summary>
        public IReadOnlyList<Shader> Extra => extraShaders ?? Array.Empty<Shader>();

        /// <summary>Thư viện có giữ tham chiếu shader tên này không (trường có tên hoặc danh sách phụ).</summary>
        public bool Contains(string shaderName)
        {
            return Lookup(shaderName) != null;
        }

        private Shader Lookup(string shaderName)
        {
            if (string.IsNullOrEmpty(shaderName))
            {
                return null;
            }

            Shader[] named = { urpLit, urpUnlit, unlitColor, oceanWater };
            for (int i = 0; i < named.Length; i++)
            {
                if (named[i] != null && named[i].name == shaderName)
                {
                    return named[i];
                }
            }

            if (extraShaders != null)
            {
                for (int i = 0; i < extraShaders.Length; i++)
                {
                    if (extraShaders[i] != null && extraShaders[i].name == shaderName)
                    {
                        return extraShaders[i];
                    }
                }
            }

            return null;
        }

        private static ShaderLibrary _current;
        private static bool _searched;

        /// <summary>
        /// Thư viện đang nạp. Bản build lấy từ Preloaded Assets; Editor thì nạp thẳng từ <see cref="AssetPath"/>.
        /// </summary>
        public static ShaderLibrary Current
        {
            get
            {
                if (_current == null && !_searched)
                {
                    _searched = true;
                    ShaderLibrary[] loaded = Resources.FindObjectsOfTypeAll<ShaderLibrary>();
                    if (loaded.Length > 0)
                    {
                        _current = loaded[0];
                    }
#if UNITY_EDITOR
                    if (_current == null)
                    {
                        _current = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(AssetPath);
                    }
#endif
                }

                return _current;
            }
        }

        /// <summary>Shader URP Lit: từ thư viện, thiếu thì tra theo tên (kèm cảnh báo).</summary>
        public static Shader ResolveLit()
        {
            return Resolve(c => c.Lit, LitName);
        }

        /// <summary>Shader URP Unlit, rồi Unlit/Color, rồi Lit. Không dùng "Standard" (không chạy trên URP).</summary>
        public static Shader ResolveUnlit()
        {
            return Resolve(c => c.Unlit, UnlitName)
                ?? Resolve(c => c.UnlitColor, UnlitColorName)
                ?? ResolveLit();
        }

        /// <summary>URP Particles/Unlit; thiếu thì dùng <see cref="ResolveUnlit"/> (hạt vẫn hiện, không hồng).</summary>
        public static Shader ResolveParticlesUnlit()
        {
            return Resolve(c => c.Lookup(ParticlesUnlitName), ParticlesUnlitName) ?? ResolveUnlit();
        }

        /// <summary>
        /// Thay cho <c>Shader.Find(tên)</c>: lấy shader từ thư viện, thiếu thì tra theo tên kèm cảnh báo. Trả null nếu không có
        /// (không bao giờ rơi về "Standard").
        /// </summary>
        public static Shader Find(string shaderName)
        {
            return Resolve(c => c.Lookup(shaderName), shaderName);
        }

        /// <summary>Shader mặt nước hải quân; null nếu không có (người gọi tự dùng ResolveLit).</summary>
        public static Shader ResolveOceanWater()
        {
            return Resolve(c => c.OceanWater, OceanWaterName);
        }

        /// <summary>Lấy shader từ thư viện; thiếu thì tra theo tên và ghi cảnh báo để lộ lỗi tham chiếu.</summary>
        private static Shader Resolve(Func<ShaderLibrary, Shader> pick, string name)
        {
            ShaderLibrary lib = Current;
            Shader shader = lib != null ? pick(lib) : null;
            if (shader != null)
            {
                return shader;
            }

            Debug.LogWarning($"ShaderLibrary thiếu '{name}' (asset {AssetPath}); tra theo tên, bản build có thể hồng.");
            return Shader.Find(name);
        }
    }

#if UNITY_EDITOR
    /// <summary>
    /// Công cụ Editor: tạo ShaderLibrary.asset, gán shader và đưa vào Preloaded Assets. Chạy một lần bằng
    /// unity_exec.sh &lt;thư mục&gt; TenTides.Settings.ShaderLibrarySetup.Install
    /// </summary>
    public static class ShaderLibrarySetup
    {
        /// <summary>Tạo hoặc cập nhật asset và thêm vào Preloaded Assets (không xoá asset cũ).</summary>
        public static void Install()
        {
            ShaderLibrary lib = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(ShaderLibrary.AssetPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<ShaderLibrary>();
                AssetDatabase.CreateAsset(lib, ShaderLibrary.AssetPath);
            }

            var so = new SerializedObject(lib);
            Assign(so, "urpLit", ShaderLibrary.LitName);
            Assign(so, "urpUnlit", ShaderLibrary.UnlitName);
            Assign(so, "unlitColor", ShaderLibrary.UnlitColorName);
            Assign(so, "oceanWater", ShaderLibrary.OceanWaterName);
            AssignExtras(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(lib);

            var preloaded = new List<UnityEngine.Object>(PlayerSettings.GetPreloadedAssets());
            if (!preloaded.Contains(lib))
            {
                preloaded.Add(lib);
                PlayerSettings.SetPreloadedAssets(preloaded.ToArray());
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"ShaderLibrary: {preloaded.Count} preloaded asset(s), tệp {ShaderLibrary.AssetPath}.");
        }

        /// <summary>Gán danh sách shader phụ theo <see cref="ShaderLibrary.ExtraNames"/>; shader không tồn tại thì bỏ qua kèm cảnh báo.</summary>
        private static void AssignExtras(SerializedObject so)
        {
            var found = new List<Shader>();
            foreach (string name in ShaderLibrary.ExtraNames)
            {
                Shader shader = Shader.Find(name);
                if (shader == null)
                {
                    Debug.LogWarning($"ShaderLibrary: không thấy shader phụ '{name}', bỏ qua.");
                    continue;
                }

                found.Add(shader);
            }

            SerializedProperty list = so.FindProperty("extraShaders");
            list.arraySize = found.Count;
            for (int i = 0; i < found.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = found[i];
            }
        }

        private static void Assign(SerializedObject so, string field, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"Không tìm thấy shader '{shaderName}'.");
            }

            so.FindProperty(field).objectReferenceValue = shader;
        }
    }
#endif
}
