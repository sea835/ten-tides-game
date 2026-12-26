using TenTides.Core.Fire;
using TenTides.Core.Weapons;

namespace TenTides.Weapons
{
    /// <summary>
    /// Ép khẩu và tư thế lên HÌNH góc nhìn thứ nhất (cờ -tt-gun của bài kiểm bản build). Dùng bản sao tư thế / trạng thái bắn
    /// nên không đụng luật bắn, không gửi gì cho server.
    /// </summary>
    public sealed partial class WeaponViewModel
    {
        /// <summary>Phần băng đạn đang rút ra giữa chừng (0,12–0,30 là lúc rút, sau đó ẩn).</summary>
        public const double ShowcaseReloadProgress = 0.22;

        private WeaponDef _showDef;
        private bool _showReload;
        private readonly FireStance _showStance = new FireStance { FirstPerson = true };
        private readonly FireState _showFire = new FireState();

        /// <summary><paramref name="pose"/>: hip | ads | reload. <paramref name="def"/> null thì thôi ép.</summary>
        public void SetShowcase(WeaponDef def, string pose)
        {
            _showDef = def;
            _showReload = pose == "reload";
            _showStance.Aiming = pose == "ads";
            _showStance.AdsT = _showStance.Aiming ? 1 : 0;
        }

        private void ApplyShowcase(double nowMs, ref WeaponDef def, ref string sightId, ref string atts, ref int magCount,
            ref FireState fireState, ref FireStance stance)
        {
            if (_showDef == null) return;
            def = _showDef;
            sightId = "";
            atts = "";
            magCount = def.Mag;
            _showFire.Gun.ReloadDur = def.Reload;
            // Đứng yên tại một mốc nạp đạn để ảnh chụp lúc nào cũng như nhau.
            _showFire.Gun.ReloadUntil = _showReload ? nowMs + def.Reload * 1000 * (1 - ShowcaseReloadProgress) : 0;
            fireState = _showFire;
            stance = _showStance;
        }
    }
}
