using TenTides.Audio;
using TenTides.Core.Combat;
using TenTides.Core.Movement;
using TenTides.Core.Protocol;
using TenTides.Localization;
using TenTides.Net.Schema;
using TenTides.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TenTides.Weapons
{
    /// <summary>Đèn gắn súng ở máy mình: phím N / LB+RB, gửi `light`, phản hồi ngay rồi theo bit `GAIT.light` của server.</summary>
    public sealed partial class WeaponController
    {
        private readonly LightSwitch _lightSwitch = new LightSwitch();
        private bool _lightShown;
        private HudView _lightHud;

        public bool LightShown => _lightShown;

        private void LightStep(double nowMs, PlayerState me, string atts, bool alive)
        {
            bool hasLamp = alive && HasLamp(atts);
            bool server = me != null && (me.gait & MoveProtocol.GAIT_LIGHT) != 0;
            double now = nowMs / 1000.0;
            InputAction key = playerMotor.Input != null ? playerMotor.Input.Player.Light : null;
            bool alt = Keyboard.current != null && Keyboard.current.altKey.isPressed; // Alt+N là nhạc
            if (alive && !alt && key != null && key.WasPressedThisFrame() && !viewModel.BagOpen)
            {
                if (!hasLamp) Hud()?.Model.ShowToast(Loc.Tr("Súng chưa gắn đèn"));
                else if (_lightSwitch.Press(true, server, now, out bool on))
                {
                    var msg = new LightMessage { on = on };
                    if (netClient != null && netClient.IsConnected && MessageValidator.Validate(msg) == null)
                        _ = netClient.Room.Send(MessageNames.Light, msg.ToWire());
                    AudioEngine.Instance?.PlaySample("mech_dryfire", bus: Bus.Weapons, volume: 0.35f, priority: VoicePriority.Self);
                }
            }

            bool shown = _lightSwitch.Shown(hasLamp, server, now) || (alive && Flashlight.SmokeForced);
            if (shown == _lightShown) return;
            _lightShown = shown;
            if (Hud() != null) _lightHud.Model.LightOn = shown;
        }

        private static bool HasLamp(string atts) => !string.IsNullOrEmpty(atts) && atts.Contains(Flashlight.Id);

        /// <summary>-tt-light: gắn thêm đèn vào hình súng dù kit chưa có.</summary>
        private static string LampAtts(string atts) =>
            !Flashlight.SmokeForced || HasLamp(atts) ? atts : string.IsNullOrEmpty(atts) ? Flashlight.Id : atts + "," + Flashlight.Id;

        private HudView Hud()
        {
            if (_lightHud == null) _lightHud = FindFirstObjectByType<HudView>();
            return _lightHud;
        }
    }
}
