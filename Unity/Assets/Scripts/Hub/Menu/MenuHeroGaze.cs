using UnityEngine;
using GolfArcade.Tennis;

namespace GolfArcade.Hub
{
    /// HERO PRESENCE (2026-11-11): on the menu the hero looked over the viewer's head (the menu camera sits low). The head now turns
    /// toward the menu camera, clamped, after the idle has posed it. HERO_PRESENCE=0 or MENU_GAZE=0 switches it off.
    /// MENU POSES 12-02 (proposal clone, work/menu-poses-1202): the shipped version aimed "the head bone's most level axis that faces the
    /// camera" at the lens. That bone axis is not the face's line of sight, so the face ended up pitched above the lens (chin up). With
    /// Fix on (MENU_GAZE_FIX!=0) the face's own forward is taken from the skinned body's bind pose (FaceAim), the turn is shared by the neck
    /// and the head, the roll is levelled and a small drift keeps it alive.
    [DefaultExecutionOrder(1050)]
    public sealed class MenuHeroGaze : MonoBehaviour
    {
        /// ACTION POSES 12-02: the clip's own head (the head follows the action).
        public static bool Suspend;
        public static bool Fix = System.Environment.GetEnvironmentVariable("MENU_GAZE_FIX") != "0";
        Camera cam; HubPlayer player; MatchHeroLook look; Transform head; int axis = -1; float weight;
        public FaceAim Face { get; private set; }
        public static MenuHeroGaze Attach(HubPlayer player, Camera cam)
        {
            if (!HeroShoeShape.Presence || System.Environment.GetEnvironmentVariable("MENU_GAZE") == "0" || !player || !cam) return null;
            var have = player.GetComponent<MenuHeroGaze>(); if (have) return have;
            var g = player.gameObject.AddComponent<MenuHeroGaze>(); g.cam = cam; g.player = player;
            return g;
        }
        static Vector3 Axis(Transform t, int i) => i switch { 0 => t.forward, 1 => -t.forward, 2 => t.up, 3 => -t.up, 4 => t.right, _ => -t.right };
        void LateUpdate()
        {
            if (!cam || !player || Suspend) return;
            var pose = player.GetComponent<GolfArcade.Hub.Menu.MenuSportPose>(); if (pose && pose.variant == 'X' && pose.Follow) return;   // the head follows the action
            if (!look || look != player.look) { look = player.look; head = null; axis = -1; Face = null; weight = 0; }
            if (!look || !look.gameObject.activeInHierarchy) return;
            if (Face == null) Face = FaceAim.For(look);
            if (!head) head = look.Bone(HumanBodyBones.Head);
            if (!head) return;
            weight = Mathf.MoveTowards(weight, 1, Time.unscaledDeltaTime * 1.5f);
            // ACTION LOOK 12-05: an action pose's eyes go where the shot goes (the serve's toss, the lane), not to the lens
            if (Fix && Face != null && pose && pose.enabled && pose.ActionLook(look, out var shot)) { Face.Aim(shot, null, weight, Time.unscaledTime, GolfArcade.Hub.Menu.MenuSportPose.ActionLookMax, bias: false); return; }
            if (Fix && Face != null) { Face.Aim(cam.transform.position, cam.transform, weight, Time.unscaledTime, pose && pose.enabled && pose.variant == 'X' ? GolfArcade.Hub.Menu.MenuSportPose.ActionGazeMax : -1); return; }
            var toCam = cam.transform.position - head.position; var flat = toCam; flat.y = 0; if (flat.sqrMagnitude < 1e-6f) return; flat.Normalize();
            if (axis < 0)
            {
                // which of the head bone's axes is the face: the most level one that points at the camera (the menu hero stands facing it)
                float best = -2;
                for (int i = 0; i < 6; i++) { var a = Axis(head, i); if (Mathf.Abs(a.y) > .75f) continue; float d = Vector3.Dot(new Vector3(a.x, 0, a.z).normalized, flat); if (d > best) { best = d; axis = i; } }
                if (best < .5f) { axis = -1; return; }
                if (Face != null) Debug.Log($"[MenuGaze] shipped axis {axis}: {Vector3.Angle(Axis(head, axis), Face.FaceDir):0.0} deg off the bind-pose face line");
            }
            Quaternion.FromToRotation(Axis(head, axis), toCam.normalized).ToAngleAxis(out float angle, out var about); if (angle > 180) angle -= 360;
            head.rotation = Quaternion.AngleAxis(Mathf.Clamp(angle * .85f, -32, 32) * weight, about) * head.rotation;
        }
    }

    /// The face's line of sight on any MatchHeroLook, from the bind pose of the skinned mesh that carries the head: in the bind the hero
    /// stands upright and looks straight ahead, so the model's front (heel to toe) and up (hips to head) at bind, carried into the head
    /// bone's space, are the face's forward and up whatever the clips do to the head bone.
    public sealed class FaceAim
    {
        public Transform head, neck; Vector3 faceLocal, upLocal;
        public Vector3 FaceDir => head.rotation * faceLocal;
        public Vector3 FaceUp => head.rotation * upLocal;
        public static float MaxDeg = 34, NeckShare = .4f, Drift = 1;
        /// Degrees below the lens the face line is aimed (MENU_GAZE_PITCH): the low menu camera looks up at the face, so a face aimed
        /// exactly at the lens still shows its underside (chin and nostrils) and reads as looking over the viewer.
        public static float PitchBias = float.TryParse(System.Environment.GetEnvironmentVariable("MENU_GAZE_PITCH"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pb) ? pb : 10;

        public static FaceAim For(MatchHeroLook look)
        {
            if (!look) return null;
            var head = look.Bone(HumanBodyBones.Head); if (!head) return null;
            if (!BindFrame(look, head, out var fl, out var ul)) return null;
            return new FaceAim { head = head, neck = look.Bone(HumanBodyBones.Neck), faceLocal = fl, upLocal = ul };
        }

        /// MENU POSES 12-02: the model's front (heel to toe) and up (hips to head) at bind, in `bone`'s own space: the bone's front whatever the pose.
        public static bool BindFrame(MatchHeroLook look, Transform bone, out Vector3 frontLocal, out Vector3 upLocal)
        {
            frontLocal = upLocal = Vector3.zero;
            if (!look || !bone) return false;
            SkinnedMeshRenderer smr = null;
            foreach (var s in look.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!s.sharedMesh || s.bones == null) continue;
                int i = System.Array.IndexOf(s.bones, bone); if (i < 0 || i >= s.sharedMesh.bindposes.Length) continue;
                smr = s; if (s == look.body) break;
            }
            if (!smr) return false;
            var bp = smr.sharedMesh.bindposes; var bones = smr.bones;
            Matrix4x4? Bind(Transform b) { if (!b) return null; int i = System.Array.IndexOf(bones, b); return i >= 0 && i < bp.Length ? bp[i].inverse : (Matrix4x4?)null; }
            var bb = Bind(bone).Value;
            Vector3 P(Matrix4x4 m) => m.GetColumn(3);
            Vector3 upMesh = smr.transform.InverseTransformDirection(look.transform.up);
            var hb = Bind(look.Bone(HumanBodyBones.Head)); var hips = Bind(look.Bone(HumanBodyBones.Hips));
            if (hb.HasValue && hips.HasValue) upMesh = (P(hb.Value) - P(hips.Value)).normalized;
            Vector3 fwdMesh = smr.transform.InverseTransformDirection(look.transform.forward);
            var lf = Bind(look.Bone(HumanBodyBones.LeftFoot)); var lt = Bind(look.Bone(HumanBodyBones.LeftToes));
            var rf = Bind(look.Bone(HumanBodyBones.RightFoot)); var rt = Bind(look.Bone(HumanBodyBones.RightToes));
            if (lf.HasValue && lt.HasValue && rf.HasValue && rt.HasValue)
            {
                var toe = (P(lt.Value) - P(lf.Value)) + (P(rt.Value) - P(rf.Value));
                toe = Vector3.ProjectOnPlane(toe, upMesh); if (toe.sqrMagnitude > 1e-8f) fwdMesh = toe.normalized;
            }
            fwdMesh = Vector3.ProjectOnPlane(fwdMesh, upMesh).normalized;
            var rb = Quaternion.LookRotation(bb.GetColumn(2), bb.GetColumn(1));   // the bone's rotation in mesh space at bind
            frontLocal = (Quaternion.Inverse(rb) * fwdMesh).normalized;
            upLocal = (Quaternion.Inverse(rb) * upMesh).normalized;
            return true;
        }

        /// Degrees the face points above (+) / below (-) the lens (x), and beside it (y).
        public Vector2 Error(Vector3 lens)
        {
            var want = (lens - head.position).normalized; var face = FaceDir;
            float elevFace = Mathf.Asin(Mathf.Clamp(face.y, -1, 1)) * Mathf.Rad2Deg, elevWant = Mathf.Asin(Mathf.Clamp(want.y, -1, 1)) * Mathf.Rad2Deg;
            float yaw = Vector3.SignedAngle(new Vector3(want.x, 0, want.z), new Vector3(face.x, 0, face.z), Vector3.up);
            return new Vector2(elevFace - elevWant, yaw);
        }

        /// Face to the lens: the neck takes `NeckShare` of the turn, the head the rest (clamped), the roll levelled; a slow drift of about a degree.
        public void Aim(Vector3 lens, Transform camT, float weight, float time, float maxDeg = -1, bool bias = true)
        {
            if (!head) return; if (maxDeg < 0) maxDeg = MaxDeg;
            if (bias && PitchBias != 0) { var dl = lens - head.position; var ax = Vector3.Cross(Vector3.up, dl); if (ax.sqrMagnitude > 1e-8f) lens = head.position + Quaternion.AngleAxis(PitchBias, ax.normalized) * dl; }
            if (camT && Drift > 0) lens += camT.right * (Mathf.Sin(time * .37f) * .06f * Drift) + camT.up * (Mathf.Sin(time * .29f + 1.1f) * .035f * Drift);
            void Turn(Transform bone, float share)
            {
                if (!bone) return;
                var want = (lens - head.position).normalized;
                Quaternion.FromToRotation(FaceDir, want).ToAngleAxis(out float a, out var about); if (a > 180) a -= 360;
                if (Mathf.Abs(a) < .01f) return;
                bone.rotation = Quaternion.AngleAxis(Mathf.Clamp(a * share, -maxDeg, maxDeg) * weight, about) * bone.rotation;
            }
            Turn(neck, NeckShare);
            Turn(head, 1);
            // level: the face's up toward the world's up about the line of sight (a tilted head reads as "looking past you")
            var face = FaceDir; var have = Vector3.ProjectOnPlane(FaceUp, face); var wantUp = Vector3.ProjectOnPlane(Vector3.up, face);
            if (have.sqrMagnitude > 1e-6f && wantUp.sqrMagnitude > 1e-6f)
                head.rotation = Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(have, wantUp, face), -10, 10) * .8f * weight, face) * head.rotation;
        }
    }
}
