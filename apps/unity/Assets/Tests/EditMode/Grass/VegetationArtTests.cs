using NUnit.Framework;
using TenTides.Map;
using UnityEditor;

namespace TenTides.Tests.EditMode.Grass
{
    /// <summary>Asset mất liên kết script (m_Script fileID 0) thì cảnh nạp ra null và cây mất vân trong Play/bản build.</summary>
    public class VegetationArtTests
    {
        [Test]
        public void VegetationArtAsset_LoadsWithAllTextures()
        {
            var art = AssetDatabase.LoadAssetAtPath<VegetationArt>("Assets/Settings/VegetationArt.asset");
            Assert.IsNotNull(art, "VegetationArt.asset không nạp được kiểu VegetationArt");
            Assert.IsNotNull(art.vegetationShader);
            Assert.IsNotNull(art.barkAlbedo);
            Assert.IsNotNull(art.barkNormal);
            Assert.IsNotNull(art.barkArm);
            Assert.IsNotNull(art.leafAtlas);
        }
    }
}
