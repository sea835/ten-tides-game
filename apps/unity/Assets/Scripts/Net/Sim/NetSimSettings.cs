using System;
using System.Globalization;

namespace TenTides.Net.Sim
{
    /// <summary>
    /// Nơi giữ mức mạng giả lập đang bật. Bật bằng cờ dòng lệnh `-netsim <p150 | RTT/jitter/mất%>` (vd `-netsim 150/15/2`),
    /// `-netsim-seed <số>`, hay biến môi trường TT_NETSIM; đổi lúc chạy bằng phím F10 (Shift+F10: lùi).
    /// CHỈ có trong Editor và Development Build (hoặc định nghĩa TT_NETSIM): bản phát hành `Available` = false,
    /// mọi cờ bị bỏ qua và NetClient không bọc kết nối.
    /// </summary>
    public static class NetSimSettings
    {
        public const string ArgName = "-netsim";
        public const string SeedArgName = "-netsim-seed";
        public const string EnvName = "TT_NETSIM";
        public const uint DefaultSeed = 20260610u;

#if UNITY_EDITOR || DEVELOPMENT_BUILD || TT_NETSIM
        public const bool Available = true;
#else
        public const bool Available = false;
#endif

        private static bool _initialized;
        private static NetSimProfile _current = NetSimProfile.Off;
        private static uint _seed = DefaultSeed;

        /// <summary>Mức mạng đang bật (Off nếu không bật hay bản phát hành).</summary>
        public static NetSimProfile Current
        {
            get
            {
                EnsureInitialized();
                return _current;
            }
        }

        public static uint Seed
        {
            get
            {
                EnsureInitialized();
                return _seed;
            }
        }

        public static event Action<NetSimProfile> Changed;

        /// <summary>Đặt mức mạng (bản phát hành: bỏ qua).</summary>
        public static void Set(NetSimProfile profile)
        {
            EnsureInitialized();
            if (!Available)
            {
                return;
            }

            _current = profile ?? NetSimProfile.Off;
            Changed?.Invoke(_current);
        }

        /// <summary>Phím debug: chuyển sang mức kế tiếp (step = 1) hay trước đó (-1).</summary>
        public static NetSimProfile Cycle(int step)
        {
            EnsureInitialized();
            Set(NetSimProfile.Next(_current, step));
            return _current;
        }

        /// <summary>Đọc cờ dòng lệnh và biến môi trường. Hàm thuần, kiểm bằng test (không động tới trạng thái tĩnh).</summary>
        public static void ParseArgs(string[] args, string env, out NetSimProfile profile, out uint seed)
        {
            profile = NetSimProfile.Off;
            seed = DefaultSeed;
            if (!string.IsNullOrWhiteSpace(env) && NetSimProfile.TryParse(env, out NetSimProfile fromEnv))
            {
                profile = fromEnv;
            }

            if (args == null)
            {
                return;
            }

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], ArgName, StringComparison.OrdinalIgnoreCase) && NetSimProfile.TryParse(args[i + 1], out NetSimProfile p))
                {
                    profile = p;
                }
                else if (string.Equals(args[i], SeedArgName, StringComparison.OrdinalIgnoreCase) &&
                         uint.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out uint s))
                {
                    seed = s;
                }
            }
        }

        /// <summary>Chỉ cho test: đặt lại để lần đọc cờ sau chạy từ đầu.</summary>
        public static void ResetForTests()
        {
            _initialized = false;
            _current = NetSimProfile.Off;
            _seed = DefaultSeed;
            Changed = null;
        }

        private static void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
            if (!Available)
            {
                return;
            }

            string[] args;
            string env;
            try
            {
                args = Environment.GetCommandLineArgs();
                env = Environment.GetEnvironmentVariable(EnvName);
            }
            catch (Exception)
            {
                return;
            }

            ParseArgs(args, env, out _current, out _seed);
        }
    }
}
