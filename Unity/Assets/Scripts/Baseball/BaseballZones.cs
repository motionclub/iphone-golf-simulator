using UnityEngine;

namespace GolfArcade.Baseball
{
    /// (12-11) Hot and cold zones: the strike zone in a 3 x 3 grid, and every batter has spots he hits hard (hot) and spots he
    /// can't do much with (cold). They come from the game's seed, the team and the lineup slot, so every phone has the same ones and
    /// they change from game to game. Once a batter has been up before, they show faintly on the TV's strike zone and on the
    /// pitcher's aim pad: the pitcher aims away from the red, the batter waits for a pitch in it.
    public static class BaseballZones
    {
        public const int Hot = 1, Cold = -1;
        /// What a ball met in a hot / cold spot does to its exit speed (mph).
        public const float HotMph = 6, ColdMph = -8;
        /// How many times a batter must have come up before his zones show (2: from his second trip to the plate).
        public static int RevealAt = 2;

        /// The batter's grid: 9 cells, row by row from the top, each across from the catcher's left (third-base side) as the
        /// catcher (and the TV behind the plate) sees it. +1 hot, -1 cold, 0 neither.
        public static int[] For(int seed, int team, int slot)
        {
            var z = new int[9];
            int h = Mathf.Abs(seed * 7919 + team * 131 + slot * 29 + 17);
            int hot = h % 9;
            // a second hot cell next to the first (above / below, or beside), a pair of cold ones across the zone from them
            int hot2 = Neighbour(hot, (h / 9) % 4);
            // the cold ones away from the hot ones (not touching them, where the grid allows)
            var far = new System.Collections.Generic.List<int>();
            for (int i = 0; i < 9; i++) if (i != hot && i != hot2 && Mathf.Max(Mathf.Abs(i / 3 - hot / 3), Mathf.Abs(i % 3 - hot % 3)) >= 2) far.Add(i);
            if (far.Count == 0) for (int i = 0; i < 9; i++) if (i != hot && i != hot2 && (i / 3 + i % 3) % 2 == 0) far.Add(i);   // (hot in the middle: a corner)
            int cold = far[(h / 36) % far.Count];
            int cold2 = Neighbour(cold, (h / 144) % 4);
            if (cold2 == hot || cold2 == hot2) cold2 = cold;
            z[cold] = Cold; z[cold2] = Cold;
            z[hot] = Hot; z[hot2] = Hot;
            return z;
        }

        static int Neighbour(int cell, int way)
        {
            int r = cell / 3, c = cell % 3;
            for (int k = 0; k < 4; k++)
            {
                int w = (way + k) % 4;
                int nr = r + (w == 0 ? -1 : w == 1 ? 1 : 0), nc = c + (w == 2 ? -1 : w == 3 ? 1 : 0);
                if (nr >= 0 && nr < 3 && nc >= 0 && nc < 3) return nr * 3 + nc;
            }
            return cell;
        }

        /// The cell a pitch crosses the plate in (row by row from the top, -1: well outside the zone). A ball just off an edge
        /// counts in the edge cell, so the corners matter.
        public static int Cell(Vector3 p)
        {
            float hw = Diamond.PlateHalfWidth + BaseballFlight.Radius;
            const float slack = .08f;
            if (Mathf.Abs(p.x) > hw + slack || p.y < Diamond.ZoneBottom - slack || p.y > Diamond.ZoneTop + slack) return -1;
            int col = Mathf.Clamp(Mathf.FloorToInt((p.x + hw) / (2 * hw) * 3), 0, 2);
            int row = Mathf.Clamp(Mathf.FloorToInt((Diamond.ZoneTop - p.y) / (Diamond.ZoneTop - Diamond.ZoneBottom) * 3), 0, 2);
            return row * 3 + col;
        }

        /// The grid as a line for the phone: 9 characters, "h" hot, "c" cold, "." neither.
        public static string Line(int[] z)
        {
            var c = new char[9];
            for (int i = 0; i < 9; i++) c[i] = z[i] == Hot ? 'h' : z[i] == Cold ? 'c' : '.';
            return new string(c);
        }

        /// A ball in play off a hot or cold spot: hit harder, or weaker (every phone gets the same, from the batter's phone's hit).
        public static BaseballHit Apply(BaseballHit hit, int zone)
        {
            if (hit.Kind != ContactKind.InPlay || zone == 0) return hit;
            hit.exitMph = Mathf.Clamp(hit.exitMph + (zone > 0 ? HotMph : ColdMph), 25, 124);
            return hit;
        }
    }
}
