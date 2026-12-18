using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.WreckSmoke
{
    /// <summary>
    /// Dựng ParticleSystem phát bằng Emit (không emission, không shape), mô phỏng toạ độ thế giới — dùng chung cho nổ, xác cháy.
    /// Mọi cấu hình đặt một lần lúc dựng; lúc chạy chỉ Emit(EmitParams) nên không cấp phát.
    /// </summary>
    public static class CombatFxBuild
    {
        public const float DefaultMaxScreenSize = 1f;

        public sealed class Spec
        {
            public string Name;
            public Material Mat;
            public int Max;
            public ParticleSystemRenderMode Mode = ParticleSystemRenderMode.Billboard;
            public float Gravity;
            public float Drag;
            public AnimationCurve Size;
            public Gradient Color;
            public int TilesX = 1;
            public int TilesY = 1;
            public bool AnimateTiles;
            public float LengthScale = 1f;
            public float VelocityScale;
            public Mesh Mesh;
            public float SpinDeg;
            public bool Lit;
            public bool Sort = true;
            public int Layer = -1;
            /// <summary>
            /// Trần cỡ hạt theo tỉ lệ khung nhìn (ParticleSystemRenderer.maxParticleSize, 1 = bằng cả màn hình). Trước là 4 (gấp bốn lần màn hình) nên
            /// hạt sát camera phủ kín; 1 vẫn đủ cho khói to ở xa vì phần sát camera đã được mờ dần theo khoảng cách (Mat_Cfx_SmokeLit).
            /// </summary>
            public float MaxScreenSize = DefaultMaxScreenSize;
        }

        public static ParticleSystem Make(Transform parent, Spec s)
        {
            var go = new GameObject(s.Name);
            go.transform.SetParent(parent, false);
            if (s.Layer >= 0) go.layer = s.Layer;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = s.Max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = s.Gravity;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.startRotation3D = s.Mode == ParticleSystemRenderMode.Mesh;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            if (s.Drag > 0f)
            {
                var lv = ps.limitVelocityOverLifetime;
                lv.enabled = true;
                lv.limit = 200f;
                lv.drag = s.Drag;
                lv.multiplyDragByParticleSize = false;
                lv.multiplyDragByParticleVelocity = false;
            }

            if (s.Size != null)
            {
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, s.Size);
            }

            if (s.Color != null)
            {
                var col = ps.colorOverLifetime;
                col.enabled = true;
                col.color = s.Color;
            }

            if (s.SpinDeg > 0f)
            {
                var rol = ps.rotationOverLifetime;
                rol.enabled = true;
                if (s.Mode == ParticleSystemRenderMode.Mesh)
                {
                    rol.separateAxes = true;
                    float r = s.SpinDeg * Mathf.Deg2Rad;
                    rol.x = new ParticleSystem.MinMaxCurve(-r, r);
                    rol.y = new ParticleSystem.MinMaxCurve(-r, r);
                    rol.z = new ParticleSystem.MinMaxCurve(-r, r);
                }
                else
                {
                    rol.z = new ParticleSystem.MinMaxCurve(-s.SpinDeg * Mathf.Deg2Rad, s.SpinDeg * Mathf.Deg2Rad);
                }
            }

            if (s.TilesX * s.TilesY > 1)
            {
                var tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                tsa.mode = ParticleSystemAnimationMode.Grid;
                tsa.numTilesX = s.TilesX;
                tsa.numTilesY = s.TilesY;
                tsa.animation = ParticleSystemAnimationType.WholeSheet;
                if (s.AnimateTiles)
                {
                    tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
                    tsa.startFrame = new ParticleSystem.MinMaxCurve(0f);
                }
                else
                {
                    tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                    tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, s.TilesX * s.TilesY - 0.01f);
                }

                tsa.cycleCount = 1;
            }

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = s.Mode;
            psr.sharedMaterial = s.Mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = s.Lit;
            psr.sortMode = s.Sort ? ParticleSystemSortMode.Distance : ParticleSystemSortMode.None;
            psr.maxParticleSize = s.MaxScreenSize;
            psr.minParticleSize = 0f;
            if (s.Mode == ParticleSystemRenderMode.Stretch)
            {
                psr.lengthScale = s.LengthScale;
                psr.velocityScale = s.VelocityScale;
                psr.cameraVelocityScale = 0f;
            }

            if (s.Mode == ParticleSystemRenderMode.Mesh)
            {
                psr.mesh = s.Mesh;
                psr.enableGPUInstancing = true;
                psr.alignment = ParticleSystemRenderSpace.World;
            }

            var streams = new List<ParticleSystemVertexStream> { ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Normal };
            if (s.Lit) streams.Add(ParticleSystemVertexStream.Tangent);
            streams.Add(ParticleSystemVertexStream.Color);
            streams.Add(ParticleSystemVertexStream.UV);
            if (s.AnimateTiles)
            {
                streams.Add(ParticleSystemVertexStream.UV2);
                streams.Add(ParticleSystemVertexStream.AnimBlend);
            }

            // Mesh + GPU instancing: URP đọc bố cục instance có AnimFrame; luồng tùy chỉnh làm lệch dữ liệu (NaN, dải đen).
            if (s.Mode != ParticleSystemRenderMode.Mesh) psr.SetActiveVertexStreams(streams);
            ps.Play(false);
            return ps;
        }

        public static AnimationCurve Curve(params float[] tv)
        {
            var keys = new Keyframe[tv.Length / 2];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(tv[i * 2], tv[i * 2 + 1]);
            var c = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; i++) c.SmoothTangents(i, 0f);
            return c;
        }

        /// <summary>Gradient: màu (r,g,b,t)… và alpha (a,t)….</summary>
        public static Gradient Grad(Color[] colors, float[] colorTimes, float[] alphas, float[] alphaTimes)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[colors.Length];
            for (int i = 0; i < ck.Length; i++) ck[i] = new GradientColorKey(colors[i], colorTimes[i]);
            var ak = new GradientAlphaKey[alphas.Length];
            for (int i = 0; i < ak.Length; i++) ak[i] = new GradientAlphaKey(alphas[i], alphaTimes[i]);
            g.SetKeys(ck, ak);
            return g;
        }

        public static Gradient Fade(params float[] alphaThenTime)
        {
            var a = new float[alphaThenTime.Length / 2];
            var t = new float[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                a[i] = alphaThenTime[i * 2];
                t[i] = alphaThenTime[i * 2 + 1];
            }

            return Grad(new[] { UnityEngine.Color.white, UnityEngine.Color.white }, new[] { 0f, 1f }, a, t);
        }
    }
}
