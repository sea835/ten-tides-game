using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace TenTides.Core
{
    /// <summary>
    /// Sổ tên việc trong khung hiện tại, để dòng [Hitch] nói được khung dài làm gì. Tắt (bản chơi thường) thì mọi lệnh chỉ là một
    /// phép kiểm bool. Chỉ gọi từ luồng chính; bộ ghi (TenTides.Bench.HitchRecorder) đọc và xoá mỗi khung.
    /// </summary>
    public static class HitchLog
    {
        public static bool Enabled;

        private static readonly List<string> Names = new List<string>();
        private static readonly Dictionary<string, (int n, long ticks)> Marks = new Dictionary<string, (int n, long ticks)>();

        public readonly struct Timed : IDisposable
        {
            private readonly string _name;
            private readonly long _start;

            public Timed(string name)
            {
                _name = name;
                _start = Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                if (_name != null) Add(_name, Stopwatch.GetTimestamp() - _start);
            }
        }

        public static Timed Scope(string name) => Enabled ? new Timed(name) : default;

        public static void Mark(string name)
        {
            if (Enabled) Add(name, 0L);
        }

        private static void Add(string name, long ticks)
        {
            if (!Marks.TryGetValue(name, out (int n, long ticks) m)) Names.Add(name);
            Marks[name] = (m.n + 1, m.ticks + ticks);
        }

        /// <summary>"tên×số(ms), …" theo thứ tự gặp (rỗng nếu không có), rồi xoá sổ.</summary>
        public static string Drain()
        {
            if (Names.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            foreach (string name in Names)
            {
                (int n, long ticks) = Marks[name];
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(name);
                if (n > 1) sb.Append('×').Append(n);
                if (ticks > 0) sb.Append('(').Append(ticks * 1000L / Stopwatch.Frequency).Append("ms)");
            }
            Names.Clear();
            Marks.Clear();
            return sb.ToString();
        }
    }
}
