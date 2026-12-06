using System;
using System.Collections.Generic;
using GolfArcade.Shot;
using GolfArcade.Swing;

namespace GolfArcade.Course
{
    /// A shot played on a hole: the flight model's arc, then a roll steered by the grass the
    /// ball is actually on, a cup that captures or lips out, and the ruling (lie, penalty, where
    /// the next stroke is played from). Sampled at 60 Hz for playback.
    public sealed class CourseShot
    {
        public const double SampleInterval = BallFlight.SampleInterval;
        /// The flight model's roll is a slow fairway. Real greens are far quicker, so a putt
        /// spends long enough rolling for the ground to move it; rough and sand grab the ball.
        public const double FairwayDeceleration = 3.2 / BallFlight.MetersPerYard;
        public const double GreenDeceleration = 1.5;
        /// g in yards/s², for the pull of a slope on a rolling ball.
        public const double GravityYards = 9.81 / BallFlight.MetersPerYard;
        /// Ice holds a rolling ball a fifth as well as the fairway: it skids on and on.
        public const double IceGrip = 0.2;
        /// Degrees a second a ball turns as it skids on the ice, per degree of curve on the shot
        /// (its sidespin): a draw or a fade carries on bending across the lake.
        public const double IceCurl = 0.6;

        public readonly GolfClub Club;
        public readonly double Power;
        public readonly double StartLine;
        public readonly double Curve;
        /// Degrees right of straight down the hole that the shot was aimed at.
        public readonly double Heading;
        public readonly Wind Wind;
        public readonly CoursePoint Origin;
        public readonly CourseLie Lie;
        public readonly double? HoledAt;
        public readonly CoursePoint NextPosition;
        public readonly CoursePoint Rest;
        public readonly double Carry;
        /// Seconds in the air, bounces included; the ball is rolling from here to `Duration`.
        public readonly double CarryTime;
        /// Where the ball starts to roll, after its bounces.
        public readonly CoursePoint Touchdown;
        /// Where the ball first comes down, and how many seconds after the strike: the end of
        /// the carry proper, before any bounce. A putt's is where it starts.
        public readonly CoursePoint Landing;
        public readonly double LandingTime;
        public readonly double Roll;
        public readonly double Apex;
        /// The backspin it was struck with, rpm (none for a putt): how fast the ball is drawn spinning.
        public readonly double SpinRPM;
        public readonly double Duration;
        public bool IsHoled => HoledAt.HasValue;
        /// It caught the cup and spun out (a groan from the gallery).
        public readonly bool LippedOut;
        /// Sample time at the first lip crossing, independent of when the ball comes to rest.
        public readonly double? LipAt;
        public int PenaltyStrokes => IsHoled ? 0 : Lie.PenaltyStrokes();
        public double Total => Origin.DistanceTo(Rest);

        /// Course-space path: X right of the tee line, D down the hole, H height, yards.
        readonly List<(double x, double h, double d)> path;

        public (double x, double h, double d) PositionAt(double time)
        {
            if(Burned && time>=BurnTime)return (Rest.X,0,Rest.D);
            if (time <= 0) return path[0];
            double index = time / SampleInterval;
            int lower = (int)index;
            if (lower >= path.Count - 1) return path[path.Count - 1];
            double t = index - lower;
            var a = path[lower]; var b = path[lower + 1];
            return (a.x + (b.x - a.x) * t, a.h + (b.h - a.h) * t, a.d + (b.d - a.d) * t);
        }

        /// Where the game draws the ball `time` into the shot (across, world height, down): in the
        /// air over the line between the ground it left and the ground it comes down on (never
        /// under the turf), on the ground and its hops after that — as GolfGame.FlyBall has it.
        public (double x, double y, double d) WorldAt(double time, Func<CoursePoint, double> ground)
        {
            if(Burned && time>=BurnTime)return (Rest.X,BurnHeight,Rest.D);
            var p = PositionAt(time);
            double under = ground(new CoursePoint(p.x, p.d));
            if (time < LandingTime && LandingTime > 0)
            {
                double g0 = ground(Origin), gL = ground(Landing);
                return (p.x, Math.Max(g0 + (gL - g0) * time / LandingTime + p.h, under), p.d);
            }
            return (p.x, GroundedHeightAt(time, ground, under), p.d);
        }

        /// The ball's world height `time` into the shot, once it has come down, with `under` the ground beneath where it is
        /// drawn. On the ground (and dipping into the cup) it is that ground's height and the path's; in a hop it is read
        /// between the world heights of the two samples either side, never under the turf. (The path keeps a hop's height
        /// over the ground under each sample: taken between two samples either side of a ledge and added to the ground under
        /// the point between, it drew the ball spiking up the whole drop for a frame — and the game lets a drawn ball fall no
        /// faster than gravity, so it hung up there and came down slowly, like a ball launched straight up. 11-24.)
        public double GroundedHeightAt(double time, Func<CoursePoint, double> ground, double under)
        {
            if (time <= 0 || path.Count < 2) return under + path[0].h;
            double index = time / SampleInterval;
            int lower = (int)index;
            if (lower >= path.Count - 1) return under + path[path.Count - 1].h;
            var a = path[lower]; var b = path[lower + 1];
            double t = index - lower;
            // (rolling, it may dip into the cup; landing and hopping, it is never drawn in the turf — the sample where a
            // flight meets a rise is a little under it)
            if (a.h <= 0 && b.h <= 0) return time > CarryTime ? under + a.h + (b.h - a.h) * t : under;
            double ya = SampleHeight(lower, a, ground), yb = SampleHeight(lower + 1, b, ground);
            return Math.Max(under, ya + (yb - ya) * t);
        }

        /// A path sample's world height: over the line the flight is drawn on while it is still in the air (the last one
        /// before the touchdown is that, and read over the ground it dipped the ball under a steep landing for a frame),
        /// over the ground under it after.
        double SampleHeight(int index, (double x, double h, double d) s, Func<CoursePoint, double> ground)
        {
            double at = index * SampleInterval;
            if (at < LandingTime && LandingTime > 0)
            {
                double g0 = ground(Origin), gL = ground(Landing);
                return g0 + (gL - g0) * at / LandingTime + s.h;
            }
            return ground(new CoursePoint(s.x, s.d)) + s.h;
        }

        /// When and where the ball met something standing on the course — for the picture and the
        /// sound. `Y` is the world height, NaN for a rolling ball (on the ground).
        public readonly struct Knock
        {
            public readonly double Time, X, Y, D;
            public readonly ObstacleKind Kind;
            public readonly bool Hard;
            public Knock(double time, double x, double y, double d, ObstacleKind kind, bool hard)
            { Time = time; X = x; Y = y; D = d; Kind = kind; Hard = hard; }
        }

        readonly List<Knock> knocks = new();
        /// Everything the ball hit, in order.
        public IReadOnlyList<Knock> Knocks => knocks;

        /// The ball's radius, yards, for meeting things (the real one; the drawn ball is bigger).
        public const double BallRadius = 0.047;

        /// The first thing on the course the flight runs into, and how: when, where (world
        /// heights), which one and which part of it, and the ball's velocity then.
        public readonly struct ObstacleHit
        {
            public readonly int Index;
            public readonly bool Trunk;
            public readonly double Time, X, Y, D, Vx, Vy, Vd;
            /// The face it met, for a solid prop (SolidIndex); zero otherwise.
            public readonly double Nx, Ny, Nd;
            public ObstacleHit(int index, bool trunk, double time, double x, double y, double d, double vx, double vy, double vd)
            { Index = index; Trunk = trunk; Time = time; X = x; Y = y; D = d; Vx = vx; Vy = vy; Vd = vd; Nx = Ny = Nd = 0; }
            public ObstacleHit(int index, double time, double x, double y, double d, double vx, double vy, double vd, double nx, double ny, double nd)
            { Index = index; Trunk = true; Time = time; X = x; Y = y; D = d; Vx = vx; Vy = vy; Vd = vd; Nx = nx; Ny = ny; Nd = nd; }
        }

        /// Along the flight as the game draws it — level with where it was struck, coming down to
        /// where it lands (`g0` to `gLand`), then its hops over the ground — the first solid prop
        /// (SolidProps) it meets before `until` seconds; Index SolidIndex. Swept, so a fast ball
        /// can't step through a fence between two samples.
        public static ObstacleHit? FirstSolidHit(BallFlight flight, Func<double, double, double, (double x, double h, double d)> world, SolidProps solids, double g0, double gLand, Func<CoursePoint, double> ground, double until)
        {
            if (solids == null || solids.Count == 0 || flight.CarryTime <= 0) return null;
            const double dt = 1.0 / 120;
            (double x, double y, double d) At(double t)
            {
                var p = flight.PositionAt(t);
                var w = world(p.LateralYards, p.HeightYards, p.DistanceYards);
                if (t <= flight.CarryTime) return (w.x, g0 + p.HeightYards + (gLand - g0) * t / flight.CarryTime, w.d);
                // its hops: over the ground under it, asked only near a prop
                return (w.x, (solids.NearOver(w.x, w.d, 3) ? ground(new CoursePoint(w.x, w.d)) : gLand) + p.HeightYards, w.d);
            }
            var a = At(0);
            for (double t = dt; t < Math.Min(until, flight.Duration); t += dt)
            {
                var b = At(t);
                if (t > 0.04 && solids.Sweep(a.x, a.y, a.d, b.x, b.y, b.d, BallRadius, out double f, out double nx, out double ny, out double nd))
                    return new ObstacleHit(SolidIndex, t - dt + f * dt, a.x + (b.x - a.x) * f, a.y + (b.y - a.y) * f, a.d + (b.d - a.d) * f,
                        (b.x - a.x) / dt, (b.y - a.y) / dt, (b.d - a.d) / dt, nx, ny, nd);
                a = b;
            }
            return null;
        }

        /// Along the flight as the game draws it — level with where it was struck at first,
        /// coming down to where it lands (`g0` to `gLand`) — the first obstacle it touches before
        /// `until` seconds.
        public static ObstacleHit? FirstObstacle(BallFlight flight, Func<double, double, double, (double x, double h, double d)> world, Obstacle[] obstacles, double g0, double gLand, double until)
        {
            if (obstacles == null || obstacles.Length == 0 || flight.CarryTime <= 0) return null;
            // the ones near enough to the flight's footprint to matter
            double minX = double.MaxValue, maxX = double.MinValue, minD = double.MaxValue, maxD = double.MinValue;
            for (double t = 0; t <= flight.CarryTime + 0.25; t += 0.25)
            {
                var p = flight.PositionAt(Math.Min(t, flight.CarryTime));
                var w = world(p.LateralYards, p.HeightYards, p.DistanceYards);
                minX = Math.Min(minX, w.x); maxX = Math.Max(maxX, w.x); minD = Math.Min(minD, w.d); maxD = Math.Max(maxD, w.d);
            }
            var near = new List<int>();
            for (int i = 0; i < obstacles.Length; i++)
            {
                var o = obstacles[i];
                double r = Math.Max(o.Radius, o.TrunkRadius) + 3;
                if (o.X > minX - r && o.X < maxX + r && o.D > minD - r && o.D < maxD + r) near.Add(i);
            }
            if (near.Count == 0) return null;
            double Height(double t, double h) => g0 + h + (gLand - g0) * t / flight.CarryTime;
            const double dt = 1.0 / 300;
            var p0 = flight.PositionAt(0);
            var w0 = world(p0.LateralYards, p0.HeightYards, p0.DistanceYards);
            double px = w0.x, py = Height(0, p0.HeightYards), pd = w0.d;
            for (double t = dt; t < Math.Min(until, flight.CarryTime); t += dt)
            {
                var p = flight.PositionAt(t);
                var w = world(p.LateralYards, p.HeightYards, p.DistanceYards);
                double y = Height(t, p.HeightYards);
                if (t > 0.04)
                    foreach (int i in near)
                        if (obstacles[i].Touches(w.x, y, w.d, BallRadius, out bool trunk, out _))
                            return new ObstacleHit(i, trunk, t, w.x, y, w.d, (w.x - px) / dt, (y - py) / dt, (w.d - pd) / dt);
                px = w.x; py = y; pd = w.d;
            }
            return null;
        }

        /// Along the flight as the game draws it, the first time it meets a windmill's blade (not
        /// the gaps between them) before `until` seconds; Index -1.
        public static ObstacleHit? FirstSailHit(BallFlight flight, Func<double, double, double, (double x, double h, double d)> world, SpinningSails sails, double g0, double gLand, double until)
        {
            if (sails == null || flight.CarryTime <= 0) return null;
            double Height(double t, double h) => g0 + h + (gLand - g0) * t / flight.CarryTime;
            const double dt = 1.0 / 300;
            var p0 = flight.PositionAt(0);
            var w0 = world(p0.LateralYards, p0.HeightYards, p0.DistanceYards);
            double px = w0.x, py = Height(0, p0.HeightYards), pd = w0.d;
            double near = (sails.Reach + 2) * (sails.Reach + 2);
            for (double t = dt; t < Math.Min(until, flight.CarryTime); t += dt)
            {
                var p = flight.PositionAt(t);
                var w = world(p.LateralYards, p.HeightYards, p.DistanceYards);
                double y = Height(t, p.HeightYards);
                double hx = w.x - sails.HubX, hy = y - sails.HubY, hd = w.d - sails.HubD;
                if (hx * hx + hy * hy + hd * hd < near)
                {
                    var (s, u, v) = sails.Local(w.x, y, w.d);
                    if (Math.Abs(s) <= SpinningSails.Thickness + BallRadius && sails.OnBlade(u, v, t))
                        return new ObstacleHit(-1, true, t, w.x, y, w.d, (w.x - px) / dt, (y - py) / dt, (w.d - pd) / dt);
                }
                px = w.x; py = y; pd = w.d;
            }
            return null;
        }

        /// A stable 0–1 from where something happened: the same shot always rattles the same way.
        static double Luck(double a, double b, int i)
        {
            double s = Math.Sin(a * 12.9898 + b * 78.233 + i * 37.719) * 43758.5453;
            return s - Math.Floor(s);
        }

        /// The ball's velocity after meeting `o`. Leaves take its pace and turn it — a crown its
        /// line only clips keeps most of it, one its line goes into drops it out of the branches,
        /// a bush all but stops it; a trunk, a rock or a wall sends it back off the face with
        /// some bounce.
        /// `kick` over 1 is pinball (PlayRules.ObstacleKick): a trunk, a rock or a wall springs the
        /// ball back harder, and leaves spit it out instead of swallowing it.
        public static (double vx, double vy, double vd) Rebound(Obstacle o, bool trunk, double x, double y, double d, double vx, double vy, double vd, double luck, double kick = 1)
        {
            if (!o.IsHard(trunk))
            {
                // Through leaves the ball rattles on, slowed and turned, rather than dying: a glancing
                // blow keeps most of its pace, one into the thick of a crown about a third of it, and now
                // and then a branch kicks it back out the way it came. A bush is thicker, and low.
                bool clip = o.Kind == ObstacleKind.Tree && o.PassDepth(x, y, d, vx, vd, BallRadius) < 0.3;
                bool bush = o.Kind == ObstacleKind.Bush;
                bool kickedBack = !clip && !bush && luck > 0.78;
                double keep = clip ? 0.65 + 0.2 * luck : bush ? 0.14 + 0.12 * luck : kickedBack ? 0.22 + 0.1 * luck : 0.22 + 0.2 * luck;
                double turn = (luck - 0.5) * (clip ? 30 : bush ? 100 : 70) * Math.PI / 180;
                if (kickedBack) turn = Math.PI + (luck - 0.89) * 4.2;   // back out, off to one side
                if (kick > 1)
                {
                    // springy leaves: out the way it came, and up
                    keep = Math.Min(0.9, keep + 0.35 * (kick - 1));
                    turn += Math.PI * Math.Min(1, (kick - 1) * 1.2);
                }
                double c = Math.Cos(turn), s = Math.Sin(turn);
                double hx = (vx * c - vd * s) * keep, hd = (vx * s + vd * c) * keep;
                // (one dropping through the crown keeps falling; one climbing through it is lifted a little and slowed)
                double hy = clip ? vy * 0.8 : kick > 1 ? Math.Abs(vy) * 0.4 + 2.5 * (kick - 1) : bush ? Math.Min(vy, 0) * 0.25 - 0.5
                          : vy < 0 ? vy * 0.6 - 0.5 : vy * 0.3 + (luck - 0.5) * 2.0;
                return (hx, hy, hd);
            }
            var n = o.Normal(x, y, d);
            // bark, stone and brick aren't flat: the face it meets is tilted a little, differently each time
            double tilt = (luck - 0.5) * 0.35;
            var nx0 = n.x + tilt * n.d; var nd0 = n.d - tilt * n.x; var ny0 = n.y + (Luck(x, d, 91) - 0.5) * 0.2;
            double nl = Math.Sqrt(nx0 * nx0 + ny0 * ny0 + nd0 * nd0);
            if (nl > 1e-9) n = (nx0 / nl, ny0 / nl, nd0 / nl);
            double vn = vx * n.x + vy * n.y + vd * n.d;
            if (vn >= 0) return (vx, vy, vd);
            double e = o.Kind switch { ObstacleKind.Rock => 0.6, ObstacleKind.Wall => 0.48, _ => 0.52 };
            double slide = 0.86;
            if (kick != 1) { e = Math.Min(1.15, e * kick); slide = Math.Min(0.95, slide + 0.1 * (kick - 1)); }
            double tx = vx - vn * n.x, ty = vy - vn * n.y, td = vd - vn * n.d;
            return (slide * tx - e * vn * n.x, slide * ty - e * vn * n.y, slide * td - e * vn * n.d);
        }

        /// From a hit, down to the ground: gravity and a little air, and anything else it meets
        /// on the way (up to four things in all). Samples at the path's times, world heights.
        public readonly struct Fall
        {
            public readonly CoursePoint Landing;
            public readonly double Time, Vx, Vy, Vd;
            public readonly List<(double t, double x, double y, double d)> Samples;
            public readonly List<Knock> Knocks;
            public Fall(CoursePoint landing, double time, double vx, double vy, double vd, List<(double, double, double, double)> samples, List<Knock> knocks)
            { Landing = landing; Time = time; Vx = vx; Vy = vy; Vd = vd; Samples = samples; Knocks = knocks; }
        }

        public static Fall FallFrom(ObstacleHit hit, Obstacle[] obstacles, Func<CoursePoint, double> ground, PlayRules rules = null, CourseMovers movers = null, SolidProps solids = null)
        {
            rules ??= PlayRules.Standard;
            var met = new List<int> { hit.Index };
            var o0 = obstacles[hit.Index];
            var knocked = new List<Knock> { new(hit.Time, hit.X, hit.Y, hit.D, o0.Kind, o0.IsHard(hit.Trunk)) };
            var (vx, vy, vd) = Rebound(o0, hit.Trunk, hit.X, hit.Y, hit.D, hit.Vx, hit.Vy, hit.Vd, Luck(hit.X, hit.D, hit.Index), rules.ObstacleKick);
            return Down(hit.Time, hit.X, hit.Y, hit.D, vx, vy, vd, met, knocked, obstacles, ground, rules, movers, -1, solids);
        }

        /// Off a windmill's blade (a wooden knock), and down.
        public static Fall FallFromSail(ObstacleHit hit, SpinningSails sails, Obstacle[] obstacles, Func<CoursePoint, double> ground, PlayRules rules = null, CourseMovers movers = null, SolidProps solids = null)
        {
            var knocked = new List<Knock> { new(hit.Time, hit.X, hit.Y, hit.D, ObstacleKind.Tree, true) };
            var (vx, vy, vd) = sails.Rebound(hit.X, hit.Y, hit.D, hit.Vx, hit.Vy, hit.Vd);
            return Down(hit.Time, hit.X, hit.Y, hit.D, vx, vy, vd, new List<int>(), knocked, obstacles, ground, rules ?? PlayRules.Standard, movers, -1, solids);
        }

        /// Off something moving about the hole (a balloon's envelope, its basket, a cart, a gull), and down.
        public static Fall FallFromMover(CourseMovers.Hit hit, CourseMovers movers, Obstacle[] obstacles, Func<CoursePoint, double> ground, PlayRules rules = null, SolidProps solids = null)
        {
            var kind = movers.All[hit.Mover].Kind;
            var knocked = new List<Knock> { new(hit.Time, hit.X, hit.Y, hit.D, CourseMovers.KnockKind(kind), kind is not (MoverKind.Gull or MoverKind.Twister or MoverKind.WindLift or MoverKind.Launchpad)) };
            var (vx, vy, vd) = movers.Rebound(hit, Luck(hit.X, hit.D, 11 + hit.Mover));
            return Down(hit.Time, hit.X, hit.Y, hit.D, vx, vy, vd, new List<int>(), knocked, obstacles, ground, rules ?? PlayRules.Standard, movers, hit.Mover, solids);
        }

        /// Off a solid prop (a fence, a bridge, a tulip bed, a house), and down.
        public static Fall FallFromSolid(ObstacleHit hit, Obstacle[] obstacles, Func<CoursePoint, double> ground, PlayRules rules = null, CourseMovers movers = null, SolidProps solids = null)
        {
            rules ??= PlayRules.Standard;
            var knocked = new List<Knock> { new(hit.Time, hit.X, hit.Y, hit.D, ObstacleKind.Wall, true) };
            var (vx, vy, vd) = SolidProps.Rebound(hit.Vx, hit.Vy, hit.Vd, hit.Nx, hit.Ny, hit.Nd, rules.ObstacleKick);
            return Down(hit.Time, hit.X, hit.Y, hit.D, vx, vy, vd, new List<int>(), knocked, obstacles, ground, rules, movers, -1, solids);
        }

        /// Over the side: the flight came down level with where it was struck, over ground well below
        /// it (the sea past an island's edge, a canal), so it keeps falling from there — onto whatever
        /// it meets on the way: the rock at the cliff's foot, a ledge, the far bank, or the water.
        public static Fall FallOverTheSide(BallFlight flight, Func<double, double, double, (double x, double h, double d)> world, double g0, Obstacle[] obstacles, Func<CoursePoint, double> ground, PlayRules rules = null, CourseMovers movers = null, SolidProps solids = null)
        {
            const double dt = 1.0 / 240;
            double t = flight.CarryTime;
            var p0 = flight.PositionAt(t - dt); var p1 = flight.PositionAt(t);
            var w0 = world(p0.LateralYards, p0.HeightYards, p0.DistanceYards); var w1 = world(p1.LateralYards, p1.HeightYards, p1.DistanceYards);
            double vy = (p1.HeightYards - p0.HeightYards) / dt;
            return Down(t, w1.x, g0 + p1.HeightYards, w1.d, (w1.x - w0.x) / dt, Math.Min(vy, -0.5), (w1.d - w0.d) / dt, new List<int>(), new List<Knock>(), obstacles, ground, rules ?? PlayRules.Standard, movers, -1, solids);
        }

        static Fall Down(double t, double x, double y, double d, double vx, double vy, double vd, List<int> met, List<Knock> knocked, Obstacle[] obstacles, Func<CoursePoint, double> ground, PlayRules rules, CourseMovers movers = null, int ignoredMover = -1, SolidProps solids = null)
        {
            var metMovers = new HashSet<int> { ignoredMover };
            double g = rules.GravityYards;
            var samples = new List<(double, double, double, double)>();
            double next = Math.Ceiling(t / SampleInterval) * SampleInterval;
            const double dt = 1.0 / 240;
            int solidKnocks = 0;
            double floorWas = ground(new CoursePoint(x, d));
            for (int step = 0; step < 240 * 12; step++)
            {
                vy -= g * dt;
                double drag = 1 - 0.25 * dt;
                vx *= drag; vd *= drag;
                double x0 = x, y0 = y, d0 = d;
                x += vx * dt; y += vy * dt; d += vd * dt; t += dt;
                // a solid prop on the way: off its face (a few times at most, then it is let through, so a ball
                // dying on a bridge deck does not rattle there forever)
                if (solidKnocks < 6 && solids != null && solids.Sweep(x0, y0, d0, x, y, d, BallRadius, out double f, out double nx, out double ny, out double nd))
                {
                    x = x0 + (x - x0) * f; y = y0 + (y - y0) * f; d = d0 + (d - d0) * f;
                    bool hard = vx * nx + vy * ny + vd * nd < -1.5;
                    (vx, vy, vd) = SolidProps.Rebound(vx, vy, vd, nx, ny, nd, rules.ObstacleKick);
                    x += nx * 0.01; y += ny * 0.01; d += nd * 0.01;
                    if (hard) knocked.Add(new Knock(t, x, y, d, ObstacleKind.Wall, true));
                    solidKnocks++;
                }
                if (met.Count < 4)
                    for (int i = 0; i < obstacles.Length; i++)
                    {
                        if (met.Contains(i)) continue;
                        if (!obstacles[i].Touches(x, y, d, BallRadius, out bool trunk, out _)) continue;
                        (vx, vy, vd) = Rebound(obstacles[i], trunk, x, y, d, vx, vy, vd, Luck(x, d, i), rules.ObstacleKick);
                        met.Add(i);
                        knocked.Add(new Knock(t, x, y, d, obstacles[i].Kind, obstacles[i].IsHard(trunk)));
                        break;
                    }
                // Continue deterministic mover collisions after the first rebound. Each volume
                // can act once per airborne segment, preventing repeated current acceleration.
                if (movers != null && metMovers.Count < 9)
                    for (int i = 0; i < movers.All.Length; i++)
                    {
                        if (metMovers.Contains(i)) continue;
                        var mover = movers.All[i];
                        for (int bodyIndex = 0; bodyIndex < mover.Bodies; bodyIndex++)
                        {
                            var body = mover.Body(bodyIndex, movers.PhaseAtLaunch + t);
                            double dx=x-body.x, dy=y-body.y, dz=d-body.d, radius=body.r+BallRadius;
                            if (dx*dx+dy*dy+dz*dz > radius*radius) continue;
                            var hit = new CourseMovers.Hit(i,bodyIndex,t,x,y,d,vx,vy,vd);
                            (vx,vy,vd)=movers.Rebound(hit,Luck(x,d,11+i));
                            metMovers.Add(i);
                            knocked.Add(new Knock(t,x,y,d,CourseMovers.KnockKind(mover.Kind),mover.Kind is not (MoverKind.Gull or MoverKind.Twister or MoverKind.WindLift or MoverKind.Launchpad)));
                            break;
                        }
                    }
                double floor = ground(new CoursePoint(x, d));
                if (y <= floor)
                {
                    // Into a face, not onto a top: the ground ahead stands well over where the ball was, so it
                    // meets the wall of a cliff, a bank or a terrace — back off it and on down, rather than up
                    // onto the top.
                    if (floor - Math.Max(y, floorWas) > 0.6 && Math.Abs(vx) + Math.Abs(vd) > 0.2)
                    {
                        x = x0; d = d0; y = Math.Max(y0, floorWas + BallRadius);
                        if (Math.Abs(vx) + Math.Abs(vd) > 2) knocked.Add(new Knock(t, x, y, d, ObstacleKind.Rock, true));
                        vx *= -0.3; vd *= -0.3;
                        floor = floorWas;
                        if (y > floor) { if (t >= next) { samples.Add((next, x, y, d)); next += SampleInterval; } continue; }
                    }
                    return new Fall(new CoursePoint(x, d), t, vx, vy, vd, samples, knocked);
                }
                floorWas = floor;
                if (t >= next) { samples.Add((next, x, y, d)); next += SampleInterval; }
            }
            return new Fall(new CoursePoint(x, d), t, vx, vy, vd, samples, knocked);
        }

        /// The slope of the ground under the ball, for its bounces and its roll (11-24). The green's sampled grid where it
        /// covers the ball (the putting read is drawn from the same numbers), elsewhere on a modelled hole the meshes
        /// themselves, read across a yard and kept per half-yard cell, and a hand-drawn surface where the hole has no meshes.
        /// Until 11-24 everything off the green's grid read as dead flat: a ball hopping or rolling into a fairway bank or a
        /// terrace's riser rode straight up its face (the drawn ball shot up into the air) and no bank slowed or turned it.
        internal sealed class Slopes
        {
            // (read across half a yard, the meshes' faces being bigger than that, and kept per half-yard cell for the roll)
            const double Cell = 0.5, Reach = 0.25;
            readonly ISurface surface;
            readonly HeightGrid grid;
            readonly Func<CoursePoint, double> ground;
            readonly Dictionary<(long, long), (double, double)> memo;

            public Slopes(Hole hole)
            {
                surface = hole.Surface ?? FlatSurface.Instance;
                grid = surface as HeightGrid;
                // (a hole whose surface is drawn by hand, contours, has its whole ground in it)
                if (hole.Ground != null && (grid != null || surface is FlatSurface)) { ground = hole.Ground; memo = new(); }
            }

            /// The rolling ball asks every step, so it is kept per cell; `exact` reads it right where a bounce lands (so the lip of a
            /// bank is not taken for its side).
            public (double dx, double dd) At(CoursePoint p, bool exact = false)
            {
                if (ground == null || (grid != null && grid.Covers(p))) return surface.Gradient(p);
                if (exact) return Read(p.X, p.D);
                var key = ((long)Math.Floor(p.X / Cell), (long)Math.Floor(p.D / Cell));
                if (memo.TryGetValue(key, out var g)) return g;
                return memo[key] = Read((key.Item1 + 0.5) * Cell, (key.Item2 + 0.5) * Cell);
            }

            (double, double) Read(double x, double d)
            {
                double gx = (ground(new CoursePoint(x + Reach, d)) - ground(new CoursePoint(x - Reach, d))) / (2 * Reach),
                       gd = (ground(new CoursePoint(x, d + Reach)) - ground(new CoursePoint(x, d - Reach))) / (2 * Reach);
                return double.IsFinite(gx) && double.IsFinite(gd) ? (gx, gd) : (0, 0);
            }
        }

        /// Ground that rises more than this (yards) between two reads of a moving ball, and more steeply than `FaceSlope`, is a
        /// face — a terrace's riser, a cliff, a bank too steep to run up — and the ball comes off it rather than over it.
        public const double FaceStep = 0.25, FaceSlope = 1.2;
        /// The same for a hop, read step by step (1/240 s): the least rise in one step that can be a face.
        public const double HopFaceStep = 0.05;
        /// The steepest slope a bounce is taken off as ground; anything steeper meets it as a face. And how much of its fall a
        /// bounce can ever give back upward: a bank never throws a ball higher than it came down from.
        public const double MaxBounceSlope = 1.0, MaxHopReturn = 0.85;

        /// The pull of a slope on a rolling ball, yards/s² across the ground: g · sin of its angle, pointing downhill (the same
        /// as g · gradient on a green, but it never passes g on a bank or at a mesh's crease).
        public static (double ax, double ad) Pull((double dx, double dd) slope)
        {
            double k = GravityYards / Math.Sqrt(1 + slope.dx * slope.dx + slope.dd * slope.dd);
            return (-k * slope.dx, -k * slope.dd);
        }

        /// Off a face the ball met going across the ground: the part of its pace into the face is turned back with a little
        /// life, the part along it is kept for the most part. `slope` is the ground's gradient at the face (it points up it).
        static void OffTheFace((double dx, double dd) slope, ref double vx, ref double vd)
        {
            double sl = Math.Sqrt(slope.dx * slope.dx + slope.dd * slope.dd), speed = Math.Sqrt(vx * vx + vd * vd);
            double nx, nd;   // out of the face, across the ground
            if (sl > 1e-6) { nx = -slope.dx / sl; nd = -slope.dd / sl; }
            else if (speed > 1e-9) { nx = -vx / speed; nd = -vd / speed; }
            else return;
            double vn = vx * nx + vd * nd;
            if (vn >= 0) { vx = -vx * 0.3; vd = -vd * 0.3; return; }   // the face is read edge on: just back off it
            double tx = vx - vn * nx, td = vd - vn * nd;
            vx = 0.7 * tx - 0.3 * vn * nx; vd = 0.7 * td - 0.3 * vn * nd;
        }

        /// From a touchdown to the start of the roll, on the course itself: every bounce is taken by the ground the ball
        /// actually comes down on (its grass, sand or ice) and off the slope it lands on, with the spin it still has
        /// (BallFlight.BounceOff), so a wedge checks on the green it pitched on, a drive skips down a fairway, a ball that
        /// carries the green and lands in the rough behind dies there, and an upslope stops what a downslope sends on.
        /// `vx, vh, vd` are yards/s (vh negative coming down), `spin` rad/s of backspin. The path's last sample is the
        /// touchdown; samples go on after it at the game's rate (heights over the ground under the ball). Returns the
        /// velocity it starts to roll with, and when (the path's own clock).
        static (double vx, double vd, double time) Hops(Hole hole, CoursePoint from, double vx, double vh, double vd, double spin, double luck,
            List<(double x, double h, double d)> path)
        {
            const double yd = BallFlight.MetersPerYard;
            var rules = hole.Rules ?? PlayRules.Standard;
            var surface = hole.Surface ?? FlatSurface.Instance;
            // (a hole with contours but no terrain under them still has heights: the contours')
            Func<CoursePoint, double> ground = hole.Ground ?? surface.Height;
            var slopes = new Slopes(hole);
            var solids = hole.Solids;
            double g = rules.GravityYards, hop = BallFlight.HopSpeed / yd * Math.Sqrt(Math.Max(0.05, rules.Gravity));
            double x = from.X, d = from.D, y = ground(from), underWas = y;
            double time = (path.Count - 1) * SampleInterval, next = path.Count * SampleInterval;
            const double dt = 1.0 / 240;
            for (int bounce = 0; bounce < 12; bounce++)
            {
                var here = new CoursePoint(x, d);
                // Coming down on the cup itself drops it (12-01, Adnan: "better chances of long distance makes via bounces";
                // a hop used to carry straight over the hole, which was only looked at once the ball rolled). The roll
                // below finds it at rest on the hole and holes it.
                if (DropsInFromAHop(hole, here, vx, vd))
                {
                    if (time >= next) path.Add((x, 0, d));
                    path.Add((hole.Pin.X, 0, hole.Pin.D));
                    return (0, 0, (path.Count - 1) * SampleInterval);
                }
                var lie = hole.LieAt(here);
                if (lie == CourseLie.Water) { vh = 0; break; }   // the roll finds it wet where it lies
                // The ground it comes down on, no steeper than a bank a ball can land on (a steeper one is met as a face, below).
                var slope = slopes.At(here, exact: true);
                double steep = Math.Sqrt(slope.dx * slope.dx + slope.dd * slope.dd);
                if (steep > MaxBounceSlope) slope = (slope.dx * MaxBounceSlope / steep, slope.dd * MaxBounceSlope / steep);
                double fell = Math.Max(0, -vh);
                var turf = TurfOn(lie, rules);
                double luckHere = bounce == 0 ? luck : 0;   // (only the first landing carries the strike's luck: after that the ball has told the ground what it is)
                // the hop the same ball would take off this turf were it level
                double fx = vx * yd, fy = vh * yd, fd = vd * yd, fSpin = spin;
                BallFlight.BounceOff(ref fx, ref fy, ref fd, ref fSpin, turf, 0, 0, rules.Bounce, luckHere);
                double mx = vx * yd, my = vh * yd, md = vd * yd;
                BallFlight.BounceOff(ref mx, ref my, ref md, ref spin, turf, slope.dx, slope.dd, rules.Bounce, luckHere);
                vx = mx / yd; vh = my / yd; vd = md / yd;
                // A ball slamming into a bank is turned along it, not thrown up off it: it leaves no quicker upward than it
                // would hop off level turf, plus what following the slope it now runs along lifts it (and never quicker than
                // it fell). Off a bank's face a drive used to pop up 25 yd/s and climb the face.
                double alongTheRise = Math.Max(0, vx * slope.dx + vd * slope.dd);
                vh = Math.Min(vh, Math.Min(MaxHopReturn * fell, Math.Max(0, fy / yd) + alongTheRise));
                // Off a face it can leave with pace away from the ground and no real hop: it stays down unless it clears the slope ahead.
                double climb = vh - (vx * slope.dx + vd * slope.dd);
                if (climb < hop) { vh = 0; break; }
                bool down = false;
                for (int step = 0; step < 240 * 6 && !down; step++)
                {
                    double x0 = x, d0 = d, y0 = y;
                    y += vh * dt - 0.5 * g * dt * dt; vh -= g * dt;
                    x += vx * dt; d += vd * dt; time += dt;
                    // a hop into a solid prop: off its face
                    if (solids != null && solids.NearOver(x, d, 1)
                        && solids.Sweep(x0, y0, d0, x, y, d, BallRadius, out double f, out double nx, out double ny, out double nd))
                    {
                        x = x0 + (x - x0) * f; d = d0 + (d - d0) * f; y = y0 + (y - y0) * f;
                        (vx, vh, vd) = SolidProps.Rebound(vx, vh, vd, nx, ny, nd, rules.ObstacleKick);
                    }
                    var over = new CoursePoint(x, d);
                    double under = ground(over);
                    if (y <= under)
                    {
                        double run = Math.Sqrt((x - x0) * (x - x0) + (d - d0) * (d - d0));
                        // (a hop reads the ground every 240th of a second, so a face shows as a little rise each step)
                        if (under - Math.Max(y0, underWas) > Math.Max(HopFaceStep, FaceSlope * run))
                        {
                            // Into a face — a terrace's riser, a cliff, a wall of the bank — not onto a top: back off it and on
                            // down, rather than up it in one step (it used to ride up the face as if it were a gentle rise).
                            OffTheFace(slopes.At(over), ref vx, ref vd);
                            x = x0; d = d0; y = Math.Max(y0, underWas); vh = Math.Min(vh, 0);
                            over = new CoursePoint(x, d); under = underWas;
                        }
                        else
                        {
                            var rise = slopes.At(over);
                            y = under;   // (still climbing faster than the ground rises: it rides the rise until it comes down on it)
                            down = vh - (vx * rise.dx + vd * rise.dd) < 0;
                        }
                    }
                    underWas = under;
                    if (time >= next) { path.Add((x, Math.Max(0, y - under), d)); next += SampleInterval; }
                }
                if (!down) { vh = 0; break; }
            }
            path.Add((x, 0, d));
            return (vx, vd, (path.Count - 1) * SampleInterval);
        }

        /// A ball dropping out of the air has longer to fall below the far rim than one rolling across, so the cup takes it
        /// this many times quicker along the ground (12-01: a chip or a pitch hopping onto the hole goes in, as in the
        /// arcade games; a full iron arriving on the full still skips out).
        public const double HopCaptureFactor = 3;

        /// Whether a ball coming down at `at`, moving `vx, vd` (yards/s) along the ground, drops into today's cup.
        public static bool DropsInFromAHop(Hole hole, CoursePoint at, double vx, double vd)
        {
            double offset = at.DistanceTo(hole.Pin), cup = hole.CupRadius;
            return offset <= cup && Math.Sqrt(vx * vx + vd * vd) <= HopCaptureFactor * CaptureSpeed(offset, cup);
        }

        /// The ground under a landing ball, lie by lie (CourseLies.Ground), under today's rules: sticky greens hold
        /// whatever pitches on them.
        static Turf TurfOn(CourseLie lie, PlayRules rules)
        {
            var turf = lie.Ground();
            return rules.StickyGreens && lie.IsPuttingSurface() ? turf.Holding(0.75, 0.95) : turf;
        }

        /// What a rolling ball last learnt about one obstacle: whether it lies under the ground there.
        struct BuriedMemo { public double X, D; public bool Buried, Known; }

        /// An obstacle whose top is below the ground the ball is rolling on is under it, not in its
        /// way: Needle's sea stacks hold up the island its green sits on, and their footprints
        /// (a dozen yards across) used to throw every putt off the green. The ground is read at
        /// most once a yard, and only while the ball is inside the footprint.
        static bool Buried(in Obstacle o, Func<CoursePoint, double> ground, double x, double d, ref BuriedMemo memo)
        {
            if (ground == null) return false;
            double dx = x - o.X, dd = d - o.D, reach = o.Footprint + BallRadius;
            if (dx * dx + dd * dd >= reach * reach) return false;
            if (memo.Known && Math.Abs(x - memo.X) < 1 && Math.Abs(d - memo.D) < 1) return memo.Buried;
            memo = new BuriedMemo { X = x, D = d, Buried = o.Top <= ground(new CoursePoint(x, d)) + 0.02, Known = true };
            return memo.Buried;
        }

        /// A rolling ball against something standing on the course: off a trunk, a rock or a
        /// wall, a little livelier than dead; caught in a bush. True when it ran into it.
        static bool RollInto(in Obstacle o, ref double x, ref double d, ref double vx, ref double vd)
        {
            double dx = x - o.X, dd = d - o.D, dist = Math.Sqrt(dx * dx + dd * dd), reach = o.Footprint + BallRadius;
            if (dist >= reach || dist < 1e-9) return false;
            double nx = dx / dist, nd = dd / dist, vn = vx * nx + vd * nd;
            bool struck = vn < 0;
            if (struck)
            {
                if (o.Kind == ObstacleKind.Bush) { vx *= 0.1; vd *= 0.1; }
                else { vx -= 1.35 * vn * nx; vd -= 1.35 * vn * nd; }
            }
            x = o.X + nx * reach; d = o.D + nd * reach;
            return struck;
        }

        /// When a rolling ball is at rest (12-04, Adnan: "slopes that move balls extremely extremely slow so it looks like the
        /// game froze but it still considers the ball moving"). The roll used to end only under 0.02 yd/s on a slope pulling
        /// less than nine tenths of the grass's hold; on anything a little steeper (a tilted green, a bunker's face, a bank in
        /// the rough) each step's pull put back the pace the grass had just taken off, so the ball crept a fifth of an inch a
        /// second, half a yard in all, until the shot's 30 s ran out. Now:
        /// - a ball the grass stops within one step stays stopped, unless the slope pulls harder than the grass holds by
        ///   `RestartPull` (yards/s²): then it rolls off, and is past `SlowSpeed` in about a second;
        /// - on ground that cannot carry it like that, a ball under `SlowSpeed` is held a little harder each moment it stays
        ///   slow (`SlowGrip`, yards/s² more for every second), so a ball trickling down a slope that all but balances the
        ///   grass (Slab's tilted green, hole 21, ran putts on at a quarter of a yard a second for ten seconds) dies in a
        ///   second or two instead; a putt dying on a fair green is under that pace for a fifth of a second and is not changed;
        /// - a ball that stays under `CreepSpeed` for `CreepSeconds` (caught in a crease between two banks) lies where it is,
        ///   and so does one that has not left a circle of `StuckRadius` yards in `StuckSeconds` (pinned at the foot of a face
        ///   it keeps being put back from: Witch's Lair, hole 14, held one there for 14 s);
        /// - after `LongRollSeconds` on the ground the grass's hold grows by `LongRollGrip` of itself a second, so the longest
        ///   run down a slope settles instead of being cut off at the cap.
        /// A ball moving faster than `SlowSpeed` is not touched: putts break and run out as they did.
        public const double RestSpeed = 0.02, RestartPull = 0.25, SlowSpeed = 0.3, SlowGrip = 0.25, CreepSpeed = 0.12, CreepSeconds = 1.0,
            LongRollSeconds = 15, LongRollGrip = 0.5, StuckRadius = 0.05, StuckSeconds = 1.0;

        /// Whether a ball moving at `speed` (yards/s) on ground pulling it downhill at `downhill` (yards/s²) against grass that
        /// slows it at `decel` has come to rest: the grass stops it within this step (`dt`), and the slope cannot set it off again.
        public static bool AtRest(double speed, double downhill, double decel, double dt) =>
            speed <= Math.Max(RestSpeed, decel * dt) && downhill < decel + RestartPull;

        /// Under today's rules: wet turf holds the ball, a turbo green lets it run.
        public static double RollingDeceleration(CourseLie lie, PlayRules rules) => RollingDeceleration(lie) * (rules ?? PlayRules.Standard).DragOn(lie);

        public static double RollingDeceleration(CourseLie lie) => lie switch
        {
            CourseLie.Green => GreenDeceleration,
            CourseLie.Fringe => (GreenDeceleration + FairwayDeceleration) / 2,
            CourseLie.Rough or CourseLie.OutOfBounds => FairwayDeceleration * 2,
            CourseLie.Bunker => FairwayDeceleration * 6,   // soft sand: a ball running in stops in a yard or two
            CourseLie.Water => FairwayDeceleration * 4,
            CourseLie.Ice => FairwayDeceleration * IceGrip,
            _ => FairwayDeceleration,
        };

        /// Where a flight first meets ground that has risen above it, if it does before it would
        /// have come down on a flat course. Its height is taken from where it was struck, so a
        /// terrace or a pinnacle in the way is met, not flown through. A gentle rise is landed on
        /// (with half its pace, as a first bounce would leave it); a face steeper than about 55°
        /// is struck, and the ball drops to its foot with a little of its pace thrown back. The
        /// velocity given for a landing is the flight's over the ground at that moment.
        public readonly struct Contact
        {
            public readonly CoursePoint Landing;
            /// True when it struck a face and dropped, rather than coming down on the slope.
            public readonly bool Wall;
            public readonly double HitTime, HitHeight, LandingTime, Vx, Vd;
            public Contact(CoursePoint landing, bool wall, double hitTime, double hitHeight, double landingTime, double vx, double vd)
            { Landing = landing; Wall = wall; HitTime = hitTime; HitHeight = hitHeight; LandingTime = landingTime; Vx = vx; Vd = vd; }
        }

        public static Contact? FirstContact(BallFlight flight, Func<double, double, double, (double x, double h, double d)> world, CoursePoint origin, Func<CoursePoint, double> ground, double gravity = 1)
        {
            double g0 = ground(origin);
            const double step = 2 * SampleInterval;
            var prev = origin;
            for (double t = step; t < flight.CarryTime; t += step)
            {
                var p = flight.PositionAt(t);
                var w = world(p.LateralYards, p.HeightYards, p.DistanceYards);
                var at = new CoursePoint(w.x, w.d);
                double y = g0 + p.HeightYards, g = ground(at);
                if (t > 0.15 && g > y + 0.15)
                {
                    double hx = (at.X - prev.X) / step, hd = (at.D - prev.D) / step;
                    double run = Math.Max(0.01, prev.DistanceTo(at)), rise = g - ground(prev);
                    if (rise < Math.Max(1.0, run * 1.4))
                        return new Contact(at, false, t, g, t, hx, hd);
                    double foot = ground(prev);
                    double fall = Math.Sqrt(2 * Math.Max(0, y - foot) / (GravityYards * gravity));
                    return new Contact(prev, true, t, y, t + fall, -hx * 0.12, -hd * 0.12);
                }
                prev = at;
            }
            return null;
        }

        /// The fastest a ball rolling dead centre over the cup can go and still drop, yards/s. A
        /// regulation cup holds 1.63 m/s (it has to fall its own radius before it reaches the far
        /// wall — Holmes, 1991); the game's cup is drawn over three times as wide and forgives
        /// half as much pace again, so a putt a little firm still goes down.
        public const double CentreCaptureSpeed = 1.5 * 1.63 / BallFlight.MetersPerYard;
        /// A dying ball within this of the rim (yards; about half a foot) is drawn over the edge
        /// and in: the lip is worn soft, and a putt that would have stopped just short or trickled
        /// just past topples in.
        public const double CupEdgeReach = 0.18;
        /// Slower than this (yards/s) the edge draws it in.
        public const double CupEdgeSpeed = 0.9;
        /// How deep the drawn ball dips crossing the hole: into it when it drops, a lip's worth
        /// when it catches the far edge and spins out.
        const double DropDepth = 0.12, LipDip = 0.035;

        /// Whether a ball crossing the cup `offset` yards from its centre at `speed` yards/s
        /// drops: the chord it crosses shrinks toward the edge, so the faster it comes the closer
        /// to the middle it has to be — dead centre holds the most, a ball through the side door
        /// has to be slower. Offsets are read against the drawn cup, so the hole is as wide as it
        /// looks and as fussy about pace as a real one.
        public static double CaptureSpeed(double offset) => CaptureSpeed(offset, Hole.CupCaptureRadius);

        /// For a cup of `radius` (a bucket swallows quicker balls, as a wider real one would: the
        /// fall across it takes longer).
        public static double CaptureSpeed(double offset, double radius)
        {
            double u = offset / radius;
            // (softer toward the rim than the chord alone, so a ball in the side door is forgiven too)
            return u >= 1 ? 0 : CentreCaptureSpeed * Math.Sqrt(radius / Hole.CupCaptureRadius) * Math.Pow(1 - u * u, 0.35);
        }

        public static bool CupCaptures(double speed, double offset) => offset <= Hole.CupCaptureRadius && speed <= CaptureSpeed(offset);

        /// A ball crossing the cup, and how it comes out: it drops; or, too quick for the chord
        /// it is on, it falls part of its radius (`Depth`, as a share) before meeting the far rim
        /// — shallow and it skims over with a little pace lost; deeper and the rim catches it,
        /// takes most of the pace square to the rim and swings it round the lip, so a ball off
        /// the edge horseshoes and one through the middle hops out straight.
        public readonly struct CupCrossing
        {
            public readonly bool Holed, Lipped;
            public readonly double Seconds, Depth, X, D, Vx, Vd;
            public CupCrossing(bool holed, bool lipped, double seconds, double depth, double x, double d, double vx, double vd)
            { Holed = holed; Lipped = lipped; Seconds = seconds; Depth = depth; X = x; D = d; Vx = vx; Vd = vd; }
        }

        public static CupCrossing CrossTheCup(double x, double d, double vx, double vd, CoursePoint pin) => CrossTheCup(x, d, vx, vd, pin, Hole.CupCaptureRadius);

        public static CupCrossing CrossTheCup(double x, double d, double vx, double vd, CoursePoint pin, double r)
        {
            double speed = Math.Sqrt(vx * vx + vd * vd);
            if (speed < 1e-6) return new CupCrossing(true, false, 0, 1, pin.X, pin.D, 0, 0);
            double dx = vx / speed, dd = vd / speed;
            double relX = pin.X - x, relD = pin.D - d;
            double along = relX * dx + relD * dd;                       // to the point nearest the middle
            double offX = x + dx * along - pin.X, offD = d + dd * along - pin.D;
            double offset = Math.Sqrt(offX * offX + offD * offD);
            double half = Math.Sqrt(Math.Max(0, r * r - offset * offset));
            double chord = Math.Max(0, along + half);                   // from here to the far rim
            double seconds = chord / speed;
            double capture = CaptureSpeed(offset, r);
            if (speed <= capture)
            {
                // in: over to the middle and down
                double toMiddle = Math.Max(0, along) / speed;
                return new CupCrossing(true, false, Math.Max(toMiddle, 1.0 / 60), 1, pin.X, pin.D, 0, 0);
            }
            double depth = capture > 0 ? (capture / speed) * (capture / speed) : 0;   // share of its radius it fell
            double ex = x + dx * chord, ed = d + dd * chord;           // where it meets the far rim
            if (depth < 0.3)
                return new CupCrossing(false, false, seconds, depth, ex, ed, vx * (1 - 0.3 * depth), vd * (1 - 0.3 * depth));
            // the rim: split the pace square to it and along it
            double nx = (ex - pin.X) / r, nd = (ed - pin.D) / r;
            double nl = Math.Max(1e-9, Math.Sqrt(nx * nx + nd * nd)); nx /= nl; nd /= nl;
            double vn = vx * nx + vd * nd;
            double tx = vx - vn * nx, td = vd - vn * nd;
            double outN = Math.Max(0, vn) * Math.Max(0.1, 1 - 1.2 * depth);   // climbing out takes most of it: the deeper, the more
            double keepT = 1 - 0.25 * depth;                           // riding round the lip, a little
            double nvx = tx * keepT + nx * outN, nvd = td * keepT + nd * outN;
            // (just outside the rim, so it is off the hole)
            return new CupCrossing(false, true, seconds, depth, pin.X + nx * r * 1.02, pin.D + nd * r * 1.02, nvx, nvd);
        }

        public readonly bool Burned;
        public readonly double BurnTime, BurnHeight;
        public readonly string BurnHazard;
        public CourseShot(GolfClub club, SwingImpact impact, double heading, CoursePoint origin, Hole hole, double lieFactor = 1, Wind wind = default)
            : this(club,impact,heading,origin,hole,lieFactor,wind,true)
        {
            if(hole.Dream==null || Duration<=0 || Power<=0 || !Array.Exists(hole.Dream.Hazards,h=>h.Kind==DreamHazardKind.LavaVent))return;
            var ground=hole.Ground ?? (_=>0.0);
            // Substeps bounded at 1/600 s: the narrowest plume is 8 yd wide and shots are <150 yd/s.
            // This includes rebounds and rolling, and only runs for a committed moving shot.
            for(double t=1.0/600;t<=Duration;t+=1.0/600){
                var w=WorldAt(t,ground);
                if(!hole.Dream.Burns(w.x,w.y,w.d,(hole.Movers?.PhaseAtLaunch??0)+t,out var hazard))continue;
                var samples=new List<(double x,double y,double d)>();
                for(double q=0;q<t;q+=SampleInterval)samples.Add(WorldAt(q,ground));
                samples.Add(w);
                Burned=true;BurnTime=t;BurnHeight=w.y;BurnHazard=hazard.Id;
                Rest=Landing=Touchdown=new CoursePoint(w.x,w.d);NextPosition=hole.Dream.SafeRecovery(hole,origin);
                Duration=CarryTime=LandingTime=t;Roll=0;HoledAt=null;Lie=CourseLie.Water;
                path.Clear();double g0=ground(origin),g1=ground(Rest);
                for(int i=0;i<samples.Count;i++){double q=Math.Min(t,i*SampleInterval);var v=samples[i];path.Add((v.x,v.y-(g0+(g1-g0)*q/Math.Max(t,.001)),v.d));}
                knocks.RemoveAll(k=>k.Time>t);return;
            }
        }
        CourseShot(GolfClub club, SwingImpact impact, double heading, CoursePoint origin, Hole hole, double lieFactor, Wind wind, bool core)
        {
            Club = club;
            Wind = wind;
            var rules = hole.Rules ?? PlayRules.Standard;
            Power = Clamp(impact.Power, 0, 1);
            StartLine = double.IsFinite(impact.StartLineDegrees) ? impact.StartLineDegrees : 0;
            // (a banana ball bends the strike's curve harder, past what a real swing would get)
            Curve = club == GolfClub.Putter ? 0 : Clamp(Clamp(impact.CurveDegrees, -20, 20) * rules.Curve, -40, 40);
            Heading = double.IsFinite(heading) ? heading : 0;
            Origin = origin;
            path = new List<(double, double, double)> { (origin.X, 0, origin.D) };
            Landing = origin;

            double speedFactor = Clamp(lieFactor, 0, 1);
            if (Power <= 0 || speedFactor <= 0)
            {
                Lie = hole.LieAt(origin); HoledAt = null; NextPosition = origin; Rest = origin;
                Carry = Roll = Apex = Duration = 0;
                return;
            }

            double launchHeading = (Heading + StartLine) * Math.PI / 180;
            double vx, vd, time;
            if (club == GolfClub.Putter)
            {
                // The putter is rated on the green: a full stroke rolls its reference distance
                // on green pace, and the meter curves so tap-ins have room.
                double distance = club.DistanceYards(Power) * speedFactor * hole.LieAt(origin).PowerFactor(club);
                double speed = Math.Sqrt(2 * GreenDeceleration * distance);
                vx = Math.Sin(launchHeading) * speed; vd = Math.Cos(launchHeading) * speed;
                time = 0; Carry = 0; Apex = 0;
            }
            else
            {
                var launch = hole.LieAt(origin).LaunchFrom(club, Power, StartLine, Curve, impact.Thin, speedFactor);
                // the strike itself: a pure one off the sweet spot flies past the club's number
                if (double.IsFinite(impact.SpeedBonus)) launch.BallSpeedMPH *= 1 + Clamp(impact.SpeedBonus, -0.2, 0.2);
                if (double.IsFinite(impact.SpinScatter)) launch.SpinRPM *= 1 + Clamp(impact.SpinScatter, -0.3, 0.3);
                SpinRPM = launch.SpinRPM;
                rules.Apply(ref launch);
                launch.WindMPH = wind.SpeedMPH;
                launch.WindDegrees = wind.RelativeTo(Heading);
                var flight = BallFlight.Simulate(launch);
                double cosH = Math.Cos(Heading * Math.PI / 180), sinH = Math.Sin(Heading * Math.PI / 180);
                // Flight samples are in the aim frame; rotate them onto the course.
                (double x, double h, double d) World(double lateral, double height, double distance) =>
                    (origin.X + lateral * cosH + distance * sinH, height, origin.D - lateral * sinH + distance * cosH);
                var first = World(flight.CarryPoint.LateralYards, 0, flight.CarryPoint.DistanceYards);
                // The flight is the same whatever it comes down on; the bounces are not, and they are flown below on the
                // ground each one lands on (Hops). How this landing differs from the average one comes from the strike.
                double luck = LandingLuck(impact);
                // the ball as it touches down, on the course: velocity (yards/s) and the backspin it still has
                double downX = flight.TouchdownVelocityX * cosH + flight.TouchdownVelocityZ * sinH, downH = flight.TouchdownVelocityY,
                       downD = -flight.TouchdownVelocityX * sinH + flight.TouchdownVelocityZ * cosH;
                Carry = flight.Carry; Apex = flight.Apex;
                var contact = hole.Ground == null ? null : FirstContact(flight, World, origin, hole.Ground, rules.Gravity);
                // Something standing in the way — a tree, a rock, a wall — met before the ground
                // is: off it or out of its branches, down, and on from where it comes to rest.
                Func<CoursePoint, double> groundAt = hole.Ground ?? (_ => 0);
                double gStart = groundAt(origin), gFlat = groundAt(new CoursePoint(first.x, first.d));
                var obstacleHit = hole.Obstacles.Length == 0 ? null
                    : FirstObstacle(flight, World, hole.Obstacles, gStart, gFlat, contact?.HitTime ?? flight.CarryTime);
                // a windmill's blade, if the ball gets to the sails before anything else
                var sailHit = FirstSailHit(flight, World, hole.Windmill, gStart, gFlat, obstacleHit?.Time ?? contact?.HitTime ?? flight.CarryTime);
                if (sailHit != null) obstacleHit = sailHit;
                // something moving about the hole — a balloon, a cart, a gull — where it is when the ball gets there
                var moverHit = hole.Movers?.FirstHit(flight, World, gStart, gFlat, obstacleHit?.Time ?? contact?.HitTime ?? flight.CarryTime);
                if (moverHit is CourseMovers.Hit mh)
                    obstacleHit = new ObstacleHit(MoverIndex, true, mh.Time, mh.X, mh.Y, mh.D, mh.Vx, mh.Vy, mh.Vd);
                // Over the side (10-28): down level with the tee over ground far below it — the sea past
                // the island's edge — it keeps falling, onto the rock at the cliff's foot or into the water,
                // rather than sliding down the line to the sea's surface through the cliff.
                var flatLie = hole.LieAt(new CoursePoint(first.x, first.d));
                bool overTheSide = contact == null && hole.Ground != null && flatLie is (CourseLie.Water or CourseLie.OutOfBounds) && gFlat < gStart - 1.0;
                double lineEnd = overTheSide ? gStart : gFlat;
                // a solid prop — a fence, a bridge, a tulip bed, a house — met first, in the air or on a hop
                var solidHit = FirstSolidHit(flight, World, hole.Solids, gStart, lineEnd, groundAt,
                    obstacleHit?.Time ?? contact?.HitTime ?? (overTheSide || flatLie == CourseLie.Water ? flight.CarryTime : flight.RollStartTime));
                if (solidHit != null) obstacleHit = solidHit;
                Fall? fallen = null; double fallFrom = 0;
                if (obstacleHit is ObstacleHit oh)
                {
                    fallen = oh.Index == MoverIndex ? FallFromMover(moverHit.Value, hole.Movers, hole.Obstacles, groundAt, rules, hole.Solids)
                           : oh.Index == SolidIndex ? FallFromSolid(oh, hole.Obstacles, groundAt, rules, hole.Movers, hole.Solids)
                           : oh.Index < 0 ? FallFromSail(oh, hole.Windmill, hole.Obstacles, groundAt, rules, hole.Movers, hole.Solids) : FallFrom(oh, hole.Obstacles, groundAt, rules, hole.Movers, hole.Solids);
                    fallFrom = oh.Time;
                }
                else if (overTheSide)
                {
                    fallen = FallOverTheSide(flight, World, gStart, hole.Obstacles, groundAt, rules, hole.Movers, hole.Solids);
                    fallFrom = flight.CarryTime;
                }
                if (fallen is Fall fall)
                {
                    knocks.AddRange(fall.Knocks);
                    double gDown = groundAt(fall.Landing);
                    Landing = fall.Landing; LandingTime = fall.Time;
                    double Level(double s) => gStart + (gDown - gStart) * s / Math.Max(1e-6, fall.Time);
                    // drawn as it flew up to the hit (and over its hops after the landing, if it was on one),
                    // then its fall, against the line the game draws from where it was struck to where it came down
                    double s0 = SampleInterval;
                    for (; s0 < fallFrom; s0 += SampleInterval)
                    {
                        var p = flight.PositionAt(s0);
                        var w = World(p.LateralYards, p.HeightYards, p.DistanceYards);
                        double y = s0 <= flight.CarryTime ? gStart + p.HeightYards + (lineEnd - gStart) * s0 / Math.Max(1e-6, flight.CarryTime)
                                 : groundAt(new CoursePoint(w.x, w.d)) + p.HeightYards;
                        path.Add((w.x, y - Level(s0), w.d));
                    }
                    foreach (var q in fall.Samples)
                        if (q.t >= s0 - 1e-9) path.Add((q.x, q.y - Level(q.t), q.d));
                    path.Add((Landing.X, 0, Landing.D));
                    Carry = origin.DistanceTo(Landing);
                    Apex = Math.Max(Apex, 0);
                    if (hole.LieAt(Landing) == CourseLie.Water)
                    {
                        Touchdown = Rest = Landing;
                        CarryTime = Duration = LandingTime;
                        Roll = 0; HoledAt = null;
                        Lie = CourseLie.Water;
                        NextPosition = Drop(Landing, origin, hole);
                        return;
                    }
                    // (out of a tree or off a wall the spin is gone: it bounces as a dead ball does)
                    (vx, vd, time) = Hops(hole, Landing, fall.Vx, fall.Vy, fall.Vd, 0, 0, path);
                    CarryTime = time;
                    goto Rolling;
                }
                if (contact is Contact c)
                {
                    // It met the ground before a flat course would have brought it down: up on a
                    // rise, or into a cliff face and down to its foot. Drawn from here as it flew —
                    // the height above the line the game draws between the two grounds.
                    double g0 = hole.Ground(origin), gL = hole.Ground(c.Landing);
                    Landing = c.Landing;
                    LandingTime = c.LandingTime;
                    for (double s = SampleInterval; s < c.LandingTime; s += SampleInterval)
                    {
                        double level = g0 + (gL - g0) * s / c.LandingTime;
                        if (s <= c.HitTime)
                        {
                            var p = flight.PositionAt(s);
                            var w = World(p.LateralYards, p.HeightYards, p.DistanceYards);
                            path.Add((w.x, g0 + p.HeightYards - level, w.d));
                        }
                        else path.Add((Landing.X, c.HitHeight - 0.5 * rules.GravityYards * (s - c.HitTime) * (s - c.HitTime) - level, Landing.D));
                    }
                    path.Add((Landing.X, 0, Landing.D));
                    Carry = origin.DistanceTo(Landing);
                    if (hole.LieAt(Landing) == CourseLie.Water)
                    {
                        Touchdown = Rest = Landing;
                        CarryTime = Duration = LandingTime;
                        Roll = 0; HoledAt = null;
                        Lie = CourseLie.Water;
                        NextPosition = Drop(Landing, origin, hole);
                        return;
                    }
                    if (c.Wall)
                    {
                        time = CarryTime = LandingTime;
                        vx = c.Vx; vd = c.Vd;
                        goto Rolling;
                    }
                    // Down on the rise: from here it bounces and checks as any landing does, on the ground and the slope
                    // it came down on, with the pace it had there (the flight's at that moment) and its spin.
                    var justBefore = flight.PositionAt(Math.Max(0, c.HitTime - SampleInterval));
                    var atHit = flight.PositionAt(c.HitTime);
                    double fallingAt = (atHit.HeightYards - justBefore.HeightYards) / SampleInterval;
                    (vx, vd, time) = Hops(hole, Landing, c.Vx, Math.Min(-0.1, fallingAt), c.Vd, flight.TouchdownSpin, luck, path);
                    CarryTime = time;
                    goto Rolling;
                }
                Landing = new CoursePoint(first.x, first.d);
                LandingTime = flight.CarryTime;
                if (flight.CarryTime > 0 && hole.LieAt(Landing) == CourseLie.Water)
                {
                    // Down in the water: it stays where it went in, bounce or no bounce.
                    for (double s = SampleInterval; s < flight.CarryTime; s += SampleInterval)
                    {
                        var p = flight.PositionAt(s);
                        path.Add(World(p.LateralYards, p.HeightYards, p.DistanceYards));
                    }
                    path.Add(first);
                    Touchdown = Rest = Landing;
                    CarryTime = Duration = flight.CarryTime;
                    Roll = 0; HoledAt = null;
                    Lie = CourseLie.Water;
                    NextPosition = Drop(Landing, origin, hole);
                    return;
                }
                for (double t = SampleInterval; t < flight.CarryTime; t += SampleInterval)
                {
                    var p = flight.PositionAt(t);
                    path.Add(World(p.LateralYards, p.HeightYards, p.DistanceYards));
                }
                if (flight.CarryTime <= 0)
                {
                    // it never left the ground (a topped or all-but-dead strike): it rolls from where it was struck
                    time = CarryTime = 0;
                    vx = flight.RollStartVelocityX * cosH + flight.RollStartVelocityZ * sinH;
                    vd = -flight.RollStartVelocityX * sinH + flight.RollStartVelocityZ * cosH;
                }
                else
                {
                    path.Add(first);
                    (vx, vd, time) = Hops(hole, Landing, downX, downH, downD, flight.TouchdownSpin, luck, path);
                    CarryTime = time;
                }
            }

            Rolling:
            // Roll on the course: the ground steers it. From the moment the ball is rolling it
            // accelerates down any slope it is on and is slowed by the grass it is on, so uphill
            // comes up short, downhill runs on and a side slope breaks the line; the cup has its
            // say, and a lip-out keeps some pace.
            var slopes = new Slopes(hole);
            var last = path[path.Count - 1];
            double x = last.x, d = last.d;
            // where the ground was last read under the rolling ball, to meet a face it runs into (FaceStep)
            double readX = x, readD = d, readG = hole.Ground?.Invoke(new CoursePoint(x, d)) ?? 0, probeX = x, probeD = d;
            // what it could run into on the way: trunks, bushes, rocks, walls it can reach at the
            // pace it has (as far as it would run on a green, and a little over)
            var inReach = new List<int>();
            double rollReach = Math.Min(150, (vx * vx + vd * vd) / (2 * GreenDeceleration * Math.Min(1, rules.GreenDrag)) + 6);
            double cup = hole.CupRadius;
            for (int i = 0; i < hole.Obstacles.Length; i++)
            {
                var o = hole.Obstacles[i];
                if (Math.Abs(o.X - x) < rollReach + o.Radius && Math.Abs(o.D - d) < rollReach + o.Radius) inReach.Add(i);
            }
            var buried = new BuriedMemo[hole.Obstacles.Length];
            var touchdown = new CoursePoint(x, d);
            Touchdown = touchdown;
            const double dt = 1.0 / 240;
            double nextSample = time + SampleInterval;
            double? holed = null;
            bool wet = false, lippedEver = false, overCup = false;
            double lastBump = -1;
            double elapsed = time, slowFor = 0, creepFor = 0, stuckFor = 0, stuckX = x, stuckD = d;
            while (elapsed < 30)
            {
                double speed = Math.Sqrt(vx * vx + vd * vd);
                var here = new CoursePoint(x, d);
                var lieNow = hole.LieAt(here);
                if (lieNow == CourseLie.Water) { wet = true; break; }
                double decel = RollingDeceleration(lieNow, rules);
                var slope = slopes.At(here);
                var (ax, ad) = Pull(slope);
                double downhill = Math.Sqrt(ax * ax + ad * ad);
                double toCup = here.DistanceTo(hole.Pin);
                // on the soft edge of the cup, dying: it is drawn over the rim (see CupEdgeReach)
                double edge = toCup > cup && toCup < cup + CupEdgeReach && speed < CupEdgeSpeed
                    ? 1 - (toCup - cup) / CupEdgeReach : 0;
                // Resting on the hole (or struck or hopped in from over it: Hops leaves a ball that dropped in at the pin):
                // it drops. (Before the stop below, which would otherwise leave a still ball sitting on the hole.)
                if (toCup <= cup && (speed <= 0.001 || elapsed <= time))
                {
                    x = hole.Pin.X; d = hole.Pin.D;
                    holed = elapsed;
                    path.Add((x, -DropDepth, d));
                    break;
                }
                // Stopped, unless the face it sits on is steep enough to start it rolling again (AtRest: 12-04, a ball on a
                // slope used to creep a fifth of an inch a second until the 30 s cap, which looked like the game had frozen).
                // (a roll that has gone on and on: the grass takes hold, so it settles on the slope instead of being cut off)
                double rolled = elapsed - time;
                if (rolled > LongRollSeconds) decel *= 1 + (rolled - LongRollSeconds) * LongRollGrip;
                if (edge <= 0)
                {
                    // dying on ground that cannot carry it: the grass takes hold of a slow ball, a little more each moment
                    slowFor = speed < SlowSpeed ? slowFor + dt : 0;
                    if (downhill < decel + RestartPull) decel += SlowGrip * slowFor;
                    if (AtRest(speed, downhill, decel, dt)) break;
                    creepFor = speed < CreepSpeed ? creepFor + dt : 0;
                    if (creepFor >= CreepSeconds) break;   // it has not got going in a second: it lies where it is
                    // pinned at the foot of a face or against a rock, bouncing on the spot: it lies there too
                    if ((x - stuckX) * (x - stuckX) + (d - stuckD) * (d - stuckD) > StuckRadius * StuckRadius) { stuckX = x; stuckD = d; stuckFor = 0; }
                    else if ((stuckFor += dt) >= StuckSeconds) break;
                }
                else { slowFor = creepFor = stuckFor = 0; stuckX = x; stuckD = d; }

                // At the cup: decided once, as the ball's centre crosses onto the hole (see
                // CrossTheCup) — it drops, catches the far lip and spins out, or skims over.
                double dx = speed > 0.001 ? vx / speed : 0, dd = speed > 0.001 ? vd / speed : 0;
                if (toCup > cup) overCup = false;
                else if (!overCup)
                {
                    overCup = true;
                    var cross = CrossTheCup(x, d, vx, vd, hole.Pin, cup);
                    // the transit, drawn: across the mouth and dipping into it
                    for (double s = SampleInterval; s < cross.Seconds; s += SampleInterval)
                    {
                        double sink = Math.Min(0.5 * GravityYards * s * s, cross.Holed ? DropDepth : LipDip);
                        path.Add((x + vx * s, -sink, d + vd * s));
                    }
                    elapsed += cross.Seconds;
                    nextSample = elapsed + SampleInterval;
                    if (cross.Holed)
                    {
                        x = hole.Pin.X; d = hole.Pin.D;
                        holed = elapsed;
                        path.Add((x, -DropDepth, d));
                        break;
                    }
                    if (cross.Lipped) { lippedEver = true; if (!LipAt.HasValue) LipAt = elapsed - cross.Seconds; }
                    x = cross.X; d = cross.D; vx = cross.Vx; vd = cross.Vd;
                    path.Add((x, 0, d));
                    continue;
                }

                if (lieNow == CourseLie.Ice && speed > 0.3)
                {
                    // skidding: the sidespin still has its say, and the line keeps bending
                    double turn = (IceCurl * Curve + 1.5 * (Luck(Origin.X, Origin.D, 7) - 0.5)) * Math.PI / 180 * dt;
                    double c = Math.Cos(turn), sn = Math.Sin(turn);
                    (vx, vd) = (vx * c + vd * sn, -vx * sn + vd * c);
                }
                if (edge > 0)
                {
                    double pull = decel * 1.1 + 2.5 * edge;
                    ax += pull * (hole.Pin.X - x) / toCup; ad += pull * (hole.Pin.D - d) / toCup;
                }
                if (speed > 0.0001)
                {
                    double friction = Math.Min(decel, speed / dt); // never reverses the ball
                    ax -= friction * vx / speed; ad -= friction * vd / speed;
                }
                vx += ax * dt; vd += ad * dt;
                double rx = x, rd = d;
                x += vx * dt; d += vd * dt;
                // a solid prop in its way — a fence post, a tulip bed, a bridge's side: off it, a little livelier than dead
                if (hole.Solids != null && hole.Solids.NearOver(x, d, 0.5) && hole.Ground != null)
                {
                    double ga = hole.Ground(new CoursePoint(rx, rd)) + BallRadius, gb = hole.Ground(new CoursePoint(x, d)) + BallRadius;
                    if (hole.Solids.Sweep(rx, ga, rd, x, gb, d, BallRadius, out double f, out double nx, out _, out double nd))
                    {
                        double nl = Math.Sqrt(nx * nx + nd * nd);
                        if (nl > 0.2)
                        {
                            nx /= nl; nd /= nl;
                            double vn = vx * nx + vd * nd;
                            x = rx + (x - rx) * f + nx * 0.01; d = rd + (d - rd) * f + nd * 0.01;
                            if (vn < 0)
                            {
                                vx -= 1.35 * vn * nx; vd -= 1.35 * vn * nd;
                                if (speed > 0.4 && elapsed - lastBump > 0.25) { knocks.Add(new Knock(elapsed, x, double.NaN, d, ObstacleKind.Wall, true)); lastBump = elapsed; }
                            }
                        }
                    }
                }
                foreach (int i in inReach)
                    if (!Buried(hole.Obstacles[i], hole.Ground, x, d, ref buried[i]) && RollInto(hole.Obstacles[i], ref x, ref d, ref vx, ref vd) && speed > 0.4)
                        knocks.Add(new Knock(elapsed, x, double.NaN, d, hole.Obstacles[i].Kind, hole.Obstacles[i].Kind != ObstacleKind.Bush));
                // a cart going round its loop: the ball runs into it, or it bumps the ball on
                if (hole.Movers != null && hole.Movers.RollInto(elapsed, ref x, ref d, ref vx, ref vd) >= 0 && elapsed - lastBump > 0.4)
                {
                    knocks.Add(new Knock(elapsed, x, double.NaN, d, ObstacleKind.Cart, true));
                    lastBump = elapsed;
                }
                // A face in its way — a terrace's riser, the foot of a cliff: off it, rather than straight up it (the roll is
                // drawn on the ground under it, so running on into a riser lifted the ball up the whole face in a frame).
                // Read once everything has had its say about where the ball is (a trunk or a prop may have nudged it), each
                // twentieth of a yard it moves and wherever it is drawn, against where it was a quarter of a yard back, so a
                // riser is met at its foot and a steep bank as well as a sheer one.
                if (hole.Ground != null && ((x - probeX) * (x - probeX) + (d - probeD) * (d - probeD) >= 0.05 * 0.05 || elapsed + dt + 1e-9 >= nextSample))
                {
                    probeX = x; probeD = d;
                    double mx = x - readX, md = d - readD, run = Math.Sqrt(mx * mx + md * md);
                    double gNow = hole.Ground(new CoursePoint(x, d));
                    if (gNow - readG > Math.Max(FaceStep, FaceSlope * run))
                    {
                        OffTheFace(slopes.At(new CoursePoint(x, d)), ref vx, ref vd);
                        if (speed > 2 && elapsed - lastBump > 0.25) { knocks.Add(new Knock(elapsed, readX, double.NaN, readD, ObstacleKind.Rock, true)); lastBump = elapsed; }
                        x = readX; d = readD; probeX = x; probeD = d;
                    }
                    else if (run >= 0.25 || gNow < readG) { readX = x; readD = d; readG = gNow; }
                }
                elapsed += dt;
                if (elapsed + 1e-9 >= nextSample) { path.Add((x, 0, d)); nextSample += SampleInterval; }
            }
            if (path[path.Count - 1].d != d || path[path.Count - 1].x != x) path.Add((x, 0, d));
            LippedOut = lippedEver && !holed.HasValue;

            var rest = new CoursePoint(x, d);
            Rest = rest;
            HoledAt = holed;
            Duration = holed ?? (path.Count - 1) * SampleInterval;
            Roll = touchdown.DistanceTo(rest);
            if (holed.HasValue)
            {
                Lie = CourseLie.Green; NextPosition = rest; return;
            }
            Lie = wet ? CourseLie.Water : hole.LieAt(rest);
            NextPosition = Lie switch
            {
                CourseLie.Water => Drop(rest, origin, hole),
                CourseLie.OutOfBounds => origin,
                _ => rest,
            };
        }

        static double Clamp(double v, double lo, double hi) => double.IsFinite(v) ? Math.Max(lo, Math.Min(hi, v)) : lo;

        /// How the ground takes a landing ball under today's rules: sticky greens hold it where it lands.
        /// How one strike's landing differs from the average (-1..1): read off the strike's own scatter, which every phone
        /// in the round already shares, so the bounce is the same everywhere and no two swings land quite alike. Zero for
        /// a shot planned exactly (the preview, the tests).
        public static double LandingLuck(SwingImpact impact)
        {
            double a = double.IsFinite(impact.SpinScatter) ? impact.SpinScatter : 0, b = double.IsFinite(impact.SpeedBonus) ? impact.SpeedBonus : 0;
            if (a == 0 && b == 0) return 0;
            double u = Math.Sin(a * 1291.7 + b * 733.1) * 43758.5453;
            return (u - Math.Floor(u)) * 2 - 1;
        }

        /// ObstacleHit.Index for a mover (the windmill's blades are -1), and for a solid prop.
        const int MoverIndex = -2, SolidIndex = -3;

        /// Walk back toward where the shot was played until the ball is on dry ground.
        static CoursePoint Drop(CoursePoint from, CoursePoint origin, Hole hole)
        {
            double length = from.DistanceTo(origin);
            if (length <= 0.5) return origin;
            double ux = (origin.X - from.X) / length, ud = (origin.D - from.D) / length;
            for (double travelled = 1; travelled < length; travelled += 1)
            {
                var p = new CoursePoint(from.X + ux * travelled, from.D + ud * travelled);
                var lie = hole.LieAt(p);
                if (lie != CourseLie.Water && lie != CourseLie.OutOfBounds) return new CoursePoint(p.X + ux * 2, p.D + ud * 2);
            }
            return origin;
        }
    }
}
