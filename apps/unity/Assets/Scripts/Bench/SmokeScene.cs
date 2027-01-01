using System;
using System.Collections.Generic;
using System.Text;
using TenTides.AtmosphereView;
using TenTides.GrassView;
using TenTides.Map;
using TenTides.VehiclesView;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace TenTides.Bench
{
    /// <summary>
    /// Công tắc A/B cho -tt-smoke -tt-ab: tắt từng hệ để đo chi phí của nó (chỉ để chẩn đoán, không đổi gì ở bản chơi thường).
    /// Mỗi công tắc nhớ trạng thái cũ và trả lại khi bật lại.
    /// </summary>
    public static class SmokeToggles
    {
        public static readonly string[] Known =
        {
            "fog", "water", "shadows", "grass", "post", "chars", "anim", "particles", "lights", "decals", "ui", "audio", "wrecks"
        };

        private static readonly Dictionary<string, List<Renderer>> HiddenRenderers = new Dictionary<string, List<Renderer>>();
        private static readonly Dictionary<string, List<Behaviour>> HiddenBehaviours = new Dictionary<string, List<Behaviour>>();
        private static float _shadowDistance = -1f;

        /// <summary>Tắt (off = true) hoặc bật lại một hệ. Trả false nếu tên lạ.</summary>
        public static bool Set(string name, bool off)
        {
            switch (name)
            {
                case "none":
                    return true;
                case "fog":
                    HeightFogHook.Enabled = !off;
                    return true;
                case "water":
                    HideRenderers<Renderer>("water", off, r => IsWater(r));
                    return true;
                case "shadows":
                    var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                    if (rp == null) return true;
                    if (off) { if (_shadowDistance < 0f) _shadowDistance = rp.shadowDistance; rp.shadowDistance = 0f; }
                    else if (_shadowDistance >= 0f) { rp.shadowDistance = _shadowDistance; _shadowDistance = -1f; }
                    return true;
                case "grass":
                    HideBehaviours<GrassField>("grass", off);
                    return true;
                case "post":
                    HideBehaviours<Volume>("post", off);
                    foreach (Camera cam in Camera.allCameras)
                    {
                        UniversalAdditionalCameraData d = cam.GetUniversalAdditionalCameraData();
                        if (d != null) d.renderPostProcessing = !off;
                    }
                    return true;
                case "chars":
                    HideRenderers<SkinnedMeshRenderer>("chars", off, null);
                    return true;
                case "anim":
                    HideBehaviours<Animator>("anim", off);
                    return true;
                case "particles":
                    HideRenderers<ParticleSystemRenderer>("particles", off, null);
                    return true;
                case "lights":
                    HideBehaviours<Light>("lights", off, l => l.type != LightType.Directional);
                    return true;
                case "decals":
                    HideBehaviours<DecalProjector>("decals", off);
                    return true;
                case "ui":
                    foreach (UIDocument d in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (d.rootVisualElement != null) d.rootVisualElement.style.display = off ? DisplayStyle.None : DisplayStyle.Flex;
                    }
                    return true;
                case "audio":
                    AudioListener.pause = off;
                    return true;
                case "wrecks":
                    SmokeStress.SetVisible(!off);
                    return true;
                case "cascades1": case "cascades2": case "cascades3":
                    var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                    if (urp == null) return true;
                    if (off) { if (_cascades < 0) _cascades = urp.shadowCascadeCount; urp.shadowCascadeCount = name[name.Length - 1] - '0'; }
                    else if (_cascades >= 0) { urp.shadowCascadeCount = _cascades; _cascades = -1; }
                    return true;
                case "dive:pass": case "dive:flat": case "dive:under":
                    return TenTides.Core.Combat.DiveOpt.Set(name, off);
                default:
                    if (name.StartsWith("ns:", StringComparison.Ordinal)) { HideNamespace(name.Substring(3), off); return true; }
                    if (name.StartsWith("hide:", StringComparison.Ordinal)) { HideGroup(name.Substring(5), off); return true; }
                    if (name.StartsWith("noshadow:", StringComparison.Ordinal)) { NoShadow(name.Substring(9), off); return true; }
                    if (name.StartsWith("feature:", StringComparison.Ordinal)) { SetFeature(name.Substring(8), off); return true; }
                    if (name == "srp:puddle") { OutOfSrpBatcher(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "TenTides/Surfaces/PuddleLit", off); return true; }
                    if (name == "srp:debris") { OutOfSrpBatcher(r => r.transform.parent != null && r.transform.parent.name == "Pool_DebrisChunks", off); return true; }
                    return false;
            }
        }

        private static int _cascades = -1;
        private static readonly Dictionary<Renderer, ShadowCastingMode> ShadowWas = new Dictionary<Renderer, ShadowCastingMode>();

        /// <summary>Ẩn một nhóm của PerfSplit (boxes, other, chars...); bao cát/ván còn DressBatch tự vẽ nên tắt cả component.</summary>
        private static void HideGroup(string group, bool off)
        {
            var names = new List<string>();
            HideRenderers<Renderer>("hide:" + group, off, r => PerfSplitRunner.GroupOf(r, names) == group);
            if (group == "sandbags" || group == "planks")
            {
                string root = group == "planks" ? "Planks" : "Sandbags";
                HideBehaviours<DressBatch>("hide:" + group, off, d => d.transform.parent != null && d.transform.parent.name == root);
            }
        }

        /// <summary>Giữ hình, chỉ tắt đổ bóng của một nhóm: hiệu số = chi phí lượt bóng của riêng nhóm đó.</summary>
        private static void NoShadow(string group, bool off)
        {
            if (!off)
            {
                foreach (KeyValuePair<Renderer, ShadowCastingMode> kv in ShadowWas) if (kv.Key != null) kv.Key.shadowCastingMode = kv.Value;
                ShadowWas.Clear();
                return;
            }
            var names = new List<string>();
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (r.shadowCastingMode == ShadowCastingMode.Off || PerfSplitRunner.GroupOf(r, names) != group) continue;
                ShadowWas[r] = r.shadowCastingMode;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>
        /// A/B cho hai thay đổi SRP Batcher: gắn MaterialPropertyBlock (màu y hệt vật liệu) đẩy renderer về đường vẽ thường
        /// như trước. Không đụng lô instanced (bao cát, ván) vì chúng không có renderer.
        /// </summary>
        private static void OutOfSrpBatcher(Func<Renderer, bool> filter, bool off)
        {
            var block = new MaterialPropertyBlock();
            foreach (MeshRenderer r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!filter(r)) continue;
                if (off) block.SetColor("_BaseColor", r.sharedMaterial.GetColor("_BaseColor"));
                r.SetPropertyBlock(off ? block : null);
            }
        }

        /// <summary>Renderer feature theo tên (ScreenSpaceAmbientOcclusion, DecalRendererFeature).</summary>
        private static void SetFeature(string feature, bool off)
        {
            foreach (ScriptableRendererFeature f in Resources.FindObjectsOfTypeAll<ScriptableRendererFeature>())
                if (f.name == feature) f.SetActive(!off);
        }

        /// <summary>Đếm MonoBehaviour đang bật theo namespace (để chọn công tắc "ns:&lt;namespace&gt;").</summary>
        public static string Census()
        {
            var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (MonoBehaviour b in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (b == null || !b.enabled) continue;
                string ns = b.GetType().Namespace ?? "(none)";
                counts.TryGetValue(ns, out int n);
                counts[ns] = n + 1;
            }
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, int> kv in counts) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' ');
            return sb.ToString();
        }

        /// <summary>Tắt mọi MonoBehaviour của một namespace (chẩn đoán chi phí CPU theo module). Không đụng namespace của bộ đo.</summary>
        private static void HideNamespace(string ns, bool off)
        {
            if (ns == "TenTides.Game" || ns == "TenTides.Bench") return;
            string key = "ns:" + ns;
            if (!HiddenBehaviours.TryGetValue(key, out List<Behaviour> list)) HiddenBehaviours[key] = list = new List<Behaviour>();
            if (off)
            {
                foreach (MonoBehaviour b in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (b == null || !b.enabled || b.GetType().Namespace != ns) continue;
                    b.enabled = false;
                    list.Add(b);
                }
            }
            else
            {
                for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].enabled = true;
                list.Clear();
            }
        }

        private static bool IsWater(Renderer r)
        {
            Material m = r.sharedMaterial;
            return m != null && m.shader != null && m.shader.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void HideRenderers<T>(string key, bool off, Func<T, bool> filter) where T : Renderer
        {
            if (!HiddenRenderers.TryGetValue(key, out List<Renderer> list)) HiddenRenderers[key] = list = new List<Renderer>();
            if (off)
            {
                foreach (T r in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!r.enabled || (filter != null && !filter(r))) continue;
                    r.enabled = false;
                    list.Add(r);
                }
            }
            else
            {
                for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].enabled = true;
                list.Clear();
            }
        }

        private static void HideBehaviours<T>(string key, bool off, Func<T, bool> filter = null) where T : Behaviour
        {
            if (!HiddenBehaviours.TryGetValue(key, out List<Behaviour> list)) HiddenBehaviours[key] = list = new List<Behaviour>();
            if (off)
            {
                foreach (T b in UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!b.enabled || (filter != null && !filter(b))) continue;
                    b.enabled = false;
                    list.Add(b);
                }
            }
            else
            {
                for (int i = 0; i < list.Count; i++) if (list[i] != null) list[i].enabled = true;
                list.Clear();
            }
        }
    }

    /// <summary>
    /// Camera cố định cho đo hiệu năng và chụp map: ghi đè vị trí camera chính ngay trước khi render (beginCameraRendering) và ở
    /// Update/LateUpdate để các hệ đọc vị trí camera (cỏ, sương, nước) thấy cùng một tầm nhìn. Tắt CinemachineBrain.
    /// </summary>
    // Sau mọi nơi ghi camera (CameraDirector 68) và trước DressInstancing (10000): cỏ, cây, bao cát đọc đúng tư thế này.
    [DefaultExecutionOrder(100)]
    public sealed class SmokeCameraRig : MonoBehaviour
    {
        private Camera _cam;
        private Vector3 _pos;
        private Quaternion _rot;

        public static SmokeCameraRig Install(Camera cam, Vector3 pos, Vector3 lookAt)
        {
            foreach (Behaviour b in cam.GetComponents<Behaviour>())
            {
                if (b != null && b.GetType().Name == "CinemachineBrain") b.enabled = false;
            }
            var rig = cam.gameObject.GetComponent<SmokeCameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<SmokeCameraRig>();
            rig._cam = cam;
            rig._pos = pos;
            rig._rot = Quaternion.LookRotation(lookAt - pos, Vector3.up);
            rig.Apply();
            return rig;
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBegin;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnBegin;
        private void Update() => Apply();
        private void LateUpdate() => Apply();

        private void OnBegin(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _cam) Apply();
        }

        private void Apply()
        {
            if (_cam != null) _cam.transform.SetPositionAndRotation(_pos, _rot);
        }
    }

    /// <summary>Chọn tầm nhìn cố định (đồi cao, bờ nước, sông) theo bản đồ đã nạp.</summary>
    public static class SmokeViews
    {
        /// <summary>"x,y,z,tx,ty,tz" (toạ độ Unity, y tính từ mặt đất): soi một chỗ bất kỳ trong bản build.</summary>
        public static bool TryParse(string name, out Vector3 pos, out Vector3 lookAt)
        {
            pos = lookAt = Vector3.zero;
            name = name ?? "";
            if (name.StartsWith("abs:", StringComparison.Ordinal)) name = name.Substring(4);
            string[] p = name.Split(',');
            if (p.Length != 6) return false;
            var v = new float[6];
            for (int i = 0; i < 6; i++)
            {
                if (!float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i])) return false;
            }
            pos = new Vector3(v[0], v[1], v[2]);
            lookAt = new Vector3(v[3], v[4], v[5]);
            return true;
        }

        /// <summary>
        /// name: hill | shore | river | auto | "x,y,z,tx,ty,tz". Điểm cố định từ EnvShotRunner (Normandy bờ biển/đồi, Frontier sông); map khác tính từ heightmap:
        /// hill = điểm cao nhất nhìn về tâm map, shore = chỗ bờ gần mặt nước nhất nhìn ra nước.
        /// </summary>
        public static bool TryPick(string name, LoadedMap map, out Vector3 pos, out Vector3 lookAt, out string why)
        {
            pos = lookAt = Vector3.zero;
            why = "";
            if (map == null || map.Terrain == null) { why = "chưa có map"; return false; }
            if (TryParse(name, out pos, out lookAt))
            {
                if (name.StartsWith("abs:", StringComparison.Ordinal)) return true; // cao độ tuyệt đối (soi dưới mặt nước)
                pos.y += map.Terrain.SampleHeight(pos) + map.Terrain.GetPosition().y;
                lookAt.y += map.Terrain.SampleHeight(lookAt) + map.Terrain.GetPosition().y;
                return true;
            }
            string id = map.MapId ?? "";
            if (id == "normandy" && name == "shore") { pos = new Vector3(100f, 3.2f, 139f); lookAt = new Vector3(40f, 0.2f, 168f); return true; }
            if (id == "normandy" && name == "hill") { pos = new Vector3(-50f, 44f, -10f); lookAt = new Vector3(10f, 0f, 130f); return true; }
            if (id == "frontier" && name == "river") { pos = new Vector3(-16f, 9f, 118f); lookAt = new Vector3(-4f, -1f, 172f); return true; }

            Terrain t = map.Terrain;
            Vector3 size = t.terrainData.size;
            Vector3 o = t.GetPosition();
            const int n = 64;
            float seaY = map.Meta != null ? map.Meta.seaLevel : 0f;
            float best = float.MinValue;
            Vector3 bestPos = Vector3.zero;
            Vector3 center = new Vector3(o.x + size.x * 0.5f, 0f, o.z + size.z * 0.5f);
            center.y = t.SampleHeight(center) + o.y;
            if (name == "hill" || name == "auto")
            {
                for (int i = 1; i < n; i++)
                {
                    for (int j = 1; j < n; j++)
                    {
                        float x = o.x + size.x * i / n;
                        float z = o.z + size.z * j / n;
                        float h = t.SampleHeight(new Vector3(x, 0f, z)) + o.y;
                        if (h > best) { best = h; bestPos = new Vector3(x, h, z); }
                    }
                }
                pos = bestPos + Vector3.up * 3f;
                lookAt = new Vector3(center.x, Mathf.Min(center.y, pos.y - 8f), center.z);
                return true;
            }

            // shore/river: ô cao hơn mặt nước 0,3–4 m có láng giềng cách 18 m thấp hơn mặt nước, gần tâm map nhất.
            float bestD = float.MaxValue;
            Vector3 bestLook = Vector3.zero;
            Vector2[] dirs = { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1) };
            for (int i = 1; i < n; i++)
            {
                for (int j = 1; j < n; j++)
                {
                    float x = o.x + size.x * i / n;
                    float z = o.z + size.z * j / n;
                    float h = t.SampleHeight(new Vector3(x, 0f, z)) + o.y;
                    if (h < seaY + 0.3f || h > seaY + 4f) continue;
                    foreach (Vector2 d in dirs)
                    {
                        float nx = x + d.x * 18f, nz = z + d.y * 18f;
                        float hn = t.SampleHeight(new Vector3(nx, 0f, nz)) + o.y;
                        if (hn >= seaY - 0.5f) continue;
                        float dist = (new Vector2(x, z) - new Vector2(center.x, center.z)).sqrMagnitude;
                        if (dist < bestD)
                        {
                            bestD = dist;
                            bestPos = new Vector3(x, h + 1.7f, z);
                            bestLook = new Vector3(x + d.x * 60f, seaY - 1f, z + d.y * 60f);
                        }
                        break;
                    }
                }
            }
            if (bestD == float.MaxValue) { why = "map không có bờ nước"; return false; }
            pos = bestPos;
            lookAt = bestLook;
            return true;
        }
    }

    /// <summary>
    /// Tải nặng giả: nhiều xác xe đang cháy (mô hình xe thật + lửa/khói của VehicleModelBuilder) đặt quanh một điểm,
    /// để đo chi phí hạt khói trong suốt chồng nhau. Hoạt hoá mỗi khung bằng <see cref="Tick"/>.
    /// </summary>
    public static class SmokeStress
    {
        private static readonly List<VehicleVisualRefs> Wrecks = new List<VehicleVisualRefs>();
        private static VehicleModelBuilder _builder;

        public static int Count => Wrecks.Count;

        public static void SpawnWrecks(int count, Vector3 center, Vector3 forward, Terrain terrain)
        {
            _builder ??= new VehicleModelBuilder();
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            string[] kinds = { "tank", "jeep", "tank", "jeep" };
            for (int i = 0; i < count; i++)
            {
                float fwd = 14f + (i % 4) * 9f;
                float side = ((i / 4) - 1) * 16f + (i % 2 == 0 ? -4f : 4f);
                Vector3 p = center + forward * fwd + right * side;
                p.y = (terrain != null ? terrain.SampleHeight(p) + terrain.GetPosition().y : center.y);
                VehicleVisualRefs refs = _builder.Build("stress" + i, kinds[i % kinds.Length], i % 2 == 0 ? "blue" : "red", true);
                refs.Root.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, i * 53f, 0f));
                Wrecks.Add(refs);
            }
        }

        public static void SetVisible(bool visible)
        {
            for (int i = 0; i < Wrecks.Count; i++) if (Wrecks[i] != null && Wrecks[i].Root != null) Wrecks[i].Root.SetActive(visible);
        }

        public static void Tick(double nowSec)
        {
            for (int i = 0; i < Wrecks.Count; i++)
            {
                VehicleVisualRefs r = Wrecks[i];
                if (r == null || r.Root == null || !r.Root.activeSelf) continue;
                float size = r.Kind == "tank" ? 1f : 0.7f;
                float top = r.Kind == "tank" ? 2.2f : 1.4f;
                VehicleModelBuilder.AnimateWreckFire(r, true, size, top, nowSec);
            }
        }
    }

    /// <summary>Quét vật liệu hồng (shader lỗi / thiếu trong bản build) và đếm điểm ảnh magenta của ảnh chụp.</summary>
    public static class SmokePink
    {
        /// <summary>Đếm renderer có vật liệu hỏng. Trả về dòng tóm tắt; mẫu đầu tiên (tối đa 12) ghi vào samples.</summary>
        public static int Scan(List<string> samples, out int total, out int nullMat)
        {
            int bad = 0;
            total = 0;
            nullMat = 0;
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                total++;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    string reason = null;
                    if (m == null) { nullMat++; if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue; reason = "null"; }
                    else if (m.shader == null) reason = "shader=null";
                    else if (!m.shader.isSupported) reason = "unsupported:" + m.shader.name;
                    else if (IsErrorShader(m.shader.name)) reason = "error:" + m.shader.name;
                    if (reason == null) continue;
                    bad++;
                    if (samples != null && samples.Count < 12) samples.Add($"{Path(r.transform)} [{(m != null ? m.name : "-")}] {reason}");
                }
            }
            foreach (DecalProjector d in UnityEngine.Object.FindObjectsByType<DecalProjector>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                total++;
                if (d.material != null && d.material.shader != null && d.material.shader.isSupported && !IsErrorShader(d.material.shader.name)) continue;
                bad++;
                if (samples != null && samples.Count < 12) samples.Add($"{Path(d.transform)} decal {(d.material != null ? d.material.name : "null")}");
            }
            return bad;
        }

        private static bool IsErrorShader(string name)
        {
            return name.IndexOf("InternalError", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("FallbackError", StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("InternalErrorShader", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string Path(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (int i = 0; i < 4 && t.parent != null; i++) { t = t.parent; sb.Insert(0, t.name + "/"); }
            return sb.ToString();
        }

        /// <summary>Tỉ lệ điểm ảnh gần magenta thuần (shader lỗi của URP vẽ ra màu này): r,b &gt; 0,7 và g &lt; 0,3.</summary>
        public static float MagentaFraction(Texture2D tex)
        {
            if (tex == null) return 0f;
            Color32[] px = tex.GetPixels32();
            if (px.Length == 0) return 0f;
            int hit = 0;
            for (int i = 0; i < px.Length; i++)
            {
                Color32 c = px[i];
                if (c.r > 178 && c.b > 178 && c.g < 77) hit++;
            }
            return hit / (float)px.Length;
        }
    }
}
