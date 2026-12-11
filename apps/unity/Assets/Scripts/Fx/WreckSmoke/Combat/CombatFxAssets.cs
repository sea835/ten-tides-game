using UnityEngine;

namespace TenTides.WreckSmoke
{
    /// <summary>
    /// Vật liệu/mesh của hiệu ứng khói lửa mới, nạp một lần từ Resources ("CombatFx/…", thư mục
    /// Assets/Materials/Fx/Resources/CombatFx do TenTides.VFX.Editor.CombatFxGenerator sinh) nên có trong bản build. Không Shader.Find.
    /// </summary>
    public static class CombatFxAssets
    {
        public const string Folder = "CombatFx/";
        public const string SmokeLit = "Mat_Cfx_SmokeLit";
        public const string SmokeNear = "Mat_Cfx_SmokeNear";
        public const string Fire = "Mat_Cfx_Fire";
        public const string FlashWorld = "Mat_Cfx_FlashWorld";
        public const string FlashView = "Mat_Cfx_FlashView";
        public const string Glow = "Mat_Cfx_Glow";
        public const string GlowView = "Mat_Cfx_GlowView";
        public const string Spark = "Mat_Cfx_Spark";
        public const string Tracer = "Mat_Cfx_Tracer";
        public const string Ring = "Mat_Cfx_Ring";
        public const string Debris = "Mat_Cfx_Debris";
        public const string Brass = "Mat_Cfx_Brass";
        public const string ShellHull = "Mat_Cfx_ShellHull";
        public const string MeshCasingRifle = "Mesh_Cfx_CasingRifle";
        public const string MeshCasingPistol = "Mesh_Cfx_CasingPistol";
        public const string MeshShell = "Mesh_Cfx_Shell";
        public const string MeshChunk = "Mesh_Cfx_Chunk";

        /// <summary>Tất cả vật liệu hạt (để test kiểm cờ pha trộn).</summary>
        public static readonly string[] ParticleMaterials = { SmokeLit, SmokeNear, Fire, FlashWorld, FlashView, Glow, GlowView, Spark, Tracer, Ring };

        public static Material Mat(string name) => Resources.Load<Material>(Folder + name);
        public static Mesh Mesh(string name) => Resources.Load<Mesh>(Folder + name);
    }
}
