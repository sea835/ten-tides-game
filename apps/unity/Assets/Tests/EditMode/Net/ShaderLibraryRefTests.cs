using NUnit.Framework;
using TenTides.Settings;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// Bảo đảm asset ShaderLibrary có đủ shader cho các chỗ đã bỏ Shader.Find (Map/BuildingDetails, Naval, Air).
    /// Bản build không có AssetDatabase, nên tham chiếu serialize là thứ giữ shader trong bản build.
    /// </summary>
    public class ShaderLibraryRefTests
    {
        [Test]
        public void ShaderLibraryAsset_HasAllShaderRefs()
        {
            var lib = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(ShaderLibrary.AssetPath);
            Assert.IsNotNull(lib, $"Thiếu {ShaderLibrary.AssetPath}; chạy TenTides.Settings.ShaderLibrarySetup.Install");
            Assert.IsNotNull(lib.Lit, "Thiếu URP Lit");
            Assert.IsNotNull(lib.Unlit, "Thiếu URP Unlit");
            Assert.IsNotNull(lib.UnlitColor, "Thiếu Unlit/Color");
            Assert.IsNotNull(lib.OceanWater, "Thiếu TenTides/Naval/OceanWater");
            Assert.AreEqual(ShaderLibrary.LitName, lib.Lit.name);
            Assert.AreEqual(ShaderLibrary.UnlitName, lib.Unlit.name);
            Assert.AreEqual(ShaderLibrary.OceanWaterName, lib.OceanWater.name);
        }

        [Test]
        public void ShaderLibraryAsset_IsPreloaded()
        {
            var lib = AssetDatabase.LoadAssetAtPath<ShaderLibrary>(ShaderLibrary.AssetPath);
            Assert.IsNotNull(lib);
            CollectionAssert.Contains(PlayerSettings.GetPreloadedAssets(), lib, "ShaderLibrary chưa nằm trong Preloaded Assets");
        }

        [Test]
        public void Resolve_ReturnsLibraryShaders_NotStandard()
        {
            Assert.AreEqual(ShaderLibrary.LitName, ShaderLibrary.ResolveLit().name);
            Assert.AreEqual(ShaderLibrary.UnlitName, ShaderLibrary.ResolveUnlit().name);
            Assert.AreEqual(ShaderLibrary.OceanWaterName, ShaderLibrary.ResolveOceanWater().name);
        }
    }
}
