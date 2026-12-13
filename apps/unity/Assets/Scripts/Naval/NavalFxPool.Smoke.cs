using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.NavalView
{
    /// <summary>
    /// Khói tàu cháy / thân tàu hỏng (B-VIS-10): trước đây là các khối cầu unlit mép cứng. Giờ mỗi cụm khói vẫn là một
    /// Transform (giữ nguyên logic vị trí, cỡ, nhịp) nhưng hình vẽ là một hệ hạt billboard dùng Mat_Fx_SmokeLit
    /// (flipbook 4×4 mép mềm, soft particles, lit) nạp bằng SetParticles. Số hạt tối đa = MaxFires + MaxHullPlumes × PuffsPerPlume = 64.
    /// Thiếu asset khói (chưa sinh) thì giữ khối cầu cũ.
    /// </summary>
    public sealed partial class NavalFxPool
    {
        /// <summary>Tên Resources của khói lit dùng chung.</summary>
        public const string SmokeResourceName = "Mat_Fx_SmokeLit";
        public const int MaxSmokeParticles = MaxFires + MaxHullPlumes * PuffsPerPlume;
        /// <summary>Đường kính khối cầu cũ → cạnh quad billboard (hình khói chiếm khoảng 0,7 quad).</summary>
        public const float SmokeQuadScale = 1.5f;

        private ParticleSystem _smokePs;
        private ParticleSystem.Particle[] _smokeParticles;

        public ParticleSystem SmokeParticleSystem => _smokePs;
        public Material SmokeMaterial => _smokePs != null ? _smokePs.GetComponent<ParticleSystemRenderer>().sharedMaterial : null;

        private void BuildSmokeBillboards(Transform parent)
        {
            Material smoke = Resources.Load<Material>(SmokeResourceName);
            if (smoke == null) return;

            var go = new GameObject("Pool_NavalSmokeBillboards");
            go.transform.SetParent(parent.parent != null ? parent.parent : parent, false);
            _smokePs = go.AddComponent<ParticleSystem>();
            _smokePs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _smokeParticles = new ParticleSystem.Particle[MaxSmokeParticles];

            var main = _smokePs.main;
            main.loop = true;
            main.playOnAwake = false;
            main.maxParticles = MaxSmokeParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var em = _smokePs.emission;
            em.enabled = false;
            var shape = _smokePs.shape;
            shape.enabled = false;

            // Khung flipbook cố định theo randomSeed của hạt (frameOverTime = 0).
            var tsa = _smokePs.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 15f);
            tsa.cycleCount = 1;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = smoke;
            psr.sortMode = ParticleSystemSortMode.Distance;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = true;
            psr.maxParticleSize = 1f; // tối đa bằng màn hình (trước 4 = gấp 4 lần màn hình, phủ trắng khi sát camera); phần sát camera mờ dần bằng _CameraFading
            psr.minParticleSize = 0f;
            psr.alignment = ParticleSystemRenderSpace.View;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Tangent,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            });
            _smokePs.Play(true);

            // Ẩn khối cầu cũ, giữ Transform làm nguồn vị trí/cỡ.
            for (int i = 0; i < MaxFires; i++)
            {
                if (_fires[i].Smoke != null && _fires[i].Smoke.TryGetComponent(out MeshRenderer mr)) mr.enabled = false;
            }
            for (int i = 0; i < MaxHullPlumes; i++)
            {
                if (_plumes[i].PuffRenderers == null) continue;
                for (int k = 0; k < _plumes[i].PuffRenderers.Length; k++) _plumes[i].PuffRenderers[k].enabled = false;
            }
        }

        private void UpdateSmokeBillboards()
        {
            if (_smokePs == null) return;
            int n = 0;
            for (int i = 0; i < MaxFires && n < MaxSmokeParticles; i++)
            {
                if (!_fires[i].Active || _fires[i].Smoke == null) continue;
                Transform t = _fires[i].Smoke;
                Put(n++, t.position, t.lossyScale.x, new Color(0.14f, 0.13f, 0.12f, 0.68f), (uint)(i * 7919 + 13), _fires[i].Seed * 20f);
            }
            for (int i = 0; i < MaxHullPlumes; i++)
            {
                if (!_plumes[i].Active) continue;
                Color c = _plumes[i].Tier == 2 ? new Color(0.14f, 0.13f, 0.12f, 0.72f) : new Color(0.85f, 0.86f, 0.87f, 0.55f);
                for (int k = 0; k < PuffsPerPlume && n < MaxSmokeParticles; k++)
                {
                    Transform t = _plumes[i].Puffs[k];
                    float s = t.lossyScale.x;
                    Color pc = c;
                    pc.a *= Mathf.Clamp01(s * 2f); // cuối đời (cỡ → 0) mờ hẳn thay vì co đột ngột
                    Put(n++, t.position, s, pc, (uint)(i * 104729 + k * 7919 + 101), k * 63f + i * 17f);
                }
            }
            _smokePs.SetParticles(_smokeParticles, n);
        }

        private void Put(int idx, Vector3 pos, float diameter, Color color, uint seed, float rot)
        {
            ref ParticleSystem.Particle p = ref _smokeParticles[idx];
            p.position = pos;
            p.velocity = Vector3.zero;
            p.startSize = Mathf.Max(0.01f, diameter) * SmokeQuadScale;
            p.startColor = color;
            p.rotation = rot;
            p.randomSeed = seed;
            p.startLifetime = 1000f; // tự dựng lại mỗi khung, hệ hạt không được tự làm chết hạt
            p.remainingLifetime = 1000f;
        }
    }
}
