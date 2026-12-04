using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GolfArcade.Bowling
{
    /// Elimination bowling (12-04; the rules are BowlingEliminationRules). Every phone runs the whole game (BowlingGame.Network), and
    /// every phone scores every ball with the bowler's own pinfall, so every phone takes the same bowler out at the same moment and runs the
    /// same roll-off: nothing more travels. An eliminated bowler's frames are skipped and their row on the sheet says OUT; their phone
    /// watches the rest.
    public sealed partial class BowlingGame
    {
        /// This game is elimination (the match's mode, or EnableElimination before NewGame).
        public bool Elimination { get; private set; }
        /// Per player: the frames they had completed when they went out (BowlingEliminationRules.CutFrames), -1 still in.
        public int[] OutAfter { get; private set; } = new int[0];
        /// A sudden-death roll-off is on: these players each roll one ball at a full rack (in this order).
        public bool RollOffActive { get; private set; }
        public IReadOnlyList<int> RollOffPlayers => rollOff;
        /// The winner once the game is over (-1 before).
        public int EliminationWinner { get; private set; } = -1;
        /// What happened, in order, for the tests and proof ("out:2@3", "rolloff:1,4", "winner:0").
        public readonly List<string> EliminationLog = new List<string>();

        readonly List<int> rollOff = new List<int>();
        readonly Dictionary<int, int> rollOffPins = new Dictionary<int, int>();
        int rollOffIndex; bool rollOffTop; BowlingScore rollOffSheet = new BowlingScore();
        readonly HashSet<int> cutsDone = new HashSet<int>();
        int[] cutFrames = new int[0];

        /// Before NewGame (the bots table and pass-the-phone), or from the match's mode.
        public void EnableElimination(bool on) { Elimination = on; }

        public bool IsOut(int player) => Elimination && player >= 0 && player < OutAfter.Length && OutAfter[player] >= 0;
        public int LiveCount => Enumerable.Range(0, Players.Count).Count(p => !IsOut(p));
        /// The sheet the ball now being bowled is scored on: the player's game, or the roll-off's one ball.
        BowlingScore Sheet => RollOffActive ? rollOffSheet : Scores[Current];

        void ResetElimination()
        {
            OutAfter = Enumerable.Repeat(-1, Players.Count).ToArray();
            RollOffActive = false; rollOff.Clear(); rollOffPins.Clear(); rollOffIndex = 0; cutsDone.Clear(); EliminationWinner = -1; EliminationLog.Clear();
            cutFrames = Elimination ? BowlingEliminationRules.CutFrames(Players.Count) : new int[0];
        }

        /// The ball just scored (Score): a roll-off ball's pins are kept.
        void EliminationScored(int knocked) { if (RollOffActive) rollOffPins[Current] = knocked; }

        /// The running score each live player is compared on.
        int RunningOf(int player) => BowlingEliminationRules.Running(Scores[player].Rolls);
        int[] Live => Enumerable.Range(0, Players.Count).Where(p => !IsOut(p)).ToArray();

        /// The sweep is over and the ball's frame (or roll-off ball) is done: the cut, a roll-off, the winner, or (false) the usual next
        /// bowler. When it returns true it has set the next bowler up (EnterSetup) or ended the game.
        bool EliminationAdvance()
        {
            if (!Elimination) return false;
            if (RollOffActive)
            {
                if (rollOffIndex + 1 < rollOff.Count) { rollOffIndex++; MoveTo(rollOff[rollOffIndex], rollOffBall: true); return true; }
                var (goes, again) = BowlingEliminationRules.RollOff(rollOffPins, rollOffTop);
                RollOffActive = false;
                string pinsLine = string.Join(" · ", rollOff.Select(p => $"{Players[p]} {rollOffPins.GetValueOrDefault(p)}"));
                if (goes.Length > 0) TakeOut(goes, pinsLine);
                if (again.Length > 1) { BeginRollOff(again, rollOffTop, "Still level! Roll again"); return true; }
                return Continue();
            }
            // a frame was finished: is everyone still in at the same frame, and is it a cut frame (or the end)?
            var live = Live;
            int frame = Scores[live[0]].Frame;
            if (live.Any(p => Scores[p].Frame != frame)) return false;
            bool end = live.All(p => Scores[p].Complete);
            if (end)
            {
                if (live.Length == 1) { Win(live[0]); return true; }
                var (goes, ties) = BowlingEliminationRules.Settle(live, p => Scores[p].Total, top: true);
                if (goes.Length > 0) TakeOut(goes, null);
                if (ties.Length > 1) { BeginRollOff(ties, true, "Tied for the win! Sudden death"); return true; }
                Win(Live[0]); return true;
            }
            if (!cutFrames.Contains(frame) || cutsDone.Contains(frame) || live.Length <= 2) return false;
            cutsDone.Add(frame);
            var (go, tied) = BowlingEliminationRules.Settle(live, RunningOf, top: false);
            if (tied.Length > 1) { BeginRollOff(tied, false, $"Tied at the bottom on {RunningOf(tied[0])}"); return true; }
            TakeOut(go, null);
            return Continue();
        }

        /// After a cut: the first bowler still in with frames left (everyone is on the same frame), or the end.
        bool Continue()
        {
            var live = Live;
            if (live.Length == 1) { Win(live[0]); return true; }
            var next = live.Where(p => !Scores[p].Complete).ToArray();
            if (next.Length == 0) return EliminationAdvance();   // (the final's roll-off is settled: the end)
            MoveTo(next[0], rollOffBall: false);
            return true;
        }

        void TakeOut(int[] players, string pinsLine)
        {
            foreach (int p in players)
            {
                OutAfter[p] = Scores[p].Frame;
                EliminationLog.Add($"out:{p}@{Scores[p].Frame}");
                hud?.MarkOut(p, true);
            }
            int left = LiveCount;
            string who = string.Join(" & ", players.Select(p => Players[p]));
            string line = (pinsLine != null ? pinsLine + " · " : "") + (left == 2 ? "Two left: the last two frames decide it!" : $"{left} bowlers left");
            if (players.Length > 0) hud?.Banner("ELIMINATED", $"{who} is out · {line}", 3.2f, BowlingHud.Praise.Bad);
            if (players.Contains(LocalPlayer)) hud?.Status("You're out · watching the rest");
        }

        void BeginRollOff(int[] players, bool top, string why)
        {
            RollOffActive = true; rollOffTop = top; rollOff.Clear(); rollOff.AddRange(players.OrderBy(p => p)); rollOffPins.Clear(); rollOffIndex = 0;
            EliminationLog.Add("rolloff:" + string.Join(",", rollOff));
            hud?.Banner("ROLL-OFF!", $"{why} · one ball each, {(top ? "most" : "fewest")} pins {(top ? "wins" : "goes out")}", 3.2f, BowlingHud.Praise.Big);
            MoveTo(rollOff[0], rollOffBall: true);
        }

        void Win(int player)
        {
            EliminationWinner = player;
            EliminationLog.Add("winner:" + player);
            Flow = Phase.GameOver;
            if (NativePostGame && !BowlingLesson.Running) hud.Hide();
            else { hud.ShowSheet(0, pin: true); hud.Banner("WINNER!", $"{Players[player]} is the last bowler standing · {Scores[player].Total}", 30, BowlingHud.Praise.Big); }
            GameOver();
        }

        /// The next ball is this player's: a fresh rack, their ball, and the others back to their waiting spots.
        void MoveTo(int player, bool rollOffBall)
        {
            if (rollOffBall) rollOffSheet = new BowlingScore();
            HandWaitSlot(Current, player);
            FreshRack();
            Current = player; WearBowlersBall();
            NeedBall(thrown: false); Send(Bowler, PickupSpot, PickupYaw);
            for (int i = 0; i < heroes.Count; i++) if (i != Current && heroes[i]) Send(heroes[i], WaitSpot(i), WaitYaw(i), sit: WaitSeated);
            EnterSetup();
        }

        /// Tests and proof shots: this player is up next (as if the frames before had been bowled; the sheet is redrawn).
        public void JumpTo(int player) { MoveTo(player, rollOffBall: false); for (int i = 0; i < Players.Count; i++) hud?.Score(i, Scores[i], i == Current); }

        /// Who bowls after this sweep, before EliminationAdvance commits it (BeginSweep sends them to the ball return early).
        int EliminationPeekNext(int usual)
        {
            if (!Elimination) return usual;
            if (RollOffActive) return rollOffIndex + 1 < rollOff.Count ? rollOff[rollOffIndex + 1] : Current;
            return IsOut(usual) ? Current : usual;
        }

        /// The status line while a roll-off ball is up.
        string RollOffStatus => $"{Players[Current]} · Roll-off · one ball · {(rollOffTop ? "most pins wins" : "fewest pins goes out")}";

        /// Elimination's leader (the gold total): the best still in.
        int EliminationLeader()
        {
            if (EliminationWinner >= 0) return EliminationWinner;
            var live = Live; if (live.Length == 0) return 0;
            return live.OrderByDescending(RunningOf).First();
        }
    }
}
