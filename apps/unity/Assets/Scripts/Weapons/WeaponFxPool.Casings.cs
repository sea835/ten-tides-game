using UnityEngine;

namespace TenTides.Weapons
{
    /// <summary>
    /// Vỏ đạn đúng cỡ thật theo loại đạn (VIS-FX-COMBAT): mesh tiện (súng trường thắt cổ có gờ, súng ngắn thẳng, shotgun nhựa đỏ +
    /// đế đồng), vật liệu đồng thau PBR (metallic 1, smoothness 0,62). Cỡ (dài × đường kính, mm): 9 mm 19,2 × 9,9; .45 ACP 22,8 × 12;
    /// 5,56 44,7 × 9,6; 7,62×39 38,7 × 11,3; 7,62×54R 53,7 × 12,4; .300 WM 66,5 × 13; 12ga 70 × 20,5.
    /// Loại đạn của phát bắn đặt qua <see cref="SetShotAmmo"/> (WeaponController gọi trước SpawnShotEffects); không có thì suy từ lớp súng.
    /// </summary>
    public sealed partial class WeaponFxPool
    {
        /// <summary>Dạng mesh vỏ.</summary>
        public enum CasingForm
        {
            Rifle = 0,
            Pistol = 1,
            Shotshell = 2,
        }

        /// <summary>Cỡ vỏ một loại đạn (mét).</summary>
        public readonly struct CasingCaliber
        {
            public readonly float Length;
            public readonly float Diameter;
            public readonly CasingForm Form;

            public CasingCaliber(float lengthMm, float diameterMm, CasingForm form)
            {
                Length = lengthMm * 0.001f;
                Diameter = diameterMm * 0.001f;
                Form = form;
            }
        }

        private static readonly CasingCaliber Cal9mm = new CasingCaliber(19.15f, 9.93f, CasingForm.Pistol);
        private static readonly CasingCaliber Cal45 = new CasingCaliber(22.8f, 12.0f, CasingForm.Pistol);
        private static readonly CasingCaliber Cal556 = new CasingCaliber(44.7f, 9.6f, CasingForm.Rifle);
        private static readonly CasingCaliber Cal762x39 = new CasingCaliber(38.7f, 11.35f, CasingForm.Rifle);
        private static readonly CasingCaliber Cal762x54 = new CasingCaliber(53.7f, 12.4f, CasingForm.Rifle);
        private static readonly CasingCaliber Cal300 = new CasingCaliber(66.5f, 13.0f, CasingForm.Rifle);
        private static readonly CasingCaliber Cal12g = new CasingCaliber(70f, 20.5f, CasingForm.Shotshell);

        private string _shotAmmo;
        private string _shotAmmoClass;
        private MeshFilter[] _casingMf;
        private MeshRenderer[] _casingMr;
        private int[] _casingForm;
        private Mesh[] _casingMeshes;
        private Material[] _casingMatsBrass;
        private Material[] _casingMatsShell;

        /// <summary>Cỡ vỏ của phát gần nhất (test/ảnh).</summary>
        public CasingCaliber LastCasingCaliber { get; private set; }

        /// <summary>Loại đạn + lớp súng của phát sắp bắn (gọi trước SpawnMuzzleFx/SpawnCasing của phát đó).</summary>
        public void SetShotAmmo(string ammo, string weaponClass)
        {
            _shotAmmo = ammo;
            _shotAmmoClass = weaponClass;
        }

        /// <summary>Cỡ vỏ theo loại đạn (ammo của weapons.json) và lớp súng; <paramref name="legacySize"/> dùng khi không biết đạn.</summary>
        public static CasingCaliber CaliberFor(string ammo, string weaponClass, float legacySize = 1f)
        {
            switch (ammo)
            {
                case "9mm": return Cal9mm;
                case "45acp": return Cal45;
                case "556": return Cal556;
                case "762": return weaponClass == "lmg" || weaponClass == "sniper" ? Cal762x54 : Cal762x39;
                case "300": return Cal300;
                case "12g": return Cal12g;
            }

            switch (weaponClass)
            {
                case "pistol":
                case "smg": return Cal9mm;
                case "shotgun": return Cal12g;
                case "sniper": return Cal300;
                case "dmr":
                case "lmg": return Cal762x54;
                case "ar": return Cal556;
            }

            return legacySize < 0.9f ? Cal9mm : (legacySize > 1.1f ? Cal762x54 : Cal556);
        }

        private void CasingSetup()
        {
            _casingMeshes = new[]
            {
                Resources.Load<Mesh>(CfxFolder + "Mesh_Cfx_CasingRifle"),
                Resources.Load<Mesh>(CfxFolder + "Mesh_Cfx_CasingPistol"),
                Resources.Load<Mesh>(CfxFolder + "Mesh_Cfx_Shell"),
            };
            Material brass = Resources.Load<Material>(CfxFolder + "Mat_Cfx_Brass");
            Material hull = Resources.Load<Material>(CfxFolder + "Mat_Cfx_ShellHull");
            if (brass == null) brass = _casingMat;
            if (hull == null) hull = brass;
            _casingMatsBrass = new[] { brass };
            _casingMatsShell = new[] { brass, hull };
            _casingMf = new MeshFilter[MaxCasings];
            _casingMr = new MeshRenderer[MaxCasings];
            _casingForm = new int[MaxCasings];
            for (int i = 0; i < MaxCasings; i++)
            {
                _casingMf[i] = _casings[i].Go.GetComponent<MeshFilter>();
                _casingMr[i] = _casings[i].Go.GetComponent<MeshRenderer>();
                _casingMr[i].receiveShadows = true;
                _casingForm[i] = -1;
            }
        }

        /// <summary>Gắn mesh/vật liệu đúng dạng vỏ cho khe <paramref name="slot"/>; trả về scale (đk, dài, đk) theo mesh đơn vị.</summary>
        private Vector3 ApplyCaliber(int slot, in CasingCaliber cal)
        {
            Mesh m = _casingMeshes != null ? _casingMeshes[(int)cal.Form] : null;
            if (m == null)
            {
                // Mesh cũ (trụ 9 × 45 mm): scale tương đối.
                return new Vector3(cal.Diameter / 0.009f, cal.Length / 0.045f, cal.Diameter / 0.009f);
            }

            if (_casingForm[slot] != (int)cal.Form)
            {
                _casingForm[slot] = (int)cal.Form;
                _casingMf[slot].sharedMesh = m;
                _casingMr[slot].sharedMaterials = cal.Form == CasingForm.Shotshell ? _casingMatsShell : _casingMatsBrass;
            }

            return new Vector3(cal.Diameter, cal.Length, cal.Diameter);
        }

        /// <summary>Bán kính chạm đất của vỏ (m) theo scale đang dùng.</summary>
        private float CasingRadius(in Vector3 scale) => _casingMeshes != null && _casingMeshes[0] != null ? scale.x * 0.5f : 0.005f * scale.x;
    }
}
