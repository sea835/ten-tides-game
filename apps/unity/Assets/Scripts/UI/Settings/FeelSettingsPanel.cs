using System;
using TenTides.Localization;
using TenTides.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace TenTides.UI.Settings
{
    /// <summary>
    /// Mục "HIỆU ỨNG CẢM GIÁC" của tab Đồ hoạ: sáu hiệu ứng (nòng nóng, rung vai, bị thương, chromatic, motion blur, DOF), mỗi cái
    /// một công tắc và một thanh cường độ 0–150%. Gắn vào các phần tử đặt tên <c>gfx-feel-&lt;id&gt;</c> (công tắc),
    /// <c>gfx-feel-&lt;id&gt;-val</c> (chữ Bật/Tắt), <c>gfx-feel-&lt;id&gt;-amt</c> (thanh) và <c>gfx-feel-&lt;id&gt;-amt-val</c>
    /// trong SettingsMenu.uxml; ghi thẳng vào GameSettings (áp ngay, tự lưu). Không có TS tương ứng (Unity thuần).
    /// </summary>
    public sealed class FeelSettingsPanel
    {
        /// <summary>Tên phần tử theo thứ tự <see cref="FeelEffect"/>.</summary>
        public static readonly string[] Ids = { "barrelheat", "gunkick", "hurt", "chromatic", "motionblur", "dof" };

        private const float AmountStep = 0.05f;

        private sealed class Row
        {
            public FeelEffect Effect;
            public Toggle Toggle;
            public Label ToggleVal;
            public VisualElement AmountRow;
            public Slider Slider;
            public Label SliderVal;
        }

        private readonly Row[] _rows = new Row[Ids.Length];
        private Func<bool> _isSyncing;

        /// <summary>Số hàng tìm thấy đủ cả công tắc lẫn thanh (test: phải bằng 6).</summary>
        public int BoundRows
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _rows.Length; i++)
                {
                    if (_rows[i] != null && _rows[i].Toggle != null && _rows[i].Slider != null) n++;
                }

                return n;
            }
        }

        /// <summary>Tìm phần tử và đăng ký callback. <paramref name="isSyncing"/>: true khi UI đang được đồng bộ từ cài đặt.</summary>
        public void Bind(VisualElement overlay, Func<bool> isSyncing)
        {
            _isSyncing = isSyncing ?? (() => false);
            for (int i = 0; i < Ids.Length; i++)
            {
                string id = Ids[i];
                var row = new Row
                {
                    Effect = (FeelEffect)i,
                    Toggle = overlay.Q<Toggle>("gfx-feel-" + id),
                    ToggleVal = overlay.Q<Label>("gfx-feel-" + id + "-val"),
                    AmountRow = overlay.Q<VisualElement>("gfx-feel-" + id + "-amt-row"),
                    Slider = overlay.Q<Slider>("gfx-feel-" + id + "-amt"),
                    SliderVal = overlay.Q<Label>("gfx-feel-" + id + "-amt-val"),
                };
                _rows[i] = row;
                FeelEffect effect = row.Effect;

                row.Toggle?.RegisterValueChangedCallback(evt =>
                {
                    if (_isSyncing()) return;
                    bool v = evt.newValue;
                    GameSettings.Update((ref GameSettingsData d) => SetOn(ref d, effect, v));
                });

                row.Slider?.RegisterValueChangedCallback(evt =>
                {
                    if (_isSyncing()) return;
                    float v = Mathf.Clamp(Mathf.Round(evt.newValue / AmountStep) * AmountStep, GameSettings.MinFeelAmount, GameSettings.MaxFeelAmount);
                    GameSettings.Update((ref GameSettingsData d) => SetAmount(ref d, effect, v));
                });
            }
        }

        /// <summary>Đồng bộ công tắc/thanh từ cài đặt (không bắn lại callback).</summary>
        public void Sync(in GameSettingsData data)
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                Row row = _rows[i];
                if (row == null) continue;
                bool on = GetOn(in data, row.Effect);
                float amt = GetAmount(in data, row.Effect);
                row.Toggle?.SetValueWithoutNotify(on);
                if (row.ToggleVal != null) row.ToggleVal.text = on ? Loc.Tr("Bật") : Loc.Tr("Tắt");
                row.Slider?.SetValueWithoutNotify(amt);
                if (row.SliderVal != null) row.SliderVal.text = $"{Mathf.RoundToInt(amt * 100f)}%";
                row.AmountRow?.EnableInClassList("disabled", !on);
                row.Slider?.SetEnabled(on);
            }
        }

        /// <summary>Đưa mọi hiệu ứng cảm giác về mặc định (nút "Mặc định tab này" của tab Đồ hoạ).</summary>
        public static void ResetToDefaults(ref GameSettingsData cur, in GameSettingsData defaults)
        {
            for (int i = 0; i < Ids.Length; i++)
            {
                var e = (FeelEffect)i;
                SetOn(ref cur, e, GetOn(in defaults, e));
                SetAmount(ref cur, e, GetAmount(in defaults, e));
            }
        }

        public static bool GetOn(in GameSettingsData d, FeelEffect e)
        {
            switch (e)
            {
                case FeelEffect.BarrelHeat: return d.feelBarrelHeat;
                case FeelEffect.GunKick: return d.feelGunKick;
                case FeelEffect.Hurt: return d.feelHurt;
                case FeelEffect.Chromatic: return d.feelChromatic;
                case FeelEffect.MotionBlur: return d.feelMotionBlur;
                default: return d.feelDof;
            }
        }

        public static float GetAmount(in GameSettingsData d, FeelEffect e)
        {
            switch (e)
            {
                case FeelEffect.BarrelHeat: return d.feelBarrelHeatAmount;
                case FeelEffect.GunKick: return d.feelGunKickAmount;
                case FeelEffect.Hurt: return d.feelHurtAmount;
                case FeelEffect.Chromatic: return d.feelChromaticAmount;
                case FeelEffect.MotionBlur: return d.feelMotionBlurAmount;
                default: return d.feelDofAmount;
            }
        }

        public static void SetOn(ref GameSettingsData d, FeelEffect e, bool v)
        {
            switch (e)
            {
                case FeelEffect.BarrelHeat: d.feelBarrelHeat = v; break;
                case FeelEffect.GunKick: d.feelGunKick = v; break;
                case FeelEffect.Hurt: d.feelHurt = v; break;
                case FeelEffect.Chromatic: d.feelChromatic = v; break;
                case FeelEffect.MotionBlur: d.feelMotionBlur = v; break;
                default: d.feelDof = v; break;
            }
        }

        public static void SetAmount(ref GameSettingsData d, FeelEffect e, float v)
        {
            switch (e)
            {
                case FeelEffect.BarrelHeat: d.feelBarrelHeatAmount = v; break;
                case FeelEffect.GunKick: d.feelGunKickAmount = v; break;
                case FeelEffect.Hurt: d.feelHurtAmount = v; break;
                case FeelEffect.Chromatic: d.feelChromaticAmount = v; break;
                case FeelEffect.MotionBlur: d.feelMotionBlurAmount = v; break;
                default: d.feelDofAmount = v; break;
            }
        }
    }
}
