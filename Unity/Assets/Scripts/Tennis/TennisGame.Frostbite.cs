using GolfArcade.Game;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// FROSTBITE PEPPERMINT (12-03): the candy cane racket's effect on the tennis ball (FrostbiteFx). Looks only: the ball flies and
    /// bounces exactly as the rally decided; this reads where it is.
    public sealed partial class TennisGame
    {
        FrostbiteFx frost; bool frostBall;
        bool FrostbiteRacket
        {
            get
            {
                var skin = Player ? Player.GetComponentInChildren<HeroRacketSkin>(true) : null;
                return skin && skin.Current == FrostbiteFx.Racket;
            }
        }
        const float FrostBallSize = .067f;   // a tennis ball (the ball's renderers include its glow, so their bounds are no measure)

        /// The player's racket met the ball: the frost ring, then the ribbon after the ball until the rival answers or it bounces twice.
        /// `power` < 0: from the stroke's grade (the serve passes its own).
        void FrostbiteContact(float power = -1)
        {
            frostBall = false;
            if (!ball || !FrostbiteRacket) { FrostbiteClear(); return; }
            if (!frost) frost = FrostbiteFx.In(transform);
            float size = FrostBallSize; if (power < 0) power = LastWasSupercharged ? 1.5f : LastGrade == Timing.Excellent || LastGrade == Timing.Great ? 1.2f : .9f;
            frost.Contact(BallPosition, BallVelocity, size * .75f, power, ring: false);
            // 12-03: a frozen Christmas rope from the racket to the net, only on our side of it
            frost.Rope(ball, .042f, 0, Player ? Player.transform.position.z : -1);
            frostBall = true;
        }

        /// The player's ball comes down on the far side: nothing there (12-03: the candy cane racket's effects stay on our side;
        /// the peppermint bounce stamp is gone).
        void FrostbiteBounce(bool byPlayer) { }

        /// 12-03: with the candy cane racket the ball wears no circle: no swing-timing ring round the incoming ball (the swing-cue bar on
        /// the HUD still times the swing). (The predicted-landing ring is gone for every racket.) Read once a frame.
        bool FrostbiteNoRings { get { if (noRingsFrame != Time.frameCount) { noRingsFrame = Time.frameCount; noRings = FrostbiteRacket; } return noRings; } }
        int noRingsFrame = -1; bool noRings;

        void FrostbiteOpponentStruck() { frostBall = false; if (frost) frost.StopFollow(); }
        void FrostbiteClear() { frostBall = false; if (frost) frost.Clear(); }
    }
}
