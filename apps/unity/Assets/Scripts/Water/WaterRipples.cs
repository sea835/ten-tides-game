using System;
using TenTides.Core.Water;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace TenTides.WaterView
{
    /// <summary>Mô phỏng gợn trên GPU: 256² phủ 48 m quanh camera, ~30 bước/giây, không cấp phát mỗi khung.</summary>
    internal sealed class WaterRipples : IDisposable
    {
        private const int Res = 256;
        private const float Size = 48f;
        private const float Texel = Size / Res;
        private const float StepSeconds = 1f / 30f;
        private const int MaxDrops = 16;

        private static readonly int PrevId = Shader.PropertyToID("_Prev");
        private static readonly int ShiftId = Shader.PropertyToID("_Shift");
        private static readonly int SimId = Shader.PropertyToID("_Sim");
        private static readonly int OriginId = Shader.PropertyToID("_Origin");
        private static readonly int DropsId = Shader.PropertyToID("_Drops");
        private static readonly int RippleId = Shader.PropertyToID("_TT_Ripple");
        private static readonly int RectId = Shader.PropertyToID("_TT_RippleRect");

        private readonly Material _mat;
        private readonly float _sea;
        private readonly Vector4[] _drops = new Vector4[MaxDrops];
        private readonly WaterHit[] _pending = new WaterHit[MaxDrops];
        private readonly CommandBuffer _cmd = new CommandBuffer { name = "TT.Ripples" };
        private RenderTexture _a, _b;
        private Vector2 _origin;
        private int _count;
        private float _acc;
        private bool _on;

        public static WaterRipples Create(float sea)
        {
            Shader shader = ShaderLibrary.Find("Hidden/TenTides/RippleSim");
            return shader != null && shader.isSupported ? new WaterRipples(shader, sea) : null;
        }

        private WaterRipples(Shader shader, float sea)
        {
            _mat = CoreUtils.CreateEngineMaterial(shader);
            _sea = sea;
        }

        public void Add(in WaterHit hit)
        {
            // Đầy hàng: giữ tác động mạnh, bỏ cái yếu nhất (mưa đạn không nuốt mất quả bom).
            if (hit.Y > _sea + hit.Radius + 1f) return;
            int slot = _count;
            if (_count == MaxDrops)
            {
                slot = 0;
                for (int i = 1; i < MaxDrops; i++) if (_pending[i].Strength < _pending[slot].Strength) slot = i;
                if (_pending[slot].Strength >= hit.Strength) return;
            }
            else _count++;
            _pending[slot] = hit;
        }

        public void Tick(float dt, Vector3 camera, bool enabled)
        {
            if (!enabled)
            {
                if (_on) Shader.SetGlobalVector(RectId, Vector4.zero);
                _on = false;
                _count = 0;
                return;
            }
            _acc = Mathf.Min(_acc + dt, StepSeconds * 3f);
            if (_acc < StepSeconds) return;
            _acc -= StepSeconds;

            var origin = new Vector2(Mathf.Round(camera.x / Texel) * Texel - Size * 0.5f, Mathf.Round(camera.z / Texel) * Texel - Size * 0.5f);
            bool fresh = _a == null || !_a.IsCreated() || !_on;
            if (_a == null) { _a = NewTarget(); _b = NewTarget(); }
            Vector2 shift = fresh ? Vector2.zero : (origin - _origin) / Size;

            int n = 0;
            for (int i = 0; i < _count; i++)
            {
                WaterHit h = _pending[i];
                float u = (h.X - origin.x) / Size, v = (h.Z - origin.y) / Size;
                if (u < 0f || u > 1f || v < 0f || v > 1f) continue;
                float radius = Mathf.Clamp(h.Radius, Texel * 2f, 6f) / Size;
                _drops[n++] = new Vector4(u, v, radius, 0.22f * Mathf.Pow(Mathf.Clamp01(h.Strength), 0.8f));
            }
            _count = 0;

            _mat.SetVectorArray(DropsId, _drops);
            _mat.SetVector(ShiftId, new Vector4(shift.x, shift.y, 1f / Res, Size));
            _mat.SetVector(SimId, new Vector4(WaterMath.RippleK, WaterMath.RippleDamping, n, 0f));
            _mat.SetVector(OriginId, new Vector4(origin.x, origin.y, 0f, 0f));
            _cmd.Clear();
            if (fresh)
            {
                _cmd.SetRenderTarget(_a);
                _cmd.ClearRenderTarget(false, true, Color.clear);
            }
            _cmd.SetGlobalTexture(PrevId, _a);
            _cmd.SetRenderTarget(_b);
            CoreUtils.DrawFullScreen(_cmd, _mat);
            Graphics.ExecuteCommandBuffer(_cmd);

            RenderTexture t = _a; _a = _b; _b = t;
            _origin = origin;
            _on = true;
            Shader.SetGlobalTexture(RippleId, _a);
            Shader.SetGlobalVector(RectId, new Vector4(origin.x, origin.y, 1f / Size, 1f));
        }

        private static RenderTexture NewTarget()
        {
            var rt = new RenderTexture(Res, Res, 0, GraphicsFormat.R16G16_SFloat) { name = "TT_Ripple", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            rt.Create();
            return rt;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(RectId, Vector4.zero);
            _cmd.Release();
            CoreUtils.Destroy(_mat);
            if (_a != null) { _a.Release(); CoreUtils.Destroy(_a); }
            if (_b != null) { _b.Release(); CoreUtils.Destroy(_b); }
        }
    }
}
