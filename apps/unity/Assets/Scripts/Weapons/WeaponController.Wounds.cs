using TenTides.Core.Combat;
using TenTides.Core.Movement;
using TenTides.Core.Weapons;
using TenTides.Localization;
using TenTides.Net.Schema;
using TenTides.Player;
using TenTides.UI;
using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Vết thương ở phía súng: mất tay / đang kéo người thì chỉ súng lục, thay đạn một tay hạ súng xuống đùi, tay bị thương thay đạn
    /// chậm hơn, và đưa tiến độ garô / kéo lên HUD.
    /// </summary>
    public sealed partial class WeaponController
    {
        private double _woundSwitchAt;
        private float _woundReloadPose;
        private int _tqBits = -1;
        private float _tqTime = 9f;
        private HudView _woundHud;
        private bool _woundHudShown;

        private int WoundBits => playerMotor != null ? playerMotor.Wounds : 0;

        private void WoundGate(double nowMs, PlayerState me, WeaponDef def, bool connected)
        {
            if (def == null || WoundActRules.CanFire(def.Class, WoundBits, playerMotor.WoundAid.Dragging)) return;
            _fireState.Input.Held = false;
            _fireState.Input.Pressed = false;
            _fireState.Input.PressedAt = 0.0;
            _fireState.Input.FireAfterReload = false;
            if (me?.kit != null && !string.IsNullOrEmpty(me.kit.pistol) && me.kit.active != "pistol" && nowMs - _woundSwitchAt > 1000.0)
            {
                _woundSwitchAt = nowMs;
                SwitchToSlot("pistol", me.kit, connected);
            }
        }

        private void WoundScaleReload(double nowMs)
        {
            double k = WoundState.WoundReload(WoundBits);
            if (k <= 1.0) return;
            _fireState.Gun.ReloadDur *= k;
            _fireState.Gun.ReloadUntil = nowMs + _fireState.Gun.ReloadDur * 1000.0;
        }

        /// <summary>Gọi sau UpdateViewModel (vị trí súng được đặt lại mỗi khung nên cộng thêm không tích luỹ).</summary>
        private void WoundViewPose(double nowMs, float dt)
        {
            bool oneHandReload = !WoundState.CanTwoHand(WoundBits) && _fireState.Gun.ReloadUntil > nowMs;
            _woundReloadPose = Mathf.MoveTowards(_woundReloadPose, oneHandReload ? 1f : 0f, dt * 5f);
            Transform gun = viewModel.GunGroup;

            // Garô vừa xong: súng hạ sang bên và giật hai nhịp như đang siết dây.
            int bits = WoundBits;
            if (_tqBits >= 0 && (bits & ~_tqBits & WoundState.Bits.Tourniquet) != 0) _tqTime = 0f;
            _tqBits = bits;
            if (_tqTime < 1.1f && gun != null)
            {
                float k = Mathf.Clamp01(_tqTime / 0.2f) * Mathf.Clamp01((1.1f - _tqTime) / 0.25f);
                gun.localPosition += new Vector3(0f, -0.16f + Mathf.Abs(Mathf.Sin(_tqTime * 9f)) * 0.05f, -0.06f) * k;
                gun.localRotation *= Quaternion.Euler(20f * k, 0f, -35f * k);
                _tqTime += dt;
            }

            if (_woundReloadPose <= 0f || gun == null) return;
            float w = Mathf.SmoothStep(0f, 1f, _woundReloadPose);
            gun.localPosition += new Vector3(0f, -0.13f, -0.05f) * w; // kẹp súng xuống đùi
            gun.localRotation *= Quaternion.Euler(28f * w, 0f, -18f * w);
        }

        private void WoundHudStep()
        {
            WoundActions aid = playerMotor != null ? playerMotor.WoundAid : null;
            bool show = aid != null && aid.Act != WoundAct.None && !(aid.Act == WoundAct.AidSelf && aid.Progress <= 0f); // gợi ý garô mình là của HUD
            if (!show && !_woundHudShown) return;
            if (_woundHud == null) _woundHud = FindFirstObjectByType<HudView>();
            if (_woundHud == null) return;
            _woundHudShown = show;
            if (!show)
            {
                _woundHud.Model.SetAction("", -1f);
                return;
            }

            bool doing = aid.Progress > 0f;
            string text = aid.Act == WoundAct.Repair ? (doing ? Loc.Tr("Đang sửa máy phát…") : Loc.Tr("Giữ E: sửa máy phát"))
                : aid.Act == WoundAct.AidSelf ? Loc.Tr("Đang garô…")
                : aid.Act == WoundAct.AidMate ? (doing ? Loc.Tr("Đang garô đồng đội…") : Loc.Tr("Giữ E để garô đồng đội"))
                : doing ? Loc.Tr("Đang kéo đồng đội") : Loc.Tr("Giữ E để kéo đồng đội");
            _woundHud.Model.SetAction(text, aid.Progress);
        }
    }
}
