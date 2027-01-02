using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TenTides.Tests.EditMode
{
    /// <summary>
    /// Khói che mắt là luật chơi: TenTides/Fx/SmokeLit phải che đúng bằng URP Particles/Lit mà nó thay (cùng vật liệu, cùng hạt).
    /// Đo bằng cách vẽ một tấm khói lên nền đen rồi nền trắng: độ che = 1 − (trắng − đen).
    /// </summary>
    public sealed class SmokeCoverageTests
    {
        private static readonly string[] Materials =
        {
            "Assets/Materials/Fx/Resources/CombatFx/Mat_Cfx_SmokeLit.mat",
            "Assets/Materials/Fx/Resources/Mat_Fx_SmokeLit.mat",
            "Assets/Materials/Fx/Mat_Fx_Smoke.mat",
        };

        [Test]
        public void CheapSmokeShader_CoversAsMuchAsUrpParticlesLit()
        {
            foreach (string path in Materials)
                foreach (float alpha in new[] { 0.05f, 0.88f })
                    foreach (float distance in new[] { 1.5f, 6f })
                    {
                        (float old, float now) = Measure(path, alpha, distance);
                        Assert.AreEqual(old, now, 0.005f, $"{path} alpha={alpha} d={distance}");
                        Assert.Greater(old, 0f, "phép đo phải thấy tấm khói");
                    }
        }

        private static (float old, float now) Measure(string path, float alpha, float distance)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            var old = new Material(mat) { shader = Shader.Find("Universal Render Pipeline/Particles/Lit") };
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            var mesh = new Mesh
            {
                vertices = new[] { new Vector3(-9, -9), new Vector3(-9, 9), new Vector3(9, 9), new Vector3(9, -9) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            var n = -Vector3.forward;
            mesh.normals = new[] { n, n, n, n };
            var t = new Vector4(1, 0, 0, -1);
            mesh.tangents = new[] { t, t, t, t };
            var c = new Color(1, 1, 1, alpha);
            mesh.colors = new[] { c, c, c, c };
            // Một ô của atlas 4×4, uv2 trùng uv.
            mesh.SetUVs(0, new[] { new Vector4(0, 0, 0, 0), new Vector4(0, .25f, 0, .25f), new Vector4(.25f, .25f, .25f, .25f), new Vector4(.25f, 0, .25f, 0) });
            mesh.SetUVs(1, new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero });
            var quad = new GameObject("smoke", typeof(MeshFilter), typeof(MeshRenderer)) { layer = 31 };
            quad.transform.position = new Vector3(0f, 5000f, distance);
            quad.GetComponent<MeshFilter>().sharedMesh = mesh;
            var cam = new GameObject("cam").AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 5000f, 0f);
            cam.cullingMask = 1 << 31;
            cam.clearFlags = CameraClearFlags.SolidColor;
            var rt = new RenderTexture(64, 64, 24, RenderTextureFormat.ARGBHalf);
            var read = new Texture2D(64, 64, TextureFormat.RGBAHalf, false, true);
            cam.targetTexture = rt;

            float Cover(Material m)
            {
                quad.GetComponent<MeshRenderer>().sharedMaterial = m;
                float Mean(Color background)
                {
                    cam.backgroundColor = background;
                    cam.Render();
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                    float sum = 0f;
                    foreach (Color p in read.GetPixels()) sum += p.r;
                    return sum / (64 * 64);
                }
                return 1f - (Mean(Color.white) - Mean(Color.black));
            }

            try { Cover(old); Cover(mat); return (Cover(old), Cover(mat)); } // lượt đầu bỏ: biến thể mới biên dịch vẽ chưa đúng
            finally
            {
                RenderTexture.active = null;
                cam.targetTexture = null;
                ShaderUtil.allowAsyncCompilation = async;
                foreach (Object o in new Object[] { quad, cam.gameObject, mesh, old, rt, read }) Object.DestroyImmediate(o);
            }
        }

        /// <summary>In số đo ra log (chạy tay qua -executeMethod).</summary>
        public static void Dump()
        {
            foreach (string path in Materials)
                foreach (float alpha in new[] { 0.05f, 0.88f })
                    foreach (float distance in new[] { 1.5f, 6f })
                    {
                        (float old, float now) = Measure(path, alpha, distance);
                        Debug.Log($"[coverage] {System.IO.Path.GetFileNameWithoutExtension(path)} a={alpha} d={distance} urp={old:F4} new={now:F4}");
                    }
            EditorApplication.Exit(0);
        }
    }
}
