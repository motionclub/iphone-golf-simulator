using System;
using System.Collections.Generic;
using GolfArcade.Course;

namespace GolfArcade.Game
{
    /// DAILY HOLE IN ONE (Adnan 2026-11-15; PLAY → Daily Challenges): three shots a day on three of the modelled holes, each one
    /// longer than the last, and every one 100–175 yards out (Adnan 12-04: "keep every shot within 100-175 yards"; the 11-22 chip is
    /// gone): 100–125, 125–150, then 150–175 yards (Bands). The cup is cut somewhere else on the green each day and drawn wider than a
    /// round's: 2.5× on every shot (CupBoost: "make the hole bigger or easier to make"). Like Wordle, the day is the only input: the
    /// UTC date (yyyymmdd) seeds a SplitMix64 stream (RoundEvents' Dice, never UnityEngine.Random or System.Random), so every phone in
    /// the world builds the same three holes, the same cups and the same spawns, and the round's wind and weather come from the same
    /// seed. A holed shot scores 1000; any other at most 800, less the farther it stops (Score); the day's total is out of 3000.
    ///
    /// The holes and cups come from the date alone, before anything is built (the cup is cut into the green as the hole is built).
    /// The spawn comes once the hole is built, because only then are its ground, trees and props known: a random spot from the day's
    /// stream (Adnan 12-04: "spawns need to be random but can't obstruct view"), on dry fairway or tee, with nothing standing in the
    /// line to the pin, nothing across the address camera's view of the flag (ViewClear, plus the built hole's colliders through
    /// StartFor's `clearView`) and no hill or cliff in the way, so the shot can be seen and made. A blocked spot is drawn again. The
    /// built hole is the same on every phone, so the spawn is too. The wind is gentler than a round's (Calmer).
    public static class DailyHoleInOne
    {
        public const int Shots = 3, Holed = 1000, BestMiss = 800;
        public const int MaxTotal = Shots * Holed;
        /// Each shot's distance from the cup, yards (the course's units), shortest first: together they cover MinYards–MaxYards
        /// and no shot is ever played from outside it (Adnan 12-04).
        public static readonly (double Min, double Max)[] Bands = { (100, 125), (125, 150), (150, 175) };
        public const double MinYards = 100, MaxYards = 175;
        /// The challenge's wind (Adnan 12-04: "reduce the wind a bit"): WindShare of the round's draw, after the weather has had its
        /// say, and never over MaxWindMPH, so a gusty day or a storm cannot push it back up. (A round's runs to 20 mph, a storm's 18.)
        public const double WindShare = .6, MaxWindMPH = 10;
        public static Wind Calmer(Wind drawn) => new(Math.Min(MaxWindMPH, Math.Round(drawn.SpeedMPH * WindShare)), drawn.DirectionDegrees);
        /// The cup's width over a round's (Hole.CupBoost), the same on all three shots (Adnan 11-22: 2.5× for every shot, not
        /// growing with the distance; a Bucket Cup twist is 2×).
        public const double CupBoost = 2.5;
        /// The shot's words for the menus and plates: "100–125 YD", "125–150 YD", "150–175 YD".
        public static string BandWords(int index) => $"{BandFor(index).Min:F0}–{BandFor(index).Max:F0} YD";
        /// Beyond this many feet a shot that is not holed scores nothing.
        public const double ZeroFeet = 150;
        public const string CourseKey = "holeinone";

        /// A shot's points: holed 1000; otherwise 800 at the lip and less for every foot farther, nothing from 150 ft or in a hazard
        /// (`feet` < 0). Every foot counts (Adnan 11-15: "5 ft away should be worth more than 7 ft"): with k = 1 − ft/150 the points
        /// are 800·(0.6k² + 0.4k), about 8 a foot near the cup and never under 2 a foot out to 150 ft, so no two whole-foot distances
        /// tie (a pure k² flattened out there: 147, 148 and 149 ft all scored 0). The phone has the same curve (DailyHoleInOne.swift).
        public static int Score(double feet, bool holed)
        {
            if (holed) return Holed;
            if (feet < 0 || double.IsNaN(feet) || double.IsInfinity(feet)) return 0;
            double k = Math.Max(0, 1 - feet / ZeroFeet);
            return (int)Math.Round(BestMiss * (.6 * k * k + .4 * k), MidpointRounding.AwayFromZero);
        }

        /// A shot's words for the card: "HOLE IN ONE!", "9.4 FT", "IN THE WATER".
        public static string Words(double feet, bool holed) => holed ? "HOLE IN ONE!" : feet < 0 ? "IN THE HAZARD" : $"{feet:F1} FT";

        /// The UTC date as yyyymmdd (what the app sends; the editor and tests use it too).
        public static int Today(DateTime? utc = null)
        {
            var d = (utc ?? DateTime.UtcNow).ToUniversalTime();
            return d.Year * 10000 + d.Month * 100 + d.Day;
        }

        /// The day's stream for one purpose (`salt`): 0 the holes, 1 + index a hole's cup, 10 + index its spawn.
        static Dice DiceFor(int day, int salt) => new Dice(unchecked(day * 7919 + salt * 104729 + 17));

        /// The day's three holes, out of every modelled one, each with its cup moved about its green. Each shot takes the first hole
        /// in the day's shuffle that suits its distance: ground to play from on its ring and a hole long enough that the spot can be
        /// back down its own fairway (else any hole with ground on the ring).
        /// 12-04 view sweep: holes where no spot 100–175 yd out sees the flag (22 Ember Causeway: a fairway crest hides the raised green;
        /// 14 Witch's Lair: the ring sits below the green) are never dealt (work/hole-in-one-1204/proof/final).
        /// 12-04 re-sweep of the holes still dealt (work/final-1204/hole-in-one): 12 Island Carry (only ever the 150–175 shot: 4 of 4
        /// days had no spot that sees the flag, bushes on the island's rim stand across it, and the lie was rough) and 21 Obsidian Slab
        /// (with the cup at the back of its raised slab no spot 100–175 yd out sees the flag over the lip) are never dealt either.
        public static readonly int[] NoView = { 12, 14, 21, 22 };
        public static Course.Course CourseFor(int day)
        {
            var pool = new List<Hole>();
            // (the biggest greens are left out, and a green ringed by water or lava — Crater's, over its lava inlet — has nowhere to
            // play from at all)
            foreach (var c in Course.Course.All()) foreach (var h in c.Holes) if (h.GreenRadius <= 30 && System.Array.IndexOf(NoView, h.Number) < 0) pool.Add(h);
            pool.Sort((a, b) => a.Number.CompareTo(b.Number));   // one order on every phone, whatever All() deals
            var dice = DiceFor(day, 0);
            for (int i = pool.Count - 1; i > 0; i--) { int j = dice.Next(i + 1); (pool[i], pool[j]) = (pool[j], pool[i]); }
            var dealt = new Hole[Shots];
            var used = new bool[pool.Count];
            // (the longest shot is dealt first: the most holes suit it, so every hole gets its turn rather than the few that only
            // suit the long one piling up there)
            for (int i = Shots - 1; i >= 0; i--)
            {
                int pick = -1;
                for (int pass = 0; pass < 2 && pick < 0; pass++)
                    for (int j = 0; j < pool.Count && pick < 0; j++)
                        if (!used[j] && (pass == 1 || pool[j].Length >= Bands[i].Min) && HasGround(pool[j], pool[j].GreenCenter, i)) pick = j;
                if (pick < 0) continue;
                used[pick] = true;
                var h = pool[pick];
                h.Ordinal = i + 1;
                h.CupBoost = CupBoost;
                h.CupOffset = CupFor(day, i, h);
                dealt[i] = h;
            }
            var holes = new List<Hole>();
            foreach (var h in dealt) if (h != null) holes.Add(h);
            return new Course.Course { Name = "Daily Hole in One", Key = CourseKey, Holes = holes.ToArray() };
        }

        /// How far from the cup shot `index` (0–2) is played, yards: its band, always inside MinYards–MaxYards.
        public static (double Min, double Max) BandFor(int index) => Bands[Math.Max(0, Math.Min(index, Bands.Length - 1))];

        /// Where the day's cup is cut: up to half the green's radius (at most 9 yd, 27 ft) from its middle, on the green and never in
        /// a hazard; the middle itself when no try fits.
        public static CoursePoint CupFor(int day, int index, Hole hole)
        {
            var dice = DiceFor(day, 1 + index);
            double reach = Math.Min(hole.GreenRadius * .5, 9);
            for (int attempt = 0; attempt < 24; attempt++)
            {
                double r = reach * Math.Sqrt(dice.NextDouble()), a = dice.NextDouble() * Math.PI * 2;
                var offset = new CoursePoint(r * Math.Sin(a), r * Math.Cos(a));
                var cup = new CoursePoint(hole.GreenCenter.X + offset.X, hole.GreenCenter.D + offset.D);
                // (and a fair lie somewhere on the shot's ring round it: a cup by the cliff edge can leave nothing but sea there)
                if (hole.LieAt(cup) == CourseLie.Green && hole.HazardAt(cup) == null && hole.GreenCenter.DistanceTo(cup) <= hole.GreenRadius - 3 && HasGround(hole, cup, index)) return offset;
            }
            return CoursePoint.Zero;
        }

        /// The spot the day's shot on a built hole is played from (index 0–2): a random spot of the shot's band (Bands, 100–175 yd),
        /// drawn from the day's stream, on the side the hole is played from, on fairway or tee, with a clear line to the pin and a
        /// clear view of the flag from the address camera. `drawnAt` names the modelled turf under a point (HoleView.GroundNameAt);
        /// `clearView` (spot, cup) checks the built hole's colliders along the camera's view and the ball's flight
        /// (GolfGame.DailyLinesClear); a blocked spot is drawn again. Tries any side and then every spot on the ring before falling
        /// back to the hole's own line of play, and whatever it picks is MinYards–MaxYards from the cup.
        public static CoursePoint StartFor(int day, int index, Hole hole, Func<CoursePoint, string> drawnAt = null, Func<CoursePoint, CoursePoint, bool> clearView = null)
        {
            // the turf as drawn (the model's FAIRWAY / TEE_BOX meshes; null: a hole without a model, where the lines are all there is)
            bool Turf(CoursePoint p) { var n = drawnAt?.Invoke(p); return n == null || n.StartsWith("FAIRWAY") || n.StartsWith("TEE_BOX"); }
            var cup = hole.Pin;
            var band = BandFor(index);
            bool Clear(CoursePoint p, bool roughOk) => Playable(hole, p, cup, roughOk) && ViewClear(hole, p, cup) && (clearView == null || clearView(p, cup));
            // "the side the hole is played from": back along the line of play from the green
            double mid = (band.Min + band.Max) / 2;
            double back = cup.HeadingTo(BackAlong(hole, mid));
            // passes, strictest first: the middle of the fairway on drawn fairway turf (the modelled turf can be narrower than the
            // fairway's width, and on the Magma holes the ash beside it still counts as fairway), any fairway on drawn turf, fairway by
            // the lines alone, then any side of the green (drawn turf, then the lines)
            for (int pass = 0; pass < 5; pass++)
            {
                var dice = DiceFor(day, 10 + index * 5 + pass);   // each pass its own stream: a looser pass never changes a stricter one's picks
                // (the long shots keep closer to the line of play: 55° off it 175 yd out is across the next fairway)
                double spread = pass >= 3 ? 180 : index >= 2 ? 30 : index == 1 ? 38 : 45;
                for (int attempt = 0; attempt < 80; attempt++)
                {
                    double u = dice.NextDouble();
                    double h = (back + (dice.NextDouble() * 2 - 1) * spread) * Math.PI / 180;
                    double yards = band.Min + (band.Max - band.Min) * u;
                    var spot = new CoursePoint(cup.X + yards * Math.Sin(h), cup.D + yards * Math.Cos(h));
                    if (pass == 0 && hole.DistanceFromCenterline(spot) > hole.FairwayWidth * .3) continue;
                    if ((pass < 2 || pass == 3) && !Turf(spot)) continue;
                    if (Clear(spot, roughOk: false)) return spot;
                }
            }
            // nothing clear in the shot's band (a raised green behind a crest, a causeway lined with rock): anywhere 100–175 yd out,
            // still random from the day
            {
                var dice = DiceFor(day, 40 + index);   // (its own stream, apart from the band passes 10–24)
                for (int attempt = 0; attempt < 160; attempt++)
                {
                    double u = dice.NextDouble();
                    double h = (back + (dice.NextDouble() * 2 - 1) * 180) * Math.PI / 180;
                    double yards = MinYards + (MaxYards - MinYards) * u;
                    var spot = new CoursePoint(cup.X + yards * Math.Sin(h), cup.D + yards * Math.Cos(h));
                    if (Turf(spot) && Clear(spot, roughOk: false)) return spot;
                }
            }
            // every spot on the ring in turn (the shot's band, then all of 100–175), nearest the line of play first: fairway on drawn turf
            // with every check, fairway with every check, rough with every check, then a fair lie (fairway, then rough) that sees the flag.
            // Every one of these sees the flag (ViewClear + the built hole's colliders): a blocked view is never dealt.
            bool Sees(CoursePoint p) => ViewClear(hole, p, cup) && (clearView == null || clearView(p, cup));
            for (int pass = 0; pass < 5; pass++)
                for (int wide = 0; wide < 2; wide++)
                    foreach (var spot in wide == 0 ? Ring(hole, cup, back, index) : Ring(hole, cup, back, MinYards, MaxYards))
                        if (pass switch
                        {
                            0 => Turf(spot) && Clear(spot, false),
                            1 => Clear(spot, false),
                            2 => Clear(spot, true),
                            3 => FairLie(hole, spot, false) && Sees(spot),
                            _ => FairLie(hole, spot, true) && Sees(spot),
                        }) return spot;
            // known places that see the flag: the fairway centreline and the tee, 100–175 yd from the cup (fair lie first, then any dry land)
            for (int dry = 0; dry < 2; dry++)
            {
                for (double y = MinYards; y <= MaxYards * 2; y += 1)
                {
                    var spot = BackAlong(hole, y); double d = spot.DistanceTo(cup);
                    if (d >= MinYards && d <= MaxYards && (dry == 0 ? FairLie(hole, spot, true) : hole.OnLand(spot) && hole.HazardAt(spot) == null) && Sees(spot)) return spot;
                }
                var tee = hole.Tee; double td = tee.DistanceTo(cup);
                if (td >= MinYards && td <= MaxYards && (dry == 0 ? FairLie(hole, tee, true) : hole.OnLand(tee) && hole.HazardAt(tee) == null) && Sees(tee)) return tee;
            }
            // any dry spot 100–175 yd out that sees the flag
            foreach (var spot in Ring(hole, cup, back, MinYards, MaxYards))
                if (hole.OnLand(spot) && hole.HazardAt(spot) == null && Sees(spot)) return spot;
            // (nothing within 100–175 yd sees the flag at all: the old last resorts, so a shot is still dealt)
            foreach (var spot in Ring(hole, cup, back, MinYards, MaxYards))
                if (Playable(hole, spot, cup, roughOk: true) || FairLie(hole, spot, true)) return spot;
            // (HasGround's own grid, which dealt this hole the shot: it has fairway somewhere on it)
            foreach (var spot in Ring(hole, cup, 0, index)) if (FairLie(hole, spot, false)) return spot;
            // nothing on the whole ring: the band's middle, back along the line of play
            double b = back * Math.PI / 180;
            return new CoursePoint(cup.X + mid * Math.Sin(b), cup.D + mid * Math.Cos(b));
        }

        /// Shot `index`'s ring round `cup` (BandFor), as spots every 3° and 2 yd, the ones nearest `back` (degrees) first.
        static IEnumerable<CoursePoint> Ring(Hole hole, CoursePoint cup, double back, int index) => Ring(hole, cup, back, BandFor(index).Min, BandFor(index).Max);

        /// The ring `min`–`max` yards round `cup`, as spots every 3° and 2 yd, the ones nearest `back` (degrees) first.
        static IEnumerable<CoursePoint> Ring(Hole hole, CoursePoint cup, double back, double min, double max)
        {
            var band = (Min: min, Max: max);
            for (int step = 0; step <= 60; step++)
                for (int side = step == 0 ? 1 : -1; side <= 1; side += 2)
                {
                    double h = (back + side * step * 3) * Math.PI / 180;
                    for (double yards = band.Min + 1; yards <= band.Max; yards += 2)
                        yield return new CoursePoint(cup.X + yards * Math.Sin(h), cup.D + yards * Math.Cos(h));
                }
        }

        /// The hole has dry fairway on shot `index`'s ring round `cup`, room for a few spots at least (a hole with less is never
        /// dealt that shot: one lone spot on a lava rim is no random spawn).
        static bool HasGround(Hole hole, CoursePoint cup, int index)
        {
            int found = 0;
            foreach (var spot in Ring(hole, cup, 0, index)) if (FairLie(hole, spot, false) && ++found >= MinGround) return true;
            return false;
        }
        const int MinGround = 12;

        static bool FairLie(Hole hole, CoursePoint spot, bool roughOk)
        {
            var lie = hole.LieAt(spot);
            return (lie == CourseLie.Fairway || lie == CourseLie.Tee || (roughOk && lie == CourseLie.Rough)) && hole.OnLand(spot) && hole.HazardAt(spot) == null;
        }

        /// A point `yards` back from the green along the hole's centreline (its last leg, then the ones before it).
        static CoursePoint BackAlong(Hole hole, double yards)
        {
            var line = hole.Centerline;
            double left = yards;
            for (int i = line.Length - 1; i > 0; i--)
            {
                var a = line[i]; var b = line[i - 1];
                double leg = a.DistanceTo(b);
                if (leg >= left && leg > 0) { double t = left / leg; return new CoursePoint(a.X + (b.X - a.X) * t, a.D + (b.D - a.D) * t); }
                left -= leg;
            }
            return hole.Tee;
        }

        /// Can the shot be made from here: a fair lie on dry land, and nothing in the way along the line to the cup?
        public static bool Playable(Hole hole, CoursePoint spot, CoursePoint cup, bool roughOk)
        {
            if (!FairLie(hole, spot, roughOk)) return false;
            if (hole.Solids != null && hole.Solids.NearOver(spot.X, spot.D, 2)) return false;
            // the ground: no standing on a ledge far above or below the green, and no rise in the way the shot cannot clear
            double startY = Height(hole, spot), cupY = Height(hole, cup);
            if (Math.Abs(startY - cupY) > 9) return false;
            double arc = Arc(spot.DistanceTo(cup));
            for (int k = 1; k < 20; k++)
            {
                double t = k / 20.0;
                var p = new CoursePoint(spot.X + (cup.X - spot.X) * t, spot.D + (cup.D - spot.D) * t);
                // the line must stay inside the hole: no carrying over the tree line (out of bounds)
                if (hole.OnLand(p) && hole.LieAt(p) == CourseLie.OutOfBounds) return false;
                // (a long iron is well up in the air mid-flight: only what rises above its arc is in the way)
                double lift = arc * 4 * t * (1 - t);
                if (Height(hole, p) > Math.Max(startY, cupY) + 3.5 + lift) return false;
                if (t < .9 && lift < 8 && hole.Solids != null && hole.Solids.NearOver(p.X, p.D, 1.2)) return false;
            }
            // trees, rocks and walls standing near the line (the last few yards before the green too), unless the ball sails over
            foreach (var o in hole.Obstacles)
            {
                double reach = Math.Max(o.Radius, o.TrunkRadius) + 1.5;
                var c = new CoursePoint(o.X, o.D);
                if (c.DistanceTo(cup) < 3) continue;   // (the flagstick's neighbours: nothing the ball flies through)
                if (SegmentDistance(spot, cup, c, out double t) >= reach) continue;
                double flight = startY + (cupY - startY) * t + arc * 4 * t * (1 - t);
                if (arc <= 0 || o.Top + 2 > flight) return false;
            }
            return true;
        }

        /// How high (yards) a shot of `yards` is taken to fly over the middle of its line, at the least: 8 yd for a 100-yard wedge,
        /// about 14 yd for a 175-yard iron (a real one peaks higher, so this keeps a margin).
        public static double Arc(double yards) => yards < 60 ? 0 : yards * .08;

        /// The address camera (CameraRig.FrameAddress: about 4 yd behind the ball and 2 yd up) and the point it must see, yards
        /// above the cup: the flag at the top of the stick (a raised green may hide the cup itself, as on a real course).
        public const double CameraBack = 4.2, CameraUp = 2.2, FlagUp = 2.0;
        /// Where the address camera stands for a ball at `spot` aimed at `cup`.
        public static CoursePoint CameraAt(CoursePoint spot, CoursePoint cup) => CameraAt(spot, cup, 0);

        /// Every place the address camera can really stand (12-04 re-sweep: the view was checked from the middle one alone, and a spot
        /// was dealt whose TV camera, half a yard to the right, sat inside a rock): the middle one the first checks used, then
        /// CameraRig.FrameAddress's own two: on the TV (landscape) 3.85 yd behind the ball, .55 to the right and 2.05 up; handheld
        /// (portrait) 4.65 behind, .2 to the left and 2.45 up. All of them must see the flag.
        public static readonly (double Back, double Right, double Up)[] Cameras = { (CameraBack, 0, CameraUp), (3.85, .55, 2.05), (4.65, -.2, 2.45) };
        /// The least the camera keeps over the ground under it (CameraRig.ClearGround).
        public const double CameraFloor = .65;

        /// Where camera `camera` (Cameras) stands for a ball at `spot` aimed at `cup`.
        public static CoursePoint CameraAt(CoursePoint spot, CoursePoint cup, int camera)
        {
            var c = Cameras[camera];
            double d = Math.Max(spot.DistanceTo(cup), 1e-6);
            double ax = (cup.X - spot.X) / d, ad = (cup.D - spot.D) / d;   // the aim; its right is (ad, -ax)
            return new CoursePoint(spot.X - ax * c.Back + ad * c.Right, spot.D - ad * c.Back - ax * c.Right);
        }

        /// How high camera `camera` is, given the ground's height under the ball and under the camera: the middle one as the first
        /// checks took it, the real two the ball's height plus their own, and never under CameraFloor over their ground.
        public static double CameraHeight(int camera, double ballGround, double cameraGround)
            => camera == 0 ? Math.Max(ballGround, cameraGround) + CameraUp : Math.Max(ballGround + Cameras[camera].Up, cameraGround + CameraFloor);

        /// The flag can be seen from the address camera (Adnan 12-04: spawns "can't obstruct view"): no tree, rock or wall of the
        /// hole's (their full height, crowns included, even ones the ball would sail over) and no rise of the ground stands across
        /// the line from the camera to the flagstick. The built hole's own colliders get the same test in GolfGame.DailyLinesClear.
        public static bool ViewClear(Hole hole, CoursePoint spot, CoursePoint cup)
        {
            if (spot.DistanceTo(cup) < 1) return true;
            for (int camera = 0; camera < Cameras.Length; camera++) if (!ViewClear(hole, spot, cup, camera)) return false;
            return true;
        }

        static bool ViewClear(Hole hole, CoursePoint spot, CoursePoint cup, int camera)
        {
            var eye = CameraAt(spot, cup, camera);
            double eyeY = CameraHeight(camera, Height(hole, spot), Height(hole, eye)), flagY = Height(hole, cup) + FlagUp;
            for (int k = 1; k < 48; k++)
            {
                double t = k / 48.0;
                var p = new CoursePoint(eye.X + (cup.X - eye.X) * t, eye.D + (cup.D - eye.D) * t);
                if (Height(hole, p) > eyeY + (flagY - eyeY) * t - .15) return false;
            }
            if (hole.Obstacles == null) return true;
            foreach (var o in hole.Obstacles)
            {
                var c = new CoursePoint(o.X, o.D);
                if (c.DistanceTo(cup) < 3) continue;   // (the flagstick's neighbours stand beside it, not in front)
                double reach = Math.Max(o.Radius, o.TrunkRadius) + .6;
                if (SegmentDistance(eye, cup, c, out double t) >= reach) continue;
                if (t >= .999 && Along(eye, cup, c) > 1) continue;   // (behind the flag: a backdrop, not in the way)
                double sight = eyeY + (flagY - eyeY) * t;
                if (o.Top > sight - .2 && o.Base < sight + .2) return false;
            }
            return true;
        }

        static double Height(Hole hole, CoursePoint p) => hole.Ground != null ? hole.Ground(p) : 0;

        /// How far along a→b (0 at a, 1 at b, past 1 beyond b) the point nearest `p` lies.
        static double Along(CoursePoint a, CoursePoint b, CoursePoint p)
        {
            double dx = b.X - a.X, dd = b.D - a.D, l2 = Math.Max(dx * dx + dd * dd, 1e-6);
            return ((p.X - a.X) * dx + (p.D - a.D) * dd) / l2;
        }

        static double SegmentDistance(CoursePoint a, CoursePoint b, CoursePoint p, out double t)
        {
            double dx = b.X - a.X, dd = b.D - a.D, l2 = Math.Max(dx * dx + dd * dd, 1e-6);
            t = Math.Min(1, Math.Max(0, ((p.X - a.X) * dx + (p.D - a.D) * dd) / l2));
            return p.DistanceTo(new CoursePoint(a.X + t * dx, a.D + t * dd));
        }
    }

    /// The world board as the phone describes it (DailyHoleInOne.swift boardJSON): the menu's Daily Challenges screens and the
    /// round's last card draw it.
    [Serializable]
    public sealed class HoleInOneBoard
    {
        public int day; public bool played; public int total; public int[] shots; public float[] feet;
        public string state, note; public int rank, players, percentile, top, hours, minutes;
        public HoleInOneBoardEntry[] entries;
        /// SEASONS 12-05 (DailyQuests.swift DailyQuestRow): the day's three quests (+ yesterday's still open), the streak, the sweep, reroll & flair.
        public DailyQuestRow[] quests; public int streak, freezes, tier; public bool sweep, canReroll; public string season, level, banner;

        public static HoleInOneBoard Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return UnityEngine.JsonUtility.FromJson<HoleInOneBoard>(json); } catch { return null; }
        }
        /// "TOP 12%" once the world has ranked it, else what the phone says (loading, signed out).
        public bool Ranked => state == "live" && rank > 0 && players > 0;
    }

    [Serializable]
    public sealed class HoleInOneBoardEntry { public int rank; public string name; public int score; public bool me; }

    [Serializable]
    public sealed class DailyQuestRow { public string id, title; public int progress, target, xp; public bool done, carried; }
}
