using System.IO;
using UnityEditor;
using UnityEngine;

namespace TenTides.AtmosphereView.Editor
{
    /// <summary>Sinh asset Texture2D LUT 32³ (dải 1024×32, RGBAHalf, linear) xấp xỉ AgX trong Editor.</summary>
    public static class AgxLutGenerator
    {
        public const string LutAssetPath = "Assets/Textures/Sky/AgxColorLut.asset";

        [MenuItem("TenTides/Atmosphere/Generate AgX LUT")]
        public static Texture2D GenerateLutAsset()
        {
            string dir = Path.GetDirectoryName(LutAssetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(LutAssetPath);
            if (existing != null && existing.width == AgxLutMath.LutSize * AgxLutMath.LutSize && existing.height == AgxLutMath.LutSize)
            {
                existing.SetPixels(AgxLutMath.BuildLutStripColors(AgxLutMath.LutSize));
                existing.Apply(false, false);
                EditorUtility.SetDirty(existing);
            }
            else
            {
                existing = AgxLutMath.CreateLutTexture2D(AgxLutMath.LutSize);
                AssetDatabase.CreateAsset(existing, LutAssetPath);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return existing;
        }
    }
}
