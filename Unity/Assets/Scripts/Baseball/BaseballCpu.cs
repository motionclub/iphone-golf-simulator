using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The computer side (PLAN_Baseball.md §2): a pitcher who works the count (fastballs when behind, breaking balls off the plate
    /// when ahead) and a batter who reads the pitch, lays off most balls and swings with skill-scaled timing. Skill 0..1.
    public static class BaseballCpu
    {
        public struct Names { public string Team, Short; public Color Shirt, Cap; }
        public static readonly Names[] Teams =
        {
            new Names { Team = "Harbor Gulls", Short = "GUL", Shirt = new Color(.13f, .22f, .45f), Cap = new Color(.08f, .13f, .30f) },
            new Names { Team = "Palm Coast Parrots", Short = "PAR", Shirt = new Color(.10f, .55f, .36f), Cap = new Color(.95f, .62f, .16f) },
            new Names { Team = "Lava Rock Sharks", Short = "SHK", Shirt = new Color(.75f, .16f, .14f), Cap = new Color(.12f, .12f, .14f) },
        };

        /// `canSuper`: the team has a star to spend; `bigSpot`: runners in scoring position late, or the last inning close (it spends one
        /// then); `full`: the meter is full (now and then, rather than waste what it earns).
        /// Pitching to a person (12-11): this share of pitches are a ball on purpose; the rest are strikes.
        public const float OccasionalBall = .12f;

        public static BaseballPitch.Thrown Pitch(int number, int balls, int strikes, float skill, System.Random rng, bool left = false, bool canSuper = false, bool bigSpot = false, bool full = false, bool toPerson = false)
        {
            // what to throw: behind in the count -> the fastball; ahead -> spin it
            float r = (float)rng.NextDouble();
            PitchType type;
            if (balls - strikes >= 2) type = r < .7f ? PitchType.Fastball : PitchType.Changeup;
            else if (strikes == 2) type = r < .3f ? PitchType.Fastball : r < .6f ? PitchType.Slider : r < .85f ? PitchType.Curveball : PitchType.Changeup;
            else type = r < .45f ? PitchType.Fastball : r < .65f ? PitchType.Slider : r < .82f ? PitchType.Curveball : PitchType.Changeup;
            // (12-11 c) to a person: mostly straight, hittable pitches (fastballs and changeups), the odd breaking ball
            if (toPerson) type = r < .55f ? PitchType.Fastball : r < .8f ? PitchType.Changeup : r < .92f ? PitchType.Slider : PitchType.Curveball;
            // where: the corners, and off the plate when ahead
            bool chase = strikes == 2 && balls < 3 && rng.NextDouble() < .45;
            // (12-11, "only throw strikes and an occasional ball") to a person: nearly always over the plate, now and then a ball
            // just off it (never on three balls)
            if (toPerson) chase = balls < 3 && rng.NextDouble() < OccasionalBall;
            float side = rng.NextDouble() < .5 ? -1 : 1;
            float x = side * (chase ? .30f + .1f * (float)rng.NextDouble() : (toPerson ? .02f + .12f * (float)rng.NextDouble() : .10f + .17f * (float)rng.NextDouble()));
            float y = chase && type != PitchType.Fastball ? .38f + .1f * (float)rng.NextDouble() : .50f + .55f * (float)rng.NextDouble();
            if (type == PitchType.Curveball) y = Mathf.Min(y, .70f);
            // the release: better pitchers hit the line more often
            float e = Normal(rng) * Mathf.Lerp(.14f, .045f, skill);
            var grade = BaseballPitch.Grade(e);
            float effort = Mathf.Clamp(.75f + .25f * skill + Normal(rng) * .08f, .5f, 1.1f);
            if (toPerson) effort *= .88f;   // a few mph off: time to see it
            var miss = BaseballPitch.Miss(grade, effort, e, number * 7919 + 13);
            if (toPerson)
            {
                if (!chase) { y = Mathf.Clamp(y, .58f, .98f); if (type == PitchType.Curveball) y = Mathf.Max(y, .62f); }
                // a strike stays a strike: the miss can move it about the zone, not out of it
                miss *= .4f;
                if (!chase) { miss.x = Mathf.Clamp(x + miss.x, -.17f, .17f) - x; miss.y = Mathf.Clamp(y + miss.y, .55f, 1.0f) - y; }
            }
            // the super pitch: to finish a batter off, or to get out of a jam
            bool super = canSuper && strikes == 2 && ((bigSpot || balls >= 2) && rng.NextDouble() < .45 || full && rng.NextDouble() < .3);
            float mph = BaseballPitch.Mph(type, effort) + (super && type == PitchType.Fastball ? BaseballPitch.RocketMph : 0);
            return new BaseballPitch.Thrown { number = number, type = (int)type, tx = x, ty = y, grade = (int)grade, mph = mph, mx = miss.x, my = miss.y, left = left, super = super };
        }

        /// The computer's fielder goes for a clutch catch (BaseballPlay.Chance): better teams make more of them.
        public static bool MakesClutchCatch(float skill, bool leap, int seed)
        {
            var r = new System.Random(seed);
            return r.NextDouble() < Mathf.Lerp(.3f, .62f, skill) * (leap ? .8f : 1f);
        }

        /// The swing for a pitch that will cross the contact point at `at`: decided early in the flight, as a person would.
        public static BaseballSwing Swing(Vector3 judgeAt, BaseballPitch.Thrown p, int balls, int strikes, float skill, System.Random rng, bool canSuper = false, bool bigSpot = false, bool full = false)
        {
            bool strike = BaseballPitch.InZone(judgeAt);
            // swing rates: in the zone 65-80 %, chasing 18-35 % (more with two strikes), and a little more for a hanging pitch
            float inZone = Mathf.Lerp(.66f, .80f, skill) + (strikes == 2 ? .15f : 0) - (balls == 3 && strikes < 2 ? .1f : 0);
            float chase = Mathf.Lerp(.34f, .16f, skill) + (strikes == 2 ? .14f : 0);
            if (p.Grade == ReleaseGrade.Bad) inZone += .1f;
            if (balls == 3 && strikes == 0 && !strike) chase *= .4f;
            // batters take a look at the first pitch more often than not
            if (balls + strikes == 0) { inZone *= .62f; chase *= .5f; }
            if (rng.NextDouble() > (strike ? inZone : chase)) return BaseballSwing.Take;
            float sigma = Mathf.Lerp(.10f, .052f, skill) * (p.Type == PitchType.Changeup ? 1.35f : p.Type == PitchType.Curveball ? 1.15f : 1f) * (p.super ? 1.2f : 1f);
            // swinging for the fences: a super swing in a big spot or ahead in the count, a charged one when the pitcher must throw a strike
            int power = canSuper && (bigSpot && rng.NextDouble() < .4 || full && rng.NextDouble() < .12) ? 2 : balls - strikes >= 1 && strikes < 2 && rng.NextDouble() < .35 ? 1 : 0;
            // off-speed pitches fool batters into swinging early
            float bias = p.Type == PitchType.Changeup ? -.03f : p.Type == PitchType.Curveball ? -.015f : 0;
            return new BaseballSwing
            {
                swung = true,
                timing = bias + Normal(rng) * sigma,
                speed = Mathf.Clamp(Mathf.Lerp(.62f, .95f, skill) + Normal(rng) * .1f, .3f, 1.1f),
                plane = Mathf.Clamp(Normal(rng) * .35f + .1f, -1, 1),
                power = power,
            };
        }

        static float Normal(System.Random r)
        {
            double u1 = 1 - r.NextDouble(), u2 = r.NextDouble();
            return (float)(System.Math.Sqrt(-2 * System.Math.Log(u1)) * System.Math.Cos(2 * System.Math.PI * u2));
        }
    }
}
