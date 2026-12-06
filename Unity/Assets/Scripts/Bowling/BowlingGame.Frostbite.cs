using GolfArcade.Game;
using UnityEngine;

namespace GolfArcade.Bowling
{
    /// FROSTBITE PEPPERMINT (12-03): the candy cane ball's effect on the pins (FrostbiteFx). Looks only: the pin action is simulated
    /// and recorded before it is shown (BowlingPinDeck), so this reads the recording's impacts and the pins as drawn. The first ball-pin
    /// hit holds the playback for a beat (PlayBall plays the frames slower while frostHold runs): the recording, the pinfall and the
    /// score are the same.
    public sealed partial class BowlingGame
    {
        FrostbiteFx frost; float frostHold, frostPrevT; bool frostHeld, frostStruck;
        /// How long the first pin hit holds the pin action (played at 6 % speed meanwhile). 12-04: .32 s was a third of a second of
        /// near-frozen pins on every candy cane ball, with the crash already sounding: it read as lag. .10 s (six frames) is a hit-stop.
        public static float FrostHitStop = .10f;
        readonly bool[] frostOn = new bool[10], frostDown = new bool[10];
        bool FrostBall => Current >= 0 && Current < PlayerBall.Count && PlayerBall[Current] == FrostbiteFx.BowlingBall;

        /// A new ball is rolling: the pins back to their own colours; a candy cane ball trails peppermint and snow down the lane.
        void FrostbiteRollStart()
        {
            frostHold = 0; frostPrevT = 0; frostHeld = frostStruck = false;
            System.Array.Clear(frostOn, 0, 10); System.Array.Clear(frostDown, 0, 10);
            if (frost) frost.ResetPins();
            if (!FrostBall) { if (frost) frost.Clear(); return; }
            if (!frost) frost = FrostbiteFx.In(transform);
            frost.Follow(ballView.transform, () => .15f, .6f, flat: true, under: BowlingLane.BallRadius - .004f);
        }

        /// The candy cane ball is drawn as a real J-shaped cane (CandyCaneBall); any other ball puts the round one back.
        CandyCaneBall cane;
        void FrostbiteWearCane()
        {
            if (!ballView) return;
            // (12-04 lag fix) anyone bowling the candy cane ball: its effects are built and drawn once now, as the match loads, not
            // on the frame of the first roll (1.7 s in the editor) or of the first pin hit (a 631 ms and a 228 ms frame)
            if (PlayerBall.Contains(FrostbiteFx.BowlingBall)) { if (!frost) frost = FrostbiteFx.In(transform); frost.Prewarm(); }
            if (FrostBall && !cane) cane = CandyCaneBall.Make(transform, ballView, () => Bowler);
            if (cane) cane.Wear(FrostBall);
        }

        Vector3 PinMiddle(int n) { var t = pinViews[n].transform; return t.position + t.up * .19f; }

        /// One frame of the pin action as shown: the pins the impacts reached frost over, the first ball hit holds, falling frosted pins
        /// burst into ice, confetti and candy, and a strike (a spare) blows up a present on the deck (PEPPERMINT PARTY).
        void FrostbitePinsStep()
        {
            if (!FrostBall || LastAction == null) return;
            if (!frost) frost = FrostbiteFx.In(transform);
            foreach (var imp in LastAction.Impacts)
            {
                if (imp.Time <= frostPrevT || imp.Time > playT) continue;
                if (imp.Pin < 1 || imp.Pin > 10 || (imp.Kind != ImpactKind.BallPin && imp.Kind != ImpactKind.PinPin)) continue;
                int n = imp.Pin - 1;
                if (!frostOn[n]) { frostOn[n] = true; frost.FrostPin(pinViews[n], PinMiddle(n)); }
                if (imp.Kind == ImpactKind.BallPin && !frostHeld)
                {
                    frostHeld = true; frostHold = FrostHitStop;
                    frost.BallHit(ballView.activeSelf ? ballView.transform.position : PinMiddle(n), BowlingLane.PinSpot(1).y);   // PEPPERMINT PARTY: flash, shockwave, kick, candy
                }
            }
            int down = 0;
            for (int n = 0; n < 10; n++)
            {
                if (frostDown[n]) { down++; continue; }
                if (!frostOn[n] || !pinViews[n].activeSelf) continue;
                if (Vector3.Angle(pinViews[n].transform.up, Vector3.up) > 55)
                {
                    frostDown[n] = true; down++;
                    frost.Shatter(PinMiddle(n), pinViews[n].transform.up * 2f, BowlingLane.PinSpot(1).y);
                }
            }
            int before = BowlingLeave.Count(LastAction.StandingBefore);
            bool cleared = before > 0 && LastAction.Knocked == before;
            if (!frostStruck && cleared && down >= Mathf.Min(7, before))
            {
                // PEPPERMINT PARTY: a strike blows up a big present on the deck, a spare a smaller one
                frostStruck = true;
                var deck = (BowlingLane.PinSpot(1) + BowlingLane.PinSpot(5) + BowlingLane.PinSpot(8) + BowlingLane.PinSpot(10)) * .25f;
                if (before == 10) frost.StrikeBurst(deck, 1.05f, 1.25f); else frost.StrikeBurst(deck, .7f, .85f);
            }
            frostPrevT = playT;
        }
    }
}
