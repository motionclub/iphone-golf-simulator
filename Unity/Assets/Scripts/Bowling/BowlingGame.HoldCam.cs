using UnityEngine;

namespace GolfArcade.Bowling
{
    /// 12-01: the camera leans in once the bowler takes hold of the ball (Hold, then the whole approach) and hands back to the
    /// ball cam after the release. Three candidate looks, picked with `HoldCam` (Off = the shipped camera):
    ///   PushIn   — a dolly: the camera moves ~1.4 m closer and a little lower behind the bowler (same lens, same angle).
    ///   SnapZoom — a broadcast punch-in: the camera stays put, the lens tightens ~25 % with a small overshoot, aimed between
    ///              the bowler and the pins.
    ///   Shoulder — (the default) a swing to a low over-the-shoulder shot on the ball side: the bowler fills the left third,
    ///              the pins sit over the shoulder. After the release it follows the ball down the lane into the low chase
    ///              instead of zooming back out, then eases into the pin shot.
    /// The lean-in is a spring layered on the eased base camera (Shoot), so it keeps its own punch; PushIn/SnapZoom spring back
    /// softly after the release and are dropped on any cut.
    public sealed partial class BowlingGame
    {
        public enum HoldCams { Off, PushIn, SnapZoom, Shoulder }
        /// 12-01: Adnan picked the over-the-shoulder look, and it follows the ball after the release instead of zooming back out.
        public static HoldCams HoldCam = HoldCams.Shoulder;

        float holdZoom, holdZoomVel;
        // Shoulder: after the release the camera glides from the shoulder down the lane after the ball (into the low chase), then
        // hands over to the pin shot; the last follow pose is kept for that hand-over (the ball's lane clock restarts at the pins)
        bool following; Vector3 followPos, followLook;
        /// The ball distance down the lane (m) where the shoulder follow lets the pin shot take over.
        const float FollowUntil = 13.5f;

        bool FollowingBall => HoldCam == HoldCams.Shoulder && Flow == Phase.Rolling && laneRecord.Count > 0 && !LastThrow.Dropped;

        bool HoldZoomWanted => HoldCam != HoldCams.Off && (Flow == Phase.Hold || Flow == Phase.Approach
            || FollowingBall && LanePosition(playT - launchLead).z <= FollowUntil);

        /// Spring frequency (rad/s) and damping per look: the zoom in, and the softer return after the release.
        void HoldSpring(bool zoomIn, out float w, out float zeta)
        {
            switch (HoldCam)
            {
                case HoldCams.SnapZoom: w = zoomIn ? 15 : 7; zeta = zoomIn ? .55f : 1; return;   // ~12 % overshoot: the "hit"
                case HoldCams.Shoulder: w = zoomIn ? 8 : 6; zeta = 1; return;                  // a smooth swing round
                default: w = zoomIn ? 10 : 6; zeta = 1; return;                                // PushIn: quick, no overshoot
            }
        }

        void ResetHoldZoom() { holdZoom = holdZoomVel = 0; following = false; }

        /// Layers the lean-in on the eased base camera (`basePos`/`baseLook`); returns the final camera and sets the lens.
        void ApplyHoldZoom(float dt, bool cut, ref Vector3 pos, ref Vector3 look)
        {
            if (Flow == Phase.Hold) following = false;
            // the base shot cuts behind the follow (pre-chase → chase, chase → pins): the follow carries on through those
            bool followOwnsShot = HoldCam == HoldCams.Shoulder && (FollowingBall || following) && Flow != Phase.Setup;
            if ((cut && !followOwnsShot) || HoldCam == HoldCams.Off) ResetHoldZoom();
            else
            {
                bool want = HoldZoomWanted;
                HoldSpring(want, out float w, out float zeta);
                float target = want ? 1 : 0;
                // semi-implicit Euler in small steps (stable at any frame time)
                int n = Mathf.Max(1, Mathf.CeilToInt(dt / .004f)); float h = dt / n;
                for (int i = 0; i < n; i++)
                {
                    holdZoomVel += (w * w * (target - holdZoom) - 2 * zeta * w * holdZoomVel) * h;
                    holdZoom += holdZoomVel * h;
                }
                if (!want && holdZoom < .002f && Mathf.Abs(holdZoomVel) < .01f) ResetHoldZoom();
            }
            if (holdZoom == 0) return;

            float x = BowlingLane.BoardX(Board), bodyX = BowlingHero.BodyX(Board);
            float bodyZ = Flow == Phase.Hold || Flow == Phase.Setup ? BowlingApproach.StartZ : BowlingApproach.BodyZ(approachT, foulSlide);
            Vector3 zPos = pos, zLook = look;
            switch (HoldCam)
            {
                case HoldCams.PushIn:
                    // closer and lower, nudged to the ball side so the bowler's head never covers the pins
                    zPos = pos + new Vector3(.15f, -.4f, 1.4f);
                    zLook = look + new Vector3(0, .15f, 0);
                    break;
                case HoldCams.SnapZoom:
                    // the lens does the work (below); the aim drops between the bowler and the pins so the tighter frame keeps both
                    zLook = new Vector3(Mathf.Lerp(bodyX, x * .2f, .5f), .35f, bodyZ + 4);
                    break;
                case HoldCams.Shoulder:
                    if (FollowingBall)
                    {
                        // from the shoulder pose at the release, glide after the ball: over its first 6 m the camera comes down and
                        // forward into the low chase behind it (the look turns onto the ball over the first 3 m)
                        float relZ = BowlingApproach.BodyZ(releaseAt, foulSlide);
                        ShoulderShot(bodyX, relZ, out var sPos, out var sLook);
                        var b = LanePosition(playT - launchLead);
                        float u = Sm((b.z - ChaseFrom) / 6f);
                        var cPos = new Vector3(b.x * .5f, Mathf.Lerp(1.05f, .62f, u), b.z - Mathf.Lerp(3.3f, 2.6f, u));
                        var cLook = new Vector3(b.x * .4f, .1f, b.z + 6);
                        followPos = Vector3.Lerp(sPos, cPos, Sm(b.z / ChaseFrom));
                        if (followPos.z < sPos.z) followPos.z = sPos.z;   // never backs up while the ball is still being laid down
                        // pass the bowler on the ball side, outside the follow-through arm (straight down the chase line went through
                        // the head): held out wide until the camera is 0.6 m past the slide, then in behind the ball over the next metre
                        float side = Sm((bodyZ + .6f - followPos.z) / 1f);
                        followPos.x = Mathf.Lerp(followPos.x, Mathf.Max(followPos.x, bodyX + .65f), side);
                        followLook = Vector3.Lerp(sLook, cLook, Sm(b.z / 3f));
                        following = true;
                    }
                    if (following) { zPos = followPos; zLook = followLook; break; }
                    ShoulderShot(bodyX, bodyZ, out zPos, out zLook);
                    break;
            }
            pos = Vector3.LerpUnclamped(pos, zPos, holdZoom);
            look = Vector3.LerpUnclamped(look, zLook, holdZoom);
            if (HoldCam == HoldCams.SnapZoom) cam.fieldOfView *= Mathf.LerpUnclamped(1, .75f, holdZoom);
        }

        /// The over-the-shoulder pose for a bowler whose body is at (`bodyX`, `bodyZ`): beside the ball shoulder, aimed straight
        /// down the lane (not across the body) so the head stays left of the pins. 12-01 (2): backed up 1.2 m, a little higher and
        /// tilted down, so the ball stays in frame through the backswing (at 2.4 m behind it dropped out of the bottom).
        static void ShoulderShot(float bodyX, float bodyZ, out Vector3 pos, out Vector3 look)
        {
            pos = new Vector3(bodyX + .65f, 2.05f, bodyZ - 3.6f);
            look = new Vector3(bodyX + .35f, .2f, bodyZ + 7);
        }
    }
}
