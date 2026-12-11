using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The captured moves: Tripo motions on the rigged Tripo bodies (12-07; before that real ballplayers from the CMU motion capture
    /// database), baked by blender/scripts/baseball_mocap.py into MocapData / MocapDataFemale, each a run of poses on the move's own clock in leg lengths and arm reaches. They play
    /// through the same spline as the keyed moves and are sized to this hero's legs and arms, so the hips lead the shoulders, the
    /// weight shifts and the feet pivot as a real swing, delivery, throw and leap do.
    public sealed partial class BaseballHero
    {
        sealed class Capture
        {
            public readonly float[] T; public readonly Pose[] P;
            public Capture(float[] t, float[] d)
            {
                T = t; P = new Pose[t.Length];
                for (int i = 0; i < t.Length; i++) P[i] = Decode(d, i * MocapData.Stride);
            }
        }

        static Vector3 V(float[] d, int i) => new Vector3(d[i], d[i + 1], d[i + 2]);
        static Pose Decode(float[] d, int o) => new Pose
        {
            Hips = V(d, o), HipsYaw = d[o + 3], Lean = d[o + 4], HipsRoll = d[o + 5], ChestYaw = d[o + 6], ChestPitch = d[o + 7], ChestRoll = d[o + 8],
            FootL = V(d, o + 9), FootR = V(d, o + 12), HeelL = d[o + 15], HeelR = d[o + 16], ToeL = d[o + 17], ToeR = d[o + 18],
            KneeL = V(d, o + 19), KneeR = V(d, o + 22), ReachL = V(d, o + 25), ReachR = V(d, o + 28), ElbowL = V(d, o + 31), ElbowR = V(d, o + 34),
            FingersL = V(d, o + 37), PalmL = V(d, o + 40), FingersR = V(d, o + 43), PalmR = V(d, o + 46), HandL = V(d, o + 49), HandR = V(d, o + 52),
            Legs = 1, Body = 1, ArmL = 1, ArmR = 1, AimL = 1, AimR = 1, ShoulderL = 1, ShoulderR = 1,
        };

        /// One set per body: the Tripo moves were retargeted onto the rigged Tripo man and woman and baked separately (MocapData,
        /// MocapDataFemale; blender/scripts/baseball_mocap.py).
        sealed class Moves
        {
            public readonly Capture Swing, Delivery, Throw, Leap, GetUp;
            public Moves(bool female)
            {
                Swing = female ? new Capture(MocapDataFemale.SwingT, MocapDataFemale.Swing) : new Capture(MocapData.SwingT, MocapData.Swing);
                Delivery = female ? new Capture(MocapDataFemale.DeliveryT, MocapDataFemale.Delivery) : new Capture(MocapData.DeliveryT, MocapData.Delivery);
                Throw = female ? new Capture(MocapDataFemale.ThrowT, MocapDataFemale.Throw) : new Capture(MocapData.ThrowT, MocapData.Throw);
                Leap = female ? new Capture(MocapDataFemale.LeapT, MocapDataFemale.Leap) : new Capture(MocapData.LeapT, MocapData.Leap);
                GetUp = female ? new Capture(MocapDataFemale.GetUpT, MocapDataFemale.GetUp) : new Capture(MocapData.GetUpT, MocapData.GetUp);
            }
        }
        static Moves maleMoves, femaleMoves;
        Moves Set => Female ? femaleMoves ??= new Moves(true) : maleMoves ??= new Moves(false);
        /// The swing, 0 stance .. .2 loaded .. .28 the stride down .. .5 contact .. 1 the finish.
        Capture SwingCap => Set.Swing;
        /// The delivery in seconds from the set: the leg lift, the foot down, the ball out at BaseballPitch.Windup, fielding by 1.9.
        Capture DeliveryCap => Set.Delivery;
        /// The throw, 0..1 with the ball out at ThrowRelease (+z = the target).
        Capture ThrowCap => Set.Throw;
        /// The two-footed leap, 0..1: off the ground at .2, the peak at .53, down at .86 (the game lifts the root).
        Capture LeapCap => Set.Leap;
        /// Up off the front, 0..1 (keys): flat, the push, the hips back over the knees, a foot under, standing where the feet were.
        Capture GetUpCap => Set.GetUp;

        /// The capture at `t` on its own clock, sized to this hero: lengths from leg lengths, each foot's ball back to its ankle point.
        Pose Captured(Capture c, float t)
        {
            var p = Keyed(c.P, c.T, t);
            p.Hips *= legU; p.HandL *= legU; p.HandR *= legU;
            p.FootL = p.FootL * legU - new Vector3(0, 0, ballL);
            p.FootR = p.FootR * legU - new Vector3(0, 0, ballR);
            return p;
        }

        // ---- the batter: the body is the capture's; the bat path keeps its keys (KeyedBat: the barrel's heading through the zone
        // is what meets the pitch) with the top hand where the captured hand is, out of the hero's own right shoulder. The capture's
        // hands come through a little close to the body, so through the zone they reach out over the plate, and the whole swing
        // stands where the sweet spot meets the pitch at contact as the keys had it.
        Vector3 swingShift, swingZone; bool swingFit;
        void FitSwing()
        {
            if (swingFit) return;
            swingFit = true;
            var c = Captured(SwingCap, .5f);
            var k = KeyedBat(.5f);
            float reach = BaseballArt.BatLength * .78f / scale - TopGripFromKnob;
            var want = k.Grip + k.Dir * reach;
            var got = c.HandR + c.FingersR * .08f + c.PalmR * .02f + k.Dir * reach;
            var need = new Vector3(want.x - got.x, 0, want.z - got.z);
            swingZone = new Vector3(0, 0, Mathf.Clamp(need.z, 0, .3f));
            swingShift = need - swingZone;
        }

        /// How far into the hitting zone the swing is (0 out of it .. 1 at contact).
        static float Zone(float s) => s < .5f ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.34f, .5f, s)) : 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, .7f, s));
    }
}
