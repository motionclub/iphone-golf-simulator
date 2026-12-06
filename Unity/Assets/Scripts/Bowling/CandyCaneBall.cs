using System;
using UnityEngine;

namespace GolfArcade.Bowling
{
    /// FROSTBITE PEPPERMINT (12-03, Adnan: "the bowling ball is suppose to be a candy cane, like an actual candy cane shape"): the
    /// candy cane ball drawn as a real J-shaped cane. Looks only: the ball that bowls is still the standard one (BowlingLane.BallRadius,
    /// the lane record, the pin deck, the scoring); its own renderers are hidden and this cane is drawn where it is:
    ///   - in the hands: the grip at the ball centre, the shaft out along the arm (away from the shoulder) and the crook curled forward;
    ///   - loose (the lane, the pit, the return): tumbling end over end about the axis across its travel, turned by the distance
    ///     travelled, its lowest point on the ball's bottom so it bounces along the boards;
    ///   - resting (stopped, not held): it eases down to lie flat.
    /// A separate object beside the ball (not a child: BowlingArt.Skin and BowlingHero.AlignHoles read the ball's own mesh filters).
    /// Mesh: Resources/CandyCane/BowlCane.bytes (work/candy-cane-cosmetics/frostbite/build_bowl_frost.py): origin = the grip, +Y up the
    /// shaft to the crook, the crook toward +Z.
    [DefaultExecutionOrder(32000)]   // after BowlingHero (950) and the game have placed the ball this frame
    public sealed class CandyCaneBall : MonoBehaviour
    {
        public const string MeshPath = "CandyCane/BowlCane";
        /// How far the cane travels for one end-over-end turn's radian (bigger = a slower tumble that still reads at 30 fps).
        public static float TumbleRadius = .36f;

        Transform ball; Func<BowlingHero> holder;
        Vector3 pivot; Vector3[] hull;
        Vector3 lastPos, travel = Vector3.forward; float angle; bool hadPos, wasHeld; float blend = 1, still;
        Quaternion from, current = Quaternion.identity; Vector3 fromAt, heldAt;
        /// The top of the crook's tube in the mesh (build_bowl_frost.py: the shaft's top at y .12, the crook radius .075 toward +Z).
        public static readonly Vector3 CrookTop = new Vector3(0, .12f + .075f, .075f);
        Renderer[] ballRenderers;

        /// The cane for `ballView`, or null when its mesh is missing. `bowler`: who holds it now (null = nobody).
        public static CandyCaneBall Make(Transform parent, GameObject ballView, Func<BowlingHero> bowler)
        {
            var mesh = GolfArcade.Game.PartyCosmetics.CosmeticMesh(MeshPath);
            if (!mesh || !ballView) { Debug.LogError("[CandyCaneBall] BowlCane mesh missing"); return null; }
            var go = new GameObject("Candy cane ball");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var c = go.AddComponent<CandyCaneBall>();
            c.ball = ballView.transform; c.holder = bowler;
            c.ballRenderers = ballView.GetComponentsInChildren<Renderer>(true);
            c.pivot = mesh.bounds.center;
            var v = mesh.vertices; c.hull = new Vector3[(v.Length + 5) / 6];
            for (int i = 0; i < c.hull.Length; i++) c.hull[i] = v[i * 6] - c.pivot;
            return c;
        }

        static Material material;
        static Material Material()
        {
            if (material) return material;
            var tex = Resources.Load<Texture2D>("Cosmetics/Cosmetic_candycane");
            if (tex) { tex.wrapModeU = TextureWrapMode.Repeat; tex.wrapModeV = TextureWrapMode.Repeat; }
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Candy cane ball (frostbite)" };
            material.SetTexture("_BaseMap", tex); material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Metallic", 0); material.SetFloat("_Smoothness", .8f);
            return material;
        }

        /// LOCKER 12-04 (Adnan: "the candy cane ball shows up as a bowling ball in the locker when u equip"): the cane on its own, the same
        /// mesh and material, with no ball to follow: the menu hero's hand (MenuSportPose.BowlCane places it with Held). Null when the
        /// mesh is missing. The game's cane (Make / LateUpdate) is untouched.
        public static GameObject Prop(Transform parent)
        {
            var mesh = GolfArcade.Game.PartyCosmetics.CosmeticMesh(MeshPath);
            if (!mesh) { Debug.LogError("[CandyCaneBall] BowlCane mesh missing"); return null; }
            var go = new GameObject("Candy cane ball (menu)");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = Material();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }
        /// The held cane's place (LateUpdate's held hang, for Prop): the crook's top through the fist at `grip` (its tube along the
        /// knuckle line), the cane hanging from it, swung out along the arm away from `shoulder`.
        public static void Held(Vector3 grip, Vector3 knuckles, Vector3 shoulder, out Vector3 origin, out Quaternion rotation)
        {
            var up = Vector3.up; var z = -knuckles;
            var arm = grip - shoulder; arm = arm.sqrMagnitude > 1e-4f ? arm.normalized : -up;
            var hang = (arm * .65f - up * .35f).normalized;
            var y = Vector3.ProjectOnPlane(-hang, z);
            if (y.sqrMagnitude < 1e-4f) y = Vector3.ProjectOnPlane(up, z);
            rotation = Quaternion.LookRotation(z.normalized, y.normalized);
            origin = grip - rotation * CrookTop;
        }

        /// On: the ball's own renderers hide and the cane shows wherever the ball does. Off: the ball comes back.
        public void Wear(bool on)
        {
            gameObject.SetActive(on);
            var hero = holder?.Invoke(); if (hero) hero.CaneHold = on;
            foreach (var r in ballRenderers) if (r) r.enabled = !on;
            hadPos = false; blend = 1;
        }

        void OnDisable() { foreach (var r in ballRenderers) if (r) r.enabled = true; }

        void LateUpdate()
        {
            if (!ball) return;
            bool live = ball.gameObject.activeInHierarchy;
            var mr = GetComponent<MeshRenderer>(); mr.enabled = live;
            if (!live) { hadPos = false; return; }
            foreach (var r in ballRenderers) if (r && r.enabled) r.enabled = false;   // (Skin / LOD swaps may switch them back on)

            var hero = holder?.Invoke();
            if (hero) hero.CaneHold = true;
            bool held = hero && hero.Ball == ball;
            Vector3 c = ball.position, up = Vector3.up;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 step = hadPos ? c - lastPos : Vector3.zero; lastPos = c; hadPos = true;
            if (held != wasHeld) { wasHeld = held; from = current; fromAt = transform.position; blend = 0; }
            blend = Mathf.Min(1, blend + dt / (held ? .25f : .15f));

            Quaternion target; Vector3 originAt;
            if (held && hero.CaneGrip(out var grip, out var palmN, out var knuckles))
            {
                // like an umbrella: the crook's top through the fist (its tube along the knuckle line), the cane hanging from it: straight
                // down when the hand is still, swung out along the arm (away from the shoulder) as the arm swings
                var z = -knuckles;
                var arm = grip - hero.BowlingShoulder; arm = arm.sqrMagnitude > 1e-4f ? arm.normalized : -up;
                var hang = (arm * .65f - up * .35f).normalized;
                var y = Vector3.ProjectOnPlane(-hang, z);
                if (y.sqrMagnitude < 1e-4f) y = Vector3.ProjectOnPlane(up, z);
                target = Quaternion.LookRotation(z.normalized, y.normalized);
                still = 0;
                current = blend < 1 ? Quaternion.Slerp(from, target, Smooth(blend)) : target;
                originAt = grip - current * CrookTop;
                if (blend < 1) originAt = Vector3.Lerp(fromAt, originAt, Smooth(blend));
                heldAt = originAt;
            }
            else if (held)
            {
                // (no grip bones: the grip at the ball centre, the shaft out along the arm)
                var t = hero.transform;
                var shoulder = t.position + up * 1.38f + t.right * .17f;
                var butt = c - shoulder; if (butt.sqrMagnitude < 1e-4f) butt = -up;
                var shaftUp = -butt.normalized;
                var crook = Vector3.ProjectOnPlane(t.forward, shaftUp); if (crook.sqrMagnitude < 1e-4f) crook = Vector3.ProjectOnPlane(-t.up, shaftUp);
                target = Quaternion.LookRotation(crook.normalized, shaftUp);
                still = 0;
                current = blend < 1 ? Quaternion.Slerp(from, target, Smooth(blend)) : target;
                originAt = heldAt = c;
            }
            else
            {
                var flat = new Vector3(step.x, 0, step.z);
                float speed = flat.magnitude / dt;
                if (speed > .4f) { travel = Vector3.Slerp(travel, flat.normalized, Mathf.Min(1, dt * 10)); still = 0; }
                else still += dt;
                angle += flat.magnitude / TumbleRadius * Mathf.Rad2Deg;
                var axis = Vector3.Cross(up, travel).normalized;
                // the J stands in the plane of travel, crook first, and turns end over end about the axis across it
                var tumble = Quaternion.AngleAxis(angle, axis) * Quaternion.LookRotation(travel, up);
                // at rest it lies down flat (the J's plane on the floor), the tumble's heading kept
                var lying = Quaternion.LookRotation(axis, travel);   // the shaft along the heading, the crook to the side, flat
                float rest = Mathf.SmoothStep(0, 1, (still - .15f) / .35f);
                target = rest > 0 ? Quaternion.Slerp(tumble, lying, rest) : tumble;
                if (rest >= 1) angle = 0;
                current = blend < 1 ? Quaternion.Slerp(from, target, Smooth(blend)) : target;
                // the lowest point of the cane on the ball's bottom
                float low = float.MaxValue;
                foreach (var p in hull) { float y = (current * p).y; if (y < low) low = y; }
                var pivotAt = new Vector3(c.x, c.y - BowlingLane.BallRadius - low + .002f, c.z);
                originAt = pivotAt - current * pivot;
                // (the hand-off from the hands: start from where the grip was)
                if (blend < 1) originAt = Vector3.Lerp(fromAt, originAt, Smooth(blend));
            }
            transform.SetPositionAndRotation(originAt, current);
        }

        static float Smooth(float x) => x * x * (3 - 2 * x);
    }
}
