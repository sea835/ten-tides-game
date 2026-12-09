using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TenTides.DestructionView;
using TenTides.Map;
using TenTides.Net;
using TenTides.Net.Schema;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace TenTides.EditorTools.FixesShots
{
    /// <summary>
    /// Ảnh kiểm việc FIXES (Edit mode, camera tạm, render vào RenderTexture rồi ghi PNG):
    /// chi tiết nhà (khung cửa sổ, gờ mái, viền móng) khi nhà sập, trước/sau sửa trên Stalingrad.
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.FixesShots.FixesShots.CollapseDetails (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class FixesShots
    {
        private const int W = 1280;
        private const int H = 800;

        private static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/FixesShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        /// <summary>
        /// Stalingrad: chụp nhà còn nguyên, nhà sập SAU sửa (chi tiết biến mất theo khối) và nhà sập giả lập TRƯỚC sửa
        /// (hồi mọi chi tiết về hiện) cùng góc máy. Ghi thêm số liệu thời gian dựng lại mesh chi tiết khi sập hàng loạt.
        /// </summary>
        public static void CollapseDetails()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            SetAmbient();
            Light sun = MakeSun(created, Quaternion.Euler(40f, 135f, 0f), 1.25f);
            var info = new StringBuilder();

            LoadedMap map = MapLoader.Load("stalingrad", 1u, null);
            try
            {
                BoxPlacement[] boxes = map.Placements.boxes;
                BuildingDetailsRuntime details = map.Root.transform.Find("BuildingDetails").GetComponent<BuildingDetailsRuntime>();
                info.AppendLine($"details={details.DetailCount} visible={details.VisibleDetailCount} cells={details.CellCount} boxes={boxes.Length}");

                var counts = new Dictionary<int, int>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i].building <= 0) continue;
                    counts.TryGetValue(boxes[i].building, out int n);
                    counts[boxes[i].building] = n + 1;
                }
                int best = -1, bestN = 0;
                foreach (var kv in counts) if (kv.Value > bestN && kv.Value < 400) { best = kv.Key; bestN = kv.Value; }
                double cx = 0, cz = 0, minY = double.MaxValue;
                var idxs = new List<int>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i].building != best) continue;
                    idxs.Add(i);
                    cx += boxes[i].x; cz += boxes[i].z;
                    minY = Math.Min(minY, boxes[i].y - boxes[i].h * 0.5);
                }
                cx /= Math.Max(1, idxs.Count); cz /= Math.Max(1, idxs.Count);
                double rad = 0;
                foreach (int i in idxs) rad = Math.Max(rad, Math.Sqrt((boxes[i].x - cx) * (boxes[i].x - cx) + (boxes[i].z - cz) * (boxes[i].z - cz)));

                var dwGo = new GameObject("DestructionWorld");
                created.Add(dwGo);
                var dw = dwGo.AddComponent<DestructionWorld>();
                dw.SetQualityOverride("high");
                dw.BindLoadedMap(map);
                var state = new IslandState { mode = "battle", battleMode = "war", phase = "battle" };
                dw.ReconcileState(state);

                Vector3 center = NetClient.WebToUnityPosition(cx, minY, cz);
                Physics.SyncTransforms();
                Vector3 target = center + Vector3.up * 3f;
                Vector3 camPos = center + new Vector3((float)rad * 1.2f + 16f, 14f, -(float)rad * 1.2f - 16f);
                var own = new HashSet<Collider>();
                foreach (int i in idxs) { BoxCollider bc = map.GetBoxCollider(i); if (bc != null) own.Add(bc); }
                for (int k = 0; k < 16; k++)
                {
                    float ang = k / 16f * Mathf.PI * 2f;
                    float dist = (float)rad + 18f;
                    Vector3 cand = center + new Vector3(Mathf.Cos(ang) * dist, 10f, Mathf.Sin(ang) * dist);
                    bool blocked = false;
                    foreach (RaycastHit hit in Physics.RaycastAll(cand, (target - cand).normalized, Vector3.Distance(cand, target)))
                    {
                        if (!own.Contains(hit.collider)) { blocked = true; break; }
                    }
                    if (!blocked) { camPos = cand; break; }
                }
                Camera cam = MakeCamera(created, camPos, target, 55f);
                Save(cam, "fix1_0_intact.png");

                // Phá mọi khối của nhà (như server khi nhà sập).
                foreach (int i in idxs) state.broken[i.ToString()] = 255;
                dw.ReconcileState(state);
                var sw = Stopwatch.StartNew();
                int pending = details.PendingCells;
                int rebuilt = details.FlushPending();
                sw.Stop();
                info.AppendLine($"building {best}: boxes={idxs.Count} pendingCells={pending} rebuilt={rebuilt} flushMs={sw.Elapsed.TotalMilliseconds:F2} visibleAfter={details.VisibleDetailCount}");
                for (float t = 0f; t < 8f; t += 0.05f) dw.DebrisPool.Step(0.05f);
                Save(cam, "fix1_1_after_fix.png");

                // Giả lập TRƯỚC sửa: chi tiết không theo khối vỡ -> hồi mọi chi tiết về hiện.
                details.ResetAll();
                details.FlushPending();
                info.AppendLine($"emulated-before: visible={details.VisibleDetailCount}");
                Save(cam, "fix1_2_before_fix_emulated.png");

                // Phá hàng loạt cả bản đồ: đo thời gian dựng lại mọi ô một lượt và theo ngân sách.
                for (int i = 0; i < boxes.Length; i++) state.broken[i.ToString()] = 255;
                dw.ReconcileState(state);
                int allPending = details.PendingCells;
                sw.Restart();
                details.FlushPending(1);
                sw.Stop();
                double oneCell = sw.Elapsed.TotalMilliseconds;
                sw.Restart();
                details.FlushPending();
                sw.Stop();
                info.AppendLine($"whole-map collapse: cells={allPending} firstCellMs={oneCell:F3} restMs={sw.Elapsed.TotalMilliseconds:F2} visible={details.VisibleDetailCount}");
                File.WriteAllText(Path.Combine(ShotDir(), "fix1_info.txt"), info.ToString());
                Debug.Log("[FixesShots] " + info);
            }
            finally
            {
                for (int i = created.Count - 1; i >= 0; i--) if (created[i] != null) Object.DestroyImmediate(created[i]);
                created.Clear();
                map?.Dispose();
            }
        }

        private static void SetAmbient()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.22f, 0.2f);
            RenderSettings.fog = false;
            DynamicGI.UpdateEnvironment();
        }

        private static Light MakeSun(List<Object> created, Quaternion rot, float intensity)
        {
            var go = new GameObject("FixesShotSun");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = intensity;
            l.color = new Color(1f, 0.95f, 0.86f);
            l.shadows = LightShadows.Soft;
            go.transform.rotation = rot;
            created.Add(go);
            return l;
        }

        private static Camera MakeCamera(List<Object> created, Vector3 pos, Vector3 look, float fov)
        {
            var go = new GameObject("FixesShotCam");
            created.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(look);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.62f, 0.72f, 0.84f);
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.requiresDepthTexture = true;
            return cam;
        }

        private static void Save(Camera cam, string file)
        {
            var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(ShotDir(), file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
