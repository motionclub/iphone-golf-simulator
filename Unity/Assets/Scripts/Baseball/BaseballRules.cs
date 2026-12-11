using System;
using System.Collections.Generic;

namespace GolfArcade.Baseball
{
    /// The game's bookkeeping (PLAN_Baseball.md §2): innings, the count, outs, runners and the line score. Pure C#: every phone in a
    /// network game applies the same pitches and plays to its own copy, so this must never read the clock or a random number.
    /// Team 0 is the visitors (bats in the top of each inning), team 1 the home team.
    public sealed class BaseballRules
    {
        public const int Balls4 = 4, Strikes3 = 3, Outs3 = 3, MaxExtra = 3, Mercy = 10, MercyAfter = 2;

        public readonly int Innings;
        public int Inning { get; private set; } = 1;
        public bool Top { get; private set; } = true;
        public int Outs { get; private set; }
        public int BallsCount { get; private set; }
        public int StrikesCount { get; private set; }
        /// Runners: bit 0 = first, bit 1 = second, bit 2 = third.
        public int Bases { get; private set; }
        public readonly int[] Runs = new int[2], Hits = new int[2];
        public readonly int[] Batter = new int[2];          // lineup slot (0..8) of each team's batter up / next
        public readonly List<int>[] Line = { new List<int>(), new List<int>() };
        public bool Over { get; private set; }
        /// The game ended on the home team's go-ahead run in the bottom of the last (or an extra) inning.
        public bool WalkOff { get; private set; }
        public bool MercyEnded { get; private set; }
        /// Plate appearances so far (both teams): with the pitch number, the seed of every play.
        public int PlateAppearances { get; private set; }

        public int Batting => Top ? 0 : 1;
        public int Fielding => Top ? 1 : 0;
        public bool On(int bse) => (Bases & (1 << (bse - 1))) != 0;
        public int Winner => !Over || Runs[0] == Runs[1] ? -1 : Runs[0] > Runs[1] ? 0 : 1;
        public int LastInning => Line[0].Count;
        /// "▲3", "▼1": the inning marker.
        public string InningLabel => (Top ? "▲" : "▼") + Inning;

        /// What a pitch or play did, for the HUD sticker and the announcer.
        public string LastCall { get; private set; } = "";
        public event Action<int> HalfInningOver;            // the team that was batting
        public event Action GameOver;

        public BaseballRules(int innings = 3)
        {
            Innings = Math.Max(1, Math.Min(9, innings));
            Line[0].Add(0); Line[1].Add(0);
        }

        // ------------------------------------------------------------------ pitches
        public void Ball()
        {
            if (Over) return;
            BallsCount++; LastCall = "BALL";
            if (BallsCount >= Balls4) { LastCall = "WALK"; Walk(); }
        }

        /// A strike: called, swinging, or a foul tip caught.
        public void Strike(bool swinging)
        {
            if (Over) return;
            StrikesCount++; LastCall = swinging ? "STRIKE" : "STRIKE";
            if (StrikesCount >= Strikes3) { LastCall = swinging ? "STRIKEOUT" : "CALLED THIRD STRIKE"; Out(1); EndPlateAppearance(); }
        }

        /// A foul ball not caught: a strike until two strikes.
        public void Foul()
        {
            if (Over) return;
            if (StrikesCount < 2) StrikesCount++;
            LastCall = "FOUL";
        }

        /// A walk or hit-by-pitch: the batter to first, forced runners up one.
        public void Walk()
        {
            int b = Bases, runs = 0;
            if ((b & 1) != 0)
            {
                if ((b & 2) != 0) { if ((b & 4) != 0) runs++; b |= 4; }
                b |= 2;
            }
            b |= 1;
            Bases = b;
            Score(runs);
            EndPlateAppearance();
        }

        // ------------------------------------------------------------------ steals and pickoffs
        /// (12-11) A runner tried to steal the next base from `from` (1 or 2) on a pitch that was not put in play: safe there, or
        /// caught stealing (an out; the third out ends the half with the batter still up next time, as in baseball).
        public void Steal(int from, bool safe)
        {
            if (Over || from < 1 || from > 2 || !On(from) || On(from + 1)) return;
            Bases &= ~(1 << (from - 1));
            if (safe) { Bases |= 1 << from; return; }
            Out(1);
            if (Outs >= Outs3) EndHalf();
        }
        /// (12-11) The pitcher threw over and caught the runner off `from`: he is out.
        public void PickedOff(int from)
        {
            if (Over || from < 1 || from > 3 || !On(from)) return;
            Bases &= ~(1 << (from - 1));
            Out(1);
            if (Outs >= Outs3) EndHalf();
        }

        // ------------------------------------------------------------------ plays
        /// A ball in play, settled by BaseballPlay: outs made, runners' bases afterwards, runs in, whether it was a hit.
        public void Play(in PlayOutcome p)
        {
            if (Over) return;
            LastCall = p.Call;
            if (p.Hit) Hits[Batting]++;
            // runs count unless the third out was a force (or the batter out before first): BaseballPlay already left those out
            int outsBefore = Outs;
            Outs = Math.Min(Outs3, Outs + p.OutsMade);
            if (Outs < Outs3 || p.RunsCountOnThirdOut) Score(p.Runs);
            if (Outs >= Outs3) { EndPlateAppearance(); return; }
            Bases = p.BasesAfter & 7;
            EndPlateAppearance();
            _ = outsBefore;
        }

        void Out(int n) { Outs = Math.Min(Outs3, Outs + n); }

        void Score(int runs)
        {
            if (runs <= 0) return;
            Runs[Batting] += runs;
            Line[Batting][Line[Batting].Count - 1] += runs;
            // walk-off: the home team takes the lead in the bottom of the last (or an extra) inning
            if (!Top && Inning >= Innings && Runs[1] > Runs[0]) { WalkOff = true; Finish(); }
        }

        void EndPlateAppearance()
        {
            PlateAppearances++;
            BallsCount = 0; StrikesCount = 0;
            Batter[Batting] = (Batter[Batting] + 1) % 9;
            if (Over) return;
            if (Outs >= Outs3) EndHalf();
        }

        void EndHalf()
        {
            int was = Batting;
            Outs = 0; Bases = 0; BallsCount = 0; StrikesCount = 0;
            HalfInningOver?.Invoke(was);
            if (Top)
            {
                // the bottom of the last is not played when the home team already leads
                if (Inning >= Innings && Runs[1] > Runs[0]) { Finish(); return; }
                if (MercyNow()) { MercyEnded = true; Finish(); return; }
                Top = false;
                return;
            }
            // a full inning is done
            if (Inning >= Innings && Runs[0] != Runs[1]) { Finish(); return; }
            if (Inning >= Innings + MaxExtra) { Finish(); return; }   // a tie after the extra innings
            if (MercyNow()) { MercyEnded = true; Finish(); return; }
            Inning++; Top = true;
            Line[0].Add(0); Line[1].Add(0);
        }

        bool MercyNow() => Inning >= MercyAfter && Math.Abs(Runs[0] - Runs[1]) >= Mercy;

        void Finish()
        {
            if (Over) return;
            Over = true; GameOver?.Invoke();
        }

        /// The game is abandoned (a player left with no one to replace them): ends where it stands.
        public void Concede() => Finish();

        /// One line for the network check and tests: "R0-R1 H0-H1 inning half outs balls strikes bases".
        public string Fingerprint => $"{Runs[0]}-{Runs[1]} {Hits[0]}-{Hits[1]} {Inning}{(Top ? "t" : "b")} {Outs} {BallsCount}-{StrikesCount} {Bases} {(Over ? "F" : "")}";
    }

    /// What one ball in play did to the game (BaseballPlay.Resolve).
    public struct PlayOutcome
    {
        public int OutsMade, Runs, BasesAfter, BatterReached;   // BatterReached: 0 out, 1..4 (4 = home run)
        public bool Hit, RunsCountOnThirdOut;
        public string Call;
    }
}
