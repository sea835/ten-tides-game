// Chuỗi hạ gục (thông báo DOUBLE / TRIPLE / MULTI KILL, mốc 5, 10, 15... mạng không chết): port
// apps/client/src/game/battle/killStreak.ts (toàn bộ, 1–75). Thuần, không đụng UI: Unity vẽ thông báo từ Callout.
using System;

namespace TenTides.Core.Destruction
{
    /// <summary>Hai lần hạ cách nhau không quá chừng này (ms) thì là một chuỗi liên hoàn (killStreak.ts: CHAIN_WINDOW).</summary>
    public static class KillStreak
    {
        public const double ChainWindow = 4000;

        /// <summary>Trạng thái: mốc lần hạ gần nhất (ms, 0 = chưa), số mạng trong chuỗi liên hoàn, số mạng trong mạng sống.</summary>
        public readonly struct State
        {
            public readonly double Last;
            public readonly int Chain;
            public readonly int Life;
            public State(double last, int chain, int life) { Last = last; Chain = chain; Life = life; }
        }

        /// <summary>Thông báo: dòng chữ lớn (tiếng Anh), dòng phụ (tiếng Việt), bậc 1–5.</summary>
        public sealed class Callout
        {
            public string Title;
            public string Sub;
            public int Tier;
        }

        public static State NewStreak() => new State(0, 0, 0);

        /// <summary>Thông báo theo số mạng trong chuỗi liên hoàn (1 mạng thì không có gì) (chainCallout).</summary>
        public static Callout ChainCalloutOf(int chain)
        {
            if (chain < 2) return null;
            if (chain == 2) return new Callout { Title = "DOUBLE KILL", Sub = "Hạ kép", Tier = 1 };
            if (chain == 3) return new Callout { Title = "TRIPLE KILL", Sub = "Hạ ba", Tier = 2 };
            if (chain == 4) return new Callout { Title = "MULTI KILL", Sub = "Liên hoàn", Tier = 3 };
            return new Callout { Title = "RAMPAGE!", Sub = $"Cuồng sát · {chain} mạng", Tier = 4 };
        }

        /// <summary>Mốc trong một mạng: 5, 10, rồi mỗi 5 mạng sau đó (lifeCallout).</summary>
        public static Callout LifeCalloutOf(int life)
        {
            if (life < 5 || life % 5 != 0) return null;
            if (life == 5) return new Callout { Title = "KHÔNG THỂ CẢN PHÁ", Sub = "Unstoppable · 5 mạng không chết", Tier = 4 };
            if (life == 10) return new Callout { Title = "BẤT KHẢ CHIẾN BẠI", Sub = "Godlike · 10 mạng không chết", Tier = 5 };
            return new Callout { Title = "HUYỀN THOẠI", Sub = $"Legendary · {life} mạng không chết", Tier = 5 };
        }

        /// <summary>
        /// Ghi n mạng vừa hạ lúc `at` (ms; nổ xe có người có thể nhiều mạng một lúc). Mốc trong mạng thắng chuỗi liên hoàn
        /// cùng bậc trở xuống; khi đó chuỗi thành dòng phụ (registerKill).
        /// </summary>
        public static (State State, Callout Callout) RegisterKill(State s, double at, int n = 1)
        {
            if (n <= 0) return (s, null);
            int chain = s.Last > 0 && at - s.Last <= ChainWindow ? s.Chain + n : n;
            int lifeBefore = s.Life;
            int life = s.Life + n;
            var state = new State(at, chain, life);
            // Nhiều mạng một lúc có thể nhảy qua mốc (4 → 6): vẫn báo mốc vừa vượt.
            Callout milestone = null;
            for (int k = life; k > lifeBefore; k--)
            {
                milestone = LifeCalloutOf(k);
                if (milestone != null) break;
            }
            var combo = ChainCalloutOf(chain);
            if (milestone != null && (combo == null || milestone.Tier >= combo.Tier))
            {
                if (combo == null) return (state, milestone);
                return (state, new Callout { Title = milestone.Title, Sub = $"{combo.Title} · {milestone.Sub}", Tier = milestone.Tier });
            }
            return (state, combo);
        }

        /// <summary>Chết thì mất chuỗi trong mạng, chuỗi liên hoàn cũng mất theo (resetLife).</summary>
        public static State ResetLife(State s) => s.Life == 0 && s.Chain == 0 ? s : new State(0, 0, 0);
    }
}
