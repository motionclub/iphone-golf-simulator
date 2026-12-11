using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The phone's motion read as a bat swing or a throw (PLAN_Baseball.md §3). Both work in CoreMotion's world frame (z up), so it
    /// does not matter exactly how the phone sits in the hand: a swing or a throw is a burst of rotation; its peak is the moment
    /// that counts (the barrel meets the ball / the ball leaves the hand) and its size is the effort.
    public sealed class BaseballMotion
    {
        /// Rotation rate (rad/s) that starts a burst and the rate that counts as a full-speed swing / throw.
        /// (12-10: 21 / 19 before; a relaxed party swing or throw on the couch now gets full power, Wii Sports style)
        public const float Start = 4.5f, FullSwing = 17f, FullThrow = 16f;
        /// The slowest burst that counts as a pitch (rad/s): anything gentler is the arm going back in the windup. (12-10: was 8)
        public const float MinThrow = 6.5f;
        const float Refractory = .7f;

        /// A finished burst: when it peaked, how fast, the swing plane, and the throw's shape (BaseballPitch.ReadThrow): of all the
        /// turning, the share that was a sideways sweep (the arm swinging round a vertical axis, sidearm) and the share that was the
        /// wrist turning over (the phone rolling about its own long axis).
        public struct Burst { public double Peak; public float Rate, Plane, Sweep, Twist, Turn; }
        /// A swing that turns less than this (radians, about 70°) or never gets this fast (rad/s) is a check swing: the batter
        /// starts it and holds up (12-10).
        public const float FullTurn = 1.2f, FullRate = 8.5f;
        /// The phone's long axis in the room (the bat: z up), from the latest sample.
        public Vector3 Along { get; private set; } = Vector3.up;

        bool inBurst; double peakTime, lastTime = -1, quietUntil;
        float peakRate, peakPlane;
        // the throw's shape, summed (radians) over the burst: the arm's turn (across the phone) and its vertical share; the roll
        float armTurn, armSweep, roll;
        public bool Busy => inBurst;
        /// The rate right now (rad/s), for the HUD's live meter.
        public float Rate { get; private set; }

        public void Reset() { inBurst = false; peakRate = 0; quietUntil = 0; }
        /// Ready for the next burst straight away (the last one did not count).
        public void Rearm() { quietUntil = 0; }

        /// One sample. Returns true (and the burst) when a swing or throw has just finished: the rate has fallen off its peak.
        public bool Ingest(double time, float qx, float qy, float qz, float qw, float rx, float ry, float rz, out Burst burst)
        {
            burst = default;
            float dt = lastTime < 0 ? 0 : (float)(time - lastTime);
            lastTime = time;
            if (dt < 0 || dt > .2f) { inBurst = false; return false; }
            var w = Rotate(qx, qy, qz, qw, new Vector3(rx, ry, rz));
            float rate = w.magnitude;
            Rate = rate;
            Along = Rotate(qx, qy, qz, qw, new Vector3(0, 1, 0));
            if (time < quietUntil) return false;
            if (!inBurst)
            {
                if (rate < Start) return false;
                inBurst = true; peakRate = 0; armTurn = armSweep = roll = 0;
            }
            {
                var along = Rotate(qx, qy, qz, qw, new Vector3(0, 1, 0));     // the phone's long axis, in the room
                float spin = Vector3.Dot(w, along);
                var arm = w - along * spin;
                roll += Mathf.Abs(spin) * dt; armTurn += arm.magnitude * dt; armSweep += Mathf.Abs(arm.z) * dt;
            }
            if (rate > peakRate)
            {
                peakRate = rate; peakTime = time;
                // the swing plane: the phone's top is the bat's barrel; its velocity's vertical share says uppercut (+) or chop (-)
                var r = Rotate(qx, qy, qz, qw, new Vector3(0, 1, 0));
                var v = Vector3.Cross(w, r);
                peakPlane = v.sqrMagnitude > 1e-4f ? Mathf.Clamp(v.z / v.magnitude * 2.2f, -1, 1) : 0;
            }
            if (rate < peakRate * .62f || rate < Start * .6f)
            {
                inBurst = false;
                quietUntil = time + Refractory;
                if (peakRate < Start * 1.5f) return false;     // a twitch, not a swing
                float turned = armTurn + roll;
                burst = new Burst { Peak = peakTime, Rate = peakRate, Plane = peakPlane,
                    Sweep = armTurn > 1e-3f ? armSweep / armTurn : 0, Twist = turned > 1e-3f ? roll / turned : 0, Turn = armTurn };
                return true;
            }
            return false;
        }

        /// Device -> CoreMotion reference frame (the attitude quaternion).
        public static Vector3 Rotate(float qx, float qy, float qz, float qw, Vector3 v)
        {
            var u = new Vector3(qx, qy, qz);
            var t = 2f * Vector3.Cross(u, v);
            return v + qw * t + Vector3.Cross(u, t);
        }
    }
}
