using TenTides.Core.Combat;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// W24 gore: vệt máu nhoè ngoài tiêu cự bám mép màn hình phía bị bắn (không lấn vào giữa khung), đậm và lâu hơn khi máu thấp,
    /// nhạt theo khi hồi. Bổ sung cho vignette máu thấp / chớp đỏ có sẵn chứ không thay. "Máu: Giảm" thì tắt.
    /// </summary>
    public sealed partial class HudView
    {
        public const int GoreSmearSlots = 8;
        private const int GoreSmearTex = 256;

        private struct GoreSmear
        {
            public VisualElement E;
            public float Age;
            public float Life;
            public float Peak;
        }

        private static readonly Texture2D[] GoreSmearTextures = new Texture2D[GoreShapes.Variants];
        private readonly GoreSmear[] _goreSmears = new GoreSmear[GoreSmearSlots];
        private VisualElement _goreLayer;
        private int _goreNext;

        /// <summary>Số vệt mép màn hình đang hiện (cho test).</summary>
        public int GoreSmearCount
        {
            get { int n = 0; for (int i = 0; i < GoreSmearSlots; i++) if (_goreSmears[i].Life > 0f) n++; return n; }
        }

        private void BuildGoreEdge()
        {
            _goreLayer?.RemoveFromHierarchy();
            _goreLayer = FillLayer("gore-edge", Color.clear);
            _goreLayer.style.display = DisplayStyle.Flex;
            _goreLayer.style.opacity = 1f;
            _goreLayer.style.overflow = Overflow.Hidden;
            _hudRoot.Insert(0, _goreLayer); // dưới mọi phần tử HUD để chữ / tâm ngắm luôn đọc được
            for (int i = 0; i < GoreSmearSlots; i++)
            {
                var e = new VisualElement { pickingMode = PickingMode.Ignore };
                e.style.position = Position.Absolute;
                e.style.display = DisplayStyle.None;
                _goreLayer.Add(e);
                _goreSmears[i] = new GoreSmear { E = e };
            }
        }

        private static Texture2D GoreSmearTexture(int variant)
        {
            if (GoreSmearTextures[variant] != null) return GoreSmearTextures[variant];
            var px = new Color32[GoreSmearTex * GoreSmearTex];
            for (int j = 0; j < GoreSmearTex; j++)
            {
                for (int i = 0; i < GoreSmearTex; i++)
                {
                    float a = GoreShapes.EdgeSmearAlpha((i + 0.5f) / GoreSmearTex, (j + 0.5f) / GoreSmearTex, variant);
                    float mottle = Mathf.PerlinNoise(i * 0.04f + variant * 7f, j * 0.04f);
                    Color c = Color.Lerp(new Color(0.62f, 0f, 0f), new Color(0.36f, 0f, 0f), a * (0.7f + 0.6f * mottle));
                    c.a = a * (0.92f + 0.08f * mottle);
                    px[j * GoreSmearTex + i] = c;
                }
            }
            var tex = new Texture2D(GoreSmearTex, GoreSmearTex, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return GoreSmearTextures[variant] = tex;
        }

        /// <summary>Một phát trúng mình: thêm vệt ở mép phía bị bắn.</summary>
        private void OnGoreEdgeHit(in HurtMark mark, HudModel m)
        {
            if (_goreLayer == null || GoreBus.Reduced) return;
            float low = GoreMath.Lowness(m.Hp, m.MaxHp);
            bool head = HurtFeel.IsHeadHit(mark.Amount, false, mark.Head);
            float rot = HurtTracker.ScreenRotationDeg(mark.Angle, m.CompassYawRad) + Random.Range(-10f, 10f);
            GoreMath.EdgeAnchor(rot, out float x, out float y);
            float size = 55f + 30f * Mathf.Clamp01(mark.Amount / 80f); // % CHIỀU CAO: ô vuông theo pixel để xoay không méo
            float h = _goreLayer.resolvedStyle.height;
            if (!(h > 1f)) h = 1080f;
            float px = h * size / 100f;

            ref GoreSmear s = ref _goreSmears[_goreNext];
            _goreNext = (_goreNext + 1) % GoreSmearSlots;
            s.Age = 0f;
            s.Life = GoreMath.EdgeLife(low);
            s.Peak = GoreMath.EdgePeak(mark.Amount, head, low);
            IStyle st = s.E.style;
            st.width = px;
            st.height = px;
            // Tâm ô nằm đúng trên viền: nửa trong là mảng máu, nửa ngoài nằm ngoài màn hình.
            st.left = new Length(x, LengthUnit.Percent);
            st.top = new Length(y, LengthUnit.Percent);
            st.marginLeft = -px * 0.5f;
            st.marginTop = -px * 0.5f;
            st.rotate = new Rotate(new Angle(Mathf.Atan2(x - 50f, 50f - y) * Mathf.Rad2Deg + 180f));
            st.backgroundImage = new StyleBackground(GoreSmearTexture(Random.Range(0, GoreShapes.Variants)));
            st.scale = new Scale(new Vector3(Random.value < 0.5f ? -1f : 1f, 1f, 1f));
            st.opacity = 0f;
            st.display = DisplayStyle.Flex;
        }

        private void UpdateGoreEdge(HudModel m, float dt)
        {
            float recover = GoreMath.EdgeRecover(GoreMath.Lowness(m.Hp, m.MaxHp));
            for (int i = 0; i < GoreSmearSlots; i++)
            {
                ref GoreSmear s = ref _goreSmears[i];
                if (s.Life <= 0f) continue;
                s.Age += dt;
                if (s.Age >= s.Life || !m.IsAlive || GoreBus.Reduced)
                {
                    s.Life = 0f;
                    s.E.style.display = DisplayStyle.None;
                    continue;
                }
                s.E.style.opacity = s.Peak * recover * GoreMath.EdgeCurve(s.Age, s.Life);
            }
        }
    }
}
