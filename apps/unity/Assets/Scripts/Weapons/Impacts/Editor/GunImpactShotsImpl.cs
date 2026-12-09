using System;
using System.Collections.Generic;
using System.IO;
using TenTides.Core;
using TenTides.Core.Combat;
using TenTides.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TenTides.Weapons.Impacts.EditorTools
{
    /// <summary>
    /// Ảnh kiểm B-GUN-2 (Edit mode, camera tạm): vách gỗ 0,25 m bị bắn xuyên (lỗ vào mặt trước, lỗ ra + bụi mảnh phía sau)
    /// so với tường bê tông (chỉ lỗ mặt trước, sau tường sạch). Dò xuyên bằng đúng luật server (ImpactBallistics).
    /// Chạy: unity_exec.sh &lt;worktree&gt; TenTides.EditorTools.Shots.GunImpactShots.All (TT_SHOT_DIR = thư mục ảnh).
    /// </summary>
    public static class GunImpactShotsImpl
    {
        private const int W = 1280;
        private const int H = 800;

        public static string ShotDir()
        {
            string dir = Environment.GetEnvironmentVariable("TT_SHOT_DIR");
            if (string.IsNullOrEmpty(dir)) dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/GunImpactShots"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void All()
        {
            bool async = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                Wall("wood", BoxMat.Wood, "Assets/Materials/Surfaces/wood.mat", Caliber.Rifle, 880);
                Wall("concrete", BoxMat.Concrete, "Assets/Materials/Surfaces/concrete.mat", Caliber.Rifle, 880);
                Wall("brick_762", BoxMat.Brick, "Assets/Materials/Surfaces/brick.mat", Caliber.Heavy, 715);
                Debug.Log($"[GunImpactShots] BulletTime(900, 300) = {BulletPhysics.BulletTime(900, 300):F4} s (không cản {300.0 / 900:F4} s) → {ShotDir()}");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async;
            }
        }

        private static void Wall(string name, BoxMat mat, string matPath, Caliber cal, double velocity)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var created = new List<Object>();
            MakeSun(created);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.22f, 0.2f);
            RenderSettings.fog = false;
            DynamicGI.UpdateEnvironment();

            const float wallZ = 20f;
            const float thick = 0.25f;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(wall);
            wall.transform.position = new Vector3(0f, 1.5f, wallZ);
            wall.transform.localScale = new Vector3(6f, 3f, thick);
            wall.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            created.Add(ground);
            ground.transform.position = new Vector3(0f, -0.05f, wallZ);
            ground.transform.localScale = new Vector3(30f, 0.1f, 30f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Surfaces/concrete_top.mat");

            var index = Boxes.BuildIndex(new List<BattleBox>
            {
                new BattleBox { X = 0, Y = 1.5, Z = wallZ, W = 6, H = 3, D = thick, Mat = mat, Solid = true, Part = BoxPart.Wall },
            });

            var fxGo = new GameObject("GunImpactFx");
            created.Add(fxGo);
            var fx = fxGo.AddComponent<WeaponFxPool>();
            fx.Initialize(AssetDatabase.LoadAssetAtPath<WeaponDatabase>("Assets/Prefabs/Weapons/WeaponDatabase.asset"));
            var player = new ImpactPlayer(fx, null);
            var queue = new ImpactQueue();
            var planner = new ImpactPlanner(queue, player);

            var o = new V3(0, 1.5, 0);
            var rng = new System.Random(11);
            int pens = 0;
            for (int i = 0; i < 9; i++)
            {
                // Chùm 9 phát quanh tâm vách (lệch tới ±1,2 m ngang, ±0,7 m dọc).
                var target = new V3(-1.2 + 0.3 * i + (rng.NextDouble() - 0.5) * 0.2, 1.5 + (rng.NextDouble() - 0.5) * 1.4, wallZ);
                ImpactBallistics.SolveRay(o, target, velocity, null, out V3 d, out double _);
                int n = planner.PlanPenetrations(index, o, d, velocity, null, 600, 120, cal, 0, Vector3.zero, 0.12f, sound: false);
                pens += n;
                if (n == 0)
                {
                    RayHit hit = Boxes.RaycastBoxesHit(index, o, d, 120, true);
                    V3 p = new V3(o.X + d.X * hit.T, o.Y + d.Y * hit.T, o.Z + d.Z * hit.T);
                    DecalKind kind = ImpactPlanner.DecalForMat(mat);
                    planner.PlanSurface(0, velocity, null, hit.T, ImpactBallistics.ToUnity(p),
                        ImpactBallistics.ToUnity(Ballistics.BoxNormalAt(index, hit.I, p)), ImpactBallistics.ToUnity(d), 0.12f, kind,
                        WeaponFxPool.SurfaceForDecal(kind), Vector3.zero, false);
                }
            }
            queue.Drain(1e9, player);
            // Cho hạt bay ra một chút để thấy hướng phụt.
            foreach (ParticleSystem ps in fxGo.GetComponentsInChildren<ParticleSystem>(true))
                ps.Simulate(0.07f, false, false, false);

            Save(MakeCamera(created, new Vector3(0.4f, 1.55f, wallZ - 2.6f), new Vector3(0f, 1.5f, wallZ)), $"gunimpact_{name}_front.png");
            Save(MakeCamera(created, new Vector3(-0.6f, 1.6f, wallZ + 2.6f), new Vector3(0f, 1.5f, wallZ)), $"gunimpact_{name}_back.png");
            Debug.Log($"[GunImpactShots] {name}: {pens} lần xuyên, decal {fx.ActiveDecalCount}, entry {player.CountOf(ImpactKind.Entry)}, exit {player.CountOf(ImpactKind.Exit)}, surface {player.CountOf(ImpactKind.Surface)}");

            for (int i = created.Count - 1; i >= 0; i--)
                if (created[i] != null) Object.DestroyImmediate(created[i]);
        }

        private static void MakeSun(List<Object> created)
        {
            var go = new GameObject("GunImpactSun");
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.25f;
            l.color = new Color(1f, 0.95f, 0.86f);
            l.shadows = LightShadows.Soft;
            go.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            created.Add(go);
        }

        private static Camera MakeCamera(List<Object> created, Vector3 pos, Vector3 look)
        {
            var go = new GameObject("GunImpactCam");
            created.Add(go);
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(look);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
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
