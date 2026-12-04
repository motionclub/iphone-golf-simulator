using UnityEngine;

namespace GolfArcade.Game
{
    /// FROSTBITE PEPPERMINT (12-03): the candy cane club's effect on the golf ball (FrostbiteFx). Looks only: the flight is the one
    /// FlyBall already draws; this reads the ball's place and the drawn ball's size.
    public sealed partial class GolfGame
    {
        FrostbiteFx frost;
        bool FrostbiteClub => (golfer && golfer.Hero != null ? golfer.Hero.EquipmentSkin : PartyCosmetics.ClubSkin) == FrostbiteFx.Club;
        float FrostDrawn => ballLook ? ballLook.DrawnDiameter : BallSize;

        /// The ball is away (FlyBall's first flight frame): the flash, frost ring and candy off the crook, then the candy helix after the ball.
        void FrostbiteLaunch()
        {
            if (!FrostbiteClub) { FrostbiteClear(); return; }
            if (!frost) frost = FrostbiteFx.In(transform);
            var a = LastShot.PositionAt(0); var b = LastShot.PositionAt(.08);
            var dir = new Vector3((float)(b.x - a.x), (float)(b.h - a.h), (float)(b.d - a.d));
            if (dir.sqrMagnitude < 1e-6f) dir = golfer ? golfer.transform.forward : Vector3.forward;
            frost.Contact(ball.position, dir, Mathf.Max(.05f, FrostDrawn), 1.2f);
            frost.Follow(ball, () => Mathf.Clamp(FrostDrawn * .7f, .08f, .24f), 1.4f, twist: true);   // the candy helix; capped: the drawn ball grows far off, the trail near the camera must not
        }

        /// The first touchdown: the helix lets go; a giant peppermint stamps the turf and a present pops out of it and explodes.
        void FrostbiteLand(Vector3 ground)
        {
            if (!frost || !FrostbiteClub) return;
            frost.StopFollow();
            var cam = Camera.main; var facing = cam ? -cam.transform.forward : Vector3.back;
            frost.Land(ground, Mathf.Max(.7f, FrostDrawn * 4.5f), facing, ball, Mathf.Max(0, ball.position.y - ground.y));   // the present where the ball stops   // PEPPERMINT PARTY: a peppermint on the turf and a present that blows up
        }

        void FrostbiteClear() { if (frost) frost.Clear(particles: true); }
    }
}
