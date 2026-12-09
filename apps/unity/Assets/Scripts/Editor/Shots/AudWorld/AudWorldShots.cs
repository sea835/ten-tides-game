using System;
using System.IO;
using System.Text;
using TenTides.Audio;
using TenTides.Audio.Ambience;
using TenTides.Audio.Lab;
using TenTides.Map;
using UnityEngine;

namespace TenTides.EditorTools.AudWorldShots
{
    /// <summary>
    /// Ảnh kiểm AUD-WORLD (B-AUD-10, B-AUD-11), vẽ thẳng từ dữ liệu (không cần camera):
    /// - shore_&lt;map&gt;.png: lưới mép nước ShoreField (xanh đậm = khơi, vàng = vùng sóng vỗ &lt; 25 m, xanh lá nhạt → đậm =
    ///   xa biển, quá 70 m hết tiếng biển), hộp bản đồ màu xám;
    /// - occlusion_frontier.png: bản đồ che khuất quanh một người nghe trong thị trấn Frontier, trái = probe cũ (đếm hộp),
    ///   phải = BudgetedOcclusionProbe (vật liệu, dày, đi vòng); trắng 0 tường, cam 1, đỏ 2, đỏ thẫm ≥ 3; xanh = âm đi vòng;
    /// - ambience_levels.txt: mức từng lớp nền theo bản đồ × lúc thử của AudioLab.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.AudWorldShots.AudWorldShots.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class AudWorldShots
    {
        private static string OutDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Application.dataPath, "../../../.unity-test/shots");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void All()
        {
            string dir = OutDir();
            try
            {
                Levels(dir);
                foreach (string id in MapCatalog.SupportedMaps) Shore(id, dir);
                Occlusion("frontier", dir);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            Debug.Log("[AudWorldShots] xong: " + dir);
        }

        private static void Levels(string dir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("map\tlúc\twind\train\tocean\tsurf\tday\tnight\tdistFire\troom\tbird/s\tgull/s\tbattle/s");
            foreach (string id in AmbienceProfiles.MapIds)
            {
                AmbienceProfile p = AmbienceProfiles.For(id);
                for (int m = 0; m < AudioLabCatalog.AmbienceMoments.Length; m++)
                {
                    AmbienceInputs s = AudioLabCatalog.AmbienceInputsFor(m, 0f);
                    AmbienceLevels l = AmbienceMix.Compute(p, s);
                    sb.AppendFormat("{0}\t{1}\t{2:0.000}\t{3:0.000}\t{4:0.000}\t{5:0.000}\t{6:0.000}\t{7:0.000}\t{8:0.000}\t{9:0.000}\t{10:0.00}\t{11:0.00}\t{12:0.000}\n",
                        id, AudioLabCatalog.AmbienceMoments[m], l.Wind, l.Rain, l.Ocean, l.Surf, l.DayBed, l.Night, l.DistantFire, l.RoomTone, l.BirdRate, l.GullRate, l.BattleRate);
                }
            }

            File.WriteAllText(Path.Combine(dir, "ambience_levels.txt"), sb.ToString());
        }

        private static void Shore(string mapId, string dir)
        {
            using (LoadedMap map = MapLoader.Load(mapId, 1, null))
            {
                if (map == null || map.Terrain == null) return;
                Terrain t = map.Terrain;
                Vector3 tp = t.transform.position;
                Vector3 size = t.terrainData.size;
                float sea = map.Meta != null ? map.Meta.seaLevel : 0f;
                ShoreField f = ShoreField.Build((x, z) => t.SampleHeight(new Vector3(x, 0f, z)) + tp.y, sea, tp.x, tp.z, size.x, size.z);
                const int px = 2; // mét mỗi điểm ảnh
                int w = Mathf.CeilToInt(size.x / px), h = Mathf.CeilToInt(size.z / px);
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                var pix = new Color32[w * h];
                for (int j = 0; j < h; j++)
                {
                    for (int i = 0; i < w; i++)
                    {
                        float x = tp.x + (i + 0.5f) * px, z = tp.z + (j + 0.5f) * px;
                        float inland = f.Inland(x, z);
                        Color c;
                        if (inland <= 0f) c = Color.Lerp(new Color(0.25f, 0.55f, 0.85f), new Color(0.05f, 0.12f, 0.35f), Mathf.Clamp01(-inland / 120f));
                        else if (inland < 25f) c = Color.Lerp(new Color(1f, 0.92f, 0.55f), new Color(0.75f, 0.85f, 0.45f), inland / 25f);
                        else if (inland < 70f) c = Color.Lerp(new Color(0.6f, 0.8f, 0.45f), new Color(0.3f, 0.55f, 0.3f), (inland - 25f) / 45f);
                        else c = new Color(0.16f, 0.3f, 0.18f);
                        pix[j * w + i] = c;
                    }
                }

                DrawBoxes(map, pix, w, h, tp.x, tp.z, px, new Color32(150, 150, 150, 255));
                tex.SetPixels32(pix);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, "shore_" + mapId + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Debug.Log($"[AudWorldShots] {mapId}: nước {f.WaterFraction:P1}");
            }
        }

        private static void DrawBoxes(LoadedMap map, Color32[] pix, int w, int h, float minX, float minZ, float px, Color32 col)
        {
            if (map.CollidersRoot == null) return;
            foreach (BoxCollider b in map.CollidersRoot.GetComponentsInChildren<BoxCollider>(true))
            {
                Bounds bb = b.bounds;
                int i0 = Mathf.FloorToInt((bb.min.x - minX) / px), i1 = Mathf.CeilToInt((bb.max.x - minX) / px);
                int j0 = Mathf.FloorToInt((bb.min.z - minZ) / px), j1 = Mathf.CeilToInt((bb.max.z - minZ) / px);
                for (int j = Mathf.Max(0, j0); j < Mathf.Min(h, j1); j++)
                    for (int i = Mathf.Max(0, i0); i < Mathf.Min(w, i1); i++)
                        pix[j * w + i] = col;
            }
        }

        private static void Occlusion(string mapId, string dir)
        {
            using (LoadedMap map = MapLoader.Load(mapId, 1, null))
            {
                if (map == null) return;
                Physics.SyncTransforms();
                BoxPlacement[] boxes = map.Placements.boxes;
                // Người nghe: chỗ trống giữa nhà gần tâm khối nhà vữa/gạch đông nhất.
                Vector3 sum = Vector3.zero;
                int n = 0;
                foreach (BoxPlacement b in boxes)
                {
                    if (b.mat == "plaster" || b.mat == "brick") { sum += new Vector3(-b.x, b.y, b.z); n++; }
                }

                Vector3 centre = n > 0 ? sum / n : Vector3.zero;
                int world = LayerMask.NameToLayer("World");
                Vector3 listener = centre;
                for (float r = 0f; r < 60f; r += 1f)
                {
                    bool found = false;
                    for (int k = 0; k < 16 && !found; k++)
                    {
                        float a = k * Mathf.PI / 8f;
                        Vector3 p = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                        p.y = map.Terrain.SampleHeight(p) + map.Terrain.transform.position.y + 1.6f;
                        if (!Physics.CheckSphere(p, 0.6f, 1 << world)) { listener = p; found = true; }
                    }

                    if (found) break;
                }

                int frame = 0;
                var budget = new BudgetedOcclusionProbe(new PhysicsAudioWorldProbe(), () => frame, () => frame)
                {
                    MaxRaysPerFrame = 1000,
                    MaterialOf = c => map.TryGetBoxIndex(c, out int i) && i >= 0 && i < boxes.Length ? boxes[i].mat : null,
                };
                var old = new PhysicsAudioWorldProbe();
                const int half = 80;
                const int w = half * 2;
                var tex = new Texture2D(w * 2 + 4, w, TextureFormat.RGB24, false);
                var pix = new Color32[(w * 2 + 4) * w];
                int stride = w * 2 + 4;
                int diffracted = 0, lighter = 0, heavier = 0, total = 0;
                for (int j = 0; j < w; j++)
                {
                    for (int i = 0; i < w; i++)
                    {
                        Vector3 s = listener + new Vector3(i - half + 0.5f, 0f, j - half + 0.5f);
                        s.y = map.Terrain.SampleHeight(s) + map.Terrain.transform.position.y + 1.4f;
                        frame++;
                        int oldWalls = old.CountWallBlockers(listener, s);
                        OcclusionSample ns = budget.Measure(listener, s, 3);
                        pix[j * stride + i] = WallColour(oldWalls, false);
                        pix[j * stride + w + 4 + i] = WallColour(ns.Walls, ns.Diffracted);
                        total++;
                        if (ns.Diffracted) diffracted++;
                        if (ns.Walls < oldWalls) lighter++;
                        if (ns.Walls > oldWalls) heavier++;
                    }
                }

                for (int j = 0; j < w; j++)
                    for (int k = 0; k < 4; k++) pix[j * stride + w + k] = new Color32(0, 0, 0, 255);
                // Người nghe: chấm xanh lá.
                for (int dj = -2; dj <= 2; dj++)
                    for (int di = -2; di <= 2; di++)
                    {
                        pix[(half + dj) * stride + half + di] = new Color32(0, 200, 0, 255);
                        pix[(half + dj) * stride + w + 4 + half + di] = new Color32(0, 200, 0, 255);
                    }

                tex.SetPixels32(pix);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(dir, "occlusion_" + mapId + ".png"), tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                string msg = $"[AudWorldShots] occlusion {mapId} tại {listener}: {total} điểm, đi vòng {diffracted}, nhẹ hơn bản cũ {lighter}, nặng hơn {heavier}";
                File.AppendAllText(Path.Combine(dir, "ambience_levels.txt"), "\n" + msg + "\n");
                Debug.Log(msg);
            }
        }

        private static Color32 WallColour(int walls, bool diffracted)
        {
            Color32 c;
            switch (walls)
            {
                case 0: c = new Color32(245, 245, 240, 255); break;
                case 1: c = new Color32(245, 160, 60, 255); break;
                case 2: c = new Color32(215, 50, 40, 255); break;
                default: c = new Color32(110, 15, 20, 255); break;
            }

            if (diffracted) c = Color32.Lerp(c, new Color32(60, 120, 255, 255), 0.45f);
            return c;
        }
    }
}
