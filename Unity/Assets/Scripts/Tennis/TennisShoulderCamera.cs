using UnityEngine;

namespace GolfArcade.Tennis
{
    public static class TennisShoulderCamera
    {
        public const float ChaseDistance = 5.6f, ChaseHeight = 3.3f, ShoulderOffset = .9f;

        public static void Frame(Vector3 player, bool leftHanded, Vector3 ball, bool overhead, float aspect,
            out Vector3 position, out Vector3 look, out float fov, bool elevated = false, Vector3? landing = null)
        {
            if (elevated)
            {
                // Preserve the previous court camera, including its overhead response.
                float lead = Mathf.Clamp(player.x, -5f, 5f);
                position = new Vector3(lead * .45f, 7f, player.z - 7.8f);
                float lift = overhead ? Mathf.Clamp((ball.y - 2.5f) * .18f, 0, .65f) : 0;
                look = new Vector3(lead * .26f, .95f + lift, player.z + 7.2f);
                fov = aspect < 1 ? 49 : 46;
                return;
            }

            fov = 48;
            // One steady shoulder keeps the player left of centre without a side swap at contact.
            // Handedness changes the stroke, not the camera; both hands retain the same sightline.
            bool liveBall = ball.y >= 0;
            float deep = liveBall ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-5f, -11f, ball.z)) : 0;
            float height = ChaseHeight + (liveBall ? Mathf.Clamp((ball.y - 3f) * .12f, 0, .9f) : 0);
            float distance = ChaseDistance + deep;
            float centre = 0;
            float halfAngle = fov * .5f - 4f; // spare room for the felt, trail and smoothing
            float sightlineX = player.x + ShoulderOffset;
            float lookZ = Mathf.Max(3f, player.z + 12f);
            // Keep both the airborne ball and court cues in the vertical frame. Close high lobs
            // need more room than the ordinary one-metre deep-ball retreat, never a lens cut.
            for (int i = 0; i < 65; i++)
            {
                position = new Vector3(sightlineX, height, player.z - distance);
                centre = Mathf.Atan2(1f - height, lookZ - position.z) * Mathf.Rad2Deg;
                if (!liveBall || ball.z <= position.z + .25f) break;
                var ground = new Vector3(ball.x, 0, ball.z);
                float top = VerticalAngle(position, ball) - halfAngle;
                float bottom = VerticalAngle(position, ground) + halfAngle;
                // Leave extra bottom space for the ring radius and the existing timing HUD.
                if (landing.HasValue && landing.Value.z > position.z + .25f)
                    bottom = Mathf.Min(bottom, VerticalAngle(position, landing.Value) + fov * .5f - 10f);
                // Include the net: following a lob must still leave a court reference in view.
                bottom = Mathf.Min(bottom, VerticalAngle(position, new Vector3(player.x, 0, 0)) + halfAngle);
                if (top <= bottom && bottom >= -10f)
                {
                    centre = Mathf.Clamp(centre, top, bottom);
                    break;
                }
                if (i == 64) { centre = (top + bottom) * .5f; break; }
                distance += .25f;
            }
            position = new Vector3(sightlineX, height, player.z - distance);
            // Narrow split-screen halves still keep a cross-court ball inside their side edges.
            float yaw = 0;
            if (liveBall && ball.z > position.z + .25f) {
                float halfWidth = Mathf.Atan(Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * Mathf.Max(.3f, aspect)) * Mathf.Rad2Deg - 4f;
                float ballYaw = Mathf.Atan2(ball.x - position.x, ball.z - position.z) * Mathf.Rad2Deg;
                yaw = Mathf.Clamp(0, ballYaw - halfWidth, ballYaw + halfWidth);
            }
            look = position + new Vector3(Mathf.Tan(yaw * Mathf.Deg2Rad), Mathf.Tan(centre * Mathf.Deg2Rad), 1) * (lookZ - position.z);
        }

        static float VerticalAngle(Vector3 eye, Vector3 point) =>
            Mathf.Atan2(point.y - eye.y, Mathf.Max(.25f, point.z - eye.z)) * Mathf.Rad2Deg;
    }

    /// 12-04 DOUBLES COURT VIEW (Adnan: "tennis doubles needs a new camera angle, it is a close 3rd person on the character in the
    /// back when playing"). Doubles used singles' chase camera on whichever partner stood further back: 5.6 m behind them and 3.3 m up,
    /// so the back player filled the picture, the net partner sat at its edge or outside it, and half the court was hidden.
    /// This is the broadcast / Wii Sports doubles view: high behind the team's baseline, centred between the two partners, drifting a
    /// little with them and the ball, and pulling back and up (then widening the lens) until both partners, the ball and the court
    /// are inside the picture. It never comes nearer than Back behind whoever of the team is furthest back, so it cannot cut through
    /// a player or the net. Singles keeps TennisShoulderCamera untouched.
    /// Pure math in the team's own frame (its baseline at -z; the far team's view is this one mirrored), so it is tested for every
    /// shape of picture: a whole TV, and the half of one shared TV (TennisDoublesTests).
    /// 12-05 (Adnan: "for the doubles camera show me 3 diff versions and i approve 1"; of the first, high one: "get a little bit
    /// lower and keep the middle ground"): three views, each lower than that first one (which stood 6.2 m up, 8 m behind the
    /// baseline) and none the old close-up, behind one switch: TennisDoublesCamera.Version (TENNIS_DOUBLES_CAM=0|1|2|3).
    public static class TennisDoublesCamera
    {
        /// Which view doubles uses: 0 the shipped close chase view on the back player (singles' camera), 1 high-middle, 2 middle,
        /// 3 low-middle. 12-05, Adnan on the three: "v2 camera is good. but move us a bit forward", so the middle one it is, standing
        /// 6.3 m behind the back player instead of 7.2 (same height; TENNIS_DOUBLES_CAM_BACK=7.2 = as first shown).
        public const int DefaultVersion = 2;
        public static readonly float MiddleBack =
            float.TryParse(System.Environment.GetEnvironmentVariable("TENNIS_DOUBLES_CAM_BACK"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float b) && b >= 5f && b <= 9f ? b : 6.3f;
        public static int Version = FromEnvironment();
        static int FromEnvironment() =>
            int.TryParse(System.Environment.GetEnvironmentVariable("TENNIS_DOUBLES_CAM"), out int v) && v >= 0 && v <= 3 ? v : DefaultVersion;

        /// One of the three views. All of them stand behind the whole team, keep both partners, the ball and the far baseline in the
        /// picture (pulling back and up, then opening the lens, when the play spreads), and see over the net partner.
        public readonly struct View
        {
            public readonly string Name;
            /// Behind whoever is furthest back (never in front of the baseline), and how high: the nearest and lowest it gets.
            public readonly float Back, Height;
            /// It pulls back to MaxBack and climbs HeightPerBack for each metre of that, to MaxHeight; past that the lens widens.
            public readonly float MaxBack, MaxHeight;
            /// The lens (vertical degrees) on a whole TV and on a narrow half of one.
            public readonly float WideFov, NarrowFov;
            /// A whole TV also keeps the team's own baseline corners in the picture (the whole court).
            public readonly bool NearCorners;
            /// The sideways slide: how much of the team's middle and of the ball's side the aim follows, the most it drifts (metres),
            /// and how much of that the camera itself moves across (the rest is a turn of the head).
            public readonly float Follow, BallFollow, MaxDrift, Slide;
            public View(string name, float back, float height, float maxBack, float maxHeight, float wideFov, float narrowFov, bool nearCorners,
                float follow, float ballFollow, float maxDrift, float slide)
            {
                Name = name; Back = back; Height = height; MaxBack = maxBack; MaxHeight = maxHeight; WideFov = wideFov; NarrowFov = narrowFov;
                NearCorners = nearCorners; Follow = follow; BallFollow = ballFollow; MaxDrift = maxDrift; Slide = slide;
            }
        }
        /// 1 HIGH-MIDDLE: the first court view brought down a quarter of the way to the old close one. Still a fixed court view:
        ///   the whole court, the team's own corners too, on a whole TV.
        /// 2 MIDDLE: halfway down. Both partners, the ball and everything beyond them; a gentle slide across with the play.
        /// 3 LOW-MIDDLE: three quarters of the way down, but far enough back that the back player is no close-up, and it rises to
        ///   see the far baseline over the net partner's head (SeeOver). It slides across the most.
        public static readonly View[] Views =
        {
            default,
            new View("high-middle", 7.6f, 5.5f, 11f, 7.3f, 50f, 54f, true, .5f, .12f, 2.2f, .7f),
            new View("middle", MiddleBack, 4.75f, 10.6f, 6.6f, 50f, 55f, false, .55f, .18f, 2.6f, .8f),
            new View("low-middle", 6.8f, 4.1f, 10.2f, 6.0f, 50f, 56f, false, .6f, .22f, 3.0f, .9f),
        };
        public static View Current => Views[Mathf.Clamp(Version, 1, 3)];
        /// Metres up for each metre it pulls back, and the widest the lens opens.
        public const float HeightPerBack = .4f, MaxFov = 66f;
        /// The far baseline is seen this far (metres) over the head of the partner nearer the net: nobody stands in front of the ball.
        public const float SeeOver = 2.25f;
        /// A picture at least this wide over high is a whole TV; narrower is a split half.
        public const float WideAspect = 1.2f;
        /// What must stay this far inside the picture's edges (of its half-size: .1 is 5 % of the screen). The top keeps the
        /// scoreboard's row clear, the bottom the players' names on a shared TV.
        public const float SideMargin = .08f, TopMargin = .17f, BottomMargin = .10f;
        /// A player's head, and how far to the side a racket reaches (both partners' swings stay in the picture).
        public const float HeadHeight = 2.0f, Reach = 1.0f;
        /// Room kept under each partner's feet (metres): the timing bar and the serve's toss meter sit there, not over the back player.
        public const float FeetRoom = 1.1f;
        static readonly Vector3[] points = new Vector3[24];

        /// The team's two players and the ball, in the team's frame; the picture's shape (width over height). The view in use.
        public static void Frame(Vector3 partnerA, Vector3 partnerB, Vector3 ball, float aspect,
            out Vector3 position, out Vector3 look, out float fov) =>
            Frame(Current, partnerA, partnerB, ball, aspect, out position, out look, out fov);

        public static void Frame(in View view, Vector3 partnerA, Vector3 partnerB, Vector3 ball, float aspect,
            out Vector3 position, out Vector3 look, out float fov)
        {
            bool wide = aspect >= WideAspect;
            fov = wide ? view.WideFov : view.NarrowFov;
            float nearest = Mathf.Min(Mathf.Min(partnerA.z, partnerB.z), -TennisRules.CourtHalfLength);
            // (a ball parked off the court between points, or already past the team, is not framed)
            bool liveBall = ball.y >= 0 && Mathf.Abs(ball.x) < 9f && ball.z < 16f && ball.z > nearest - 1.5f;
            float middle = (partnerA.x + partnerB.x) * .5f;
            float drift = Mathf.Clamp(middle * view.Follow + (liveBall ? ball.x * view.BallFollow : 0), -view.MaxDrift, view.MaxDrift);
            int n = 0;
            for (int i = 0; i < 2; i++)
            {
                Vector3 p = i == 0 ? partnerA : partnerB;
                points[n++] = new Vector3(p.x, -FeetRoom, p.z); points[n++] = new Vector3(p.x, HeadHeight, p.z);
                points[n++] = new Vector3(p.x - Reach, 1, p.z); points[n++] = new Vector3(p.x + Reach, 1, p.z);
            }
            // the far baseline's corners (the tramlines' edge) and the other team's heads behind it
            float w = TennisDoubles.HalfWidth, l = TennisRules.CourtHalfLength;
            points[n++] = new Vector3(-w, 0, l); points[n++] = new Vector3(w, 0, l);
            points[n++] = new Vector3(-w + .9f, HeadHeight, l + .6f); points[n++] = new Vector3(w - .9f, HeadHeight, l + .6f);
            // the high-middle view on a whole TV shows the whole court; the others the team, the ball and everything beyond them
            if (wide && view.NearCorners) { points[n++] = new Vector3(-w, 0, -l); points[n++] = new Vector3(w, 0, -l); }
            if (liveBall) { points[n++] = ball; points[n++] = new Vector3(ball.x, 0, ball.z); }

            position = look = default;
            float front = Mathf.Min(-1f, Mathf.Max(partnerA.z, partnerB.z));
            // back and up, a quarter of a metre at a time, until everything is in the picture...
            for (float back = view.Back; back <= view.MaxBack + .01f; back += .25f)
            {
                float z = nearest - back;
                float height = Mathf.Min(view.MaxHeight, view.Height + (back - view.Back) * HeightPerBack);
                // ...never so low that the partner nearer the net stands in front of the far baseline
                height = Mathf.Min(view.MaxHeight, Mathf.Max(height, SeeOver * (l - z) / (l - front)));
                position = new Vector3(drift * view.Slide, height, z);
                if (Aim(position, drift, fov, aspect, n, out look)) return;
            }
            // ...then, from as far back as it goes, the lens opens (as wide as it goes the aim keeps what it can)
            while (fov < MaxFov)
            {
                fov = Mathf.Min(MaxFov, fov + 2);
                if (Aim(position, drift, fov, aspect, n, out look)) return;
            }
        }

        /// Where the camera at `eye` looks so the points share the picture: across toward `drift` (or the middle of what must fit if
        /// that leaves something out), up and down between the lowest and the highest of them. False when they do not all fit.
        static bool Aim(Vector3 eye, float drift, float fov, float aspect, int n, out Vector3 look)
        {
            float tanV = Mathf.Tan(fov * .5f * Mathf.Deg2Rad), tanH = tanV * aspect;
            float preferred = Mathf.Atan2(drift - eye.x, 1.5f - eye.z);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < n; i++) { float az = Mathf.Atan2(points[i].x - eye.x, points[i].z - eye.z); lo = Mathf.Min(lo, az); hi = Mathf.Max(hi, az); }
            bool fits = false; look = eye + Vector3.forward;
            // (when the preferred aim leaves something out it turns only as far as it must, so the pan grows smoothly as a partner
            // runs wide; the middle of everything is the last resort)
            float turn = Mathf.Atan(tanH * (1 - SideMargin)) * .96f;
            for (int attempt = 0; attempt < 3 && !fits; attempt++)
            {
                if (attempt == 1 && hi - turn > lo + turn) continue;
                float yaw = attempt == 0 ? preferred : attempt == 1 ? Mathf.Clamp(preferred, hi - turn, lo + turn) : (lo + hi) * .5f;
                Vector3 ahead = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)), right = new Vector3(ahead.z, 0, -ahead.x);
                // pitch: every point's elevation above the lens must sit between the bottom and the top margins
                float top = Mathf.Atan(tanV * (1 - TopMargin)), bottom = Mathf.Atan(tanV * (1 - BottomMargin));
                float least = float.MinValue, most = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = points[i] - eye;
                    float e = Mathf.Atan2(v.y, Mathf.Max(.5f, Vector3.Dot(v, ahead)));
                    least = Mathf.Max(least, e - top); most = Mathf.Min(most, e + bottom);
                }
                // by choice it looks at the court just past the net, a metre up
                float pitch = Mathf.Atan2(1f - eye.y, Mathf.Max(1f, 1.5f - eye.z));
                bool vertical = least <= most;
                pitch = vertical ? Mathf.Clamp(pitch, least, most) : (least + most) * .5f;
                bool across = true;
                float cos = Mathf.Cos(pitch), sin = Mathf.Sin(pitch);
                for (int i = 0; i < n && across; i++)
                {
                    Vector3 v = points[i] - eye;
                    float depth = Vector3.Dot(v, ahead) * cos + v.y * sin;
                    if (depth < .5f || Mathf.Abs(Vector3.Dot(v, right)) > depth * tanH * (1 - SideMargin)) across = false;
                }
                look = eye + (ahead * cos + Vector3.up * sin) * 20f;
                fits = vertical && across;
            }
            return fits;
        }
    }
}
