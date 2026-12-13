using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TenTides.EditorTools.WetTerrainShots
{
    /// <summary>
    /// Công cụ một lần (wave M vis-wet-terrain): đưa hệ số sáng 1,6 của vật liệu Surfaces từ <c>_BaseColor</c> (albedo &gt; 1,
    /// sai PBR, khối trắng loá, tint của bản đồ nhân 1,6) sang texture chi tiết. URP Lit nhân albedo với 2 × detail (MULX2),
    /// nên detail_noise × 1,6 cho cùng kết quả hiển thị với <c>_BaseColor</c> = 1. Sinh
    /// <c>Assets/Textures/Terrain/surface_detail_bright.png</c> (cùng nhập khẩu tuyến tính với detail_noise.png) và gán
    /// vào mọi vật liệu Surfaces đang dùng detail_noise; in ra GUID để đặt màu = 1 bằng chỉnh tay tệp .mat.
    /// Chạy: <c>unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.WetTerrainShots.SurfaceAlbedoBake.Run</c>.
    /// </summary>
    public static class SurfaceAlbedoBake
    {
        public const string SourcePath = "Assets/Textures/Surfaces/detail/detail_noise.png";
        public const string TargetPath = "Assets/Textures/Terrain/surface_detail_bright.png";
        /// <summary>Hệ số sáng cũ của _BaseColor, nay nằm trong texture.</summary>
        public const float Gain = 1.6f;

        public static void Run()
        {
            int code = 0;
            try
            {
                byte[] src = File.ReadAllBytes(SourcePath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (!tex.LoadImage(src, false)) throw new InvalidOperationException("Không đọc được " + SourcePath);
                Color32[] px = tex.GetPixels32();
                int clipped = 0;
                for (int i = 0; i < px.Length; i++)
                {
                    int v = Mathf.RoundToInt(px[i].r * Gain);
                    if (v > 255) { v = 255; clipped++; }
                    px[i] = new Color32((byte)v, (byte)v, (byte)v, 255);
                }
                tex.SetPixels32(px);
                tex.Apply(false);
                Directory.CreateDirectory(Path.GetDirectoryName(TargetPath));
                File.WriteAllBytes(TargetPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(TargetPath, ImportAssetOptions.ForceSynchronousImport);

                var srcImp = (TextureImporter)AssetImporter.GetAtPath(SourcePath);
                var dstImp = (TextureImporter)AssetImporter.GetAtPath(TargetPath);
                dstImp.textureType = srcImp.textureType;
                dstImp.sRGBTexture = srcImp.sRGBTexture;
                dstImp.mipmapEnabled = srcImp.mipmapEnabled;
                dstImp.wrapMode = srcImp.wrapMode;
                dstImp.filterMode = srcImp.filterMode;
                dstImp.anisoLevel = srcImp.anisoLevel;
                dstImp.alphaSource = TextureImporterAlphaSource.None;
                dstImp.isReadable = false;
                dstImp.SaveAndReimport();
                string guid = AssetDatabase.AssetPathToGUID(TargetPath);
                Debug.Log($"[SurfaceAlbedoBake] {TargetPath} guid={guid} sRGB={dstImp.sRGBTexture} cắt={clipped}");
                File.WriteAllText("/Users/haingo/tt-work/orch/wave-m/vis-wet-terrain/bake_guid.txt", guid + "\n");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
