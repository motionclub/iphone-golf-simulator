using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The TV's director (PLAN_Baseball.md §10): a broadcast's shots for each moment, cut or eased between, with a little shake for
    /// the big ones. The opening flies in over the park and down the lines past both teams; a new batter gets a walk-up close-up
    /// (with a practice swing and his line on the card); a big hit cuts low beside the plate in slow motion, a home run to the
    /// wall with fireworks and then the trot home to the teammates waiting there; a clutch chance cuts in low behind the fielder in
    /// slow motion; a strikeout goes to the umpire's punch-out; the end circles the winners on the mound.
    public sealed partial class BaseballGame
    {
        /// (12-11) How the camera covers a ball in play: Party (one camera from behind home that rises and pans after the ball),
        /// Broadcast (a high TV camera behind home that pans and zooms, then a cut across the diamond for the fielding) or Arcade
        /// (a close chase behind the ball, then a tilted follow). Batting, home-run and clutch shots are the same in all three.
        public enum CamStyle { Party, Broadcast, Arcade }
        public static CamStyle CameraStyle = CamStyle.Arcade;
        public enum Shot { Opening, Lineup, Crane, WalkUp, Batter, Pitcher, LowContact, Follow, Clutch, Wall, Trot, Plate, Umpire, Mound, Chase, Mob, Field, Trail, Overview }
        public Shot CurrentShot { get; private set; } = Shot.Opening;
        /// The TV is on a cinematic shot: the HUD letterboxes it and the scoreboard steps aside.
        public bool Cinematic => CurrentShot switch
        {
            Shot.Opening or Shot.Lineup or Shot.WalkUp or Shot.LowContact or Shot.Chase or Shot.Wall or Shot.Trot or Shot.Plate or Shot.Clutch
                or Shot.Umpire or Shot.Mound or Shot.Mob => true,
            _ => false,
        };
        /// Where the bat met the ball (the HUD's burst).
        public Vector3 ImpactAt { get; private set; }

        struct View { public Vector3 Pos, Look; public float Fov; public View(Vector3 p, Vector3 l, float f) { Pos = p; Look = l; Fov = f; } }

        Vector3 camPos, camLook; float camFov = 30;
        Vector3 camVel, lookVel; float fovVel;
        float camBlend = 1; const float CamBlendTime = .65f; View camFrom;
        float shake, shakeSeed;
        bool snapCamera = true;
        float fireworksAt = -1; int fireworksShot;
        bool strikeoutShot;
        Renderer[] umpRenderers; bool umpShown = true;

        /// Proof tools: jump the camera straight to its shot.
        public void SnapCamera() => snapCamera = true;
        /// A callout for the TV ("ROCKET!", "SUPER SWING!") and when it was made (unscaled time).
        public string Callout { get; private set; } = ""; public float CalloutAt { get; private set; } = -9;
        void Say(string what) { Callout = what; CalloutAt = BaseballHudArt.Now; }

        void Shake(float amount) { shake = Mathf.Max(shake, amount); shakeSeed = Random.value * 100; }
        /// When the TV last flashed white (a square hit, unscaled time).
        public float FlashAt { get; private set; } = -9;

        static float Smooth(float k) { k = Mathf.Clamp01(k); return k * k * k * (k * (k * 6 - 15) + 10); }
        /// (12-10, Wii Sports feel) the batting camera stands in the batter's box with him: low, just behind him toward the catcher, on the
        /// third-base side, so the batter and his bat are big on the left of the TV and the pitch comes in over the plate on the right.
        /// It used to be the broadcast view from behind the catcher (0, 1.62, -4.1), where the bat read as a toothpick.
        static View BatterCam => new View(new Vector3(.05f, 1.25f, -2.3f), new Vector3(.1f, 1.0f, 18f), 46);
        /// The old view from behind the plate (the umpire is hidden while the camera is near it).
        static readonly Vector3 PlateCamPos = new Vector3(0, 1.62f, -4.1f);
        static View PitcherCam => new View(new Vector3(-1.5f, 2.6f, 26.5f), new Vector3(.25f, 1.0f, 0), 20);

        void UpdateCamera(double now, Vector3 ballPos)
        {
            float dt = Mathf.Max(BaseballHudArt.Dt, 1e-3f);
            var want = ChooseShot(ballPos, out var id, out bool cut, out bool follow);
            if (id != CurrentShot || snapCamera)
            {
                if (cut || snapCamera) { camPos = want.Pos; camLook = want.Look; camFov = want.Fov; camVel = lookVel = Vector3.zero; fovVel = 0; camBlend = 1; }
                else { camFrom = new View(camPos, camLook, camFov); camBlend = 0; }
                CurrentShot = id;
            }
            var pos = want.Pos; var look = want.Look; float fov = want.Fov;
            if (follow && camBlend >= 1 && !snapCamera)
            {
                // a follow shot glides after its subject (no jitter from the ball's sampling or a runner's turn)
                pos = Vector3.SmoothDamp(camPos, pos, ref camVel, .25f, 200, dt);
                look = Vector3.SmoothDamp(camLook, look, ref lookVel, .12f, 400, dt);
                fov = Mathf.SmoothDamp(camFov, fov, ref fovVel, .3f, 200, dt);
            }
            if (camBlend < 1)
            {
                camBlend = Mathf.Min(1, camBlend + dt / CamBlendTime);
                float k = Smooth(camBlend);
                pos = Vector3.Lerp(camFrom.Pos, pos, k); look = Vector3.Lerp(camFrom.Look, look, k); fov = Mathf.Lerp(camFrom.Fov, fov, k);
                camVel = lookVel = Vector3.zero; fovVel = 0;
            }
            snapCamera = false;
            camPos = pos; camLook = look; camFov = fov;
            var rot = Quaternion.LookRotation(camLook - camPos);
            if (shake > 0)
            {
                shake = Mathf.MoveTowards(shake, 0, dt * 2.4f);
                float tt = BaseballHudArt.Now * 31 + shakeSeed, a = shake * shake * 1.6f;
                rot *= Quaternion.Euler((Mathf.PerlinNoise(tt, 0) - .5f) * a, (Mathf.PerlinNoise(0, tt) - .5f) * a, (Mathf.PerlinNoise(tt, tt) - .5f) * a * .5f);
            }
            cam.transform.SetPositionAndRotation(camPos, rot);
            cam.fieldOfView = camFov;
            // the umpire stands between the plate camera and the zone: he is not drawn while the camera is back there
            ShowUmpire((camPos - BatterCam.Pos).sqrMagnitude > 9 && (camPos - PlateCamPos).sqrMagnitude > 9);
            // (12-10) the batter's-box camera stands just behind the catcher's back: he would cover the zone, so he is not drawn while
            // it is there (the pitch still pops into his mitt by sound; he shows again on every other shot)
            ShowCatcher(Rules == null || (camPos - BatterCam.Pos).sqrMagnitude > 2.25f);
        }

        BaseballHero hiddenCatcher;
        void ShowCatcher(bool on)
        {
            var c = Rules != null ? Fielder(1) : null;
            if (hiddenCatcher && hiddenCatcher != c) { SetDrawn(hiddenCatcher, true); hiddenCatcher = null; }   // the sides changed
            if (!c) return;
            if (!on) { if (hiddenCatcher != c) { SetDrawn(c, false); hiddenCatcher = c; } }
            else if (hiddenCatcher == c) { SetDrawn(c, true); hiddenCatcher = null; }
        }
        // forceRenderingOff, not enabled: the hero's own switches (the hidden racket, the held ball) are left as they are
        static void SetDrawn(BaseballHero h, bool on) { foreach (var r in h.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on; }

        void ShowUmpire(bool on)
        {
            if (!ump || on == umpShown) return;
            umpShown = on;
            // (only the ones that were showing: the hero's hidden tennis racket stays hidden)
            if (umpRenderers == null) umpRenderers = System.Array.FindAll(ump.GetComponentsInChildren<Renderer>(true), r => r.enabled);
            foreach (var r in umpRenderers) if (r) r.enabled = on;
        }

        View ChooseShot(Vector3 ballPos, out Shot id, out bool cut, out bool follow)
        {
            cut = true; follow = false;
            float t = PhaseTime;
            switch (Flow)
            {
                case Phase.Intro:
                    if (t < 2.8f)
                    {
                        // in over the harbour and the stands, down to the plate
                        id = Shot.Opening; float k = Smooth(t / 2.8f);
                        var a = new Vector3(-95, 60, -70); var b = new Vector3(-40, 34, -12); var c = new Vector3(-12, 6, -15);
                        var pos = Vector3.Lerp(Vector3.Lerp(a, b, k), Vector3.Lerp(b, c, k), k);
                        return new View(pos, Vector3.Lerp(new Vector3(0, 0, 60), new Vector3(0, 1, 10), k), Mathf.Lerp(48, 40, k));
                    }
                    if (t < 5.3f)
                    {
                        // along the lines from the infield side: the visitors down the third-base line, then the home side down the first
                        id = Shot.Lineup; bool home = t >= 4.05f; float k = Smooth(home ? (t - 4.05f) / 1.25f : (t - 2.8f) / 1.25f);
                        var line = new Vector3(home ? 1 : -1, 0, 1).normalized; var field = new Vector3(home ? -1 : 1, 0, 1).normalized;
                        float s = Mathf.Lerp(4, 17, k);
                        return new View(line * s + field * 4.2f + Vector3.up * 1.55f + line * -2.5f, line * (s + 1.5f) + Vector3.up * 1.25f, 40);
                    }
                    id = Shot.Batter; return BatterCam;
                case Phase.Switch:
                    {
                        id = Shot.Crane; float k = Smooth(t / SwitchTime);
                        return new View(Vector3.Lerp(new Vector3(0, 30, -30), new Vector3(0, 16, 4), k), Vector3.Lerp(new Vector3(0, 0, 26), new Vector3(0, 0, 46), k), 46);
                    }
                case Phase.GameOver:
                    {
                        id = Shot.Mound; float a = t * .22f + .6f;
                        var m = new Vector3(0, 0, Diamond.RubberZ);
                        return new View(m + new Vector3(Mathf.Sin(a) * 10, 2.6f + .4f * Mathf.Sin(t * .5f), -Mathf.Cos(a) * 10), m + Vector3.up * 1.2f, 40);
                    }
                case Phase.PrePitch:
                    if (WalkUp && t < WalkUpTime)
                    {
                        // the walk-up: in close on the batter's practice swing and set
                        id = Shot.WalkUp; float k = Smooth(t / WalkUpTime);
                        var bh = Batter;
                        var head = bh && bh.HeadBone ? bh.HeadBone.position : BatterBox + Vector3.up * 1.55f;
                        // from the mound side, a little in front of him: his face as he takes the practice swing and settles in
                        var from = head + new Vector3(1.05f, -.05f, 3.3f); var to = head + new Vector3(.8f, -.12f, 2.25f);
                        return new View(Vector3.Lerp(from, to, k), head + new Vector3(.12f, -.3f, 0), Mathf.Lerp(32, 27, k));
                    }
                    break;
                case Phase.Result:
                    if (strikeoutShot && t < .95f) { id = Shot.Umpire; return new View(new Vector3(2.1f, 1.35f, 1.6f), new Vector3(-.1f, 1.15f, -1.9f), 30); }
                    if (strikeoutShot)
                    {
                        // the pitcher, pumped: low in front of the mound
                        id = Shot.Mob; var m = Diamond.Rubber;
                        return new View(m + new Vector3(1.3f, 1.25f, -4.6f), m + new Vector3(0, 1.35f, 0), 30);
                    }
                    if (resultAfterPlay) { id = CurrentShot; follow = false; cut = false; return new View(camPos, camLook, camFov); }
                    break;
                case Phase.Play: return PlayShot(ballPos, out id, out cut, out follow);
            }
            // (12-11) two people on one TV: the batter's view fills it, the pitcher's sits in its inset (BaseballGame.TwoViews)
            if (HumanPitching && !TwoPeopleOneTv) { id = Shot.Pitcher; return PitcherCam; }
            id = Shot.Batter;
            var v = BatterCam;
            // a super pitch: the camera leans in as it comes
            if (Flow == Phase.Pitch && LastPitch.super) v.Fov -= 3 * Mathf.Clamp01(PhaseTime / Mathf.Max(.2f, arrival.Contact.T));
            return v;
        }
        bool resultAfterPlay;
        /// How long the contact trail rides after a ball in play before the overview (seconds of play).
        const float TrailTime = 1.0f, TrailMax = 3.2f;

        View PlayShot(Vector3 ballPos, out Shot id, out bool cut, out bool follow)
        {
            var p = LastPlay; float t = playClock;
            cut = true; follow = false;
            // the clutch chance: low behind the fielder, in slow motion, and a beat after
            if (p.Clutch.HasValue && clutch != ClutchState.None && t >= p.Clutch.Value.T - ClutchLead - .05f && (clutch == ClutchState.Waiting || t < clutchDecidedAt + 1.1f))
            {
                id = Shot.Clutch;
                var c = p.Clutch.Value; var flat = new Vector3(c.At.x, 0, c.At.z); var dir = flat.normalized; var side = Vector3.Cross(Vector3.up, dir);
                if (c.Throw)
                {
                    // the throw chance: from a little way down the line of his throw (the infield side, never out by the wall), on the
                    // fielder as he lets it go
                    var to = (p.Throws.Count > 0 ? p.Throws[0].B : Diamond.Base(2)) - flat; to.y = 0; var td = to.normalized; var ts = Vector3.Cross(Vector3.up, td);
                    return new View(flat + td * 6.5f + ts * 2.4f + Vector3.up * 1.7f, flat + Vector3.up * 1.0f, 36);
                }
                if (c.Leap) return new View(flat - dir * 11 + side * 2.5f + Vector3.up * 1.6f, flat + Vector3.up * 3.4f, 40);
                return new View(flat - dir * 4.6f + side * 2.6f + Vector3.up * 1.2f, new Vector3(c.At.x, .6f, c.At.z), 32);
            }
            bool big = p.HomeRun || LastHit.power == 2 || LastHit.exitMph > 104;
            if (big && t < .6f)
            {
                // the money shot: low beside the plate, the ball leaving the bat in slow motion
                id = Shot.LowContact;
                return new View(new Vector3(3.0f, .75f, 1.9f), Vector3.Lerp(new Vector3(-.9f, 1.2f, .3f), ballPos, .55f), 42);
            }
            // the fielding chase: in behind the player's fielder, tracking the ball down to him (BaseballGame.Chase)
            if (ChaseShot(ballPos, t, out var chaseView)) { id = Shot.Field; return chaseView; }
            float lastT = p.Path.Count > 0 ? p.Path[p.Path.Count - 1].T : 0;
            if (p.HomeRun && t >= .6f && t <= lastT - .35f)
            {
                // (12-11) the payoff: a crane sweeping up from behind the plate and round toward the seats where it will land (not
                // glued to the ball): the ball climbs away through the frame into the bleachers
                id = Shot.Crane; follow = false; cut = CurrentShot != Shot.Crane;
                var land = p.Path[p.Path.Count - 1].P; var flatL = new Vector3(land.x, 0, land.z);
                var radial = flatL.sqrMagnitude > 1 ? flatL.normalized : Vector3.forward; var side = Vector3.Cross(Vector3.up, radial);
                float k = Smooth((t - .6f) / Mathf.Max(.4f, lastT - .95f));
                var from = new Vector3(0, 3.2f, -7); var to = flatL * .42f - side * 16 * Mathf.Sign(land.x + .01f) + Vector3.up * 22;
                var pos = Vector3.Lerp(Vector3.Lerp(from, (from + to) * .5f + Vector3.up * 10, k), Vector3.Lerp((from + to) * .5f + Vector3.up * 10, to, k), k);
                var look = Vector3.Lerp(Vector3.Lerp(ballPos, flatL + Vector3.up * 8, .35f), flatL + radial * 10 + Vector3.up * 9, k * k);
                return new View(pos, look, Mathf.Lerp(46, 54, k));
            }
            float trailEnd = p.FieldedIndex >= 0 ? Mathf.Min(p.FieldT + .25f, TrailMax) : Mathf.Min(lastT, TrailMax);
            var endP = p.Path.Count > 0 ? p.Path[p.Path.Count - 1].P : ballPos;
            var end = p.FieldedIndex >= 0 ? new Vector3(p.FieldAt.x, 0, p.FieldAt.z) : new Vector3(endP.x, 0, endP.z);
            var pathDir = end.sqrMagnitude > 1 ? end.normalized : Vector3.forward;
            var flatB = new Vector3(ballPos.x, 0, ballPos.z);
            // where to aim: between the ball and the ground under/ahead of it, so the grass and the fielders stay in the frame
            // even when the ball is high (a camera aimed straight at a fly ball sees only sky)
            var aim = Vector3.Lerp(Vector3.Lerp(flatB, end, .35f), ballPos, .45f);
            bool inFlight = !p.HomeRun && t < Mathf.Max(TrailTime, trailEnd);
            if (CameraStyle == CamStyle.Party && !p.HomeRun && !(p.HomeRun && t > lastT - .35f))
            {
                // one camera, no cuts: from behind home it lifts and pans after the ball and leans in toward it
                id = Shot.Trail; cut = CurrentShot != Shot.Trail && CurrentShot != Shot.Overview; follow = true;
                float d = flatB.magnitude, k = Smooth(Mathf.Clamp01(t / .6f));
                var pos = Vector3.Lerp(new Vector3(0, 2.2f, -5.5f), new Vector3(flatB.x * .22f, 6 + d * .16f, -9 + flatB.z * .22f), k);
                float fov = Mathf.Clamp(58 - d * .3f, 30, 58);
                return new View(pos, aim, fov);
            }
            if (CameraStyle == CamStyle.Broadcast && !p.HomeRun)
            {
                if (inFlight)
                {
                    // the TV camera high behind home: pans and zooms with the ball, the frame about 30 m across where it is
                    id = Shot.Trail; cut = CurrentShot != Shot.Trail; follow = true;
                    var cam = new Vector3(0, 15, -24);
                    float dist = (aim - cam).magnitude;
                    float fov = Mathf.Clamp(2 * Mathf.Atan(17f / dist) * Mathf.Rad2Deg, 20, 56);
                    return new View(cam, aim, fov);
                }
                // the fielding: cut across the diamond, from high in the stands on the far side from the ball, on the throw
                id = Shot.Overview; cut = CurrentShot != Shot.Overview; follow = true;
                float sideX = ballPos.x <= 0 ? 1 : -1;
                var at = new Vector3(Mathf.Clamp(ballPos.x, -60, 60), 0, Mathf.Clamp(ballPos.z, 0, 100));
                var from = new Vector3(sideX * 34, 14, 14);
                return new View(from, Vector3.Lerp(at, new Vector3(0, 0, 18), .3f), 44);
            }
            if (inFlight)
            {
                // (12-11 b) off the bat: a chase camera that rides in close behind the ball, a few metres back and above it, all
                // the way until a fielder has it (or it drops), so how hard and where it went is plain on the TV
                id = Shot.Trail; follow = false; cut = CurrentShot != Shot.Trail;
                float k = Smooth(Mathf.Clamp01(t / .45f));
                // starts just behind the plate, then settles into its spot behind and above the ball, looking down onto it and
                // the grass where it is going
                var start = -pathDir * 5.5f + Vector3.up * 2.4f;
                var chase = flatB - pathDir * (9f + ballPos.y * .2f) + Vector3.up * (5f + ballPos.y * .9f);
                var pos = Vector3.Lerp(start, chase, k);
                var look = Vector3.Lerp(ballPos, aim + pathDir * 4, k);
                return new View(pos, look, Mathf.Lerp(52, 54, k));
            }
            if (p.HomeRun && t > lastT - .35f && t < lastT + 1.4f)
            {
                // gone: the ball into the seats with the fireworks going up over it
                id = Shot.Wall;
                var w = p.Path[p.Path.Count - 1].P; var radial = new Vector3(w.x, 0, w.z).normalized; var side = Vector3.Cross(Vector3.up, radial);
                if (t >= lastT && fireworksShot < 3 && BaseballHudArt.Now >= fireworksAt)
                {
                    fireworksAt = BaseballHudArt.Now + .35f;
                    fx?.Firework(new Vector3(w.x, 0, w.z) + radial * (10 + fireworksShot * 4) + side * (fireworksShot - 1) * 9 + Vector3.up * (15 + fireworksShot * 4), fireworksShot * 17 + PitchNumber);
                    fireworksShot++;
                    if (fireworksShot == 1) Shake(.35f);
                }
                // from the outfield grass, the wall and the seats with the shells bursting over them
                var at = new Vector3(w.x, 0, w.z);
                return new View(at * .58f + side * 4 + Vector3.up * 2.2f, at + radial * 6 + Vector3.up * 11, 56);
            }
            if (p.HomeRun && t >= lastT + 1.4f)
            {
                var bh = Hero(playTeam, runnerAtPlay[0]);
                var at = bh ? bh.Position : Vector3.zero;
                // the last steps home: at the plate with the teammates waiting
                if (bh && Diamond.Base(3).x * at.x > 0 && at.z < Diamond.Base(3).z * .55f && greeters.Count > 0)
                { id = Shot.Plate; return new View(new Vector3(-5.2f, 1.7f, 4.2f), new Vector3(.2f, 1.1f, -1.6f), 36); }
                id = Shot.Trot; cut = CurrentShot != Shot.Trot; follow = true;
                var ahead = bh ? bh.transform.forward : Vector3.forward;
                return new View(at + ahead * 5.2f + Vector3.Cross(Vector3.up, ahead) * 1.8f + Vector3.up * 1.5f, at + Vector3.up * 1.2f, 32);
            }
            // (12-11) the play: a tilted overview high behind the plate (about 50° down, not flat top-down), so the ball's height
            // over its shadow, the fielders' spacing and the runners all read at once; it drifts after the ball
            id = Shot.Overview; cut = false; follow = true;
            // (12-11 b) close enough to see the players: it follows the ball (and the throws) from behind and above, aimed a
            // little on the home side of the ball so the fielder going for it and the runner both stay in shot
            var flat2 = new Vector3(Mathf.Clamp(ballPos.x, -80, 80), 0, Mathf.Clamp(ballPos.z, -2, 115));
            var fromHome = flat2 - new Vector3(0, 0, -22); fromHome.y = 0;
            var od = fromHome.sqrMagnitude > 1 ? fromHome.normalized : Vector3.forward;
            var focus = flat2 - od * 3 + Vector3.up * Mathf.Min(ballPos.y, 12) * .3f;
            var opos = focus - od * 21 + Vector3.up * 19;
            return new View(opos, focus, 50);
        }

        /// The batted ball's flight at play-time `t` (between its samples).
        static Vector3 PathAt(BaseballPlay p, float t)
        {
            var path = p.Path; if (path.Count == 0) return Vector3.zero;
            int lo = 0, hi = path.Count - 1;
            if (t <= path[0].T) return path[0].P;
            if (t >= path[hi].T) return path[hi].P;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (path[mid].T <= t) lo = mid; else hi = mid; }
            return Vector3.Lerp(path[lo].P, path[hi].P, Mathf.InverseLerp(path[lo].T, path[hi].T, t));
        }

        // ---------------------------------------------------------------- moments
        /// A pitch result is called: the umpire's signals, the strikeout's punch-out shot and the batter's walk of shame.
        void OnCall(string what)
        {
            strikeoutShot = false; resultAfterPlay = false;
            int team = BattedTeam, slot = (Rules.Batter[team] + 8) % 9;
            var batter = Hero(team, slot);
            switch (what)
            {
                case "STRIKEOUT":
                case "CALLED THIRD STRIKE":
                    strikeoutShot = true;
                    if (ump) { ump.Signal = "strike"; ump.SignalT = 0; }
                    { var pitcher = Fielder(0); if (pitcher) { pitcher.Mode = BaseballHero.Move.Free; pitcher.Delivery = -1; pitcher.Emote("EmoteFistPump"); } }
                    if (batter && batter.Mode == BaseballHero.Move.Batter)
                    {
                        batter.Mode = BaseballHero.Move.Free; batter.Bat = null;
                        bat.transform.SetPositionAndRotation(BatterBox + new Vector3(.5f, .04f, -.2f), Quaternion.Euler(0, 75, 88));
                        batter.Emote("EmoteSlump");
                    }
                    Shake(.2f);
                    break;
                case "STRIKE":
                    if (ump) { ump.Signal = "out"; ump.SignalT = 0; }
                    break;
                case "WALK":
                    if (batter && batter.Mode == BaseballHero.Move.Batter)
                    {
                        // drops the bat and trots for first
                        batter.Mode = BaseballHero.Move.Free; batter.Bat = null;
                        bat.transform.SetPositionAndRotation(BatterBox + new Vector3(.5f, .04f, -.2f), Quaternion.Euler(0, 75, 88));
                        batter.RunTo(Diamond.Base(1), 3.2f);
                    }
                    break;
            }
        }

        /// A super move is armed (this phone's player, the computer's plan, the other phone): the cut-in with the hero's face.
        void SuperCutIn(bool pitch)
        {
            if (Rules == null) return;
            if (pitch) hud?.CutIn(Fielder(0), BaseballPitch.SuperName(Selected) + "!", "SUPER PITCH", Rules.Fielding, true);
            else hud?.CutIn(Batter, "SUPER SWING!", "STAR POWER", Rules.Batting, false);
            sound?.Super();
        }
        void SuperCutIn(PitchType type)
        {
            if (Rules == null) return;
            hud?.CutIn(Fielder(0), BaseballPitch.SuperName(type) + "!", "SUPER PITCH", Rules.Fielding, true);
            sound?.Super();
        }

        /// A super pitch leaves the hand: its name on the TV and a jolt.
        void OnSuperPitch() { Say(BaseballPitch.SuperName(LastPitch.Type) + "!"); Shake(LastPitch.Type == PitchType.Fastball ? .45f : .25f); }

        /// The clutch chance is settled: the crowd, and a jolt for the catch.
        void OnClutchDecided(bool caught)
        {
            if (caught) { Shake(.4f); sound?.Crowd(1f); }
            else sound?.Groan();
        }
    }
}
