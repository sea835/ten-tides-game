using System;
using TenTides.Core.Combat;
using TenTides.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI
{
    /// <summary>
    /// Cảm giác trúng/hạ của HudView (W23 hitfx): (1) banner hạ gục giữa dưới tâm (tên nạn nhân, súng, "+XP" bay lên, dải HEADSHOT,
    /// "×N" khi chuỗi hạ); (2) nhịp pop của dấu trúng (dữ liệu truyền vào <see cref="HitmarkerElement"/>); (3) bị bắn: chớp trắng/đỏ
    /// 80 ms + màn mờ phai theo đường cong ù tai khi trúng đầu, cú đẩy nhỏ khi trúng thân; (4) máu thấp: viền đỏ đập theo nhịp tim.
    /// Phát hiện sự kiện từ HudModel (không cần HudBinder): hit mới = HitmarkerRemaining nhảy lên, bị bắn = dấu HurtTracker mới.
    /// Phần tử dựng bằng mã, dùng lại; rảnh thì không làm gì.
    /// </summary>
    public sealed partial class HudView
    {
        /// <summary>Banner sống bao lâu (giây).</summary>
        public const float KillBannerSeconds = 1.15f;
        /// <summary>XP mặc định ghi trên banner khi chưa thấy dòng XP của server.</summary>
        public const int KillBannerDefaultXp = 100;

        /// <summary>Đồng hồ (giây) của phần cảm giác; null thì Time.unscaledTimeAsDouble. Test đặt hàm riêng.</summary>
        public Func<double> KillFeelClock { get; set; }

        /// <summary>
        /// Lần trúng hiện tại là trúng đồng đội (dấu xanh mảnh, không "sướng"). HudBinder đặt trước <c>TriggerHitmarker</c> khi server gửi cờ
        /// `friendly`; tự về false khi dấu trúng tắt.
        /// </summary>
        public bool HitFriendly { get; set; }

        private static readonly Color KbGold = new Color(1f, 0.84f, 0.38f, 1f);
        private static readonly Color KbRed = new Color(1f, 0.30f, 0.26f, 1f);
        private static readonly float[] KbTierSize = { 20f, 21f, 22f, 24f, 26f };

        private readonly KillChain _kfChain = new KillChain();
        private readonly HurtShockGate _kfGate = new HurtShockGate();
        private VisualElement _kbRoot;
        private Label _kbHead;
        private Label _kbXp;
        private Label _kbName;
        private Label _kbWeapon;
        private Label _kbChainLabel;
        private VisualElement _hfFlash;
        private VisualElement _hfVeil;

        private bool _kfInit;
        private double _kfLastNow;
        private float _kfLastRemaining;
        private double _kfLastHurtBorn = double.NegativeInfinity;
        private long _kfConsumedSeq;
        private float _kbAge = -1f;
        private bool _kbPending;
        private bool _kbHeadshot;
        private int _kbXpAmount;
        private int _kbChain;
        private float _hfFlashAge = -1f;
        private float _hfFlashLife;
        private float _hfFlashPeak;
        private float _hfVeilAge = -1f;
        private float _hfVeilLife;
        private float _hfVeilPeak;
        private float _kfHeartPhase;

        /// <summary>Banner hạ đang hiện (cho test).</summary>
        public bool KillBannerVisible => _kbAge >= 0f;

        /// <summary>Chữ tên nạn nhân trên banner (rỗng nếu chưa biết).</summary>
        public string KillBannerName => _kbName?.text ?? string.Empty;

        /// <summary>Banner có dải HEADSHOT không.</summary>
        public bool KillBannerHeadshot => _kbAge >= 0f && _kbHeadshot;

        /// <summary>Số mạng trong chuỗi hạ của banner hiện tại.</summary>
        public int KillBannerChain => _kbChain;

        /// <summary>Độ đậm hiện tại của chớp bị bắn (0–1) và của màn mờ (cho test).</summary>
        public float HurtFlashLevel => _hfFlashAge >= 0f ? _hfFlashPeak * (1f - _hfFlashAge / _hfFlashLife) : 0f;
        public float HurtVeilLevel => _hfVeilAge >= 0f ? _hfVeilPeak * HurtFeel.TinnitusLevel(_hfVeilAge, _hfVeilLife) : 0f;

        private void BuildKillFeel()
        {
            _kbRoot?.RemoveFromHierarchy();
            _hfFlash?.RemoveFromHierarchy();
            _hfVeil?.RemoveFromHierarchy();

            _hfVeil = FillLayer("hf-veil", new Color(0.10f, 0.04f, 0.04f, 1f));
            _hfFlash = FillLayer("hf-flash", Color.white);
            _hudRoot.Insert(0, _hfVeil);
            _hudRoot.Insert(0, _hfFlash);
            BuildGoreEdge(); // W24 (HudView.Gore.cs)

            _kbRoot = new VisualElement { name = "kill-banner", pickingMode = PickingMode.Ignore };
            IStyle s = _kbRoot.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.right = 0f;
            s.top = new StyleLength(new Length(55f, LengthUnit.Percent));
            s.flexDirection = FlexDirection.Column;
            s.alignItems = Align.Center;
            s.display = DisplayStyle.None;

            _kbXp = KbLabel(15f, KbGold);
            _kbHead = KbLabel(11f, KbRed);
            _kbHead.style.letterSpacing = 3f;
            _kbHead.style.marginBottom = 1f;
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            _kbWeapon = KbLabel(11f, new Color(0.78f, 0.80f, 0.76f, 0.95f));
            _kbWeapon.style.marginRight = 8f;
            _kbName = KbLabel(20f, Color.white);
            _kbChainLabel = KbLabel(18f, KbGold);
            _kbChainLabel.style.marginLeft = 8f;
            row.Add(_kbWeapon);
            row.Add(_kbName);
            row.Add(_kbChainLabel);
            _kbRoot.Add(_kbXp);
            _kbRoot.Add(_kbHead);
            _kbRoot.Add(row);
            if (_overlays?.Buy != null && _overlays.Buy.parent == _hudRoot) _hudRoot.Insert(_hudRoot.IndexOf(_overlays.Buy), _kbRoot);
            else _hudRoot.Add(_kbRoot);

            _kfInit = false;
            _kbAge = -1f;
            _hfFlashAge = -1f;
            _hfVeilAge = -1f;
        }

        private static VisualElement FillLayer(string name, Color color)
        {
            var e = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            e.style.position = Position.Absolute;
            e.style.left = 0f;
            e.style.right = 0f;
            e.style.top = 0f;
            e.style.bottom = 0f;
            e.style.backgroundColor = color;
            e.style.opacity = 0f;
            e.style.display = DisplayStyle.None;
            return e;
        }

        private static Label KbLabel(float size, Color color)
        {
            var l = new Label { pickingMode = PickingMode.Ignore };
            l.style.fontSize = size;
            l.style.unityFontStyleAndWeight = FontStyle.Bold;
            l.style.color = color;
            l.style.marginLeft = 0f;
            l.style.marginRight = 0f;
            l.style.marginTop = 0f;
            l.style.marginBottom = 0f;
            l.style.paddingLeft = 0f;
            l.style.paddingRight = 0f;
            l.style.paddingTop = 0f;
            l.style.paddingBottom = 0f;
            l.style.textShadow = new TextShadow { offset = new Vector2(0f, 1f), blurRadius = 3f, color = new Color(0f, 0f, 0f, 0.9f) };
            return l;
        }

        /// <summary>Tuổi (giây) và thông số dấu trúng hiện tại, dùng ở chỗ gọi <c>_hitmarker.SetState</c>.</summary>
        private float HitmarkerAge(HudModel m)
        {
            return Mathf.Max(0f, Mathf.Max(0.01f, m.HitmarkerDuration) - m.HitmarkerRemaining);
        }

        private void UpdateKillFeel(HudModel m)
        {
            if (_kbRoot == null || m == null) return;
            double now = KillFeelClock != null ? KillFeelClock() : Time.unscaledTimeAsDouble;
            float dt = _kfInit ? Mathf.Clamp((float)(now - _kfLastNow), 0f, 0.1f) : 0f;
            _kfLastNow = now;

            if (!_kfInit)
            {
                _kfInit = true;
                _kfConsumedSeq = NewestKillfeedSeq(m); // dòng killfeed cũ không phải của banner
                _kfLastRemaining = m.HitmarkerRemaining;
            }

            // --- dấu trúng mới = HitmarkerRemaining nhảy lên
            if (m.HitKind != HitmarkerKind.None && m.HitmarkerRemaining > _kfLastRemaining + 0.0005f
                && m.HitKind == HitmarkerKind.Kill && !HitFriendly && m.IsAlive)
            {
                StartKillBanner(m, now);
            }

            _kfLastRemaining = m.HitmarkerRemaining;
            if (m.HitKind == HitmarkerKind.None) HitFriendly = false;

            UpdateKillBanner(m, dt);
            UpdateHurtShock(m, now, dt);
            UpdateLowHpBreath(m, dt);
            UpdateGoreEdge(m, dt);
        }

        private static long NewestKillfeedSeq(HudModel m)
        {
            long best = 0;
            for (int i = 0; i < m.Killfeed.Count; i++) best = Math.Max(best, m.Killfeed[i].SequenceId);
            return best;
        }

        private void StartKillBanner(HudModel m, double now)
        {
            _kbChain = _kfChain.Register(now * 1000.0);
            KillSkullTracker sk = m.Skulls;
            _kbHeadshot = sk.Skulls.Count > 0 && sk.SinceLast < 0.25f && sk.Skulls[sk.Skulls.Count - 1].Head;
            _kbXpAmount = LatestKillXp(m, now);
            _kbAge = 0f;
            _kbPending = true;
            _kbName.text = string.Empty;
            _kbWeapon.text = string.Empty;
            ResolveKillBannerVictim(m);
        }

        private static int LatestKillXp(HudModel m, double now)
        {
            for (int i = m.XpFeed.Lines.Count - 1; i >= 0; i--)
            {
                XpFeedLine l = m.XpFeed.Lines[i];
                if (l.RankUp == 0 && l.Amount > 0 && now - l.BornAt < 1.0 && (l.Kind == "kill" || l.Kind == "headshot")) return l.Amount;
            }

            return KillBannerDefaultXp;
        }

        private void ResolveKillBannerVictim(HudModel m)
        {
            // Dòng killfeed có mình mà mới hơn lần đã dùng, khi mình còn sống = mạng mình vừa hạ (nạn nhân là người kia).
            for (int i = 0; i < m.Killfeed.Count; i++)
            {
                KillfeedEntry e = m.Killfeed[i];
                if (e.SequenceId <= _kfConsumedSeq || !e.IsLocalInvolved) continue;
                _kfConsumedSeq = e.SequenceId;
                _kbName.text = e.VictimName ?? string.Empty;
                _kbWeapon.text = e.WeaponLabel ?? string.Empty;
                _kbHeadshot |= e.IsHeadshot;
                _kbPending = false;
                return;
            }
        }

        private void UpdateKillBanner(HudModel m, float dt)
        {
            if (_kbAge < 0f)
            {
                if (_kbRoot.style.display != DisplayStyle.None) _kbRoot.style.display = DisplayStyle.None;
                return;
            }

            _kbAge += dt;
            if (_kbPending) ResolveKillBannerVictim(m);
            if (_kbAge >= KillBannerSeconds || !m.IsAlive)
            {
                _kbAge = -1f;
                _kbRoot.style.display = DisplayStyle.None;
                return;
            }

            _kbRoot.style.display = DisplayStyle.Flex;
            int tier = HitFeel.KillTier(_kbChain);
            bool named = !string.IsNullOrEmpty(_kbName.text);
            if (!named) _kbName.text = Loc.Tr("Hạ gục"); // chưa thấy dòng killfeed: vẫn báo hạ
            _kbName.style.fontSize = KbTierSize[tier];
            _kbName.style.color = _kbHeadshot ? KbGold : Color.white;
            _kbChainLabel.text = _kbChain >= 2 ? "×" + _kbChain : string.Empty;
            _kbChainLabel.style.display = _kbChain >= 2 ? DisplayStyle.Flex : DisplayStyle.None;
            _kbHead.text = _kbHeadshot ? Loc.Tr("Phát vào đầu").ToUpperInvariant() : string.Empty;
            _kbHead.style.display = _kbHeadshot ? DisplayStyle.Flex : DisplayStyle.None;
            _kbXp.text = "+" + _kbXpAmount;

            float u = _kbAge / KillBannerSeconds;
            float fade = u > 0.75f ? Mathf.Clamp01((1f - u) / 0.25f) : 1f;
            float pop = _kbAge < 0.14f ? Mathf.Lerp(1.45f, 1f, _kbAge / 0.14f) : 1f; // vọt vào rồi lắng
            _kbRoot.style.opacity = fade;
            _kbRoot.style.scale = new StyleScale(new Scale(new Vector3(pop, pop, 1f)));
            // "+XP" bay lên khỏi tên rồi mờ.
            _kbXp.style.translate = new StyleTranslate(new Translate(0f, -22f * Mathf.Clamp01(u * 1.6f)));
            _kbXp.style.opacity = Mathf.Clamp01(1.4f - u * 1.4f);
        }

        private void UpdateHurtShock(HudModel m, double now, float dt)
        {
            if (_hfFlashAge >= 0f)
            {
                _hfFlashAge += dt;
                if (_hfFlashAge >= _hfFlashLife || !m.IsAlive) _hfFlashAge = -1f;
            }

            if (_hfVeilAge >= 0f)
            {
                _hfVeilAge += dt;
                if (_hfVeilAge >= _hfVeilLife || !m.IsAlive) _hfVeilAge = -1f;
            }

            if (m.IsAlive)
            {
                var marks = m.Hurts.Marks;
                int youngest = -1;
                for (int i = 0; i < marks.Count; i++)
                {
                    if (youngest < 0 || marks[i].Age < marks[youngest].Age) youngest = i;
                }

                if (youngest >= 0)
                {
                    double born = now - marks[youngest].Age;
                    if (born > _kfLastHurtBorn + 0.004)
                    {
                        _kfLastHurtBorn = born;
                        OnHurtShock(marks[youngest].Amount, now, marks[youngest].Head);
                        OnGoreEdgeHit(marks[youngest], m);
                    }
                }
            }

            SetLayer(_hfFlash, HurtFlashLevel);
            SetLayer(_hfVeil, HurtVeilLevel);
        }

        private static void SetLayer(VisualElement e, float a)
        {
            DisplayStyle d = a > 0.002f ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != d) e.style.display = d;
            if (d == DisplayStyle.Flex) e.style.opacity = a;
        }

        /// <summary>Một cú bị bắn mới: đầu = chớp trắng 80 ms + màn mờ phai 1–2 s; thân = chớp đỏ nhẹ 50 ms (giới hạn tần suất).</summary>
        private void OnHurtShock(float amount, double now, bool? explicitHead = null)
        {
            bool head = HurtFeel.IsHeadHit(amount, false, explicitHead);
            HurtShockGate.Shock shock = _kfGate.Allow(now * 1000.0, head, out float scale);
            if (shock == HurtShockGate.Shock.None) return;

            bool headShock = shock == HurtShockGate.Shock.Head;
            float intensity = HurtFeel.Intensity(amount, headShock) * scale;
            _hfFlashAge = 0f;
            _hfFlashLife = HurtFeel.FlashSeconds(headShock);
            _hfFlashPeak = headShock ? 0.55f * scale : 0.16f * intensity;
            _hfFlash.style.backgroundColor = headShock ? new Color(1f, 0.93f, 0.9f, 1f) : new Color(0.85f, 0.1f, 0.08f, 1f);

            float veilSec = HurtFeel.TinnitusSeconds(intensity, headShock);
            if (veilSec > 0f)
            {
                _hfVeilAge = 0f;
                _hfVeilLife = veilSec;
                _hfVeilPeak = headShock ? 0.3f * scale : 0.1f;
            }
        }

        private void UpdateLowHpBreath(HudModel m, float dt)
        {
            if (_lowHpVignette == null) return;
            bool low = m.IsAlive && m.Hp > 0f && m.Hp < HurtFeel.LowHp;
            if (!low)
            {
                _kfHeartPhase = 0f;
                return;
            }

            _kfHeartPhase += dt / HurtFeel.HeartbeatPeriod(m.Hp);
            _kfHeartPhase -= Mathf.Floor(_kfHeartPhase);
            _lowHpVignette.style.opacity = 0.4f + 0.6f * HurtFeel.HeartbeatPulse(_kfHeartPhase);
        }
    }
}
