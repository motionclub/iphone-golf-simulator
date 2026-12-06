using System;
using GolfArcade.Tennis;
using UnityEngine;

namespace GolfArcade.Capture
{
    /// LOADING SHOTS 12-05 (Editor/LoadingShotCapture): capture only, never attached by the game. Turns the neck and head onto a point after every animation and pose pass (capture only).
    [DefaultExecutionOrder(31000)]
    public sealed class ShotGaze : MonoBehaviour
    {
        public Transform head, neck;
        public Vector3 localFwd = Vector3.forward, localUp = Vector3.up;
        public Func<Vector3?> Target;
        public float Weight = 1, MaxAngle = 75, NeckShare = .35f;
        /// The steepest the face may look up (a serve toss straight overhead would crank the neck back).
        public float MaxUp = 90;
        public float ErrorBefore, ErrorAfter;
        public static ShotGaze Attach(MatchHeroLook look)
        {
            var g = look.gameObject.AddComponent<ShotGaze>();
            g.head = look.Bone(HumanBodyBones.Head); g.neck = look.Bone(HumanBodyBones.Neck);
            if (!g.head) throw new Exception("hero has no head bone");
            return g;
        }
        public void Calibrate(Vector3 worldFace)
        {
            localFwd = Quaternion.Inverse(head.rotation) * worldFace.normalized;
            localUp = Quaternion.Inverse(head.rotation) * Vector3.up;
        }
        public Vector3 Eye => head.position + head.rotation * localUp * .07f;
        float Error(Vector3 t) => Vector3.Angle(head.rotation * localFwd, t - Eye);
        void Turn(Transform bone, Vector3 t, float share)
        {
            var d = Quaternion.FromToRotation(head.rotation * localFwd, (t - Eye).normalized);
            d.ToAngleAxis(out float a, out Vector3 axis); if (a > 180) a -= 360;
            if (Mathf.Abs(a) < .01f || float.IsNaN(axis.x)) return;
            a = Mathf.Clamp(a, -MaxAngle, MaxAngle) * share * Weight;
            bone.rotation = Quaternion.AngleAxis(a, axis) * bone.rotation;
        }
        void LateUpdate()
        {
            var t = Target?.Invoke(); if (t == null || !head) return;
            ErrorBefore = Error(t.Value);
            var to = t.Value - Eye; float flat = new Vector2(to.x, to.z).magnitude;
            if (MaxUp < 90 && Mathf.Atan2(to.y, flat) * Mathf.Rad2Deg > MaxUp) t = Eye + new Vector3(to.x, flat * Mathf.Tan(MaxUp * Mathf.Deg2Rad), to.z);
            if (Weight > 0)
            {
                if (neck) Turn(neck, t.Value, NeckShare);
                Turn(head, t.Value, 1);
            }
            ErrorAfter = Error(t.Value);
        }
    }
}
