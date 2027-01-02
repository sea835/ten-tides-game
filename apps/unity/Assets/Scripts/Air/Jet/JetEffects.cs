using System.Collections.Generic;
using TenTides.Settings;
using TenTides.WreckSmoke;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.AirView
{
    /// <summary>
    /// Hiệu ứng máy bay phản lực dùng pool cố định, 0 cấp phát và 0 tạo vật liệu mỗi khung:
    /// - Lửa ống xả theo ga &amp; đốt tăng lực (lõi HDR thấy rõ ban ngày).
    /// - Vệt khói đầu cánh khi lượn gắt.
    /// - Khói đen từ động cơ khi máu &lt; 40%.
    /// Khi đỗ (không ga, không lượn, máu đủ) mọi renderer hiệu ứng tắt để tổng draw call thân gộp giữ ≤ 3.
    /// </summary>
    public sealed class JetEffects
    {
        public const float DamageSmokeThreshold = 0.40f;
        public const float HardTurnInputThreshold = 0.45f;
        public const float MinTrailSpeedMps = 30f;

        private const int DamageSmokePoolCapacity = 192;

        private readonly GameObject _afterburnerRoot;
        private readonly Transform _outerPlume;
        private readonly Transform _innerCore;
        private readonly Renderer _outerRenderer;
        private readonly Renderer _coreRenderer;

        private readonly ParticleSystem _damageSmokePs;
        private readonly ParticleSystemRenderer _damageSmokeRenderer;

        private readonly MaterialPropertyBlock _mpb = new MaterialPropertyBlock();
        private ParticleSystem.EmitParams _emitParams;

        private float _flickerPhase;
        private float _damageSmokeAcc;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public bool AfterburnerVisible => _afterburnerRoot != null && _afterburnerRoot.activeSelf;
        public bool WingTrailEmitting { get; private set; }
        public bool DamageSmokeEmitting { get; private set; }
        public TrailRenderer LeftTrail { get; }
        public TrailRenderer RightTrail { get; }
        public int DamageSmokeParticleCount => _damageSmokePs != null ? _damageSmokePs.particleCount : 0;

        private JetEffects(
            GameObject afterburnerRoot,
            Transform outerPlume,
            Transform innerCore,
            Renderer outerRenderer,
            Renderer coreRenderer,
            TrailRenderer leftTrail,
            TrailRenderer rightTrail,
            ParticleSystem damageSmokePs,
            ParticleSystemRenderer damageSmokeRenderer)
        {
            _afterburnerRoot = afterburnerRoot;
            _outerPlume = outerPlume;
            _innerCore = innerCore;
            _outerRenderer = outerRenderer;
            _coreRenderer = coreRenderer;
            LeftTrail = leftTrail;
            RightTrail = rightTrail;
            _damageSmokePs = damageSmokePs;
            _damageSmokeRenderer = damageSmokeRenderer;
        }

        public static JetEffects Build(Transform parent, JetMeshes meshes, Shader unlitShader, List<Object> owned)
        {
            var fxRoot = new GameObject("JetEffects").transform;
            fxRoot.SetParent(parent, false);

            // 1. Cụm lửa ống xả (ẩn khi đỗ).
            var abRoot = new GameObject("AfterburnerPlume");
            abRoot.transform.SetParent(fxRoot, false);
            abRoot.transform.localPosition = new Vector3(0f, 0f, -7.42f);

            // Sprites/Default có sẵn trong bản build (ShaderLibrary), trộn alpha, hai mặt, không cần keyword.
            Shader sprite = ShaderLibrary.Find("Sprites/Default") ?? unlitShader;
            Material outerMat = CreateSpriteMaterial(sprite, "Jet_FlameOuter", BuildFlameTexture(core: false, owned), owned);
            Material coreMat = CreateSpriteMaterial(sprite, "Jet_FlameCore", BuildFlameTexture(core: true, owned), owned);

            var outerGo = new GameObject("OuterPlume");
            Renderer outerR = AddFlame(outerGo, abRoot.transform, meshes.AfterburnerCone, outerMat, 0);
            var coreGo = new GameObject("InnerCore");
            Renderer coreR = AddFlame(coreGo, abRoot.transform, meshes.AfterburnerCore, coreMat, 1);

            abRoot.SetActive(false);

            var trailTex = BuildTrailTexture(owned);
            Material trailMat = CreateSpriteMaterial(sprite, "Jet_WingTrail", trailTex, owned);
            TrailRenderer leftTrail = CreateTrail("Jet_WingTrailL", fxRoot, new Vector3(-4.72f, -0.05f, -2.60f), trailMat);
            TrailRenderer rightTrail = CreateTrail("Jet_WingTrailR", fxRoot, new Vector3(4.72f, -0.05f, -2.60f), trailMat);

            // 2. Pool hạt vệt khói đầu cánh & khói đen động cơ.
            Material smokeMat = CombatFxAssets.Mat(CombatFxAssets.SmokeLit);
            bool hasFlipbook = smokeMat != null;
            if (smokeMat == null)
            {
                Shader pShader = ShaderLibrary.ResolveParticlesUnlit();
                smokeMat = new Material(pShader) { name = "Jet_SmokeFallback", enableInstancing = true };
                if (smokeMat.HasProperty("_Surface")) smokeMat.SetFloat("_Surface", 1f);
                smokeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                smokeMat.renderQueue = (int)RenderQueue.Transparent;
                owned.Add(smokeMat);
            }

            ParticleSystem damageSmokePs = CreatePooledSmokePs(
                "Jet_DamageSmoke",
                fxRoot,
                smokeMat,
                DamageSmokePoolCapacity,
                hasFlipbook,
                growEndScale: 2.5f,
                out ParticleSystemRenderer damageSmokeR);

            return new JetEffects(abRoot, outerGo.transform, coreGo.transform, outerR, coreR, leftTrail, rightTrail, damageSmokePs, damageSmokeR);
        }

        public void Apply(Transform jetRoot, in JetPose p, float dt)
        {
            float safeDt = Mathf.Max(0f, dt);
            _flickerPhase += safeDt * 38f;
            bool alive = p.Health > 0f;

            ApplyAfterburner(in p, alive);
            ApplyWingtipTrails(in p, alive);
            ApplyDamageSmoke(jetRoot, in p, safeDt);

            if (!Application.isPlaying && safeDt > 0f)
            {
                if (_damageSmokePs != null && _damageSmokePs.particleCount > 0) _damageSmokePs.Simulate(safeDt, false, false);
            }
        }

        private void ApplyAfterburner(in JetPose p, bool alive)
        {
            float thr = Mathf.Clamp01(p.Throttle);
            bool show = alive && (thr > 0.05f || p.Afterburner);
            if (_afterburnerRoot == null) return;
            if (_afterburnerRoot.activeSelf != show) _afterburnerRoot.SetActive(show);
            if (!show) return;

            float flick = 0.94f + 0.05f * Mathf.Sin(_flickerPhase) + 0.03f * Mathf.Cos(_flickerPhase * 2.3f);
            float length = p.Afterburner ? flick : Mathf.Lerp(0.08f, 0.22f, thr) * flick;
            float radius = p.Afterburner ? 1f : Mathf.Lerp(0.55f, 0.75f, thr);
            _outerPlume.localScale = new Vector3(radius, radius, length);
            _innerCore.localScale = new Vector3(radius, radius, p.Afterburner ? length : length * 0.8f);

            float alpha = p.Afterburner ? 1f : 0.15f + 0.30f * thr;
            var tint = new Color(1f, 1f, 1f, alpha);
            ApplyColorMpb(_outerRenderer, tint);
            ApplyColorMpb(_coreRenderer, tint);
        }

        private void ApplyWingtipTrails(in JetPose p, bool alive)
        {
            bool hardTurn = alive
                && p.Speed >= MinTrailSpeedMps
                && (Mathf.Abs(p.Roll) >= HardTurnInputThreshold || Mathf.Abs(p.Pitch) >= HardTurnInputThreshold);
            WingTrailEmitting = hardTurn;
            SetTrail(LeftTrail, hardTurn);
            SetTrail(RightTrail, hardTurn);
        }

        private static void SetTrail(TrailRenderer t, bool emitting)
        {
            if (t == null) return;
            t.emitting = emitting;
            bool show = emitting || t.positionCount > 0;
            if (t.enabled != show) t.enabled = show;
        }

        private void ApplyDamageSmoke(Transform jetRoot, in JetPose p, float dt)
        {
            bool damaged = p.Health < DamageSmokeThreshold;
            DamageSmokeEmitting = damaged;

            if (_damageSmokePs == null) return;

            if (damaged && dt > 0f)
            {
                if (!_damageSmokePs.isPlaying) _damageSmokePs.Play(false);
                float sev = Mathf.Clamp01((DamageSmokeThreshold - Mathf.Max(0f, p.Health)) / DamageSmokeThreshold);
                float rate = Mathf.Lerp(16f, 32f, sev);
                _damageSmokeAcc += rate * dt;
                int count = Mathf.Min(4, (int)_damageSmokeAcc);
                _damageSmokeAcc -= count;

                if (count > 0)
                {
                    Vector3 origin = jetRoot.TransformPoint(new Vector3(0f, 0.08f, -3.6f));
                    Vector3 drift = -jetRoot.forward * 4f + Vector3.up * 1.4f;
                    var col = new Color(0.08f, 0.08f, 0.09f, 0.86f);
                    for (int i = 0; i < count; i++)
                    {
                        EmitParticle(_damageSmokePs, origin, drift, Mathf.Lerp(1.1f, 1.8f, sev), 2.4f, col);
                    }
                }
            }
            else if (!damaged)
            {
                _damageSmokeAcc = 0f;
            }

            if (_damageSmokeRenderer != null)
            {
                bool showR = damaged || _damageSmokePs.particleCount > 0;
                if (_damageSmokeRenderer.enabled != showR) _damageSmokeRenderer.enabled = showR;
            }
        }

        private void EmitParticle(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, float life, Color color)
        {
            _emitParams.position = pos;
            _emitParams.velocity = vel;
            _emitParams.startSize = size;
            _emitParams.startLifetime = life;
            _emitParams.startColor = color;
            ps.Emit(_emitParams, 1);
        }

        private void ApplyColorMpb(Renderer r, Color c)
        {
            if (r == null) return;
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            r.SetPropertyBlock(_mpb);
        }

        private static Material CreateSpriteMaterial(Shader shader, string name, Texture2D tex, List<Object> owned)
        {
            var mat = new Material(shader) { name = name, mainTexture = tex, renderQueue = (int)RenderQueue.Transparent };
            owned.Add(mat);
            return mat;
        }

        private static Renderer AddFlame(GameObject go, Transform parent, Mesh mesh, Material mat, int order)
        {
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return r;
        }

        private static TrailRenderer CreateTrail(string name, Transform parent, Vector3 localPos, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TrailRenderer>();
            t.sharedMaterial = mat;
            t.time = 1.3f;
            t.minVertexDistance = 1.0f;
            t.widthCurve = AnimationCurve.Linear(0f, 0.28f, 1f, 1.3f);
            t.startColor = new Color(1f, 1f, 1f, 0.75f);
            t.endColor = new Color(1f, 1f, 1f, 0f);
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.receiveShadows = false;
            t.emitting = false;
            t.enabled = false;
            return t;
        }

        /// <summary>Vẽ lửa: u dọc từ miệng ống, v ngang. Lõi: trắng vàng + vòng sốc; ngoài: xanh ở gốc, cam tan dần.</summary>
        private static Texture2D BuildFlameTexture(bool core, List<Object> owned)
        {
            const int w = 256, h = 64;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float width = Mathf.Lerp(0.72f, 0.18f, u) + 0.22f * Mathf.Sin(Mathf.Clamp01(u * 3f) * Mathf.PI * 0.5f) * (1f - u);
                    float edge = Mathf.Clamp01(1f - v / Mathf.Max(0.05f, width));
                    float along = Mathf.Pow(1f - u, core ? 1.1f : 1.4f);
                    Color c;
                    if (core)
                    {
                        // Vòng sốc: hạt sáng cách đều, thu nhỏ dần.
                        float cell = Mathf.Repeat(u * 5.2f - 0.25f, 1f) - 0.5f;
                        float diamond = Mathf.Clamp01(1f - (Mathf.Abs(cell) * 2.6f + v / Mathf.Max(0.05f, width * 0.8f)));
                        c = Color.Lerp(new Color(1f, 0.72f, 0.36f), new Color(1f, 0.98f, 0.90f), Mathf.Max(diamond * 1.6f, 1f - u * 4f));
                        c.a = Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, edge) * along * 0.65f + diamond * (1f - u) * 1.5f);
                    }
                    else
                    {
                        Color hot = Color.Lerp(new Color(1f, 0.55f, 0.12f), new Color(0.90f, 0.22f, 0.04f), u);
                        c = Color.Lerp(new Color(0.30f, 0.45f, 1f), hot, Mathf.Clamp01((u - 0.04f) * 4.5f));
                        c.a = Mathf.SmoothStep(0f, 1f, edge * 1.35f) * along * 0.85f;
                    }
                    px[y * w + x] = c;
                }
            }
            return MakeFxTexture("Jet_Flame", w, h, px, owned);
        }

        private static Texture2D BuildTrailTexture(List<Object> owned)
        {
            const int h = 32;
            var px = new Color32[h];
            for (int y = 0; y < h; y++)
            {
                float v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                px[y] = new Color(0.97f, 0.98f, 1f, Mathf.SmoothStep(0f, 1f, 1f - v));
            }
            return MakeFxTexture("Jet_Trail", 1, h, px, owned);
        }

        private static Texture2D MakeFxTexture(string name, int w, int h, Color32[] px, List<Object> owned)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, mipChain: true, linear: false) { name = name, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            owned.Add(tex);
            return tex;
        }

        private static ParticleSystem CreatePooledSmokePs(
            string name,
            Transform parent,
            Material mat,
            int maxParticles,
            bool hasFlipbook,
            float growEndScale,
            out ParticleSystemRenderer psr)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 1.5f;
            main.startSize = 0.6f;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            if (hasFlipbook)
            {
                var texSheet = ps.textureSheetAnimation;
                texSheet.enabled = true;
                texSheet.mode = ParticleSystemAnimationMode.Grid;
                texSheet.numTilesX = 4;
                texSheet.numTilesY = 4;
                texSheet.animation = ParticleSystemAnimationType.WholeSheet;
                texSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 1f);
            }

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, growEndScale));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(1f, 0.14f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            if (hasFlipbook)
            {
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
            }
            psr.enabled = false;
            ps.Clear(false);
            ps.Play(false);
            return ps;
        }
    }
}
