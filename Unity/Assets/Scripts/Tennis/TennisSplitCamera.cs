using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// Where the two cameras of the split screen go. Each half of the TV shows the whole court from behind one player's baseline; the
    /// far player's camera is the near player's turned half way round the middle of the court, so both players see their own end in
    /// front of them and the same court. The placement is solved from the half's own shape (width over height): a half is nearly
    /// square, and it must keep the court's width and both players in view, which a TV-wide camera never had to.
    ///
    /// Pure math (no Camera), so the fit is tested for every shape a half can have: see SplitScreenFramingTests.
    public static class TennisSplitCamera
    {
        public struct Placement { public Vector3 position, look; public float fov; public float courtArea; }

        /// The court and both players stay this far (a fraction of the half) inside its edge.
        public const float Margin = .04f;
        /// What must stay in view: the court with its alleys and the room a player runs and serves in beyond the baselines
        /// (HalfWidth, HalfLength), and a player's head (HeadHeight) at the widest a player runs (PlayerReach).
        public const float HalfWidth = 5.5f, HalfLength = 12.9f, HeadHeight = 2.3f, PlayerReach = 4.9f;
        /// The singles court itself: its projected size is what the placement tries to make large.
        public const float SinglesHalfWidth = TennisRules.CourtHalfWidth, SinglesHalfLength = TennisRules.CourtHalfLength;
        /// 12-05 (Adnan: "ours is not great", PLAN_SplitScreen_Tennis_1205.md): the motion tennis games (Switch Sports, Mario Tennis
        /// Fever / Aces, Wii Sports) put each half's camera high behind the baseline, the net about a third down and next to no sky.
        /// Capped at 11 m and aiming no lower than z -4, this solve left 19-26 % of a half as sky. Up to 15 m and tilted at most 45°
        /// (steeper reads ball height poorly) it leaves 5-9 %.
        ///
        /// Like Fever and Aces, the near end no longer has to show its alleys and the room behind the baseline: only the singles
        /// baseline and the player's head within NearReach of the camera's line. The camera comes closer and lower (TV half: 11 m
        /// up, 29° down instead of 15 m and 43°), and your own player is twice as tall (15 % of the half, was 7 %). The camera then
        /// drifts sideways with that player, up to Drift, so a player out wide is never cut off; the far end fits with Drift to spare.
        public const float MinHeight = 7f, MaxHeight = 15f, MaxPitch = 45f;
        /// Sideways drift of a half's camera, at most, and how far from its line the near player's head must stay in view.
        public const float Drift = 2f, NearReach = 3.5f;

        /// Points that must be inside the picture, in the near player's frame (the court is symmetrical, so the far player's
        /// frame needs the same set): the far end with its alleys and the far players' heads (wide enough for the drift either way),
        /// the near singles baseline and the near player's head and feet.
        public static IReadOnlyList<Vector3> MustFit { get; } = new[]
        {
            new Vector3(-(HalfWidth + Drift), 0, HalfLength), new Vector3(HalfWidth + Drift, 0, HalfLength),
            new Vector3(-(PlayerReach + Drift), HeadHeight, HalfLength), new Vector3(PlayerReach + Drift, HeadHeight, HalfLength),
            new Vector3(-SinglesHalfWidth, 0, -SinglesHalfLength), new Vector3(SinglesHalfWidth, 0, -SinglesHalfLength),
            new Vector3(-NearReach, HeadHeight, -12.4f), new Vector3(NearReach, HeadHeight, -12.4f),
            new Vector3(0, 0, -HalfLength),
        };

        /// A placement moved sideways by `x` metres (it keeps looking the same way, so the lines stay upright and the halves keep their shape).
        public static Placement Shifted(Placement p, float x)
        {
            p.position.x += x; p.look.x += x; return p;
        }
        /// How far a half's camera drifts towards its player at `playerX` (in that half's own frame): enough to keep a player at
        /// the far sideline inside NearReach, never more than Drift.
        public static float DriftFor(float playerX) => Mathf.Clamp(playerX * .4f, -Drift, Drift);

        static readonly Dictionary<int, Placement> cache = new Dictionary<int, Placement>();

        /// 12-05 (step 4): the display shapes (width over height) the split is laid out for and tested at: from a square Mac window
        /// to a 21:9 screen and beyond (SplitScreenShapeTests). Phones and iPads show it in landscape.
        public const float MinDisplay = 1f, MaxDisplay = 2.8f;
        /// The tallest a half gets: a 4:3 display's (iPad 4:3, an old TV). Narrower than that (a Mac window near square) the far
        /// player cannot be 7 % of the half's height and the court's width at once, so the halves keep this shape with a navy bar
        /// above and below them (BarFraction), as games do on a screen shape they were not made for.
        public static float MinHalf = 2f / 3;   // (a field so the harness's camera previews can try other shapes: VersusPeerCapture MP_SPLIT_PREVIEWS)
        /// The far player at least this much of the half's height (gate S-G1), wherever the court's width allows it.
        public const float FarPlayerMin = .07f;
        /// The two halves are always side by side (never top and bottom: a court seen from behind is deep, not wide), each the
        /// display's full height (less the bars on a display narrower than 4:3): seat 0 left, seat 1 right.
        public static Rect HalfRect(int side, float display)
        {
            float h = Mathf.Min(1, Mathf.Max(.25f, display) * .5f / MinHalf);
            return new Rect(side == 0 ? 0 : .5f, (1 - h) / 2, .5f, h);
        }
        /// The shape of one half of a display `display` wide over high (what its camera is told).
        public static float HalfAspect(float display) => Mathf.Max(MinHalf, Mathf.Max(.25f, display) * .5f);
        /// The bar above (and below) the halves, as a fraction of the display's height: 0 at 4:3 and wider.
        public static float BarFraction(float display) => (1 - HalfRect(0, display).height) / 2;
        /// A taller half's second search may go this high (TennisSplitCamera.Solve).
        public const float TallMaxHeight = 18f;
        /// The look the motion tennis games' halves have (SplitScreenFramingTests): the far player at least FarPlayerMin, the near
        /// player's feet in the bottom 14 %, at most 12 % above the far player's head, the net 27-40 % down.
        public static bool Looks(Placement c, float aspect)
        {
            if (FarPlayer(c, aspect) < FarPlayerMin) return false;
            if (!Project(c, aspect, new Vector3(0, 0, -SinglesHalfLength - .3f), out _, out float feet, out _) || (1 + feet) / 2 > .14f) return false;
            if (!Project(c, aspect, new Vector3(0, 1.8f, SinglesHalfLength), out _, out float sky, out _) || (1 - sky) / 2 > .12f) return false;
            if (!Project(c, aspect, new Vector3(0, .914f, 0), out _, out float net, out _)) return false;
            float fromTop = (1 - net) / 2;
            return fromTop >= .27f && fromTop <= .40f;
        }
        /// How tall the far player (1.8 m at the far baseline) is in the picture, as a fraction of its height.
        public static float FarPlayer(Placement c, float aspect)
        {
            Project(c, aspect, new Vector3(0, 0, SinglesHalfLength), out _, out float feet, out _);
            Project(c, aspect, new Vector3(0, 1.8f, SinglesHalfLength), out _, out float head, out _);
            return (head - feet) / 2;
        }

        /// The camera behind the near baseline (seat 0's end).
        public static Placement Near(float aspect)
        {
            int key = (int)Math.Round(aspect * 1000);
            if (cache.TryGetValue(key, out var found)) return found;
            return cache[key] = Solve(key / 1000.0);
        }

        /// A placement tried in place of the solved one (harness previews of other camera options only; null in the game).
        public static Placement? Preview;

        /// The camera for a seat: seat 1's is seat 0's turned half way round the middle of the court. `drift`: sideways, in that
        /// seat's own frame (DriftFor).
        public static Placement For(int seat, float aspect, float drift = 0)
        {
            var near = Shifted(Preview ?? Near(aspect), drift);
            return seat == 0 ? near : Turn(near);
        }

        public static Placement Turn(Placement p) => new Placement
        {
            position = new Vector3(-p.position.x, p.position.y, -p.position.z),
            look = new Vector3(-p.look.x, p.look.y, -p.look.z),
            fov = p.fov, courtArea = p.courtArea,
        };

        /// Where a world point lands in a camera's picture: x and y in -1..1 across the picture, depth along the view. False when behind it.
        public static bool Project(Placement camera, float aspect, Vector3 point, out float x, out float y, out float depth)
        {
            double px = camera.position.x, py = camera.position.y, pz = camera.position.z;
            double fx = camera.look.x - px, fy = camera.look.y - py, fz = camera.look.z - pz;
            double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz); fx /= fl; fy /= fl; fz /= fl;
            // Unity is left-handed: right = up x forward.
            double rx = fz, ry = 0, rz = -fx; double rl = Math.Sqrt(rx * rx + rz * rz); rx /= rl; rz /= rl;
            double ux = fy * rz - fz * ry, uy = fz * rx - fx * rz, uz = fx * ry - fy * rx;
            double vx = point.x - px, vy = point.y - py, vz = point.z - pz;
            double d = vx * fx + vy * fy + vz * fz;
            depth = (float)d;
            double tanV = Math.Tan(camera.fov * Math.PI / 360), tanH = tanV * aspect;
            x = y = 0;
            if (d < .1) return false;
            x = (float)((vx * rx + vz * rz) / (d * tanH));
            y = (float)((vx * ux + vy * uy + vz * uz) / (d * tanV));
            return true;
        }

        /// True when every point that must be in view is inside the picture with the margin to spare.
        public static bool Fits(Placement camera, float aspect)
        {
            foreach (var point in MustFit)
                if (!Project(camera, aspect, point, out float x, out float y, out _) || Math.Abs(x) > 1 - Margin || Math.Abs(y) > 1 - Margin) return false;
            return true;
        }

        /// Size of the singles court in the picture (the area it covers, 0..4), the quantity the placement maximizes.
        public static float CourtArea(Placement camera, float aspect)
        {
            var corners = new[] { new Vector3(-SinglesHalfWidth, 0, -SinglesHalfLength), new Vector3(SinglesHalfWidth, 0, -SinglesHalfLength),
                                  new Vector3(SinglesHalfWidth, 0, SinglesHalfLength), new Vector3(-SinglesHalfWidth, 0, SinglesHalfLength) };
            var xs = new float[4]; var ys = new float[4];
            for (int i = 0; i < 4; i++) if (!Project(camera, aspect, corners[i], out xs[i], out ys[i], out _)) return 0;
            float twice = 0;
            for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; twice += xs[i] * ys[j] - xs[j] * ys[i]; }
            return Math.Abs(twice) / 2;
        }

        /// How far the camera looks down (degrees below level).
        public static float Pitch(Placement p) => Mathf.Atan2(p.position.y - p.look.y, p.look.z - p.position.z) * Mathf.Rad2Deg;

        // Searching once per shape of half (cached, and warmed while the match loads): the biggest court that still fits, within
        // sensible heights and tilts.
        static Placement Solve(double aspect)
        {
            Placement best = default; float bestArea = -1;
            // (a half wider than any phone gives, a 21:9 screen or a wide Mac window, may go down to 28°: there a 34° lens was the
            // narrowest allowed and the court stopped growing (88 % across at a 1.23 half). TV, phone and iPad halves keep 34°+
            // and their placement from step 1.)
            for (float fov = aspect > 1.15 ? 28 : 34; fov <= 68; fov += 2)
                for (float height = MinHeight; height <= MaxHeight; height += 1)
                    for (float back = 0; back <= 45; back += .5f)
                        for (float aim = -12; aim <= 8; aim += 1)
                        {
                            var candidate = new Placement { position = new Vector3(0, height, -(HalfLength + back)), look = new Vector3(0, 0, aim), fov = fov };
                            if (Pitch(candidate) > MaxPitch) continue;
                            if (!Fits(candidate, (float)aspect)) continue;
                            float area = CourtArea(candidate, (float)aspect);
                            if (area > bestArea) { bestArea = area; best = candidate; best.courtArea = area; }
                        }
            // 12-05 (step 4, gate S-G1): the far player at least FarPlayerMin of the half's height. Every half from ~0.73 up already
            // has that and keeps the placement above. A taller half (an iPad 4:3 or 11", an old TV) was width-bound at MaxHeight and
            // the far player came out 6.4-6.8 %: it searches again, higher (up to TallMaxHeight) and finer, for the biggest court
            // that also keeps the look (feet low, little sky, the net about a third down). 4:3: 17-18 m up, far 7.2 %, court 2.25
            // (was 2.16).
            if (bestArea >= 0 && FarPlayer(best, (float)aspect) < FarPlayerMin)
            {
                Placement tall = default; float tallArea = -1;
                for (float fov = 30; fov <= 50; fov += 1)
                    for (float height = 12; height <= TallMaxHeight; height += 1)
                        for (float back = 4; back <= 30; back += .5f)
                            for (float aim = -8; aim <= 0; aim += .5f)
                            {
                                var candidate = new Placement { position = new Vector3(0, height, -(HalfLength + back)), look = new Vector3(0, 0, aim), fov = fov };
                                if (Pitch(candidate) > MaxPitch || !Fits(candidate, (float)aspect)) continue;
                                float area = CourtArea(candidate, (float)aspect);
                                if (area <= tallArea || !Looks(candidate, (float)aspect)) continue;
                                tallArea = area; tall = candidate; tall.courtArea = area;
                            }
                if (tallArea >= 0) { best = tall; bestArea = tallArea; }
            }
            if (bestArea < 0)   // no shape this thin or wide is expected; stay safe rather than nowhere
                best = new Placement { position = new Vector3(0, MaxHeight, -(HalfLength + 45)), look = Vector3.zero, fov = 58f };
            Debug.Log($"[SplitCamera] half {aspect:F3}: height {best.position.y:F0} m, {-best.position.z - HalfLength:F1} m back, look z {best.look.z:F0}, fov {best.fov:F0}, pitch {Pitch(best):F0}°, court {bestArea:F2}");
            return best;
        }
    }
}
