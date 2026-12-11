using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The diamond (PLAN_Baseball.md §2), metres. Home plate's back point is the origin, +z runs out to centre field, +x toward first
    /// base (right field). Spray angles are degrees from the centre-field line, + toward right field; ±45° are the foul lines.
    public static class Diamond
    {
        public const float BaseDistance = 27.432f;                    // 90 ft
        public const float RubberZ = 18.44f;                          // 60 ft 6 in
        public const float MoundHeight = .254f, MoundRadius = 2.74f;
        public const float PlateDepth = .432f, PlateHalfWidth = .216f;
        /// Where the batter meets the ball on a well-timed swing (the front of the plate, a little out in front).
        public const float ContactZ = .55f;
        /// The plate plane where balls and strikes are judged (the middle of the plate).
        public const float JudgeZ = .22f;
        public const float ZoneBottom = .46f, ZoneTop = 1.07f;
        public const float WallHeight = 3.0f;
        public const float FoulLine = 45f;

        public static Vector3 Base(int b)
        {
            float h = BaseDistance / Mathf.Sqrt(2);
            switch (b)
            {
                case 1: return new Vector3(h, 0, h);
                case 2: return new Vector3(0, 0, 2 * h);
                case 3: return new Vector3(-h, 0, h);
                default: return Vector3.zero;   // home
            }
        }
        public static Vector3 Rubber => new Vector3(0, MoundHeight, RubberZ);
        /// The fence's distance from home at a spray angle: 100 m down the lines, 122 m to centre (330 / 400 ft).
        public static float Fence(float sprayDeg) => 100f + 22f * Mathf.Cos(2 * Mathf.Clamp(sprayDeg, -FoulLine, FoulLine) * Mathf.Deg2Rad);
        public static float Spray(Vector3 p) => Mathf.Atan2(p.x, p.z) * Mathf.Rad2Deg;
        public static Vector3 At(float distance, float sprayDeg, float y = 0) =>
            new Vector3(distance * Mathf.Sin(sprayDeg * Mathf.Deg2Rad), y, distance * Mathf.Cos(sprayDeg * Mathf.Deg2Rad));
        public static bool Fair(Vector3 p) => p.z > -.01f && Mathf.Abs(Spray(p)) <= FoulLine;
        /// The ground height (the mound is the only bump).
        public static float Ground(float x, float z)
        {
            float dz = z - (RubberZ - .4f), r = Mathf.Sqrt(x * x + dz * dz);
            return r >= MoundRadius ? 0 : MoundHeight * (1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((r - .9f) / (MoundRadius - .9f))));
        }
        /// The infield dirt: the skin around the bases (a circle of 29 m about the rubber, plus the running lanes).
        public const float InfieldArc = 28.96f;                       // 95 ft from the rubber
        public static bool Dirt(float x, float z)
        {
            if (x * x + z * z < 4f * 4f) return true;                                   // the circle round home
            float dz = z - RubberZ;
            if (x * x + dz * dz < MoundRadius * MoundRadius) return true;               // the mound
            if (x * x + dz * dz > InfieldArc * InfieldArc || z <= 0) return false;       // the outfield grass
            return !InfieldGrass(x, z);
        }
        /// The square of grass inside the base paths.
        public static bool InfieldGrass(float x, float z)
        {
            float h = BaseDistance / Mathf.Sqrt(2);
            return Mathf.Abs(x) + Mathf.Abs(z - h) < h - 1.3f && x * x + z * z > 4f * 4f;
        }
    }

    /// A ball in the air: position (m), velocity (m/s), spin (rad/s, a vector along the spin axis by the right-hand rule in Unity's frame).
    public struct BallState
    {
        public Vector3 P, V, W;
        public float T;
        public BallState(Vector3 p, Vector3 v, Vector3 w, float t = 0) { P = p; V = v; W = w; T = t; }
    }

    /// One sample of a batted ball's path (fixed steps), for the play simulation and the picture.
    public struct BallSample
    {
        public Vector3 P; public float T; public bool Air;
        public BallSample(Vector3 p, float t, bool air) { P = p; T = t; Air = air; }
    }

    /// Pitched and batted balls (PLAN_Baseball.md §2): gravity, drag and the Magnus force, integrated in fixed steps so every phone
    /// gets the same path from the same start. Bounces and rolls on the grass and dirt, the outfield wall, home runs.
    public static class BaseballFlight
    {
        public const float Mass = .145f, Radius = .0366f, Rho = 1.2f, Gravity = 9.81f;
        public const float Dt = 1f / 240f;
        static readonly float Area = Mathf.PI * Radius * Radius;
        public const float DragCoefficient = .35f;
        /// Batted balls' Magnus lift (pitches use BaseballPitch.Lift): sets how far a barrel carries (100 mph at 28 deg ~ 112 m).
        public const float BattedLift = .75f;
        public const float MphToMs = .44704f;

        public static Vector3 Acceleration(Vector3 v, Vector3 w, float lift = 1f)
        {
            float speed = v.magnitude;
            var a = new Vector3(0, -Gravity, 0);
            if (speed < 1e-4f) return a;
            float k = .5f * Rho * Area / Mass;
            a += -k * DragCoefficient * speed * v;
            float wm = w.magnitude;
            if (wm > 1e-3f)
            {
                float s = Radius * wm / speed;
                float cl = 1f / (2.32f + .4f / Mathf.Max(1e-4f, s));     // Sawicki et al.: lift from the spin factor
                // Unity is left-handed: (w x v) points the Magnus way when w follows the left-hand rule; spin vectors here are built for it
                a += k * cl * lift * speed * speed * Vector3.Cross(w, v).normalized;
            }
            return a;
        }

        public static void Step(ref BallState s, float dt, float lift = 1f)
        {
            // midpoint (RK2): stable and cheap at 240 Hz
            var a1 = Acceleration(s.V, s.W, lift);
            var vm = s.V + a1 * (dt * .5f);
            var a2 = Acceleration(vm, s.W, lift);
            s.P += vm * dt;
            s.V += a2 * dt;
            s.W *= 1f - .02f * dt;     // spin decays slowly
            s.T += dt;
        }

        /// Flies a pitch until it crosses the plane z = `planeZ` (toward home). Returns the crossing; false if it never gets there.
        public static bool Cross(BallState s, float planeZ, out BallState at, float maxTime = 3f, float lift = 1f)
        {
            at = s;
            while (s.T < maxTime)
            {
                var prev = s;
                Step(ref s, Dt, lift);
                if (s.P.z <= planeZ)
                {
                    float f = Mathf.InverseLerp(prev.P.z, s.P.z, planeZ);
                    at = new BallState(Vector3.Lerp(prev.P, s.P, f), Vector3.Lerp(prev.V, s.V, f), s.W, Mathf.Lerp(prev.T, s.T, f));
                    return true;
                }
                if (s.P.y < -1) break;
            }
            return false;
        }

        /// The release velocity that sends a pitch of this speed and spin from `release` through `target` (a point on the plane
        /// z = target.z): aim straight at it, then correct the aim by the miss a few times.
        public static Vector3 Solve(Vector3 release, Vector3 target, float speed, Vector3 spin, float lift = 1f)
        {
            // first guess: straight at it, lifted by gravity's drop over the flight
            float t0 = Mathf.Abs(target.z - release.z) / Mathf.Max(1, speed);
            var aim = target + Vector3.up * (.5f * Gravity * t0 * t0);
            Vector3 v = (aim - release).normalized * speed;
            for (int i = 0; i < 10; i++)
            {
                v = (aim - release).normalized * speed;
                if (!Cross(new BallState(release, v, spin), target.z, out var at, 3f, lift)) { aim += Vector3.up * .5f; continue; }
                var miss = new Vector3(at.P.x - target.x, at.P.y - target.y, 0);
                if (miss.sqrMagnitude < 1e-6f) break;
                aim -= miss;
            }
            return v;
        }

        // ------------------------------------------------------------------ batted balls
        /// A batted ball's start: exit speed (mph), launch angle (deg, up), spray (deg, + right field), backspin and sidespin (rpm,
        /// sidespin + hooks toward right field). Leaves the bat at the contact point.
        public static BallState Batted(Vector3 contact, float exitMph, float launchDeg, float sprayDeg, float backspinRpm, float sidespinRpm)
        {
            float v = exitMph * MphToMs;
            float la = launchDeg * Mathf.Deg2Rad, sp = sprayDeg * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(la) * Mathf.Sin(sp), Mathf.Sin(la), Mathf.Cos(la) * Mathf.Cos(sp));
            // backspin: the axis is horizontal, across the flight (Magnus lifts); sidespin about the vertical bends it sideways.
            // (Acceleration uses w x v: for flight along +z, w = -x lifts and w = +y pushes toward +x; BaseballFlightTests checks both.)
            var across = Vector3.Cross(Vector3.up, new Vector3(dir.x, 0, dir.z)).normalized;   // the flight's right-hand side
            float rpmToRad = 2 * Mathf.PI / 60f;
            var w = across * (-backspinRpm * rpmToRad) + Vector3.up * (sidespinRpm * rpmToRad);
            return new BallState(contact, dir * v, w);
        }

        public enum End { Rest, HomeRun, Fence, OutOfPlay, Time }

        /// Flies, bounces and rolls a batted ball until it stops, leaves the park or `maxTime`; samples every `sampleDt`.
        public static End Fly(BallState s, List<BallSample> path, out int firstBounce, float sampleDt = 1f / 60f, float maxTime = 12f)
        {
            path.Clear(); firstBounce = -1;
            bool air = true; float nextSample = 0; int bounces = 0;
            End end = End.Time;
            while (s.T < maxTime)
            {
                if (s.T >= nextSample) { path.Add(new BallSample(s.P, s.T, air)); nextSample += sampleDt; }
                var prev = s;
                if (air) Step(ref s, Dt, BattedLift);
                else
                {
                    // rolling: friction slows it (more on grass), it follows the ground
                    var h = new Vector3(s.V.x, 0, s.V.z);
                    float speed = h.magnitude;
                    float decel = Diamond.Dirt(s.P.x, s.P.z) ? 2.2f : 3.4f;
                    if (speed <= decel * Dt) { s.V = Vector3.zero; path.Add(new BallSample(s.P, s.T, false)); end = End.Rest; break; }
                    s.V = h * (1 - decel * Dt / speed);
                    s.P += s.V * Dt; s.P.y = Diamond.Ground(s.P.x, s.P.z) + Radius; s.T += Dt;
                }
                float dist = new Vector2(s.P.x, s.P.z).magnitude;
                float spray = Diamond.Spray(s.P);
                bool fairSide = Mathf.Abs(spray) <= Diamond.FoulLine && s.P.z > 0;
                // the wall: only in fair territory (the stands run along the foul lines beyond it, out of play)
                float fence = Diamond.Fence(spray);
                if (dist >= fence && new Vector2(prev.P.x, prev.P.z).magnitude < fence)
                {
                    if (fairSide && s.P.y > Diamond.WallHeight) { path.Add(new BallSample(s.P, s.T, air)); end = End.HomeRun; break; }
                    if (!fairSide) { path.Add(new BallSample(s.P, s.T, air)); end = End.OutOfPlay; break; }
                    // off the wall: the radial speed turns back, softened
                    var radial = new Vector3(s.P.x, 0, s.P.z).normalized;
                    float vr = Vector3.Dot(s.V, radial);
                    if (vr > 0) s.V -= radial * vr * 1.35f;
                    s.V *= .7f;
                    s.P = new Vector3(radial.x * (fence - .05f), s.P.y, radial.z * (fence - .05f));
                    end = End.Fence;
                }
                // foul balls past the stands' rail are out of play
                if (!fairSide && (dist > 70 || s.P.z < -18 || Mathf.Abs(s.P.x) > 70)) { path.Add(new BallSample(s.P, s.T, air)); end = End.OutOfPlay; break; }
                if (air)
                {
                    float ground = Diamond.Ground(s.P.x, s.P.z) + Radius;
                    if (s.P.y <= ground && s.V.y < 0)
                    {
                        if (firstBounce < 0) firstBounce = path.Count;
                        s.P.y = ground;
                        bool dirt = Diamond.Dirt(s.P.x, s.P.z);
                        float e = dirt ? .45f : .38f;
                        s.V = new Vector3(s.V.x * (dirt ? .84f : .80f), -s.V.y * e, s.V.z * (dirt ? .84f : .80f));
                        s.W *= .4f;
                        bounces++;
                        if (s.V.y < 1.2f || bounces > 6) { air = false; s.V.y = 0; }
                    }
                }
            }
            if (path.Count == 0 || path[path.Count - 1].T < s.T) path.Add(new BallSample(s.P, s.T, air));
            return end;
        }
    }
}
