using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Kính ngắm liền không phóng đại (AWM chưa lắp ống): thân ống đặc che mất đường ngắm, nên lúc áp mắt tắt thân ("optic")
    /// và bật khung ngắm ("ads": vành ống + chữ thập). Súng không có node "ads" thì không làm gì.
    /// </summary>
    public sealed partial class WeaponViewModel
    {
        private const float ScopeEyeAt = 0.8f;

        private Transform _scopeTube, _scopePicture;

        private void ScopeOnRebuild()
        {
            // Lắp ống ngắm phụ kiện thì HideBuiltinOptic tắt cả hai, không đụng nữa.
            bool builtin = string.IsNullOrEmpty(_sightId);
            _scopePicture = builtin ? FindChildByName(_gunVisualRoot, "ads") : null;
            _scopeTube = _scopePicture != null ? FindChildByName(_gunVisualRoot, "optic") : null;
        }

        private void UpdateScopePicture()
        {
            if (_scopePicture == null || _scopeTube == null) return;
            bool atEye = _aim > ScopeEyeAt;
            if (_scopePicture.gameObject.activeSelf != atEye) _scopePicture.gameObject.SetActive(atEye);
            if (_scopeTube.gameObject.activeSelf == atEye) _scopeTube.gameObject.SetActive(!atEye);
        }
    }
}
