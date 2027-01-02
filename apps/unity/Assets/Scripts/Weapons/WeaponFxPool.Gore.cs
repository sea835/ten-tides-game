using TenTides.Core.Combat;
using TenTides.FxGuards;
using TenTides.Weapons.Impacts;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>Máu W24 gore: vệt trên bề mặt (GoreDirector), giọt rỉ và phun do nổ (dùng lại hai hệ hạt máu).</summary>
    public sealed partial class WeaponFxPool
    {
        private static readonly Color BloodDark = new Color(0.42f, 0.03f, 0.022f, 0.97f);

        private static Material _dropMat;

        /// <summary>
        /// Giọt máu dùng chung vật liệu sương nên mỗi giọt vẽ cả tấm flipbook 2×2 mờ, gần như vô hình: thay bằng bản sao có chấm đặc.
        /// </summary>
        private void EnsureCrispDrops()
        {
            if (_bloodDropsPs == null) return;
            var renderer = _bloodDropsPs.GetComponent<ParticleSystemRenderer>();
            if (renderer.sharedMaterial == null || renderer.sharedMaterial == _dropMat) return;
            if (_dropMat == null)
            {
                const int n = 32;
                var px = new Color32[n * n];
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        float d = new Vector2((i + 0.5f) / n * 2f - 1f, (j + 0.5f) / n * 2f - 1f).magnitude;
                        px[j * n + i] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01((0.95f - d) / 0.35f)));
                    }
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                tex.SetPixels32(px);
                tex.Apply(true, true);
                _dropMat = new Material(renderer.sharedMaterial) { name = "BloodDrop", hideFlags = HideFlags.HideAndDontSave };
                _dropMat.SetTexture("_BaseMap", tex);
                _dropMat.mainTexture = tex;
            }
            renderer.sharedMaterial = _dropMat;
        }

        /// <summary>Vệt máu trên tường / đất phía sau nạn nhân. Gọi sau <see cref="SpawnBloodFeel"/>.</summary>
        public void SpawnBloodGore(Vector3 point, Vector3 bulletDir, bool headshot, int damage)
        {
            GoreDirector gore = GoreDirector.Ensure(); // null ngoài Play mode
            if (gore != null) gore.Splatter(point, bulletDir, headshot, damage);
        }

        /// <summary>Một giọt máu rơi từ thân người bị thương (rơi theo trọng lực của hệ hạt).</summary>
        public void SpawnBloodDrip(Vector3 torso)
        {
            if (!_prewarmed) Prewarm();
            EnsureCrispDrops();
            EmitHeavyDrop(torso + Random.insideUnitSphere * 0.12f, Vector3.down * 0.4f + Random.insideUnitSphere * 0.2f, Random.Range(0.035f, 0.055f), 0.7f);
        }

        /// <summary>Nổ gần người: sương máu + giọt nặng văng theo hướng nổ, mạnh theo <paramref name="strength"/> (0–1).</summary>
        public void SpawnBloodBurst(Vector3 center, Vector3 away, float strength)
        {
            if (GoreBus.Reduced) return;
            if (!_prewarmed) Prewarm();
            EnsureCrispDrops();
            int drops = 6 + Mathf.RoundToInt(16f * strength);
            for (int i = 0; i < drops; i++)
                EmitHeavyDrop(center + Random.insideUnitSphere * 0.2f,
                    away * Random.Range(2f, 4f + 5f * strength) + Random.insideUnitSphere * 1.8f + Vector3.up * Random.Range(0f, 2f),
                    Random.Range(0.035f, 0.085f), Random.Range(0.5f, 1.1f));
            EmitDarkMist(center, away, 2 + Mathf.RoundToInt(3f * strength), 0.3f, 0.6f);
        }

        /// <summary>Đạn bị giáp chặn: bụi vải màu ka-ki bật ra, không máu.</summary>
        public void SpawnClothPuff(Vector3 point, Vector3 back)
        {
            if (!_prewarmed) Prewarm();
            if (_bloodMistPs == null) return;
            for (int i = 0; i < 3; i++)
            {
                _emitParams.position = point + Random.insideUnitSphere * 0.03f;
                _emitParams.velocity = back * Random.Range(0.4f, 1.2f) + Random.insideUnitSphere * 0.4f;
                _emitParams.startSize = Random.Range(0.12f, 0.22f);
                _emitParams.startLifetime = Random.Range(0.25f, 0.4f);
                _emitParams.rotation = Random.Range(0f, 360f);
                _emitParams.startColor = Lit(new Color(0.55f, 0.48f, 0.36f, 0.8f));
                _bloodMistPs.Emit(_emitParams, 1);
            }
        }

        // Hạt máu không nhận sáng: tự tối theo ambient, không thì ban đêm đỏ rực như phát sáng.
        private static Color Lit(Color c)
        {
            var sh = RenderSettings.ambientProbe;
            float f = Mathf.Lerp(0.15f, 1f, Mathf.Clamp01((sh[0, 0] + sh[1, 0] + sh[2, 0] - 0.35f) / 1.5f));
            return new Color(c.r * f, c.g * f, c.b * f, c.a);
        }

        private void EmitHeavyDrop(Vector3 pos, Vector3 velocity, float size, float life)
        {
            if (_bloodDropsPs == null) return;
            _emitParams.position = pos;
            _emitParams.velocity = velocity;
            _emitParams.startSize = size;
            _emitParams.startLifetime = life;
            _emitParams.startColor = Lit(BloodDark);
            if (FxRenderGuard.IsValidStretchEmission(_bloodDropsPs, _bloodDropsPs.GetComponent<ParticleSystemRenderer>(), _emitParams))
                _bloodDropsPs.Emit(_emitParams, 1);
        }

        private void EmitDarkMist(Vector3 pos, Vector3 dir, int count, float minSize, float maxSize)
        {
            if (_bloodMistPs == null) return;
            for (int i = 0; i < count; i++)
            {
                _emitParams.position = pos + dir * (i * 0.04f) + Random.insideUnitSphere * 0.07f;
                _emitParams.velocity = dir * Random.Range(0.4f, 2f) + Random.insideUnitSphere * 0.5f;
                _emitParams.startSize = Random.Range(minSize, maxSize);
                _emitParams.startLifetime = Random.Range(0.32f, 0.45f);
                _emitParams.rotation = Random.Range(0f, 360f);
                _emitParams.startColor = Lit(new Color(0.8f, 0.015f, 0.018f, 1f));
                _bloodMistPs.Emit(_emitParams, 1);
            }
        }
    }
}
