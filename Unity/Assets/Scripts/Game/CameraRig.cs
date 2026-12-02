using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GolfArcade.Game
{
    /// Wii Sports framing: over the golfer's shoulder looking down the aim line while you set
    /// up, then chasing the ball from behind through the air, then a hold on where it stopped.
    public sealed class CameraRig : MonoBehaviour
    {
        public Camera Camera { get; private set; }

        Vector3 targetPosition, targetLookAt;
        float positionLag = 0.12f, lookLag = 0.08f;
        Vector3 positionVelocity, lookVelocity;
        Vector3 lookAt;
        bool snap = true;
        // The lens: a zoom on top of whatever field of view the camera was given (the phone's
        // 60°, the big screen's 42°), in tan space so 2× halves the window either way. The
        // base is re-read whenever the zoom is at rest, so a change of screen is picked up.
        float zoom = 1f, targetZoom = 1f, zoomVelocity, baseFov = 60f;
        float addressZoom = 1f;   // map-polish 11-24: the address lens (a long lens from further back on a raised rock-stack tee)
        bool zooming;
        // the bank: a few degrees of roll the cinematic chase leans into its turns with
        float roll, targetRoll, rollVelocity;
        const float ZoomLag = 0.35f;

        public static CameraRig Create()
        {
            var go = new GameObject("Camera Rig");
            var rig = go.AddComponent<CameraRig>();
            rig.Camera = go.AddComponent<Camera>();
            go.tag = "MainCamera";
            rig.Camera.fieldOfView = 60; // portrait phone: tall and narrow, so open it up
            rig.Camera.nearClipPlane = 0.05f;
            rig.Camera.farClipPlane = GolfArcade.Course.HoleAtmosphere.FarClip;
            rig.Camera.clearFlags = CameraClearFlags.Skybox;
            rig.Camera.backgroundColor = new Color(0.55f, 0.78f, 0.95f);
            rig.Camera.depthTextureMode |= DepthTextureMode.Depth;
            rig.Camera.GetUniversalAdditionalCameraData().requiresDepthTexture = true;
            GolfArcade.Tennis.TennisLook.SetupPost(rig.Camera);
            go.AddComponent<AudioListener>();
            return rig;
        }

        /// Close third-person address: the whole golfer sits left of the ball, with the
        /// target line and course ahead. The camera stays near shoulder height.
        public void FrameAddress(Vector3 ball, Vector3 aimDirection, bool putting, float look = 0, Vector3? pin = null)
        {
            aimDirection = GroundDirection(aimDirection);
            var right = Vector3.Cross(Vector3.up, aimDirection);
            bool portrait = Camera.aspect < 1.2f;
            float back = portrait ? (putting ? 4.4f : 4.65f) : (putting ? 3.3f : 3.85f);
            targetPosition = ball - aimDirection * back + right * (portrait ? -.2f : .55f) + Vector3.up * (portrait ? 2.45f : 2.05f);
            targetLookAt = ball + aimDirection * (portrait ? 2.1f : 3f) + Vector3.up * (portrait ? .8f : .95f);
            var course = Course.HoleView.Current;
            if (portrait && !putting && Course.GolfCoastalComposition.Enabled && course && course.Hole.Number is 9 or 12)
            {
                var fromTee = ball - Course.HoleView.ToWorld(course.Hole.Tee); fromTee.y = 0;
                if (fromTee.sqrMagnitude < 24f * 24f)
                {
                    // Rise above the near turf lip so the coastal opening reads
                    // during ordinary play. Preserve the lens and downward aim angle.
                    targetPosition += Vector3.up * (course.Hole.Number==9 ? .8f : .9f);
                    if(course.Hole.Number==9) targetLookAt-=right*1.15f;
                    if(course.Hole.Number==12 && (GolfArcade.EnvironmentArt.DreamGolfGarden.Enabled || System.Environment.GetEnvironmentVariable("GOLF_DREAM_CAMERA")=="1"))
                    {
                        // The island's green rises above the tee. Frame the world
                        // beyond that wall while the ball stays above phone controls.
                        targetPosition=ball-aimDirection*7f-right*.2f+Vector3.up*4.2f;
                        targetLookAt=ball+aimDirection*5f+Vector3.up*1.05f;
                    }
                }
            }
            addressZoom = 1f;
            Look(ball, aimDirection, look, pin, 14f, 5f);
            ClearGround();
            cueUp = Vector3.up; targetRoll = 0;
            positionLag = 0.35f; lookLag = 0.3f;
        }

        /// The joystick pushed up or down while aiming (`look` -1..1): up, the camera climbs and
        /// backs off and the view swings out to the pin, so it can be found over a rise or down
        /// a long hole; down, it comes in low over the ball. `climb` and `backOff` are how far up
        /// and back a full push goes (more climb for a pin higher than the ball).
        void Look(Vector3 ball, Vector3 aimDirection, float look, Vector3? pin, float climb, float backOff)
        {
            if (look > 0)
            {
                // a pin up on a summit or a terrace needs the camera up level with it to be seen
                float above = pin.HasValue ? Mathf.Max(0f, pin.Value.y - ball.y) : 0f;
                targetPosition += Vector3.up * ((climb + above) * look) - aimDirection * (backOff * look);
                // 11-24 (Adnan: "when zoomed up you cant move to the right"): the view looks down the aim, as far out as the pin and
                // at its height, rather than fixed on the pin, so turning the aim in the aerial view turns the view with it.
                // (aimed at the pin, it is the same view as before)
                float reach = 150f, height = ball.y;
                if (pin.HasValue) { var flat = pin.Value - ball; flat.y = 0; reach = Mathf.Max(20f, flat.magnitude); height = pin.Value.y; }
                var towards = ball + aimDirection * reach; towards.y = height;
                targetLookAt = Vector3.Lerp(targetLookAt, towards + Vector3.up * 1.5f, 0.85f * look);
            }
            else if (look < 0)
            {
                float down = -look;
                targetPosition = Vector3.Lerp(targetPosition, ball - aimDirection * 3.5f + Vector3.up * 2.2f, 0.6f * down);
                targetLookAt = Vector3.Lerp(targetLookAt, ball + aimDirection * 1.5f, 0.6f * down);
            }
        }

        /// Reading a putt: low and a little behind the ball on the side away from the golfer,
        /// so the golfer frames the left edge and the line to the hole is clear — ball, break,
        /// cup — with the whole read in view, and it stays put while the putt rolls.
        public void FrameGreen(Vector3 ball, Vector3 aimDirection, float distanceToPin, float look = 0, Vector3? pin = null)
        {
            aimDirection = GroundDirection(aimDirection);
            var right = Vector3.Cross(Vector3.up, aimDirection);
            targetPosition = ball + right * .65f - aimDirection * 3.8f + Vector3.up * 2.5f;
            targetLookAt = ball + aimDirection * Mathf.Clamp(distanceToPin * .4f, 2f, 4f) + Vector3.up * .35f;
            Look(ball, aimDirection, look, pin, 7f, 3f);
            ClearGround();
            cueUp = Vector3.up; targetRoll = 0;
            positionLag = 0.35f; lookLag = 0.3f;
        }

        /// Return to the exact address composition, so the result feels like part of the shot.
        public void FrameGolfParty(Vector3 origin,Vector3 direction,bool result) {
            RestoreFov();ResetZoom();direction=GroundDirection(direction);
            float back=Camera.aspect<1.2f?10.5f:7.5f;
            var center=origin-direction*1.3f;
            targetPosition=center+direction*(result?back:-back)+Vector3.up*3.4f;
            targetLookAt=center+Vector3.up*.85f;
            cueUp=Vector3.up;targetRoll=0;shotFrame=povThisFrame=false;
            positionLag=.22f;lookLag=.22f;ClearGround();
        }

        public void FrameShotResult()
        {
            RestoreFov(); ResetZoom();
            targetPosition = launchCamera;
            targetLookAt = launchLook;
            cueUp = Vector3.up; targetRoll = 0;
            shotFrame = povThisFrame = false;
        }

        /// Face the player after rest; leave the right-hand result card and phone footer clear.
        float resultAspect;
        public void FrameCharacterResult(Transform golfer)
        {
            if (Mathf.Abs(resultAspect-Camera.aspect)>.01f) SnapNext();
            resultAspect=Camera.aspect;
            bool portrait=Camera.aspect<1.2f;
            var facing=GroundDirection(golfer.forward);
            FrameStage(golfer.position,facing,0,portrait?.29f:.16f,portrait?.76f:.82f,4f);
            var right=Vector3.Cross(Vector3.up,-facing);
            float distance=Vector3.Distance(targetPosition,targetLookAt);
            float halfWidth=distance*Mathf.Tan(Camera.fieldOfView*Mathf.Deg2Rad/2)*Camera.aspect;
            var shift=right*halfWidth*(portrait?.14f:.34f);
            targetPosition+=shift;targetLookAt+=shift;
            shotFrame=povThisFrame=false;cueUp=Vector3.up;targetRoll=0;
        }

        public bool LandingView { get; private set; }
        Vector3 landingCamera;
        public const float LaunchHoldSeconds = 1.5f;
        public const float FollowTransitionSeconds = .28f;
        Vector3 launchCamera, launchLook, flightDirection;
        Vector3 flightBall;
        bool shotFrame;

        static Vector3 GroundDirection(Vector3 direction)
        {
            direction.y = 0;
            return direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.forward;
        }

        void ClearGround()
        {
            float floor = (float)Course.HoleView.GroundHeight(Course.HoleView.ToCourse(targetPosition)) + .65f;
            targetPosition.y = Mathf.Max(targetPosition.y, floor);
        }

        /// Keep the ground out of the line from the camera to `subject`: the camera rises until that line clears the ground
        /// under it by a margin. 12-01 (Adnan, Cliffside: "weird flashing light"): a ball that ran off a green into the sea was
        /// chased down the cliff to the water, and the camera skimmed the cliff top and the waterline, the picture flicking
        /// between grass and sea every few frames. Now it stops at the edge and looks down at the ball.
        void ClearSight(Vector3 subject)
        {
            const float margin = 1.2f, most = 30f;
            var from = targetPosition;
            float need = from.y, highest = float.MinValue;
            for (int i = 1; i <= 8; i++)
            {
                float f = i / 10f;   // (up to 0.8 of the way: the ground right under the ball is the ball's own)
                var p = Vector3.Lerp(from, subject, f);
                float g = (float)Course.HoleView.GroundHeight(Course.HoleView.ToCourse(p)) + margin;
                highest = Mathf.Max(highest, g);
                if (Mathf.Lerp(from.y, subject.y, f) < g) need = Mathf.Max(need, (g - subject.y * f) / (1 - f));
            }
            targetPosition.y = Mathf.Min(need, Mathf.Max(from.y, highest) + most);
        }

        /// Keep the strike's heading for the whole shot, including bounce, cup and runout.
        /// Capturing the current pose lets the launch view lead into the chase without a cut.
        public void BeginShot(Vector3 direction)
        {
            LandingView=false; BroadcastStage=0; chasePrevTime=-1;
            launchCamera = transform.position;
            launchLook = lookAt;
            flightDirection = GroundDirection(direction);
            positionVelocity = lookVelocity = Vector3.zero;
            cueUp = Vector3.up;
            targetRoll = 0;
            povThisFrame = false;
        }

        // ---- The broadcast shot (work/golf-flow-camera/REFERENCES.md: tour coverage of a tee shot and of a holed putt) ----
        // A full shot is three set-ups joined by cuts, never a swoop: the address camera stays where it is behind the golfer and
        // tilts up after the ball while the golfer holds the finish (the post-swing hold); a long lens chases the ball through the
        // air (the follow); a static camera off to the side of where it comes down picks it up a second before touchdown and pans
        // with the bounce and the roll (the landing camera), and holds on it at rest (the post-shot hold). A putt never leaves the
        // address camera: it eases its look along the line to the cup, and the golfer fades out of the way (GolferFade).

        /// The post-swing hold, at least this long (seconds after contact) and longer on a long flight.
        public const float BroadcastHoldSeconds = 1.3f, BroadcastLongHoldSeconds = 1.9f;
        /// The landing camera picks the ball up this long before it first comes down.
        public const float BroadcastLandingLead = 1.1f;
        /// Which of the three a full shot is on: 0 the hold, 1 the follow, 2 the landing camera.
        public int BroadcastStage { get; private set; }
        Vector3 landingAnchor;

        /// One frame of the broadcast shot camera. `ball` where it is; `landing` and `rest` where it first comes down and where
        /// it stops (world); `sinceLaunch` seconds since contact, `toLanding` seconds until it first comes down (negative after),
        /// `flight` the seconds it is in the air.
        public void BroadcastShot(Vector3 ball, Vector3 landing, Vector3 rest, Vector3 cup, float sinceLaunch, float toLanding, float flight, bool putting)
        {
            shotFrame = false; povThisFrame = false; cueUp = Vector3.up; targetRoll = 0;
            if (putting)
            {
                // the address view holds; its eyes ease along the line so the ball and the cup both stay in the picture
                BroadcastStage = 0;
                targetPosition = launchCamera;
                var along = Vector3.Lerp(ball, cup, .45f);
                float w = Mathf.SmoothStep(0, 1, Mathf.Clamp01((sinceLaunch - .25f) / 1.2f));
                targetLookAt = Vector3.Lerp(launchLook, new Vector3(along.x, Mathf.Lerp(launchLook.y, along.y + .2f, .5f), along.z), .55f * w);
                positionLag = .5f; lookLag = .45f; targetZoom = 1f;
                return;
            }
            if (ChaseCamera) { Chase(ball, sinceLaunch); ClearGround(); ClearSight(ball); return; }
            float hold = flight > 4.5f ? BroadcastLongHoldSeconds : BroadcastHoldSeconds;
            var right = Vector3.Cross(Vector3.up, flightDirection);
            int stage = sinceLaunch < hold && toLanding > BroadcastLandingLead ? 0 : toLanding > BroadcastLandingLead ? 1 : 2;
            if (sinceLaunch < .9f) stage = 0;   // a chip or a topped shot: the hold sees it all
            if (stage < BroadcastStage) stage = BroadcastStage;   // never back
            if (stage != BroadcastStage)
            {
                BroadcastStage = stage; SnapNext();
                if (stage == 2)
                {
                    // off to the side of the run-out, back toward the tee a little, high enough to see the ground it lands on
                    LandingView = true;
                    var mid = Vector3.Lerp(landing, rest, .4f);
                    float run = Vector3.Distance(new Vector3(landing.x, 0, landing.z), new Vector3(rest.x, 0, rest.z));
                    float side = Mathf.Clamp(run * .55f + 13f, 14f, 30f);
                    float sign = SideWithView(mid, right, side);
                    landingAnchor = mid + right * side * sign - flightDirection * side * .45f + Vector3.up * (5f + side * .25f);
                }
            }
            if (stage == 0)
            {
                // the address camera stays put; it tilts up after the ball, the golfer still in the bottom of the picture
                targetPosition = launchCamera;
                float w = Mathf.SmoothStep(0, 1, Mathf.Clamp01(sinceLaunch / .45f));
                targetLookAt = Vector3.Lerp(launchLook, ball, .5f * w);
                positionLag = .3f; lookLag = .12f; targetZoom = 1f;
            }
            else if (stage == 1)
            {
                // the long lens behind and above the ball
                targetPosition = ball - flightDirection * 26f + right * 2.2f + Vector3.up * 7f;
                targetLookAt = ball + flightDirection * 2f;
                positionLag = .08f; lookLag = .06f; targetZoom = 1.25f;
                shotFrame = true; flightBall = ball;
            }
            else
            {
                // the landing camera does not travel: it waits on the spot the ball comes down on, then pans with the run-out,
                // the ground round the ball in the picture (a broadcast's landing shot is wide enough to read the bounce)
                targetPosition = landingAnchor;
                targetLookAt = Vector3.Lerp(ball, landing, .5f * Mathf.Clamp01(toLanding / BroadcastLandingLead));
                positionLag = .6f; lookLag = .2f;
                float d = Vector3.Distance(landingAnchor, ball);
                FrameWindow(d, 24f, 24f);
            }
            ClearGround();
        }

        // ---- The chase camera (map-polish 11-23, GOLF_CHASE_CAM=1): instead of the long lens and the side landing camera, a
        // third-person camera rides just behind and above the ball the whole way (an action-game follow cam): it cuts in a
        // beat after contact, steers with the ball's ground heading (so it swings round with a hook or a kick), keeps the ball
        // a little below the middle of the picture with the ground ahead in view, and stays on it through bounce and roll.
        public static bool ChaseCamera => System.Environment.GetEnvironmentVariable("GOLF_CHASE_CAM") != "0";   // 11-24 merge: on in the game
        Vector3 chasePrev, chaseHeading; float chasePrevTime = -1;
        /// Round 2 (11-23): hold the address view for the swing finish while the lens pushes in on the ball, then a smooth
        /// fly-in to the chase pose (no cut), and a higher chase.
        public const float ChaseHold = 1.5f, ChaseFlyIn = .7f;
        void Chase(Vector3 ball, float sinceLaunch)
        {
            BroadcastStage = 1; LandingView = false;
            // track the ball's ground heading from the very first frame (the fly-in needs where it is going)
            if (chasePrevTime < 0) { chasePrev = ball; chasePrevTime = sinceLaunch - .016f; chaseHeading = flightDirection; }
            float dt = Mathf.Max(1e-3f, sinceLaunch - chasePrevTime);
            var v = (ball - chasePrev) / dt; chasePrev = ball; chasePrevTime = sinceLaunch;
            var ground = new Vector3(v.x, 0, v.z); float speed = ground.magnitude;
            if (speed > .4f) chaseHeading = Vector3.Slerp(chaseHeading, ground / speed, 1f - Mathf.Exp(-dt / .35f)).normalized;
            float climb = Mathf.Clamp(v.y / Mathf.Max(speed, 1f), -1f, 1f);
            float back = Mathf.Lerp(5.5f, 9f, Mathf.Clamp01(speed / 50f)), up = 2.4f + Mathf.Max(0, -climb) * 1.8f;
            var right = Vector3.Cross(Vector3.up, chaseHeading);
            var chasePos = ball - chaseHeading * back + Vector3.up * up + right * .6f;
            var chaseLook = ball + chaseHeading * Mathf.Lerp(3f, 9f, Mathf.Clamp01(speed / 50f)) + Vector3.up * (climb * 2.5f - .6f);
            if (sinceLaunch < ChaseHold)
            {
                // the swing finish: the address camera stays; its eyes follow the ball up and the lens pushes in on it
                targetPosition = launchCamera;
                float w = Mathf.SmoothStep(0, 1, Mathf.Clamp01(sinceLaunch / .5f));
                targetLookAt = Vector3.Lerp(launchLook, ball, .55f * w);
                positionLag = .3f; lookLag = .1f;
                targetZoom = Mathf.Lerp(addressZoom, Mathf.Max(1.6f, addressZoom * 1.25f), Mathf.SmoothStep(0, 1, Mathf.Clamp01((sinceLaunch - .5f) / 1.0f)));
                return;
            }
            float k = Mathf.SmoothStep(0, 1, Mathf.Clamp01((sinceLaunch - ChaseHold) / ChaseFlyIn));
            if (k < 1f)
            {
                // the fly-in: from the address camera along a gentle arc down onto the ball's tail
                var arc = Vector3.up * Mathf.Sin(k * Mathf.PI) * 6f;
                targetPosition = Vector3.Lerp(launchCamera, chasePos, k) + arc;
                targetLookAt = Vector3.Lerp(ball, chaseLook, k * k);
                positionLag = .02f; lookLag = .03f; targetZoom = Mathf.Lerp(Mathf.Max(1.6f, addressZoom * 1.25f), .9f, k);
                return;
            }
            targetPosition = chasePos; targetLookAt = chaseLook;
            positionLag = .05f; lookLag = .05f; targetZoom = .9f;
            shotFrame = true; flightBall = ball; flightDirection = chaseHeading;
        }

        /// +1 or -1: the side of the line a landing camera at `mid` + right × `side` sees from best (the lower ground, so a
        /// bank does not fill the lens).
        static float SideWithView(Vector3 mid, Vector3 right, float side)
        {
            float GroundAt(Vector3 p) => (float)Course.HoleView.GroundHeight(Course.HoleView.ToCourse(p));
            float r = GroundAt(mid + right * side), l = GroundAt(mid - right * side);
            return r <= l + 1.5f ? 1f : -1f;
        }

        /// The post-shot hold: the camera that saw the ball stop stays where it is and settles its eyes on it.
        public void HoldOnRest(Vector3 ball)
        {
            RestoreFov();
            targetLookAt = ball + Vector3.up * .3f;
            positionLag = .8f; lookLag = .45f;
            cueUp = Vector3.up; targetRoll = 0; shotFrame = povThisFrame = false;
        }

        /// Zoom so a window `window` yards tall around something `distance` away fills the
        /// frame — the long lens a broadcast follows a ball with — never tighter than `minFov`.
        void FrameWindow(float distance, float window, float minFov)
        {
            float wanted = Mathf.Clamp(2f * Mathf.Atan(window / (2f * Mathf.Max(distance, 1f))) * Mathf.Rad2Deg, minFov, baseFov);
            targetZoom = Mathf.Tan(baseFov * Mathf.Deg2Rad / 2f) / Mathf.Tan(wanted * Mathf.Deg2Rad / 2f);
        }

        // ---- The shot camera, from the air: at the strike the camera cranes up and back from
        // the address view into the sky behind the tee, a little off the line so the ball's arc
        // reads across the hole rather than straight away, looking down the fairway to where it
        // will come down; then it follows down the line, staying well behind and above the ball,
        // closing in and coming lower (but never low) as the ball does, so the landing is seen
        // from above; once the ball is down it looks down on it as it runs out. Nothing is keyed
        // to the ball's frame-to-frame motion: position comes off how far along the line the ball
        // is, smoothed long.

        /// One frame of it: `ball` where it is, `origin` where it was struck, `landing` where it
        /// first comes down, `line` the shot's direction over the ground; `along` how far down
        /// the line the ball is and `carry` how far the landing is; `down` once it has landed;
        /// `since` seconds since this camera took over (the crane up is slower than the follow).
        public void Drone(Vector3 ball, Vector3 origin, Vector3 landing, Vector3 line, float along, float carry, bool down, float since = 10f)
        {
            line.y = 0;
            if (line.sqrMagnitude < 1e-4f) line = transform.forward; line.y = 0; line.Normalize();
            carry = Mathf.Max(carry, 1f);
            float s = Mathf.SmoothStep(0, 1, Mathf.Clamp01(along / carry));
            float farBack = Mathf.Clamp(carry * 0.2f, 14f, 46f), farUp = Mathf.Clamp(carry * 0.2f, 16f, 46f);
            float nearBack = Mathf.Clamp(carry * 0.08f, 11f, 22f), nearUp = Mathf.Clamp(carry * 0.075f, 11f, 20f);
            float back = Mathf.Lerp(farBack, nearBack, s), up = Mathf.Lerp(farUp, nearUp, s);
            var right = Vector3.Cross(Vector3.up, line);
            float side = Mathf.Clamp(carry * 0.05f, 3f, 11f);
            float camAlong = Mathf.Max(along - back, -farBack);
            var flat = origin + line * camAlong + right * side;
            float ground = (float)Course.HoleView.GroundHeight(Course.HoleView.ToCourse(flat));
            targetPosition = new Vector3(flat.x, Mathf.Max(ground, origin.y - 2f) + up, flat.z);
            // in the air: down the fairway ahead of the ball toward the landing, drawn onto the
            // ball as it comes down; down: just past the ball
            var ahead = origin + line * Mathf.Lerp(along, carry, 0.6f); ahead.y = landing.y;
            targetLookAt = down ? ball + line * 4f : Vector3.Lerp(ahead, ball, 0.3f + 0.35f * s);
            // the crane up and back from the address view is long and soft; the follow is quicker
            positionLag = Mathf.Lerp(0.9f, 0.5f, Mathf.Clamp01(since / 1.4f)); lookLag = 0.35f;
            float floor = (float)Course.HoleView.GroundHeight(Course.HoleView.ToCourse(targetPosition)) + 1.8f;
            if (targetPosition.y < floor) targetPosition.y = floor;
            targetZoom = 1f; targetRoll = 0f;
        }

        // ---- Codex's ball POV (Hole_12_Cinematic.blend, CAM_Ball_POV), for an approach that comes
        // down by the pin. His camera rides a fixed offset from the ball on the tee→cup line —
        // 4 m back, 2.5 m to the right so the trail never crosses the lens, 7 m up — on a 24 mm
        // lens, looking 44.7° down, with the ball big and low on the left (35 % across the frame)
        // and the course, the green and the flag ahead of it. From half a second before touchdown
        // it eases back to 8 m and lifts its eyes to 24° down, the ball a little nearer the middle
        // (40 %), and rides the bounces and the roll to the cup like that. Numbers read off the
        // .blend. His pitch is kept as it is; across, the ball keeps its place in the frame, since
        // a portrait phone is far narrower than his 16:9.
        const float PovMetres = 1.094f;          // his scene metres in course yards (181 m ↔ 198 yd)
        const float PovPitchInFlight = 44.7f, PovPitchDown = 24.1f, PovAcrossInFlight = 0.35f, PovAcrossDown = 0.40f;
        public const float PovLensHorizontal = 73.7f;   // 24 mm on a 36 mm sensor
        Vector3 povBall;
        float povAcross, povPitch;
        bool povThisFrame;
        float povTurnLag = 0.25f;

        /// Looking `pitch` degrees down, the heading that puts `ball` at `across` (0–1) of the
        /// frame's width from `from`.
        Quaternion PovRotation(Vector3 from, Vector3 ball, float across, float pitch)
        {
            float tanH = Mathf.Tan(Camera.fieldOfView * Mathf.Deg2Rad / 2f) * Camera.aspect;
            float want = (across * 2f - 1f) * tanH;
            var d = ball - from;
            var flat = new Vector3(d.x, 0, d.z);
            if (flat.sqrMagnitude < 1e-6f) return transform.rotation;
            float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            var tilt = Quaternion.AngleAxis(pitch, Vector3.right);
            for (int i = 0; i < 6; i++)
            {
                var local = Quaternion.Inverse(Quaternion.AngleAxis(yaw, Vector3.up) * tilt) * d;
                if (local.z < 1e-3f) break;
                yaw += Mathf.Atan(local.x / local.z) * Mathf.Rad2Deg - Mathf.Atan(want) * Mathf.Rad2Deg;
            }
            return Quaternion.AngleAxis(yaw, Vector3.up) * tilt;
        }

        /// A slow settle on the resting ball, with the pin in shot when it is near.
        public void HoldOn(Vector3 ball, Vector3 towardPin, bool putting)
        {
            var dir = towardPin; dir.y = 0; dir.Normalize();
            targetPosition = ball - dir * (putting ? 5.5f : 6f) + Vector3.up * (putting ? 2.8f : 2.5f);
            targetLookAt = ball + dir * (putting ? 3f : 12f);
            // from the tee view this is the trip up the hole to the ball: longer the further it is
            positionLag = Mathf.Clamp(Vector3.Distance(transform.position, targetPosition) / 150f, 0.6f, 1.6f); lookLag = 0.5f;
            targetZoom = 1f; targetRoll = 0f;
        }

        /// The showcase on the way to the first tee: an aerial sweep round the whole hole
        /// that ends high behind the tee, then a low walkthrough up the fairway to the green.
        /// `t` runs 0→1 over the whole thing; the first `AerialShare` of it is the aerial.
        public const float AerialShare = 0.4f;
        Course.Hole showcaseHole;
        readonly System.Collections.Generic.List<Vector3> showcasePath = new();
        public void Showcase(Course.Hole hole, float t)
        {
            RestoreFov(); ResetZoom();
            cueUp = Vector3.up; targetRoll = 0; shotFrame = povThisFrame = false;
            var tee = Course.HoleView.ToWorld(hole.Tee); var pin = Course.HoleView.ToWorld(hole.Pin);
            var mid = (tee + pin) / 2;
            var along = pin - tee; along.y = 0; float length = along.magnitude; along.Normalize();
            var right = Vector3.Cross(Vector3.up, along);
            if(showcaseHole != hole)
            {
                showcaseHole=hole;showcasePath.Clear();showcasePath.Add(tee-along*16);
                foreach(var point in hole.Centerline)showcasePath.Add(Course.HoleView.ToWorld(point));
            }
            Vector3 Establishing(float u)
            {
                float angle=Mathf.Lerp(55f,-105f,Mathf.SmoothStep(0,1,u))*Mathf.Deg2Rad;
                var focus=mid+Vector3.up*3;
                var offset=(right*Mathf.Cos(angle)+along*Mathf.Sin(angle))*(length*.48f+32)+Vector3.up*(length*.22f+25);
                // Both tee and green stay inside the portrait lens during the reveal.
                float vertical=Mathf.Tan(Camera.fieldOfView*.5f*Mathf.Deg2Rad)*.84f;
                float horizontal=vertical*Mathf.Max(.3f,Camera.aspect);
                for(int attempt=0;attempt<16;attempt++)
                {
                    var inverse=Quaternion.Inverse(Quaternion.LookRotation(-offset));bool fits=true;
                    foreach(var point in new[]{tee,pin})
                    {
                        var local=inverse*(point-focus-offset);
                        if(local.z<=0 || Mathf.Abs(local.x)>local.z*horizontal || Mathf.Abs(local.y)>local.z*vertical){fits=false;break;}
                    }
                    if(fits)break;offset*=1.1f;
                }
                return focus+offset;
            }
            if (t < AerialShare)
            {
                targetPosition = Establishing(t/AerialShare);
                targetLookAt = mid + Vector3.up * 3;
                positionLag = .25f; lookLag = .25f;
            }
            else
            {
                float progress=Mathf.Clamp01((t-AerialShare)/(1-AerialShare));
                float u=Mathf.SmoothStep(0,1,progress);
                var at=Spline(showcasePath,u);var ahead=Spline(showcasePath,Mathf.Min(1,u+.10f));
                var forward=ahead-at;forward.y=0;
                forward=forward.sqrMagnitude>.001f?forward.normalized:along;
                var position=at-forward*18+right*(7*Mathf.Sin(u*Mathf.PI));
                position.y=(float)Course.HoleView.GroundHeight(Course.HoleView.ToCourse(position))+Mathf.Lerp(18,9,u);
                var look=Vector3.Lerp(ahead+Vector3.up*2,pin+Vector3.up,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.85f,1,u)));
                float descend=Mathf.SmoothStep(0,1,Mathf.Clamp01(progress/.2f));
                targetPosition=Vector3.Lerp(Establishing(1),position,descend);
                targetLookAt=Vector3.Lerp(mid+Vector3.up*3,look,descend);
                positionLag=.22f;lookLag=.20f;
            }
        }

        /// Catmull-Rom through `points`, `u` in 0..1 over the whole run, ends clamped.
        static Vector3 Spline(System.Collections.Generic.List<Vector3> points, float u)
        {
            int n = points.Count - 1;
            float s = Mathf.Clamp01(u) * n;
            int i = Mathf.Min((int)s, n - 1); float f = s - i;
            Vector3 P(int k) => points[Mathf.Clamp(k, 0, n)];
            Vector3 p0 = P(i - 1), p1 = P(i), p2 = P(i + 1), p3 = P(i + 2);
            return 0.5f * ((2 * p1) + (-p0 + p2) * f + (2 * p0 - 5 * p1 + 4 * p2 - p3) * f * f + (-p0 + 3 * p1 - 3 * p2 + p3) * f * f * f);
        }

        /// The locker: the golfer in the top of the screen over the panel, level and square in front of
        /// them. `head` 0 frames the whole golfer, 1 the head and shoulders (the HAIR and HEADWEAR tabs).
        public void FrameLocker(Vector3 feet, Vector3 facing, float head) => FrameStage(feet, facing, head, 0.53f, 0.93f);

        /// The golfer standing square to the camera between `screenBottom` and `screenTop` (fractions of the
        /// screen's height from its foot): the locker, and the clubhouse on the home screen. `head` 0 frames
        /// the whole golfer, 1 the head and shoulders.
        public void FrameStage(Vector3 feet, Vector3 facing, float head, float screenBottom, float screenTop, float tilt = 0)
        {
            var f = facing; f.y = 0; f.Normalize();
            RestoreFov(); ResetZoom();
            float ScreenBottom = screenBottom, ScreenTop = screenTop;   // the part of the screen the golfer has (from the bottom)
            float lo = Mathf.Lerp(0f, 1.32f, head), hi = Mathf.Lerp(2.16f, 2.14f, head);   // yards above the feet at those two lines
            float span = (hi - lo) / (ScreenTop - ScreenBottom);    // the screen's height, at the golfer
            float distance = span / (2f * Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad));
            float centre = lo - ScreenBottom * span + 0.5f * span;
            // looking down a little (`tilt` degrees) onto the floor they stand on, from the same distance
            var back = Quaternion.AngleAxis(-tilt, Vector3.Cross(Vector3.up, f)) * f;
            targetLookAt = feet + Vector3.up * centre;
            targetPosition = targetLookAt + back * distance;
            positionLag = 0.35f; lookLag = 0.3f;
        }

        /// The course screen: high over the hole and circling it, a turn a minute, near enough
        /// that the whole of it — a circle of `radius` round `centre` — fills the picture's width
        /// whichever way round it is. Returns how far off it is.
        public float Orbit(Vector3 centre, float radius, float t)
        {
            RestoreFov(); ResetZoom();
            float half = Mathf.Atan(Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Camera.aspect);
            float distance = radius / Mathf.Sin(half) * 0.96f;   // (the circle is the worst case)
            float pitch = 42f * Mathf.Deg2Rad, angle = (200f + t * 6f) * Mathf.Deg2Rad;
            var round = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            targetPosition = centre + round * (distance * Mathf.Cos(pitch)) + Vector3.up * (distance * Mathf.Sin(pitch));
            targetLookAt = centre;
            positionLag = 0.25f; lookLag = 0.25f;
            Camera.farClipPlane = Mathf.Max(FarClip, distance * 3f);
            return distance;
        }

        static float FarClip => GolfArcade.Course.HoleAtmosphere.FarClip;

        public void SnapNext() => snap = true;
        public void ApplyFrame() => LateUpdate();

        /// Chase these with the given lags (seconds) — for a shot keyed elsewhere that should
        /// still move like a camera operator, not jump (the instant replay).
        public void Follow(Vector3 ball, Vector3 velocity, bool putting)
        {
            var dir = velocity; dir.y = 0;
            if (dir.sqrMagnitude < .01f) dir = transform.forward;
            dir.Normalize();
            float back = putting ? 3f : 14f, up = putting ? 1.6f : 3.5f;
            targetPosition = ball - dir * back + Vector3.up * up;
            targetLookAt = ball + dir * (putting ? 1f : 8f);
            positionLag = .25f; lookLag = .08f;
        }

        public void Follow(Vector3 position, Vector3 look, float lag, float lookLagSeconds)
        {
            targetPosition = position; targetLookAt = look; positionLag = lag; lookLag = lookLagSeconds;
        }

        /// Push the lens in (2 = twice as tight), eased like the flight camera's.
        public void Zoom(float z) => targetZoom = Mathf.Max(0.5f, z);
        /// Any framing that is not a flight shot wants the plain lens back.
        public void ResetZoom() { targetZoom = 1f; targetRoll = 0f; }

        /// Put the camera exactly here this frame, no damping — for a shot keyed elsewhere
        /// (the signature shot's Blender camera), called every frame it runs.
        public void Cue(Vector3 position, Vector3 lookAt) { targetPosition = position; targetLookAt = lookAt; snap = true; cueUp = Vector3.up; }
        public void Cue(Vector3 position, Vector3 lookAt, Vector3 up) { targetPosition = position; targetLookAt = lookAt; snap = true; cueUp = up; }
        Vector3 cueUp = Vector3.up;

        float restFov; bool fovOverridden;
        /// Frame like a camera of this horizontal field of view: what a landscape render was
        /// composed with, kept across this screen's width whatever its shape (clamped, so a
        /// portrait phone does not turn into a fisheye).
        /// Frame with this vertical field of view until RestoreFov (a hole's opening and its introductions).
        public void SetVerticalFov(float degrees)
        {
            if (!fovOverridden) { restFov = Camera.fieldOfView; fovOverridden = true; }
            Camera.fieldOfView = Mathf.Clamp(degrees, 5f, 85f);
        }
        public void SetHorizontalFov(float degrees)
        {
            if (!fovOverridden) { restFov = Camera.fieldOfView; fovOverridden = true; }
            float vertical = 2f * Mathf.Atan(Mathf.Tan(degrees * Mathf.Deg2Rad / 2f) / Mathf.Max(0.2f, Camera.aspect)) * Mathf.Rad2Deg;
            Camera.fieldOfView = Mathf.Clamp(vertical, 30f, 85f);
        }
        public void RestoreFov() { if (fovOverridden) { Camera.fieldOfView = restFov; fovOverridden = false; } }

        void LateUpdate()
        {
            bool cut = snap;
            if (snap)
            {
                transform.position = targetPosition; lookAt = targetLookAt; snap = false;
                positionVelocity = lookVelocity = Vector3.zero;
            }
            else
            {
                transform.position = Vector3.SmoothDamp(transform.position, targetPosition, ref positionVelocity, positionLag);
                lookAt = Vector3.SmoothDamp(lookAt, targetLookAt, ref lookVelocity, lookLag);
            }
            if (shotFrame)
            {
                // Position and look smoothing must never let the ball pass behind the lens.
                float ahead = Vector3.Dot(transform.position - flightBall, flightDirection);
                if (ahead > -1f) transform.position -= flightDirection * (ahead + 1f);
                float lookAhead = Vector3.Dot(lookAt - transform.position, flightDirection);
                if (lookAhead < 1f) lookAt += flightDirection * (1f - lookAhead);
            }
            var forward = lookAt - transform.position;
            roll = cut ? targetRoll : Mathf.SmoothDamp(roll, targetRoll, ref rollVelocity, 0.4f);
            if (povThisFrame)
            {
                // the POV turns to hold the ball where Codex framed it; the look point follows so
                // the view holds still when the POV lets go
                var wanted = PovRotation(transform.position, povBall, povAcross, povPitch);
                transform.rotation = cut ? wanted : Quaternion.Slerp(transform.rotation, wanted, 1f - Mathf.Exp(-Time.deltaTime / povTurnLag));
                lookAt = targetLookAt = transform.position + transform.forward * 20f;
                lookVelocity = Vector3.zero;
                povThisFrame = false;
            }
            else if (forward.sqrMagnitude > 1e-4f)
            {
                var wanted = Quaternion.LookRotation(forward, cueUp) * Quaternion.Euler(0, 0, roll);
                transform.rotation = shotFrame && !cut
                    ? Quaternion.Slerp(transform.rotation, wanted, 1f - Mathf.Exp(-Time.deltaTime / .10f)) : wanted;
            }
            shotFrame = false;
            if (cut) cueUp = Vector3.up;
            // the lens
            if (cut) { zoom = targetZoom; zoomVelocity = 0; }
            else zoom = Mathf.SmoothDamp(zoom, targetZoom, ref zoomVelocity, ZoomLag);
            if (Mathf.Abs(zoom - 1f) < 1e-3f && Mathf.Abs(targetZoom - 1f) < 1e-3f) zoom = 1f;
            if (fovOverridden) return;
            if (zoom == 1f)
            {
                if (zooming) { Camera.fieldOfView = baseFov; zooming = false; }   // hand the lens back exactly
                baseFov = Camera.fieldOfView;                                    // and follow whoever sets it
            }
            else
            {
                zooming = true;
                Camera.fieldOfView = 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad / 2f) / zoom) * Mathf.Rad2Deg;
            }
        }
    }
}
