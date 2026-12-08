#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.MapEditor
{
    /// <summary>
    /// Thiết lập nhập khẩu cho vân bề mặt (Assets/Textures/Surfaces): diff = sRGB; _nor_gl = normal map; _mask (R kim loại,
    /// G AO, A độ bóng) và detail = tuyến tính, không sRGB. Mọi vân: mipmap, aniso 8, tối đa 2048, nén chất lượng cao.
    /// </summary>
    public sealed class SurfaceTextureImporter : AssetPostprocessor
    {
        private const string Root = "Assets/Textures/Surfaces/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root, System.StringComparison.Ordinal)) return;

            var importer = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);

            importer.mipmapEnabled = true;
            importer.streamingMipmaps = true;
            importer.anisoLevel = 8;
            importer.maxTextureSize = 2048;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            if (file.EndsWith("_nor_gl", System.StringComparison.Ordinal))
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.sRGBTexture = false;
            }
            else if (file.EndsWith("_diff", System.StringComparison.Ordinal))
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
            }
            else
            {
                // _mask và detail: dữ liệu tuyến tính, không được hiểu là màu sRGB.
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
            }
        }
    }
}
#endif
