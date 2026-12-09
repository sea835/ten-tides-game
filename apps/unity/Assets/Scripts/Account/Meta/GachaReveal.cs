// Màn mở hòm gacha: nhịp bass dồn dập, rồi lật lần lượt từng thẻ (Thường, Hiếm, Sử thi, Huyền thoại có tiếng riêng), vầng hào quang khi ra
// Huyền thoại. Dòng thời gian chạy bằng Tick(dt) nên test điều khiển được; ngoài trận, GachaScreen gọi Tick mỗi khung bằng đồng hồ của UI.
// TS: apps/client/src/gacha/GachaScreen.tsx dòng 136–222 (Reveal), gacha/gacha.css dòng 330–470 (lật thẻ, nhịp dồn, tia sáng)
using System;
using System.Collections.Generic;
using TenTides.Account.UiSound;
using TenTides.Core.Account;
using TenTides.Core.Meta;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.Account.Meta
{
    public sealed class GachaReveal
    {
        /// <summary>Giây chờ trước thẻ đầu: hiếm càng cao chờ càng lâu (0,6 + 0,22 × độ hiếm cao nhất 0–3).</summary>
        public static float BuildUpSeconds(int bestRank) => 0.6f + bestRank * 0.22f;

        /// <summary>Giây giữa hai thẻ liên tiếp.</summary>
        public const float FlipGap = 0.26f;

        /// <summary>Giây một thẻ lật xong (xoay quanh trục dọc).</summary>
        public const float FlipSeconds = 0.5f;

        private sealed class Card
        {
            public VisualElement Root;
            public VisualElement Inner;
            public SkinRarity Rarity;
            public float FlipStart = -1f;
            public bool FaceShown;
        }

        private readonly VisualElement _root;
        private readonly VisualElement _pulse;
        private readonly VisualElement _burst;
        private readonly VisualElement _cards;
        private readonly VisualElement _actions;
        private readonly Button _flipAllBtn;
        private readonly Button _doneBtn;
        private readonly Button _againBtn;
        private readonly List<Card> _list = new List<Card>();
        private readonly RollResponse _outcome;
        private readonly Func<int> _coins;
        private float _clock;
        private float _nextFlipAt;
        private int _flipped;
        private int _sounded;
        private bool _lit;

        public GachaReveal(VisualElement parent, RollResponse outcome, Func<int> coins, Action onDone, Action<int> onAgain)
        {
            _outcome = outcome ?? throw new ArgumentNullException(nameof(outcome));
            _coins = coins ?? (() => 0);
            Count = outcome.results.Count;
            Best = 0;
            foreach (RollResultDto r in outcome.results) Best = Math.Max(Best, Rarity.Rank(MetaColor.ParseRarity(r.rarity)));
            BuildUp = BuildUpSeconds(Best);

            _root = MetaUi.V("mt-reveal", "best-" + MetaColor.RarityClass(SkinRarities.List[Math.Min(3, Best)]), "charging");
            _root.name = "gacha-reveal";
            _burst = MetaUi.V("mt-reveal-burst");
            _burst.style.position = Position.Absolute;
            _burst.style.width = 1400;
            _burst.style.height = 1400;
            _burst.style.backgroundImage = new StyleBackground(Background.FromTexture2D(GachaFx.Rays));
            _burst.style.display = DisplayStyle.None;
            _burst.pickingMode = PickingMode.Ignore;
            _root.Add(_burst);
            _pulse = MetaUi.V("mt-reveal-pulse");
            _pulse.style.backgroundImage = new StyleBackground(Background.FromTexture2D(GachaFx.Glow));
            _pulse.pickingMode = PickingMode.Ignore;
            _root.Add(_pulse);

            _cards = MetaUi.V("mt-reveal-cards", Count == 1 ? "n1" : "n" + Count);
            _cards.name = "gacha-cards";
            _root.Add(_cards);
            for (int i = 0; i < Count; i++)
            {
                Card c = BuildCard(outcome.results[i]);
                _list.Add(c);
                _cards.Add(c.Root);
            }

            _actions = MetaUi.V("mt-reveal-actions");
            _flipAllBtn = MetaUi.B(MetaText.T("meta.reveal.flipAll"), FlipAll, "mt-btn");
            _flipAllBtn.name = "gacha-flip-all";
            _doneBtn = MetaUi.B(MetaText.T("meta.reveal.done"), () => onDone?.Invoke(), "mt-btn");
            _doneBtn.name = "gacha-done";
            _againBtn = MetaUi.B(MetaText.T("meta.reveal.again", Count), () => onAgain?.Invoke(Count == 10 ? 10 : 1), "mt-btn", "primary");
            _againBtn.name = "gacha-again";
            _actions.Add(_flipAllBtn);
            _actions.Add(_doneBtn);
            _actions.Add(_againBtn);
            _root.Add(_actions);
            _actions.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            // Bấm đâu cũng lật hết (như bản web).
            _root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (!IsDone) FlipAll();
            });
            parent.Add(_root);
            Refresh();

            // Mở hòm: nhịp bass dồn dập trước thẻ đầu.
            UiSfx.PlayGachaBuildUp(BuildUp, Best);
            _nextFlipAt = BuildUp;
        }

        public VisualElement Root => _root;
        public int Count { get; }
        public int Best { get; }
        public float BuildUp { get; }
        public int Flipped => _flipped;
        public bool IsDone => _flipped >= Count;
        public bool Charging => _flipped == 0;
        public bool Lit => _lit;
        public float Clock => _clock;

        /// <summary>Rarity của thẻ thứ i (cho test).</summary>
        public SkinRarity RarityAt(int i) => _list[i].Rarity;

        /// <summary>Thẻ i đã lật xong và đang hiện mặt trước.</summary>
        public bool FaceShownAt(int i) => _list[i].FaceShown;

        public void Remove()
        {
            _root.RemoveFromHierarchy();
        }

        private Card BuildCard(RollResultDto r)
        {
            SkinRarity rarity = MetaColor.ParseRarity(r.rarity);
            bool known = Skins.ById.TryGetValue(r.skinId, out SkinDef def);
            var card = new Card { Rarity = rarity };
            card.Root = MetaUi.V("mt-flip", MetaColor.RarityClass(rarity));
            card.Inner = MetaUi.V();
            card.Inner.style.flexGrow = 1;
            card.Root.Add(card.Inner);

            VisualElement back = MetaUi.V("mt-face", "mt-face-back");
            back.Add(MetaUi.L("?", "mt-face-back-mark"));
            card.Inner.Add(back);

            VisualElement front = MetaUi.V("mt-face", "mt-face-front");
            MetaUi.TintRarity(front, rarity, 1f, 0.2f);
            front.Add(MetaUi.SkinImage(known ? r.skinId : "", "mt-face-swatch"));
            front.Add(MetaUi.L(known ? MetaText.SkinName(r.skinId) : r.skinId, "mt-face-name"));
            Label rar = MetaUi.L(MetaText.RarityName(rarity).ToUpperInvariant(), "mt-face-rarity");
            rar.style.color = MetaColor.OfRarity(rarity);
            front.Add(rar);
            front.Add(MetaUi.L(known && def.Weapon != null ? MetaWeapons.Name(def.Weapon) : MetaText.T("meta.reveal.anyGun"), "mt-face-weapon"));
            Label tag = r.isNew ? MetaUi.L(MetaText.T("meta.reveal.new"), "mt-face-tag", "new") : MetaUi.L("x" + r.count, "mt-face-tag", "dupe");
            front.Add(tag);
            card.Inner.Add(front);
            return card;
        }

        /// <summary>Bước thời gian dt giây: tới giờ thì lật thẻ kế, và chạy hoạt ảnh lật.</summary>
        public void Tick(float dt)
        {
            _clock += Mathf.Max(0f, dt);
            while (_flipped < Count && _clock >= _nextFlipAt)
            {
                StartFlip(_flipped);
                _flipped++;
                _nextFlipAt += FlipGap;
                SoundFor(_flipped);
            }

            Animate();
            Refresh();
        }

        /// <summary>Lật hết ngay (nút "Lật hết" hoặc bấm vào màn).</summary>
        public void FlipAll()
        {
            while (_flipped < Count)
            {
                StartFlip(_flipped);
                _flipped++;
            }

            SoundFor(_flipped);
            Animate();
            Refresh();
        }

        private void StartFlip(int i)
        {
            if (_list[i].FlipStart < 0f) _list[i].FlipStart = _clock;
            if (_list[i].Rarity == SkinRarity.Legendary) _lit = true;
        }

        /// <summary>Tiếng theo thẻ hiếm nhất vừa lộ ra từ lần trước: lật hết một lần thì chỉ vang tiếng của thẻ hiếm nhất.</summary>
        private void SoundFor(int upTo)
        {
            if (upTo <= _sounded) return;
            int top = 0;
            for (int i = _sounded; i < upTo; i++) top = Math.Max(top, Rarity.Rank(_list[i].Rarity));
            _sounded = upTo;
            UiSfx.Play(top == 3 ? UiSoundKind.Legendary : top == 2 ? UiSoundKind.Epic : UiSoundKind.Flip);
        }

        private void Animate()
        {
            foreach (Card c in _list)
            {
                if (c.FlipStart < 0f)
                {
                    c.Root.style.scale = new Scale(Vector3.one);
                    continue;
                }

                float t = Mathf.Clamp01((_clock - c.FlipStart) / FlipSeconds);
                // Xoay quanh trục dọc: co ngang tới 0 rồi nở ra, đổi mặt ở giữa.
                float sx = Mathf.Abs(Mathf.Cos(t * Mathf.PI));
                bool face = t >= 0.5f;
                if (face != c.FaceShown)
                {
                    c.FaceShown = face;
                    c.Root.EnableInClassList("flipped", face);
                }

                float pop = c.Rarity == SkinRarity.Legendary && t >= 1f ? 1f + 0.06f * Mathf.Abs(Mathf.Sin((_clock - c.FlipStart - FlipSeconds) * 3f)) : 1f;
                c.Root.style.scale = new Scale(new Vector3(Mathf.Max(0.02f, sx) * pop, pop, 1f));
            }

            // Quầng sáng đập theo nhịp bass khi còn dồn (hiếm càng cao đập càng nhanh).
            float period = Best >= 3 ? 0.26f : Best == 2 ? 0.34f : 0.42f;
            if (Charging)
            {
                float ph = (_clock % period) / period;
                float k = ph < 0.15f ? ph / 0.15f : 1f - (ph - 0.15f) / 0.85f;
                _pulse.style.opacity = 0.2f + 0.8f * Mathf.Clamp01(k);
                float s = 0.85f + 0.21f * Mathf.Clamp01(k);
                _pulse.style.scale = new Scale(new Vector3(s, s, 1f));
            }
            else
            {
                _pulse.style.opacity = 0f;
            }

            if (_lit)
            {
                MetaUi.Show(_burst, true);
                float ang = _clock * 25f;
                _burst.style.rotate = new Rotate(Angle.Degrees(ang));
            }
        }

        private void Refresh()
        {
            _root.EnableInClassList("charging", Charging);
            _root.EnableInClassList("lit", _lit);
            MetaUi.Show(_flipAllBtn, !IsDone);
            MetaUi.Show(_doneBtn, IsDone);
            MetaUi.Show(_againBtn, IsDone);
            _againBtn.SetEnabled(_coins() >= Gacha.Cost(Count == 10 ? 10 : 1));
        }
    }

    /// <summary>Hình tia sáng và vầng sáng dùng cho màn lật thẻ (dựng một lần).</summary>
    public static class GachaFx
    {
        private static Texture2D _rays;
        private static Texture2D _glow;

        /// <summary>Tia sáng toả từ tâm (mỗi 18° một tia rộng 6°, mép mềm), mờ dần ra xa; ảnh vuông 512.</summary>
        public static Texture2D Rays
        {
            get
            {
                if (_rays != null) return _rays;
                const int n = 512;
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                        float deg = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                        if (deg < 0f) deg += 360f;
                        // Khoảng cách tới tâm tia (rộng 6° trong chu kỳ 18°), mép mềm 0,8°.
                        float m = deg % 18f;
                        float inRay = Mathf.Clamp01((3f - Mathf.Abs(m - 3f)) / 0.8f);
                        float fade = r < 0.12f ? r / 0.12f : Mathf.Clamp01(1f - (r - 0.12f) / 0.88f);
                        px[y * n + x] = new Color(1f, 0.84f, 0.43f, 0.2f * inRay * fade * fade);
                    }
                }

                _rays = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "gacha_rays", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                _rays.SetPixels32(px);
                _rays.Apply(false, false);
                return _rays;
            }
        }

        /// <summary>Vầng sáng tròn trắng mờ dần ra rìa (nhuộm màu bằng unity-background-image-tint-color); ảnh vuông 128.</summary>
        public static Texture2D Glow
        {
            get
            {
                if (_glow != null) return _glow;
                const int n = 128;
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                        float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) * 2f);
                        float a = (1f - r) * (1f - r);
                        px[y * n + x] = new Color(1f, 1f, 1f, a);
                    }
                }

                _glow = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = "gacha_glow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
                _glow.SetPixels32(px);
                _glow.Apply(false, false);
                return _glow;
            }
        }
    }
}
