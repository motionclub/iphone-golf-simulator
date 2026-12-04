using System;
using System.Collections.Generic;
using System.Linq;

namespace GolfArcade.Bowling
{
    /// Elimination bowling's rules (12-04, Adnan: "theres 8 ppl and they do a full game of bowling until theres only 1 person left, but not sure
    /// exactly how to make this competitive"). Pure, shared by BowlingGame.Elimination and the tests.
    ///
    /// One full game, bowled frame by frame as usual. After each "cut frame" (8 bowlers: frames 3, 4, 5, 6, 7 and 8) the bowler with the
    /// lowest score on the board goes out and watches; so two are left for frames 9 and 10, the final, where the higher game wins. A tie at
    /// the bottom (or at the top in the final) is settled by a sudden-death roll-off: each tied bowler rolls one ball at a full rack,
    /// fewest pins goes out (the final: most pins wins), and a tie in the roll-off rolls again.
    public static class BowlingEliminationRules
    {
        /// The frames (counted complete: 3 = after the 3rd frame) after which one bowler goes, for `players` bowlers: as many cuts as it
        /// takes to leave two for frames 9 and 10, latest first (fewer bowlers start cutting later, so everyone gets a few frames in).
        public static int[] CutFrames(int players)
        {
            int cuts = Math.Max(0, Math.Min(6, players - 2));
            var frames = new SortedSet<int>();
            for (int i = 0; i < cuts; i++) frames.Add(8 - (int)Math.Floor(i * 6.0 / cuts));
            return frames.ToArray();
        }

        /// The score on the board after the balls rolled so far, counting each strike's and spare's bonus balls as they come (a strike in
        /// the frame just finished counts its 10 now). Everyone compared has bowled the same frames.
        public static int Running(IReadOnlyList<int> rolls)
        {
            int total = 0, i = 0;
            for (int f = 0; f < BowlingScore.Frames && i < rolls.Count; f++)
            {
                int Ball(int k) => i + k < rolls.Count ? rolls[i + k] : 0;
                if (f == BowlingScore.Frames - 1) { for (int k = i; k < rolls.Count; k++) total += rolls[k]; break; }
                if (rolls[i] == 10) { total += 10 + Ball(1) + Ball(2); i += 1; continue; }
                if (i + 1 >= rolls.Count) { total += rolls[i]; break; }
                int two = rolls[i] + rolls[i + 1];
                total += two + (two == 10 ? Ball(2) : 0);
                i += 2;
            }
            return total;
        }

        /// Who must roll off, or who goes: among `live` (player indexes) with their scores, the lowest `goes` if only one has it; else the
        /// tied lowest roll off. `top`: the final, where the highest is kept (everyone below goes; a tie at the top rolls off).
        public static (int[] goes, int[] rollOff) Settle(IReadOnlyList<int> live, Func<int, int> score, bool top)
        {
            if (live.Count < 2) return (new int[0], new int[0]);
            if (top)
            {
                int best = live.Max(score);
                var leaders = live.Where(p => score(p) == best).ToArray();
                var below = live.Where(p => score(p) < best).ToArray();
                return leaders.Length == 1 ? (below, new int[0]) : (below, leaders);
            }
            int worst = live.Min(score);
            var bottom = live.Where(p => score(p) == worst).ToArray();
            return bottom.Length == 1 ? (bottom, new int[0]) : (new int[0], bottom);
        }

        /// A roll-off's balls are in (pins per bowler): who goes, or who rolls again. `top`: the final's (most pins wins).
        public static (int[] goes, int[] again) RollOff(IReadOnlyDictionary<int, int> pins, bool top)
        {
            var players = pins.Keys.OrderBy(p => p).ToArray();
            var settled = Settle(players, p => pins[p], top);
            return settled;
        }
    }
}
