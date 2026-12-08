using UnityEngine;

namespace TenTides.Settings
{
    /// <summary>Gắn trong cảnh để đưa vật liệu decal (DecalLibrary) cho các pool hiệu ứng dùng chung.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)] // phải đặt Active trước khi các pool (VehicleFxPool, WeaponFxPool) Prewarm
    public sealed class RenderSetup : MonoBehaviour
    {
        [SerializeField] private DecalLibrary decalLibrary;

        private void Awake()
        {
            if (decalLibrary != null)
            {
                DecalLibrary.Active = decalLibrary;
            }
        }

        private void OnDestroy()
        {
            if (decalLibrary != null && DecalLibrary.Active == decalLibrary)
            {
                DecalLibrary.Active = null;
            }
        }
    }
}
