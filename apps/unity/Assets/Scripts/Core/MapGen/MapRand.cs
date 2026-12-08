// Port packages/rules/src/rng.ts (nextFloat) và packages/content/src/worldgen.ts (makeRand, subSeed).
// Toàn bộ là số nguyên không dấu 32 bit: phép nhân Math.imul = nhân uint (tràn tự động), kết quả khớp từng bit.
using System.Collections.Generic;

namespace TenTides.Core.MapGen
{
    /// <summary>PRNG của luật chơi (TS: nextFloat). Trả về số trong [0, 1) và trạng thái kế tiếp.</summary>
    public static class MapRand
    {
        public static double NextFloat(uint rng, out uint next)
        {
            unchecked
            {
                next = rng + 0x6d2b79f5u;
                uint t = next;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (double)(t ^ (t >> 14)) / 4294967296.0;
            }
        }

        /// <summary>Trộn seed với nhãn để mỗi phần của bản đồ có luồng random riêng (TS: subSeed).</summary>
        public static uint SubSeed(uint seed, string label)
        {
            unchecked
            {
                uint h = 0x811c9dc5u ^ seed;
                for (int i = 0; i < label.Length; i++)
                {
                    h ^= label[i];
                    h *= 0x01000193u;
                }
                return h;
            }
        }
    }

    /// <summary>Luồng random có trạng thái (TS: makeRand): gọi Next(), Int(), Pick(), Shuffle().</summary>
    public sealed class Rand
    {
        private uint _state;

        public Rand(uint seed) { _state = seed; }

        public double Next()
        {
            double v = MapRand.NextFloat(_state, out uint next);
            _state = next;
            return v;
        }

        /// <summary>Số nguyên trong [min, max], tính cả hai đầu.</summary>
        public int Int(int min, int max) => min + (int)System.Math.Floor(Next() * (max - min + 1));

        public T Pick<T>(IReadOnlyList<T> items) => items[(int)System.Math.Floor(Next() * items.Count)];

        /// <summary>Xáo trộn bản sao (TS: shuffle, Fisher–Yates từ cuối, một lần gọi Next mỗi bước).</summary>
        public T[] Shuffle<T>(IReadOnlyList<T> items)
        {
            var output = new T[items.Count];
            for (int i = 0; i < items.Count; i++) output[i] = items[i];
            for (int i = output.Length - 1; i > 0; i--)
            {
                int j = (int)System.Math.Floor(Next() * (i + 1));
                (output[i], output[j]) = (output[j], output[i]);
            }
            return output;
        }
    }
}
