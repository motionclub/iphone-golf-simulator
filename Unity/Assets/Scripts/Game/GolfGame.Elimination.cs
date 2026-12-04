using System;
using System.Linq;
using GolfArcade.Multiplayer;
using GolfArcade.UI;
using GolfArcade.Course;
using UnityEngine;

namespace GolfArcade.Game
{
    /// Elimination golf on every phone (12-04, Adnan: "they play 5 holes, with 8 ppl ... theres a cut off each hole. we want the 5th hole to
    /// only be a 1v1, then the winner is announced"). The host's NetworkGolfRound runs the rules (EliminationRules); this draws them:
    /// the cut card after each hole (who went, who goes on), the final's 1v1 call, a "you're out, watching" line on a cut golfer's
    /// phone, and the winner's card at the end.
    public sealed partial class GolfGame
    {
        int eliminationCutShown = -1, eliminationFinalShown = -1;
        /// The phone's last elimination card, for the tests and proof shots ("cut" / "final" / "winner" and its headline).
        public string EliminationCard { get; private set; } = "";

        /// Each frame of an elimination round, before its phase is drawn: the final's call once, and the spectator's status line.
        void EliminationFrame(NetworkGolfState state)
        {
            if (!state.elimination || state.complete) return;
            int last = state.holes > 0 ? state.holes - 1 : course.Holes.Length - 1;
            var finalists = state.golfers.Where(g => !g.Out).ToArray();
            if (state.hole == last && eliminationFinalShown != state.hole && (state.phase == "aim" || state.phase == "play") && finalists.Length == 2)
            {
                eliminationFinalShown = state.hole;
                hud.ShowTurn("FINAL · 1 v 1", $"{NetworkName(finalists[0].seat)} vs {NetworkName(finalists[1].seat)} · lowest score on this hole wins", new Color(1f, .82f, .2f));
                EliminationCard = $"final|{NetworkName(finalists[0].seat)} vs {NetworkName(finalists[1].seat)}";
            }
        }

        /// Status for a phone whose golfers are all cut (set after the phase drew its own line).
        void EliminationStatus(NetworkGolfState state)
        {
            if (!state.elimination || state.complete || partyConfiguration == null) return;
            var mine = state.golfers.Where(g => partyConfiguration.Controls(partyConfiguration.localID, g.seat)).ToArray();
            if (mine.Length == 0 || mine.Any(g => !g.Out)) return;
            int left = state.golfers.Count(g => !g.Out);
            hud.SetStatus(left == 2 ? "You're out · watching the final" : $"You're out · watching · {left} left");
        }

        /// The cut after a hole: everyone's running total, those cut marked OUT, and who goes on to the next hole.
        void EliminationCutFrame(NetworkGolfState state)
        {
            Swing.Armed = false; if (NativeShotReady) RequireNativeReady();
            if (eliminationCutShown == state.hole) return;
            eliminationCutShown = state.hole;
            cardShownFor = 2000 + state.hole;   // (put away when the next hole starts, like the round card)
            EndNetworkShot(); if (shotResultPanel) shotResultPanel.gameObject.SetActive(false); holeOutCard?.Hide(); aimLine.positionCount = 0;
            var cutNow = state.cutSeats ?? new int[0];
            var still = state.golfers.Where(g => !g.Out).ToArray();
            int last = state.holes > 0 ? state.holes - 1 : course.Holes.Length - 1;
            string goesOn = still.Length == 2 && state.hole + 1 == last ? $"Final: {NetworkName(still[0].seat)} vs {NetworkName(still[1].seat)}" : $"{still.Length} go on to hole {state.hole + 2}";
            string headline = cutNow.Length == 0 ? "Nobody cut · " + goesOn : "CUT: " + string.Join(", ", cutNow.Select(NetworkName)) + " · " + goesOn;
            ShowEliminationCard(state, $"Hole {hole.PlayNumber} · the cut", headline, final: false);
            EliminationCard = "cut|" + headline;
            bool meCut = cutNow.Any(s => partyConfiguration.Controls(partyConfiguration.localID, s));
            hud.SetStatus(meCut ? "You've been cut · you'll watch the rest" : "The cut");
            if (meCut) sounds.PlayReady();
        }

        /// The end: the winner's card (the final's two first, then everyone in the order they went out).
        void EliminationResultCard(NetworkGolfState state)
        {
            if (cardShownFor == 3000) return;
            cardShownFor = 3000;
            EndNetworkShot(); if (shotResultPanel) shotResultPanel.gameObject.SetActive(false); holeOutCard?.Hide(); aimLine.positionCount = 0;
            string headline = state.winner >= 0 ? $"{NetworkName(state.winner)} wins Elimination Golf!" : "The final is halved";
            ShowEliminationCard(state, "Elimination golf · winner", headline, final: true);
            EliminationCard = "winner|" + headline;
            sounds.PlayReady();
        }

        /// The card itself: a row per golfer (their holes), and the standings as tiles: still in (their total against par), OUT after hole N.
        void ShowEliminationCard(NetworkGolfState state, string title, string headline, bool final)
        {
            var order = EliminationStanding(state);
            var rows = new RoundCard.Row[order.Length];
            var tiles = new RoundCard.Highlight[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                var g = order[i];
                var strokes = new int?[course.Holes.Length]; int toPar = 0;
                for (int h = 0; h < strokes.Length && h < g.card.Length; h++) if (g.card[h] > 0) { strokes[h] = g.card[h]; toPar += g.card[h] - course.Holes[h].Par; }
                rows[i] = new RoundCard.Row { Name = NetworkName(g.seat), Color = Lobby.PlayerColor(g.seat), Strokes = strokes };
                string value = g.dnf ? "LEFT" : g.cut >= 0 ? $"OUT · H{g.cut + 1}" : final && g.seat == state.winner ? "WINNER" : Scorecard.FormatToPar(toPar);
                tiles[i] = new RoundCard.Highlight { Icon = i == 0 && (!final || g.seat == state.winner) ? "trophy" : "ball", Title = $"{i + 1}. {NetworkName(g.seat)}", Value = value };
            }
            var mine = state.golfers.FirstOrDefault(g => partyConfiguration.Controls(partyConfiguration.localID, g.seat)) ?? state.golfers[0];
            var card = new Scorecard(course); for (int h = 0; h < mine.card.Length; h++) if (mine.card[h] > 0) card.Record(h, mine.card[h]);
            hud.ShowPlayHud(false);
            hud.ShowScorecard(card, title, headline, tiles, false, rows, showRoundActions: false);
        }

        /// Everyone best first: the winner, the rest still in by their total, then the cut by how long they lasted (later is better).
        static NetworkGolfer[] EliminationStanding(NetworkGolfState state) => state.golfers
            .OrderBy(g => g.dnf && g.cut < 0 ? 1 : 0)
            .ThenBy(g => g.seat == state.winner ? 0 : 1)
            .ThenByDescending(g => g.cut < 0 ? int.MaxValue : g.cut)
            .ThenBy(g => g.card.Sum())
            .ThenBy(g => g.seat)
            .ToArray();
    }
}
