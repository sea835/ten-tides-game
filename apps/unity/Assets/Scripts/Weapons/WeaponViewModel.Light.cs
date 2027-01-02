using TenTides.Core.Combat;
using TenTides.Map.Lab;
using UnityEngine;
using UnityEngine.Rendering;

namespace TenTides.Weapons
{
    /// <summary>
    /// Đèn gắn súng góc nhìn một: đèn spot đi theo nòng (kể cả khi giật), và làm tối súng + tay khi đứng trong vùng mất điện
    /// (camera súng không qua lượt độ hở trời, nên hạ màu nền của chính súng và tay).
    /// </summary>
    public sealed partial class WeaponViewModel
    {
        private Light _spot;
        private Transform _lampModel;
        private Material _lampBody;
        private const float GunDarkScale = 0.16f; // camera súng không đổ bóng, không qua lượt độ hở trời
        private const float GunSpillScale = 0.34f; // đèn mình bật: súng hắt sáng nhẹ
        private float _gunDark = 1f; // hệ số màu nền đang ghi đè (1 = không)
        private float _near = 1f;
        private MaterialPropertyBlock _darkBlock;

        /// <summary>Đèn đang chiếu (WeaponController.Light.cs đặt; chỉ góc nhìn một).</summary>
        public bool LampOn;

        public Light LampSpot => _spot;

        private void BuildLamp(GunSpecs.Spec spec, Vector3 muzzleBase)
        {
            _lampModel = null;
            _gunDark = 1f; // renderer mới: ghi đè lại
            if (!HasAttachment(_atts, Flashlight.Id)) return;
            _lampBody = ResolveGearMaterial("gear:metal") ?? _procGunMat;
            _lampModel = Flashlight.Build(_gunVisualRoot, Flashlight.Mount(muzzleBase, _weaponClass == "pistol"), _lampBody, viewLayer);
        }

        private void UpdateLamp()
        {
            UpdateGunDark();
            if (_lampModel != null) Flashlight.SetLit(_lampModel, LampOn, _lampBody);
            if (!LampOn || mainCamera == null)
            {
                if (_spot != null) _spot.enabled = false;
                return;
            }

            if (_spot == null) _spot = Flashlight.CreateSpot(transform, true);
            Transform cam = mainCamera.transform;
            bool gun = _root != null && _root.gameObject.activeSelf && _muzzleRef != null;
            Vector3 dir = gun ? _gunG.forward : cam.forward;
            Vector3 at = gun ? _muzzleRef.position + dir * 0.03f : cam.position + cam.forward * 0.3f - cam.up * 0.08f;
            // Nòng chọc vào tường thì kéo đèn lại, không thì nó chiếu từ trong tường.
            Vector3 to = at - cam.position;
            if (Physics.Raycast(cam.position, to.normalized, out RaycastHit hit, to.magnitude + 0.1f, ~(1 << viewLayer), QueryTriggerInteraction.Ignore))
                at = cam.position + to.normalized * Mathf.Max(0f, hit.distance - 0.12f);
            // Mỗi khung một tia (không cấp phát); làm mượt theo log (~0,15 s) để quét qua khung cửa không giật sáng.
            float target = Physics.Raycast(at, dir, out RaycastHit wall, (float)LampExposure.FullDistance, ~(1 << viewLayer), QueryTriggerInteraction.Ignore)
                ? LampExposure.NearDim(wall.distance) : 1f;

            _spot.transform.SetPositionAndRotation(at, Quaternion.LookRotation(dir, cam.up));
            _near = _spot.enabled ? _near * Mathf.Pow(target / _near, 1f - Mathf.Exp(-Time.deltaTime / 0.05f)) : target;
            _spot.intensity = Flashlight.Intensity * _near * Mathf.Lerp(0.35f, 1f, Flashlight.Darkness(cam.position));
            _spot.enabled = true;
        }

        private void OnDisable()
        {
            if (_spot != null) _spot.enabled = false;
        }

        /// <summary>Hạ màu nền của súng và tay (ghi đè theo renderer, không sửa vật liệu); chỉ làm khi đổi trạng thái.</summary>
        private void UpdateGunDark()
        {
            float scale = mainCamera != null && LabStructure.IsDark(mainCamera.transform.position) ? (LampOn ? GunSpillScale : GunDarkScale) : 1f;
            if (scale == _gunDark || _gunG == null) return;
            _gunDark = scale;
            bool dark = scale < 1f;
            _darkBlock ??= new MaterialPropertyBlock();
            foreach (Renderer r in _gunG.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (!dark || m == null || m.renderQueue >= (int)RenderQueue.Transparent || !m.HasProperty("_BaseColor") || r.name == "Lens")
                    {
                        r.SetPropertyBlock(null, i);
                        continue;
                    }
                    Color c = m.GetColor("_BaseColor") * scale;
                    c.a = 1f;
                    _darkBlock.SetColor("_BaseColor", c);
                    _darkBlock.SetFloat("_Smoothness", 0.1f);
                    _darkBlock.SetFloat("_Metallic", 0f);
                    r.SetPropertyBlock(_darkBlock, i);
                }
            }
        }
    }
}
