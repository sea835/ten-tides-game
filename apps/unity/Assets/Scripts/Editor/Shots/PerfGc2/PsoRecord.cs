using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using TenTides.EditorTools.Shots.PerfGfx;
using TenTides.Map;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Debug = UnityEngine.Debug;

namespace TenTides.EditorTools.Shots.PerfGc2
{
    /// <summary>
    /// Ghi thêm trạng thái đồ hoạ (PSO) cho <c>Assets/Settings/TenTidesMatch.graphicsstate</c> ngay trong Edit mode batch, không cần vào trận:
    /// mở P2_Battle, nạp Frontier, bật <see cref="GraphicsStateCollection.BeginTrace"/> trên chính asset, chạy <see cref="MapPrewarm.Run"/>
    /// (12 lượt render từ căn cứ + bàn mẫu mọi vật liệu của <c>MapArtLibrary.prewarm</c> cùng shader giữa trận: hơi nóng nòng, vòng bo, skin,
    /// vũng nước, sông), rồi <c>EndTrace</c> và ghi ra tệp tạm trong thư mục ảnh. Công cụ KHÔNG ghi đè asset; chỉ ghi tệp tạm và báo cáo xem có đủ
    /// 9 tên shader còn thiếu. KẾT QUẢ ĐO (wave M): trong Edit mode batch BeginTrace trả true nhưng không ghi thêm state nào (111 → 111 state,
    /// 82 variant), nên tệp không được thay. Cách ghi đúng: build Player (TenTides/Build Bench), chạy một trận có mưa + vòng bo hẹp với
    /// <c>-recordpso</c>, chép tệp ra Assets/Settings/TenTidesMatch.graphicsstate (PsoWarmup.FinishRecordingIfActive in sẵn lệnh chép).
    /// Chạy: <c>PERFGFX_DIR=… unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.PerfGc2.PsoRecord.Run</c>.
    /// </summary>
    public static class PsoRecord
    {
        public const string AssetPath = "Assets/Settings/TenTidesMatch.graphicsstate";

        /// <summary>9 shader wave K/L mà tệp ghi 10/12 chưa có.</summary>
        public static readonly string[] NewShaders =
        {
            "Hidden/TenTides/HeightFog", "Hidden/TenTides/GodRays", "Hidden/TenTides/RainGlass", "TenTides/Surfaces/PuddleLit",
            "TenTides/Water/River", "TenTides/Weapons/BarrelHeat", "TenTides/Weapons/SkinSurface", "TenTides/ZoneLine", "TenTides/ZoneWall",
        };

        /// <summary>Báo cáo: shader nào có tên trong một tệp graphicsstate (tệp là JSON văn bản).</summary>
        public static string[] ShadersIn(string path)
        {
            string text = File.ReadAllText(path);
            return NewShaders.Where(n => text.Contains("\"" + n + "\"") || text.Contains(n)).ToArray();
        }

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("PERFGFX_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/PerfGfxShots"));
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            int code = 0;
            LoadedMap map = null;
            try
            {
                var col = AssetDatabase.LoadAssetAtPath<GraphicsStateCollection>(AssetPath);
                if (col == null) throw new InvalidOperationException("Không nạp được " + AssetPath);
                string before = ShadersIn(Path.GetFullPath(Path.Combine(Application.dataPath, "../" + AssetPath))).Length.ToString();
                log.AppendLine($"Trước: states={col.totalGraphicsStateCount} variants={col.variantCount}; shader mới có trong tệp: {before}/9");

                EditorSceneManager.OpenScene("Assets/Scenes/P2_Battle.unity", OpenSceneMode.Single);
                map = GcSweep.LoadMap("frontier");
                Vector3 basePos = GcSweep.BasePos(map);
                Camera cam = Camera.main;
                if (cam != null) cam.transform.SetPositionAndRotation(basePos + Vector3.up * 1.7f, Quaternion.Euler(0f, 90f, 0f));
                var lib = AssetDatabase.LoadAssetAtPath<MapArtLibrary>("Assets/Settings/MapArtLibrary.asset");

                bool started = col.BeginTrace();
                log.AppendLine("BeginTrace=" + started + " isTracing=" + col.isTracing);
                IEnumerator it = MapPrewarm.Run(map, cam, lib != null ? lib.prewarm : null);
                int steps = 0;
                while (it.MoveNext() && steps < 200) steps++;
                log.AppendLine($"MapPrewarm: {MapPrewarm.LastRenders} lượt render, bàn mẫu {MapPrewarm.LastGallery} vật liệu (thêm {MapPrewarm.LastExtraMaterials} shader giữa trận), {steps} bước");
                // Thêm vài khung camera chính để hậu kỳ/sương chạy đủ.
                if (cam != null)
                {
                    var rt = new RenderTexture(1280, 720, 24);
                    cam.targetTexture = rt;
                    for (int i = 0; i < 6; i++) cam.Render();
                    cam.targetTexture = null;
                    UnityEngine.Object.DestroyImmediate(rt);
                }
                if (col.isTracing) col.EndTrace();
                log.AppendLine($"Sau: states={col.totalGraphicsStateCount} variants={col.variantCount}");

                string tmp = Path.Combine(dir, "TenTidesMatch.recorded.graphicsstate");
                bool saved = col.SaveToFile(tmp);
                string[] has = saved ? ShadersIn(tmp) : new string[0];
                log.AppendLine($"SaveToFile={saved} → {tmp}; shader mới trong tệp mới: {has.Length}/9 ({string.Join(", ", has)})");
                string proj = Path.GetFullPath(Path.Combine(Application.dataPath, "../" + AssetPath));
                log.AppendLine("Kích thước: cũ " + new FileInfo(proj).Length + " B, mới " + (saved ? new FileInfo(tmp).Length : 0) + " B");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                log.AppendLine("LỖI " + e);
                code = 1;
            }
            finally
            {
                map?.Dispose();
            }
            File.WriteAllText(Path.Combine(dir, "pso_record.txt"), log.ToString());
            Debug.Log("[PsoRecord]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
