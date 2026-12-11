using System;
using UnityEngine;

namespace GolfArcade.Baseball
{
    public enum PitchType { Fastball, Curveball, Slider, Changeup }

    /// How the release met the meter's yellow line (PLAN_Baseball.md §3.1).
    public enum ReleaseGrade { Perfect, Good, Ok, Bad }

    /// The pitch arsenal and the pitch itself (PLAN_Baseball.md §2, §3.1): MLB The Show's pick + target + meter, the meter read from
    /// the real throwing motion. A pitch is made from what the pitcher's phone decided (type, target, grade, effort, miss) and flies
    /// the same on every phone.
    public static class BaseballPitch
    {
        public struct Def
        {
            public string Name, Short;
            public float MinMph, MaxMph;
            /// Spin axis (unit, for a pitch flying toward home, -z) and rate.
            public Vector3 Axis; public float Rpm;
            public Color Colour;
        }

        public static readonly Def[] Arsenal =
        {
            // carry: backspin about +x lifts a pitch flying toward -z
            new Def { Name = "4-Seam Fastball", Short = "FB", MinMph = 90, MaxMph = 99, Axis = new Vector3(1, .12f, 0).normalized, Rpm = 2300, Colour = new Color(.95f, .30f, .26f) },
            // 12-6 drop: topspin, a little toward the glove side
            new Def { Name = "Curveball", Short = "CB", MinMph = 74, MaxMph = 82, Axis = new Vector3(-1, -.25f, 0).normalized, Rpm = 2150, Colour = new Color(.30f, .62f, 1f) },
            // sweeps to the pitcher's glove side (+x) with a small drop
            new Def { Name = "Slider", Short = "SL", MinMph = 82, MaxMph = 88, Axis = new Vector3(-.35f, -1, 0).normalized, Rpm = 2400, Colour = new Color(1f, .78f, .24f) },
            // fades arm side (-x) and sinks against the fastball
            new Def { Name = "Changeup", Short = "CH", MinMph = 80, MaxMph = 86, Axis = new Vector3(.55f, .85f, 0).normalized, Rpm = 1700, Colour = new Color(.40f, .86f, .48f) },
        };
        public static Def Of(PitchType t) => Arsenal[(int)t];

        /// The ball flies at this fraction of the speed the TV shows, so a person can hit it on a TV with delay. The breaks still come out
        /// in proportion (they are set by the spin), and every number the player reads is the real speed.
        public const float PlayPace = .80f;
        /// Pitches' Magnus lift against the batted-ball model: brings the breaks to real pitch-tracking sizes (FB carry ~0.45 m).
        public const float Lift = .75f;

        /// The right-hander's release point: arm side, above the mound, a long stride in front of the rubber.
        public static Vector3 Release(bool leftHanded = false) => new Vector3(leftHanded ? .48f : -.48f, 1.78f, Diamond.RubberZ - 1.55f);

        /// The windup's length, set to the yellow line (the release frame) and where the meter tops out (seconds after THROW was pressed).
        public const float Windup = 1.15f, MeterTop = .78f;
        /// Release timing windows (seconds either side of the yellow line).
        public const float PerfectWindow = .040f, GoodWindow = .090f, OkWindow = .160f;

        public static ReleaseGrade Grade(float releaseError)
        {
            float e = Mathf.Abs(releaseError);
            return e <= PerfectWindow ? ReleaseGrade.Perfect : e <= GoodWindow ? ReleaseGrade.Good : e <= OkWindow ? ReleaseGrade.Ok : ReleaseGrade.Bad;
        }

        // ---------------------------------------------------------------- the pitch read from the throw (motion play)
        /// Motion play picks the pitch from the throw itself, as The Show's pinpoint pitching does with a gesture per pitch:
        /// a straight overhand throw is the fastball, turning the wrist over through it the curveball, a sidearm sweep across the
        /// body the slider, and a soft, easy throw the changeup. Shares from BaseballMotion.Burst; effort = arm speed / full.
        /// (12-10: the changeup line moved up with BaseballMotion.FullThrow's drop from 19 to 16 rad/s: the same soft arm, ~10 rad/s)
        public const float SliderSweep = .55f, CurveTwist = .30f, ChangeupEffort = .66f;

        /// The motion for each pitch, as the phone and the TV teach it.
        public static string Motion(PitchType t) => t switch
        {
            PitchType.Fastball => "Throw straight and hard",
            PitchType.Curveball => "Turn your wrist over as you throw",
            PitchType.Slider => "Sweep it sidearm across your body",
            _ => "Throw it soft and easy",
        };

        /// The pitch a throw makes, and how cleanly it was made (0 = on the edge of another pitch, 1 = unmistakable). Never a
        /// wrong throw: whatever is unclear is the nearest pitch, and a plain throw is a fastball.
        public static PitchType ReadThrow(float effort, float sweep, float twist, out float clean)
        {
            if (sweep >= SliderSweep) { clean = Mathf.Clamp01((sweep - SliderSweep) / .25f); return PitchType.Slider; }
            if (twist >= CurveTwist) { clean = Mathf.Clamp01(Mathf.Min((twist - CurveTwist) / .2f, (SliderSweep - sweep) / .3f)); return PitchType.Curveball; }
            float straight = Mathf.Clamp01(Mathf.Min((SliderSweep - sweep) / .3f, (CurveTwist - twist) / .2f));
            if (effort < ChangeupEffort) { clean = Mathf.Min(straight, Mathf.Clamp01((ChangeupEffort - effort) / .2f + .3f)); return PitchType.Changeup; }
            clean = straight; return PitchType.Fastball;
        }

        /// A motion throw's grade, from how cleanly the pitch was made (forgiving: never worse than OK).
        /// (12-10: PERFECT from .45 and GOOD from .15, were .6 / .3: most honest throws now land on the spot)
        public static ReleaseGrade ShapeGrade(float clean) => clean >= .45f ? ReleaseGrade.Perfect : clean >= .15f ? ReleaseGrade.Good : ReleaseGrade.Ok;
        /// A motion pitch misses its spot by this share of MissRadius (Wii Sports: a pitch goes where it was aimed).
        public const float MotionMiss = .6f;
        /// The grade of a pitch picked by tapping its card first (Wii Sports' buttons): the throw only has to be a throw; a firm one is
        /// PERFECT, a soft one GOOD (a changeup is meant to be soft: always PERFECT).
        public static ReleaseGrade PickedGrade(PitchType t, float effort) => t == PitchType.Changeup || effort >= .55f ? ReleaseGrade.Perfect : ReleaseGrade.Good;

        /// How far a release of this grade can miss the target (metres), before effort.
        public static float MissRadius(ReleaseGrade g) => g switch { ReleaseGrade.Perfect => .02f, ReleaseGrade.Good => .07f, ReleaseGrade.Ok => .15f, _ => .30f };

        /// Effort 0..1.25: the arm's speed against a full throw. 1 = the pitch's top speed, past 1 = max effort (faster, wilder).
        public static float Mph(PitchType t, float effort)
        {
            var d = Of(t);
            float e = Mathf.Clamp(effort, 0, 1.25f);
            float mph = Mathf.Lerp(d.MinMph - 4, d.MaxMph, Mathf.Clamp01(e));
            if (e > 1) mph += (e - 1) * 8f;      // max effort: up to +2 mph
            return mph;
        }

        /// The miss for a release: a direction and size from a seeded draw (the pitcher's phone draws it; the packet carries the result).
        public static Vector2 Miss(ReleaseGrade g, float effort, float releaseError, int seed)
        {
            var rng = new System.Random(seed);
            float r = MissRadius(g) * (.35f + .65f * (float)rng.NextDouble());
            if (effort > 1) r += (effort - 1) * .32f;       // max effort widens the miss
            // late releases sail high and arm side, early ones bury low (as real pitchers' misses do)
            float a = (float)(rng.NextDouble() * Math.PI * 2);
            var m = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            m.y += Mathf.Clamp(releaseError, -.3f, .3f) * (g == ReleaseGrade.Perfect ? 0 : .35f);
            return m;
        }

        /// Everything about one thrown pitch: what every phone needs to fly it.
        [Serializable] public struct Thrown
        {
            public int number;            // pitch number in the game (the seed and the network key)
            public int type;              // PitchType
            public float tx, ty;          // the target: x across the plate (+ = first-base side), y height, at the judge plane
            public int grade;             // ReleaseGrade
            public float mph;             // the speed the TV shows
            public float mx, my;          // the miss
            public bool left;             // a left-handed pitcher
            public bool super;            // a super pitch (a star spent): BaseballPitch.SuperName
            public PitchType Type => (PitchType)type;
            public ReleaseGrade Grade => (ReleaseGrade)grade;
            public Vector3 Target => new Vector3(tx, ty, Diamond.JudgeZ);
            /// Where the pitch will really cross the plate: the target plus the miss (a BAD release also hangs toward the middle).
            public Vector3 Aimed
            {
                get
                {
                    var p = new Vector3(tx + mx, ty + my, Diamond.JudgeZ);
                    if (Grade == ReleaseGrade.Bad) p = Vector3.Lerp(p, new Vector3(0, .82f, Diamond.JudgeZ), .35f);
                    return p;
                }
            }
        }

        /// The pitch's flight from the release: solved so it crosses the plate at `Aimed`. A BAD release keeps less of its break
        /// (it "hangs"): its spin is cut, and the solve is for the spin it really has.
        public static BallState Launch(in Thrown p)
        {
            var d = Of(p.Type);
            float spinScale = p.Grade == ReleaseGrade.Bad ? .45f : 1f;
            // the super curve falls off a cliff: more topspin and more bite from it (the solve still lands it on the target)
            if (p.super && p.Type == PitchType.Curveball) spinScale *= 1.4f;
            // a left-hander is the mirror image across x = 0: the spin axis (a pseudovector) keeps x and flips y, z
            var axis = p.left ? new Vector3(d.Axis.x, -d.Axis.y, -d.Axis.z) : d.Axis;
            var w = axis * (d.Rpm * spinScale * 2 * Mathf.PI / 60f);
            var release = Release(p.left);
            float speed = p.mph * BaseballFlight.MphToMs * PlayPace;
            var v = BaseballFlight.Solve(release, p.Aimed, speed, w * PlayPace, LiftFor(p));
            return new BallState(release, v, w * PlayPace);
        }

        /// The flight's key moments: when it crosses the judge plane and the contact point, and where.
        public struct Arrival { public BallState Judge, Contact; public bool Ok; }
        public static Arrival Arrive(in BallState launch, float lift = Lift)
        {
            var a = new Arrival();
            a.Ok = BaseballFlight.Cross(launch, Diamond.ContactZ, out a.Contact, 3f, lift) & BaseballFlight.Cross(launch, Diamond.JudgeZ, out a.Judge, 3f, lift);
            return a;
        }
        public static Arrival Arrive(in Thrown p) => Arrive(Launch(p), LiftFor(p));

        /// The Magnus lift a pitch flies with (the super curve's spin bites harder than any real one could).
        public static float LiftFor(in Thrown p) => p.super && p.Type == PitchType.Curveball ? Lift * 1.75f : Lift;

        /// A strike: the ball's centre within a ball's radius of the zone (the rule: any part of the ball over any part of the plate).
        public static bool InZone(Vector3 p)
        {
            float r = BaseballFlight.Radius;
            return Mathf.Abs(p.x) <= Diamond.PlateHalfWidth + r && p.y >= Diamond.ZoneBottom - r && p.y <= Diamond.ZoneTop + r;
        }

        // ---------------------------------------------------------------- super pitches (a star from the team's meter)
        /// Each pitch's super version: the fastball is a ROCKET (8 mph more, on fire), the curve a CLIFF DROP (twice the drop), the
        /// slider a ZIGZAG (it snakes on the way in), the changeup a FLOATER (it hangs, then darts). The flight itself is always the
        /// real one, so the bat meets the ball where the physics says; the zigzag and the floater only change how it looks coming in.
        public static string SuperName(PitchType t) => t switch { PitchType.Fastball => "ROCKET", PitchType.Curveball => "CLIFF DROP", PitchType.Slider => "ZIGZAG", _ => "FLOATER" };
        public const float RocketMph = 8;
        /// The batter's timing window and the exit speed against a super pitch.
        public const float SuperWindow = .78f, SuperPower = .92f;

        /// The zigzag's sideways weave (metres) `t` seconds into a flight that reaches the bat at `contactT`: none at the hand or
        /// the plate, three swings between.
        public static Vector3 SuperOffset(in Thrown p, float t, float contactT)
        {
            if (!p.super || p.Type != PitchType.Slider || contactT <= 0) return Vector3.zero;
            float u = Mathf.Clamp01(t / contactT);
            return new Vector3(.34f * Mathf.Sin(u * Mathf.PI * 6) * Mathf.Sin(u * Mathf.PI), .06f * Mathf.Sin(u * Mathf.PI * 3), 0);
        }

        /// The floater's clock: where along its flight the ball is shown at `t` (it reaches the bat on time: slow out of the hand,
        /// then quick at the end).
        public static float SuperWarp(in Thrown p, float t, float contactT)
        {
            if (!p.super || p.Type != PitchType.Changeup || contactT <= 0 || t >= contactT) return t;
            const float k = .62f;
            return t - contactT * k / Mathf.PI * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / contactT));
        }

        /// The break against a spinless pitch thrown the same way (metres at the plate): for the tests and the pitch card.
        public static Vector2 Break(PitchType t)
        {
            var aim = new Vector3(0, .8f, Diamond.JudgeZ);
            var p = new Thrown { type = (int)t, tx = aim.x, ty = aim.y, grade = (int)ReleaseGrade.Perfect, mph = (Of(t).MinMph + Of(t).MaxMph) / 2 };
            var launch = Launch(p);
            var plain = new BallState(launch.P, launch.V, Vector3.zero);
            BaseballFlight.Cross(plain, Diamond.JudgeZ, out var at, 3f, Lift);
            return new Vector2(aim.x - at.P.x, aim.y - at.P.y);
        }
    }
}
