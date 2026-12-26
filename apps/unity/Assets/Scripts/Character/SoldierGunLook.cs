using TenTides.Weapons;
using UnityEngine;

namespace TenTides.Character
{
    /// <summary>
    /// Súng cầm trên lính (góc nhìn ba) phải trông như súng góc nhìn thứ nhất: GLB súng không có UV và dùng vật liệu giữ chỗ
    /// "gear:*" (xám 0,8 → trắng bệch, mặt phẳng bắt sáng thành "tấm trắng"). Làm như WeaponViewModel: UV hộp + vật liệu gear_* thật.
    /// </summary>
    public static class SoldierGunLook
    {
        public static void Apply(GameObject gun)
        {
            if (gun == null) return;
            // Tên do SoldierAnimator đặt ("Weapon_{id}"); bản Instantiate thẳng từ GLB là "gun_{id}(Clone)".
            string name = gun.name.Replace("(Clone)", "");
            GunSpecs.ApplyBakedMaterial(gun.transform, name.Substring(name.LastIndexOf('_') + 1));
            SoldierGearLibrary lib = SoldierGearLibrary.Current;
            Renderer[] rends = gun.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rends.Length; i++)
            {
                Renderer r = rends[i];
                if (r is MeshRenderer)
                {
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) mf.sharedMesh = GunMeshUvCache.GetOrBuildBoxUvMesh(mf.sharedMesh);
                }

                if (lib == null) continue;
                Material[] shared = r.sharedMaterials;
                bool changed = false;
                for (int k = 0; k < shared.Length; k++)
                {
                    Material src = shared[k];
                    if (src == null || !src.name.StartsWith("gear:", System.StringComparison.OrdinalIgnoreCase)) continue;
                    string key = src.name.Substring(5).Replace(" (Instance)", "").Trim().ToLowerInvariant();
                    Material m = lib.GunGearFor(key == "polymer" ? "poly" : key);
                    if (m == null) continue;
                    shared[k] = m;
                    changed = true;
                }
                if (changed) r.sharedMaterials = shared;
            }
        }
    }
}
