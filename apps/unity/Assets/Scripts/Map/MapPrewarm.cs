using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using TenTides.Settings;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace TenTides.Map
{
    /// <summary>
    /// Làm nóng sau khi dựng bản đồ, trong lúc màn tải còn che (RoomMapLoader giữ Phase = Attaching): một camera tạm chép cấu hình
    /// camera chính (cùng renderer URP, hậu kỳ, HDR) chụp vào RenderTexture nhỏ từ căn cứ xanh, đỏ và tâm bản đồ theo 4 hướng,
    /// mỗi khung một lần, kèm một "bàn mẫu" quad mang vật liệu sẽ xuất hiện sau khi vào trận (lính, súng, hiệu ứng: danh sách
    /// <see cref="MapArtLibrary.prewarm"/>). Mục đích: shader/PSO của mọi vật liệu đã thấy được tạo trước, các hệ hoãn việc nặng sang
    /// Update kế tiếp sau MapLoaded (cỏ dựng lưới, probe…) chạy xong khi còn màn tải, rồi GC.Collect một lần — để không khung nào
    /// &gt; 50 ms sau khi màn tải tắt. Pass toàn màn hình (sương độ cao, tia nắng) chạy theo camera Game nên cũng được làm nóng.
    /// </summary>
    public static partial class MapPrewarm
    {
        /// <summary>Số hướng nhìn mỗi điểm (90° một hướng, FOV 90°).</summary>
        public const int Directions = 4;
        /// <summary>Cạnh RenderTexture (px): PSO không phụ thuộc kích thước, nhỏ cho rẻ.</summary>
        public const int TargetSize = 256;
        /// <summary>Số khung chờ thêm cuối cùng cho các hệ dựng trễ (Update sau MapLoaded) chạy xong.</summary>
        public const int SettleFrames = 3;

        private static readonly ProfilerMarker SetupMarker = new ProfilerMarker("TT.Prewarm.Setup");
        private static readonly ProfilerMarker RenderMarker = new ProfilerMarker("TT.Prewarm.Render");
        private static readonly ProfilerMarker GcMarker = new ProfilerMarker("TT.Prewarm.GC");

        /// <summary>Số lần render đã làm ở lần chạy gần nhất (test/kiểm).</summary>
        public static int LastRenders { get; private set; }
        /// <summary>Số vật liệu trên bàn mẫu ở lần chạy gần nhất.</summary>
        public static int LastGallery { get; private set; }

        /// <summary>
        /// Shader chỉ xuất hiện giữa trận (hơi nóng nòng súng, vòng bo, mặt skin, vũng nước, sông) và không có vật liệu nào trong
        /// <see cref="MapArtLibrary.prewarm"/>: nạp từ Resources (đều nằm trong thư mục Resources) hoặc ShaderLibrary rồi dựng vật liệu tạm
        /// đưa lên bàn mẫu. Trước đây lần đầu thấy chúng (nổ súng nóng nòng, vòng bo hẹp lại) mới biên dịch/tạo PSO ngay giữa trận.
        /// </summary>
        public static readonly string[] ExtraShaderResources = { "TenTidesBarrelHeat", "TenTidesZoneLine", "TenTidesZoneWall", "TenTidesSkinSurface" };

        /// <summary>Tên shader tra qua ShaderLibrary (đã nằm trong ExtraNames, không Shader.Find lúc chạy).</summary>
        public static readonly string[] ExtraShaderNames = { "TenTides/Surfaces/PuddleLit", "TenTides/Water/River" };

        /// <summary>Số vật liệu tạm dựng từ <see cref="ExtraShaderResources"/>/<see cref="ExtraShaderNames"/> ở lần chạy gần nhất.</summary>
        public static int LastExtraMaterials { get; private set; }

        /// <summary>Vật liệu tạm cho các shader giữa trận; mỗi cái do hàm này sở hữu (gọi bỏ vào owned để huỷ).</summary>
        public static List<Material> BuildExtraMaterials(List<Object> owned)
        {
            var list = new List<Material>();
            foreach (string r in ExtraShaderResources) AddExtra(Resources.Load<Shader>(r), list, owned);
            foreach (string n in ExtraShaderNames) AddExtra(ShaderLibrary.Current != null && ShaderLibrary.Current.Contains(n) ? ShaderLibrary.Find(n) : null, list, owned);
            return list;
        }

        private static void AddExtra(Shader sh, List<Material> list, List<Object> owned)
        {
            if (sh == null || !sh.isSupported) return;
            var m = new Material(sh) { name = "prewarm_" + sh.name.Replace('/', '_') };
            owned.Add(m);
            list.Add(m);
        }

        /// <summary>Điểm đứng (Unity, mắt cao 1,7 m trên đất): căn cứ xanh, căn cứ đỏ, tâm bản đồ.</summary>
        public static List<Vector3> SweepPoints(LoadedMap map)
        {
            var pts = new List<Vector3>(3);
            if (map == null) return pts;
            BasesPlacement b = map.Placements != null ? map.Placements.bases : null;
            if (b != null && b.blue != null) pts.Add(Ground(map, -b.blue.x, b.blue.z));
            if (b != null && b.red != null) pts.Add(Ground(map, -b.red.x, b.red.z));
            pts.Add(Ground(map, 0f, 0f));
            return pts;
        }

        private static Vector3 Ground(LoadedMap map, float x, float z)
        {
            float y = 0f;
            if (map.Terrain != null) y = map.Terrain.SampleHeight(new Vector3(x, 0f, z)) + map.Terrain.transform.position.y;
            else if (map.Meta != null) y = map.Meta.seaLevel;
            return new Vector3(x, y + 1.7f, z);
        }

        /// <summary>
        /// Chạy làm nóng, mỗi bước một khung (yield null). Dọn camera tạm/bàn mẫu trong finally (kể cả khi bị dừng giữa chừng).
        /// </summary>
        public static IEnumerator Run(LoadedMap map, Camera main, IReadOnlyList<Material> gallery)
        {
            LastRenders = 0;
            LastGallery = 0;
            LastExtraMaterials = 0;
            GameObject camGo = null;
            GameObject board = null;
            RenderTexture rt = null;
            var owned = new List<Object>();
            DrawStage draws = null;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (map == null) yield break;
                SetupMarker.Begin();
                TenTides.Core.HitchLog.Mark("làm-nóng.dựng");
                camGo = new GameObject("MapPrewarmCamera");
                Camera cam = camGo.AddComponent<Camera>();
                if (main != null) cam.CopyFrom(main);
                cam.enabled = false;
                cam.fieldOfView = 90f;
                cam.aspect = 1f;
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                UniversalAdditionalCameraData src = main != null ? main.GetUniversalAdditionalCameraData() : null;
                UniversalAdditionalCameraData dst = cam.GetUniversalAdditionalCameraData();
                if (src != null && dst != null)
                {
                    dst.renderPostProcessing = src.renderPostProcessing;
                    dst.antialiasing = src.antialiasing;
                    dst.antialiasingQuality = src.antialiasingQuality;
                    dst.renderShadows = src.renderShadows;
                    dst.requiresDepthOption = src.requiresDepthOption;
                    dst.requiresColorOption = src.requiresColorOption;
                    dst.volumeLayerMask = src.volumeLayerMask;
                }
                rt = new RenderTexture(TargetSize, TargetSize, 24, RenderTextureFormat.ARGB32) { name = "MapPrewarmRT" };
                rt.Create();
                cam.targetTexture = rt;

                var all = new List<Material>();
                if (gallery != null) all.AddRange(gallery);
                List<Material> extra = BuildExtraMaterials(owned);
                LastExtraMaterials = extra.Count;
                all.AddRange(extra);
                board = BuildGallery(camGo.transform, all, owned);
                List<Vector3> points = SweepPoints(map);
                draws = DrawStage.Build(camGo.transform);
                SetupMarker.End();
                TenTides.WaterView.WaterSurface.Prewarming = true;
                foreach (Vector3 p in points)
                {
                    for (int d = 0; d < Directions; d++)
                    {
                        camGo.transform.SetPositionAndRotation(p, Quaternion.Euler(4f, d * (360f / Directions), 0f));
                        draws.Submit(cam);
                        using (TenTides.Core.HitchLog.Scope("làm-nóng.vẽ"))
                        using (RenderMarker.Auto()) cam.Render();
                        LastRenders++;
                        yield return null;
                    }
                }

                if (board != null) board.SetActive(false);
                draws.Root.SetActive(false);
                Debug.Log($"[Prewarm] làm nóng {LastGallery + draws.Total} loại (bàn mẫu {LastGallery}, hạt {draws.Particles}, vệt {draws.Lines}, lưới ẩn {draws.Meshes}, instancing {draws.Instanced}, decal {draws.Decals}) trong {timer.ElapsedMilliseconds} ms");
                for (int i = 0; i < SettleFrames; i++) yield return null;
                // Gom rác một lần sau khi dựng bản đồ (vẫn còn màn tải) để lần GC đầu không rơi vào giây đầu trận.
                using (TenTides.Core.HitchLog.Scope("làm-nóng.gc"))
                using (GcMarker.Auto()) GC.Collect();
                yield return null;
            }
            finally
            {
                TenTides.WaterView.WaterSurface.Prewarming = false;
                if (draws != null && draws.Root != null) Kill(draws.Root);
                if (camGo != null) Kill(camGo);
                if (board != null) Kill(board);
                foreach (Object o in owned) Kill(o);
                if (rt != null)
                {
                    rt.Release();
                    Kill(rt);
                }
            }
        }

        /// <summary>Lưới quad 0,25 m cách camera 1,2 m, mỗi ô một vật liệu (không va chạm, đổ bóng bật như vật thật).</summary>
        private static GameObject BuildGallery(Transform parent, IReadOnlyList<Material> gallery, List<Object> owned)
        {
            if (gallery == null || gallery.Count == 0) return null;
            var board = new GameObject("MapPrewarmGallery");
            board.transform.SetParent(parent, false);
            board.transform.localPosition = new Vector3(0f, 0f, 1.2f);
            Mesh quad = BuildQuad();
            owned.Add(quad);
            int cols = Mathf.CeilToInt(Mathf.Sqrt(gallery.Count));
            const float cell = 0.25f;
            int n = 0;
            for (int i = 0; i < gallery.Count; i++)
            {
                Material m = gallery[i];
                if (m == null) continue;
                var go = new GameObject("prewarm_" + m.name);
                go.transform.SetParent(board.transform, false);
                int cx = n % cols, cy = n / cols;
                go.transform.localPosition = new Vector3((cx - cols * 0.5f) * cell, (cy - cols * 0.5f) * cell, 0f);
                go.transform.localScale = Vector3.one * (cell * 0.9f);
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = ShadowCastingMode.On;
                n++;
            }
            LastGallery = n;
            return board;
        }

        /// <summary>Quad đủ kênh (vị trí, pháp tuyến, tiếp tuyến, uv0, uv1, màu) để khớp bố cục đỉnh của lưới thật nhiều nhất.</summary>
        private static Mesh BuildQuad()
        {
            var mesh = new Mesh { name = "MapPrewarmQuad" };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            mesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            var t = new Vector4(1f, 0f, 0f, 1f);
            mesh.tangents = new[] { t, t, t, t };
            var uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.uv = uv;
            mesh.uv2 = uv;
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
