using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// 12-05 (Adnan: "find a clip of wii sports playing, and see exactly how their camera works, if it moves, etc ... and just copy it",
    /// then "make sure this angle is the permanent angle for tennis overall"): tennis's one gameplay camera, copied from Wii Sports.
    ///
    /// Measured from 1080p Wii Sports footage (Y2fnRzbW3nY two-player split, SMducjFAyIY one screen), fitting a camera to the court
    /// lines of each frame (residual under 0.5 % of the picture):
    ///  - the camera rides behind your player (in doubles the one further back): about 6.2 m up and 9.4 m behind them, looking 20° down
    ///    with a ~31° lens (split half, 0.89 wide) or ~29° (whole 16:9 screen); the height, tilt and lens never change during a rally;
    ///  - it moves with that player, forwards and back one for one and sideways about 0.85 of their move, a little behind them (eased),
    ///    so they stay at the bottom middle of the picture, feet ~92 % down;
    ///  - the net sits ~30 % down, the far baseline ~20 %, and the back wall fills the top; the sides of your own end run off the
    ///    picture (only the far end shows its alleys).
    /// A whole screen and a split half frame the court the same way from top to bottom; a wider picture only shows more to the sides.
    /// A half taller than Wii's (an iPad's) widens the lens until it sees as much across as Wii's half does, and the camera comes in
    /// to keep the same top-to-bottom framing.
    ///
    /// TENNIS_CAMERA=classic brings back the previous cameras (chase, elevated, the split's whole-court camera).
    public static class TennisWiiCamera
    {
        public static bool On = Environment.GetEnvironmentVariable("TENNIS_CAMERA") != "classic";

        /// Where things sit, as fractions of the picture's height from the top, with the player on their baseline (PlayerZ).
        public const float FeetDown = .92f, NetDown = .30f, FarBaselineDown = .20f, PlayerZ = -12.4f;
        /// The lens (vertical, degrees), at least; and the least it sees across (tan of half the horizontal angle: Wii's half).
        public const float BaseFov = 30f, MinTanAcross = .248f;
        /// Sideways the camera moves this much of the player's move; it eases after the player at this rate (per second).
        public const float FollowX = .85f, Rate = 3.5f;
        /// The centred camera keeps its player inside this much of the half-width (0..1).
        public const float EdgeKeep = .9f;
        /// The player positions the camera follows are kept within these (own frame: z negative towards your own back fence).
        public const float MaxX = 7f, MinZ = -17f, MaxZ = -1.5f;

        /// 12-05 harness previews (Adnan: "center it instead of following ... one backed up a bit, one backed up a bit more"):
        /// Centered locks the camera on the middle of your baseline; ExtraBack moves it further back (metres) with the same tilt.
        /// Adnan picked centred, backed up 3.5 m (12-05): the shipped camera. (Fields so tests and harness previews can change them.)
        public const bool ShippedCentered = true; public const float ShippedExtraBack = 3.5f;
        public static bool Centered = ShippedCentered; public static float ExtraBack = ShippedExtraBack;

        struct Rig { public float height, back, pitch, fov; }
        static readonly Dictionary<int, Rig> rigs = new Dictionary<int, Rig>();

        /// The lens for a picture `aspect` wide over high.
        public static float Fov(float aspect)
        {
            float wide = 2 * Mathf.Atan(MinTanAcross / Mathf.Max(.2f, aspect)) * Mathf.Rad2Deg;
            return Mathf.Max(BaseFov, wide);
        }

        /// The camera behind the player at `player` (x across, y = z along the court, in this player's own frame: their end is z < 0).
        public static TennisSplitCamera.Placement Behind(Vector2 player, float aspect)
        {
            var r = RigFor(aspect);
            float x = Mathf.Clamp(player.x, -MaxX, MaxX), z = Mathf.Clamp(player.y, MinZ, MaxZ);
            if (Centered)
            {
                // centred on your baseline and still; it slides sideways only as far as it must to keep your player (an arm's reach
                // either side, head to feet) inside the picture when they run wide
                var c = Make(r.height, r.back + ExtraBack, r.pitch, r.fov, 0, PlayerZ);
                float pz = Mathf.Min(z, PlayerZ);
                TennisSplitCamera.Project(c, aspect, new Vector3(1, 0, pz), out float perMetre, out _, out _);
                TennisSplitCamera.Project(c, aspect, new Vector3(1, 1.8f, pz), out float perMetreHead, out _, out _);
                float reach = EdgeKeep / Mathf.Max(1e-3f, Mathf.Max(perMetre, perMetreHead));   // metres from the middle still in view
                float over = Mathf.Abs(x) + .8f - reach;
                return Make(r.height, r.back + ExtraBack, r.pitch, r.fov, over > 0 ? Mathf.Sign(x) * over : 0, PlayerZ);
            }
            return Make(r.height, r.back + ExtraBack, r.pitch, r.fov, FollowX * x, z);
        }

        /// Seat 0 plays from z < 0; seat 1's camera is the same shot from the other end (`player` in seat 1's own frame).
        public static TennisSplitCamera.Placement For(int seat, Vector2 player, float aspect)
        {
            var p = Behind(player, aspect);
            return seat == 0 ? p : TennisSplitCamera.Turn(p);
        }

        /// A player's world position in their own end's frame (seat 1 plays from z > 0: turned half way round).
        public static Vector2 OwnFrame(Vector3 world, bool farEnd) => farEnd ? new Vector2(-world.x, -world.z) : new Vector2(world.x, world.z);

        /// Eases the followed position towards the player's (dt in seconds; `snap` takes it at once).
        public static Vector2 Ease(Vector2 current, Vector2 target, float dt, bool snap)
        {
            target = new Vector2(Mathf.Clamp(target.x, -MaxX, MaxX), Mathf.Clamp(target.y, MinZ, MaxZ));
            return snap ? target : Vector2.Lerp(current, target, 1 - Mathf.Exp(-Rate * Mathf.Max(0, dt)));
        }

        static TennisSplitCamera.Placement Make(float height, float back, float pitch, float fov, float x, float z)
        {
            float rad = pitch * Mathf.Deg2Rad;
            var position = new Vector3(x, height, z - back);
            return new TennisSplitCamera.Placement { position = position, look = position + new Vector3(0, -Mathf.Sin(rad), Mathf.Cos(rad)) * 10, fov = fov };
        }

        static Rig RigFor(float aspect)
        {
            int key = (int)Math.Round(Mathf.Max(.2f, aspect) * 1000);
            if (rigs.TryGetValue(key, out var rig)) return rig;
            return rigs[key] = Solve(key / 1000f);
        }

        /// How far down the picture (0 top, 1 bottom) each reference point lands for a rig: the player's feet, the net's top, the far baseline.
        static void Downs(float aspect, float fov, double h, double back, double pitch, out double feet, out double net, out double far)
        {
            var c = Make((float)h, (float)back, (float)pitch, fov, 0, PlayerZ);
            TennisSplitCamera.Project(c, aspect, new Vector3(0, 0, PlayerZ), out _, out float y0, out _);
            TennisSplitCamera.Project(c, aspect, new Vector3(0, .914f, 0), out _, out float y1, out _);
            TennisSplitCamera.Project(c, aspect, new Vector3(0, 0, TennisRules.CourtHalfLength), out _, out float y2, out _);
            feet = (1 - y0) / 2; net = (1 - y1) / 2; far = (1 - y2) / 2;
        }

        /// Height, distance back and tilt that put the feet, the net and the far baseline where Wii Sports has them (Newton's method;
        /// starts from Wii's half, which it reproduces, and lands in a few steps for any shape).
        static Rig Solve(float aspect)
        {
            float fov = Fov(aspect);
            double h = 6.2, back = 9.4, pitch = 20;
            for (int it = 0; it < 30; it++)
            {
                Downs(aspect, fov, h, back, pitch, out var f0, out var n0, out var b0);
                double[] r = { f0 - FeetDown, n0 - NetDown, (b0 - FarBaselineDown) };
                if (Math.Abs(r[0]) + Math.Abs(r[1]) + Math.Abs(r[2]) < 1e-5) break;
                var J = new double[3, 3]; double[] x = { h, back, pitch }; double[] step = { .01, .01, .01 };
                for (int k = 0; k < 3; k++)
                {
                    double[] t = (double[])x.Clone(); t[k] += step[k];
                    Downs(aspect, fov, t[0], t[1], t[2], out var f1, out var n1, out var b1);
                    J[0, k] = (f1 - f0) / step[k]; J[1, k] = (n1 - n0) / step[k]; J[2, k] = (b1 - b0) / step[k];
                }
                if (!Solve3(J, r, out var d)) break;
                h = Clamp(h - d[0], 3, 14); back = Clamp(back - d[1], 3, 25); pitch = Clamp(pitch - d[2], 8, 40);
            }
            Debug.Log($"[WiiCamera] picture {aspect:F3}: {h:F2} m up, {back:F2} m behind the player, {pitch:F1}° down, lens {fov:F1}°");
            return new Rig { height = (float)h, back = (float)back, pitch = (float)pitch, fov = fov };
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        static bool Solve3(double[,] a, double[] b, out double[] x)
        {
            x = new double[3];
            double det = a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0]) + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
            if (Math.Abs(det) < 1e-12) return false;
            for (int c = 0; c < 3; c++)
            {
                var m = (double[,])a.Clone();
                for (int r = 0; r < 3; r++) m[r, c] = b[r];
                x[c] = (m[0, 0] * (m[1, 1] * m[2, 2] - m[1, 2] * m[2, 1]) - m[0, 1] * (m[1, 0] * m[2, 2] - m[1, 2] * m[2, 0]) + m[0, 2] * (m[1, 0] * m[2, 1] - m[1, 1] * m[2, 0])) / det;
            }
            return true;
        }
    }
}
