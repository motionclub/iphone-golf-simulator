using System;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The batter's swing as the controller measured it (PLAN_Baseball.md §3.2).
    [Serializable] public struct BaseballSwing
    {
        public bool swung;
        /// Seconds from the ideal contact moment (the ball at the contact point, as the batter saw it): + late, - early.
        public float timing;
        /// Bat speed against a full swing, 0..1.2.
        public float speed;
        /// The swing plane: -1 chop, 0 level, +1 uppercut.
        public float plane;
        /// 0 a normal swing, 1 charged (held: more power, a smaller window), 2 a super swing (a star: much more power, a bigger window).
        public int power;
        /// (12-10) A bunt: the bat held out level over the plate, the ball tapped down. `timing` is unused; `plane` aims it
        /// (-1 third-base side .. +1 first-base side).
        public bool bunt;
        public static BaseballSwing Take => new BaseballSwing { swung = false };
    }

    public enum ContactKind { Take, Miss, FoulBack, InPlay }

    /// What the bat did to the ball.
    [Serializable] public struct BaseballHit
    {
        public int kind;              // ContactKind
        public float exitMph, launch, spray, backspin, sidespin;
        /// 0..1: how square and on time (1 = the barrel, for the "PERFECT" sticker and the crack's loudness).
        public float quality;
        /// The swing's power (BaseballSwing.power): the super swing's fire and the star it spent travel with the hit.
        public int power;
        public ContactKind Kind => (ContactKind)kind;
    }

    /// Swing + pitch → batted ball (PLAN_Baseball.md §3.2). Wii Sports' rules: timing decides pull / centre / opposite field / foul,
    /// bat speed decides power; on top, the pitch's location (off the plate is weaker, far off is a miss), its height and the swing
    /// plane (uppercut / level / chop) set the launch angle. The noise comes from a seed, so every phone gets the same ball.
    public static class BaseballContact
    {
        /// The half-width of the timing window (seconds) at 85 mph: inside it the bat meets the ball.
        public const float Window = .105f;
        /// The swing's sweet spot is this much of the window either side of perfect (the "PERFECT" sticker).
        public const float Barrel = .2f;

        public static float WindowFor(float pitchMph) => Window * Mathf.Sqrt(85f / Mathf.Max(60, pitchMph));
        /// The widest window any swing gets (a super swing's): how long the game waits before calling a take.
        public static float WidestFor(float pitchMph) => WindowFor(pitchMph) * SuperSwingWindow;

        /// Charged and super swings (arcade power): the window and the exit speed against a normal swing.
        public const float ChargeWindow = .85f, ChargePower = 1.1f, SuperSwingWindow = 1.3f, SuperSwingPower = 1.17f;

        /// (12-10, Wii Sports feel) A person swinging the phone at a TV gets this much help over the computer's batters: a timing
        /// window this many times wider (±160 ms at 85 mph instead of ±105), a bat that reaches further off the plate and squares the
        /// ball up more often (fewer tips back and pop-ups). The computer keeps 1, so computer-vs-computer games score the same.
        public const float HumanAssist = 1.55f;
        /// (12-11 c, "too hard to hit the npc") Against the computer's pitcher a person gets more still: a wider window again and a
        /// longer bat. Two people (one pitching to the other) keep HumanAssist.
        public const float VsCpuAssist = 2.1f;

        /// `assist` (1 = the computer, HumanAssist = a person): the window, the reach and how square the contact is.
        public static BaseballHit Resolve(in BaseballSwing s, Vector3 at, float pitchMph, bool leftBatter, int seed, bool superPitch = false, float assist = 1)
        {
            if (!s.swung) return new BaseballHit { kind = (int)ContactKind.Take };
            if (s.bunt) return Bunt(s, at, pitchMph, leftBatter, seed, assist);
            var rng = new System.Random(seed);
            float help = Mathf.Max(1, assist);
            float windowScale = (s.power == 2 ? SuperSwingWindow : s.power == 1 ? ChargeWindow : 1) * (superPitch ? BaseballPitch.SuperWindow : 1) * help;
            float powerScale = (s.power == 2 ? SuperSwingPower : s.power == 1 ? ChargePower : 1) * (superPitch ? BaseballPitch.SuperPower : 1);
            float tw = WindowFor(pitchMph) * windowScale;
            // how far the ball is from where a bat can square it up: off the plate's far or near edge, under the knees, over the letters
            float offX = Mathf.Max(0, Mathf.Abs(at.x) - (Diamond.PlateHalfWidth + .10f)) / .22f;
            float offLow = Mathf.Max(0, (Diamond.ZoneBottom - .05f) - at.y) / .25f;
            float offHigh = Mathf.Max(0, at.y - (Diamond.ZoneTop + .08f)) / .28f;
            // the bat reaches further for a person (half of the extra window's help)
            float reach = (offX + offLow + offHigh) / (1 + (help - 1) * .6f);
            float tq = Mathf.Abs(s.timing) / tw;
            if (reach > 1f || tq > 1f)
            {
                // just outside the window: sometimes a tick straight back
                if (tq < 1.12f && reach < 1.1f && rng.NextDouble() < .45) return new BaseballHit { kind = (int)ContactKind.FoulBack, quality = 0, power = s.power };
                return new BaseballHit { kind = (int)ContactKind.Miss, power = s.power };
            }
            float timingQ = 1 - tq * tq;
            // (12-10, "every time it's a home run") a person's wide window is for making contact, not for power: the power is
            // judged against the computer's (narrow) window, and falls off straight from perfect, so only a swing within a few
            // hundredths of perfect gets all of it (Wii: the home run is the perfectly timed swing)
            float powerQ = help > 1 ? Mathf.Clamp01(1 - Mathf.Abs(s.timing) / (tw / help)) : timingQ;
            // under (+) or over (-) the ball: noise that grows with poor timing and reach, the swing plane, and the pitch's height
            float ev = Normal(rng) * (.20f + .42f * tq + .32f * reach) / (1 + (help - 1) * .8f) + Mathf.Clamp(s.plane, -1, 1) * .30f + (at.y - .78f) * .55f;
            // a person's contact leans toward a line drive (Wii Sports: on time is a hit)
            // toward a line drive (~15°) when the timing is off; a perfectly timed swing keeps its lift (the home-run angle)
            if (help > 1)
            {
                float pq = Mathf.Clamp01(1 - Mathf.Abs(s.timing) / (WindowFor(pitchMph) * (superPitch ? BaseballPitch.SuperWindow : 1)));
                ev = Mathf.Lerp(ev, Mathf.Lerp(.1f, .38f, pq * pq), .2f * Mathf.Min(1, (help - 1) / (HumanAssist - 1)));
            }
            // a super swing squares it up: the contact comes most of the way toward a line drive in the air
            if (s.power == 2) ev = Mathf.Lerp(ev, .42f, .35f);
            if (Mathf.Abs(ev) > 1.3f) return new BaseballHit { kind = (int)ContactKind.FoulBack, quality = .05f, power = s.power };
            float launch = Mathf.Clamp(11 + 40 * ev + Normal(rng) * 3, -38, 82);
            float bat = Mathf.Clamp(s.speed, 0, help > 1 ? 1.05f : 1.2f);     // a wild phone swing is no more than a full one
            float batMph = 50 + 30 * bat;
            float sq = Mathf.Min(1, ev * ev);
            float exit = (.2f * pitchMph + 1.2f * batMph) * (help > 1 ? .5f + .5f * powerQ : .55f + .45f * timingQ) * (1 - .34f * sq) * (1 - .45f * reach);
            exit = Mathf.Clamp((exit + Normal(rng) * 1.5f) * powerScale, 25, 124);
            // spray: late goes the other way, early pulls; an inside pitch is pulled more. Right-handers pull to left field (-)
            float hand = leftBatter ? -1 : 1;
            float inside = leftBatter ? at.x : -at.x;     // + = toward the batter
            float spray = hand * (s.timing / tw) * 54f - hand * inside * 40f + Normal(rng) * 5f;
            // pop-ups and chops lose their direction
            spray += Normal(rng) * Mathf.Abs(ev) * 6f;
            float backspin = Backspin(launch, ev);
            // pulled balls hook toward the pull side, opposite-field balls slice away from it
            float sidespin = -spray * 14f * (1 - .5f * timingQ);
            float quality = Mathf.Clamp01(timingQ * (1 - Mathf.Abs(ev - .35f) / 1.1f) * (1 - reach));
            return new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = exit, launch = launch, spray = spray, backspin = backspin, sidespin = sidespin, quality = quality, power = s.power };
        }

        /// The bunt: the bat is held out over the plate, so only the pitch's place matters (no timing). In the zone it is put down:
        /// a soft roller (18-30 mph, launch -14..2°) toward the side the bat is angled to; a high pitch pops it up, one well off the
        /// plate is missed, the edges are tipped foul.
        public static BaseballHit Bunt(in BaseballSwing s, Vector3 at, float pitchMph, bool leftBatter, int seed, float assist = 1)
        {
            var rng = new System.Random(seed);
            float help = Mathf.Max(1, assist);
            float offX = Mathf.Max(0, Mathf.Abs(at.x) - (Diamond.PlateHalfWidth + .12f)) / .2f;
            float offLow = Mathf.Max(0, (Diamond.ZoneBottom - .08f) - at.y) / .22f;
            float offHigh = Mathf.Max(0, at.y - (Diamond.ZoneTop + .05f)) / .25f;
            float reach = (offX + offLow + offHigh) / (1 + (help - 1) * .6f);
            if (reach > 1f) return new BaseballHit { kind = (int)ContactKind.Miss };
            if (reach > .55f && rng.NextDouble() < .6) return new BaseballHit { kind = (int)ContactKind.FoulBack, quality = 0 };
            float high = Mathf.Clamp01((at.y - .95f) / .3f);
            float launch = Mathf.Lerp(-12, 2, (float)rng.NextDouble()) + high * 38;
            float exit = Mathf.Clamp(18 + 12 * (float)rng.NextDouble() + pitchMph * .04f, 15, 34);
            float hand = leftBatter ? -1 : 1;
            float spray = Mathf.Clamp(s.plane, -1, 1) * 26f * hand + (float)(rng.NextDouble() - .5) * 14f;
            return new BaseballHit { kind = (int)ContactKind.InPlay, exitMph = exit, launch = launch, spray = spray, backspin = Backspin(launch), sidespin = 0, quality = .3f, power = 0 };
        }

        /// Backspin (rpm) by launch angle: liners carry little (they sink in front of the outfielders), fly balls a lot, grounders topspin.
        public static float Backspin(float launch, float ev = 0) =>
            launch > 2 ? 600 + 2200 * Mathf.Pow(Mathf.Clamp01((launch - 4) / 36f), 1.3f) : -500 - 400 * Mathf.Clamp01(-ev);

        static float Normal(System.Random r)
        {
            double u1 = 1 - r.NextDouble(), u2 = r.NextDouble();
            return (float)(Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
        }
    }
}
