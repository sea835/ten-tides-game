using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace TenTides.Map
{
    /// <summary>
    /// Bàn mẫu quad không đi đúng đường vẽ của hạt, vệt đạn, vật instancing và decal DBuffer, nên chương trình GPU của chúng bị tạo giữa trận
    /// (khựng 200–460 ms). Phần này vẽ thật mỗi loại một mẫu trước camera tạm: bản sao hệ hạt / vệt của pool, lưới đang ẩn trong pool
    /// (cả RenderMeshInstanced) và một DecalProjector cho mỗi vật liệu decal.
    /// </summary>
    public static partial class MapPrewarm
    {
        public sealed class DrawStage
        {
            public GameObject Root;
            public int Particles, Lines, Meshes, Instanced, Decals;
            public int Total => Particles + Lines + Meshes + Instanced + Decals;
            private readonly List<(Mesh mesh, Material mat, Transform at)> _instanced = new List<(Mesh, Material, Transform)>();
            private readonly Matrix4x4[] _one = new Matrix4x4[1];

            /// <summary>Gửi các lượt RenderMeshInstanced cho camera tạm; gọi mỗi khung ngay trước cam.Render().</summary>
            public void Submit(Camera cam)
            {
                foreach (var (mesh, mat, at) in _instanced)
                {
                    var rp = new RenderParams(mat) { camera = cam, shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
                    _one[0] = at.localToWorldMatrix;
                    Graphics.RenderMeshInstanced(rp, mesh, 0, _one, 1);
                }
            }

            /// <summary>Gom mẫu từ mọi pool đang có trong cảnh, đặt làm con của <paramref name="camera"/> cách 3 m.</summary>
            public static DrawStage Build(Transform camera)
            {
                var s = new DrawStage { Root = new GameObject("MapPrewarmDraws") };
                Transform root = s.Root.transform;
                var seen = new HashSet<(Material, int, Mesh)>();

                // Thu danh sách trước khi nhân bản để không nhặt lại chính bản sao.
                ParticleSystem[] systems = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                LineRenderer[] lines = Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                MeshRenderer[] meshes = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                DecalProjector[] decals = Object.FindObjectsByType<DecalProjector>(FindObjectsInactive.Include, FindObjectsSortMode.None);

                foreach (ParticleSystem ps in systems)
                {
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    if (r == null || r.sharedMaterial == null || HasScripts(ps.gameObject)) continue;
                    if (!seen.Add((r.sharedMaterial, (int)r.renderMode, r.renderMode == ParticleSystemRenderMode.Mesh ? r.mesh : null))) continue;
                    ParticleSystem c = Clone(ps, root);
                    ParticleSystem.MainModule main = c.main;
                    main.simulationSpace = ParticleSystemSimulationSpace.Local; // đi theo camera khi quét 4 hướng
                    c.GetComponent<ParticleSystemRenderer>().enabled = true;
                    c.Play();
                    c.Emit(new ParticleSystem.EmitParams { position = Vector3.zero, velocity = Vector3.up * 0.01f, startLifetime = 30f }, 2);
                    s.Particles++;
                }

                foreach (LineRenderer line in lines)
                {
                    if (line.sharedMaterial == null || HasScripts(line.gameObject) || !seen.Add((line.sharedMaterial, -1, null))) continue;
                    LineRenderer c = Clone(line, root);
                    c.useWorldSpace = false;
                    c.positionCount = 2;
                    c.SetPosition(0, new Vector3(-0.3f, 0f, 0f));
                    c.SetPosition(1, new Vector3(0.3f, 0f, 0f));
                    c.enabled = true;
                    s.Lines++;
                }

                // Lưới đang hiện thì các lượt quét đã vẽ; chỉ cần lưới ẩn (vỏ đạn, chớp nòng, mảnh vỡ… trong pool).
                foreach (MeshRenderer mr in meshes)
                {
                    if (mr.gameObject.activeInHierarchy && mr.enabled) continue;
                    var filter = mr.GetComponent<MeshFilter>();
                    Mesh mesh = filter != null ? filter.sharedMesh : null;
                    Material mat = mr.sharedMaterial;
                    if (mesh == null || mesh.vertexCount == 0 || mat == null || !seen.Add((mat, -2, null))) continue;
                    var go = new GameObject("prewarm_" + mat.name);
                    go.transform.SetParent(root, false);
                    Vector3 e = mesh.bounds.extents;
                    float scale = 0.2f / Mathf.Max(0.01f, Mathf.Max(e.x, Mathf.Max(e.y, e.z)));
                    go.transform.localScale = Vector3.one * scale;
                    go.transform.localPosition = -mesh.bounds.center * scale;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var copy = go.AddComponent<MeshRenderer>();
                    copy.sharedMaterials = mr.sharedMaterials;
                    copy.shadowCastingMode = mr.shadowCastingMode;
                    s.Meshes++;
                    if (mat.enableInstancing)
                    {
                        s._instanced.Add((mesh, mat, go.transform));
                        s.Instanced++;
                    }
                }

                foreach (DecalProjector d in decals)
                {
                    if (d.material == null || !seen.Add((d.material, -3, null))) continue;
                    var go = new GameObject("prewarmDecal_" + d.material.name);
                    go.transform.SetParent(root, false);
                    var p = go.AddComponent<DecalProjector>();
                    p.material = d.material;
                    p.pivot = Vector3.zero;
                    p.size = new Vector3(0.6f, 0.6f, 1f);
                    s.Decals++;
                }

                root.SetParent(camera, false);
                root.localPosition = new Vector3(0f, 0f, 3f);
                return s;
            }

            // Bản sao kéo theo script sẽ chạy Awake của hệ thật: bỏ qua các đối tượng đó.
            private static bool HasScripts(GameObject go) => go.GetComponentsInChildren<MonoBehaviour>(true).Length > 0;

            private static T Clone<T>(T source, Transform parent) where T : Component
            {
                T c = Object.Instantiate(source, parent);
                c.gameObject.SetActive(true);
                // Layer viewmodel bị camera tạm loại; layer không đổi biến thể shader.
                foreach (Transform t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;
                c.transform.localPosition = Vector3.zero;
                c.transform.localRotation = Quaternion.identity;
                c.transform.localScale = Vector3.one;
                return c;
            }
        }
    }
}
