namespace TenTides.WreckSmoke
{
    /// <summary>Loại vụ nổ (quyết định cỡ và số lớp hạt). Ánh xạ từ BoomMessage.kind ở <see cref="ExplosionProfile.KindOfBoom"/>.</summary>
    public enum ExplosionKind
    {
        /// <summary>Lựu đạn nổ / M203 (BoomMessage "frag"): quả cầu lửa ~4 m.</summary>
        Grenade = 0,
        /// <summary>Mìn chống tăng / C4 (BoomMessage "mine"): ~6 m, nhiều đất.</summary>
        Mine = 1,
        /// <summary>Đạn pháo, cối, đạn tăng, RPG chạm đất (BoomMessage "shell"): ~9–10 m.</summary>
        Shell = 2,
        /// <summary>Tên lửa trên không (AirFx "end").</summary>
        Rocket = 3,
    }

    /// <summary>
    /// Thông số một loại nổ: bán kính lửa (m), số hạt từng lớp (ở mật độ 1), tuổi khói, đèn chớp. Dữ liệu thuần, không cấp phát lúc chạy
    /// (bảng tĩnh dựng một lần).
    /// </summary>
    public sealed class ExplosionProfile
    {
        public ExplosionKind Kind;
        /// <summary>Bán kính quả cầu lửa lúc nở hết (m). Đường kính = 2×.</summary>
        public float FireRadius;
        public int Flash;
        public int Fire;
        public int Smoke;
        public float SmokeLifeMin;
        public float SmokeLifeMax;
        /// <summary>Độ sáng khói (0 đen – 1 trắng) — pháo/mìn đen hơn lựu đạn.</summary>
        public float SmokeShade;
        public int Dust;
        public int Sparks;
        public int Debris;
        public float LightIntensity;
        public float LightRange;
        public float LightSec;
        /// <summary>Bán kính vòng sóng xung kích/bụi mặt đất lúc tan (m).</summary>
        public float RingRadius;

        private static readonly ExplosionProfile[] Table =
        {
            new ExplosionProfile { Kind = ExplosionKind.Grenade, FireRadius = 2.0f, Flash = 2, Fire = 12, Smoke = 16, SmokeLifeMin = 4f, SmokeLifeMax = 6.5f, SmokeShade = 0.22f, Dust = 14, Sparks = 36, Debris = 14, LightIntensity = 45f, LightRange = 14f, LightSec = 0.16f, RingRadius = 6f },
            new ExplosionProfile { Kind = ExplosionKind.Mine, FireRadius = 3.0f, Flash = 2, Fire = 16, Smoke = 22, SmokeLifeMin = 5f, SmokeLifeMax = 7.5f, SmokeShade = 0.16f, Dust = 22, Sparks = 44, Debris = 26, LightIntensity = 65f, LightRange = 20f, LightSec = 0.2f, RingRadius = 9f },
            new ExplosionProfile { Kind = ExplosionKind.Shell, FireRadius = 4.6f, Flash = 3, Fire = 20, Smoke = 28, SmokeLifeMin = 5.5f, SmokeLifeMax = 8f, SmokeShade = 0.12f, Dust = 26, Sparks = 60, Debris = 30, LightIntensity = 90f, LightRange = 30f, LightSec = 0.24f, RingRadius = 13f },
            new ExplosionProfile { Kind = ExplosionKind.Rocket, FireRadius = 2.6f, Flash = 2, Fire = 14, Smoke = 14, SmokeLifeMin = 4f, SmokeLifeMax = 6f, SmokeShade = 0.2f, Dust = 0, Sparks = 40, Debris = 10, LightIntensity = 55f, LightRange = 18f, LightSec = 0.18f, RingRadius = 0f },
        };

        public static ExplosionProfile Of(ExplosionKind kind)
        {
            int i = (int)kind;
            return i >= 0 && i < Table.Length ? Table[i] : Table[0];
        }

        /// <summary>BoomMessage.kind → loại nổ; trả false cho "smoke"/"flash" và chuỗi lạ (không phải quả nổ lửa).</summary>
        public static bool KindOfBoom(string boomKind, out ExplosionKind kind)
        {
            switch (boomKind)
            {
                case "frag": kind = ExplosionKind.Grenade; return true;
                case "mine": kind = ExplosionKind.Mine; return true;
                case "shell": kind = ExplosionKind.Shell; return true;
                default: kind = ExplosionKind.Grenade; return false;
            }
        }

        /// <summary>Mật độ hạt theo khoá chất lượng ("low" / "medium" / "high"): Thấp còn một nửa.</summary>
        public static float DensityOf(string qualityKey) => qualityKey == "low" ? 0.5f : (qualityKey == "high" ? 1.2f : 1f);

        /// <summary>Số hạt sau mật độ, tối thiểu 1 nếu lớp có hạt.</summary>
        public static int Scaled(int n, float density) => n <= 0 ? 0 : System.Math.Max(1, (int)(n * density + 0.5f));
    }
}
