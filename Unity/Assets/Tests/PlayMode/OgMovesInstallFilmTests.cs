using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GolfArcade.Bowling;
using GolfArcade.Game;
using GolfArcade.Hub;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GolfArcade.PlayTests
{
    /// OG MOVES 12-02 (work/og-moves-install-1202): proof film of the installed OG movement set through the game's own code paths:
    /// a bowling trip (BowlingHero + HubHeroAnimator: jog with start / stop, standing step-turns, the ball hug, side-steps), the menu hero
    /// (HubPlayer: the OG idle, the Heroic stance over it, the hello wave) and the golfer (GolferView: the OG idle and each post-hole tier).
    /// One body per run (OG_FILM_SEX=male|female; never two runs at once: PlayerPrefs are shared). OG_MOVES=0 films the shipped clips.
    /// Out: HERO_FILM_DIR/<part>/f#####.png (30 fps) + metrics.csv (per frame: segment, planted toe speed, fastest world bone turn, hand
    /// turn against the forearm, hips offset from the spot, transition) for the gates in the README.
    public class OgMovesInstallFilmTests
    {
        static string Dir => System.Environment.GetEnvironmentVariable("HERO_FILM_DIR") is { Length: > 0 } d ? d : "Library/Captures/ogmoves_install";
        static bool Female => System.Environment.GetEnvironmentVariable("OG_FILM_SEX") == "female";
        /// 60FPS 12-05: OG_FILM_FPS=60 captures 60 frames a game second (default 30, as before).
        static int Fps => int.TryParse(System.Environment.GetEnvironmentVariable("OG_FILM_FPS"), out var f) && f > 0 ? f : 30;
        static string Parts => System.Environment.GetEnvironmentVariable("OG_FILM_PARTS") ?? "bowling,menu,golf";

        Camera cam; int frame; string part; StreamWriter csv; string segment = "";
        MatchHeroLook look; HubHeroAnimator anim; Transform spot;
        readonly Dictionary<Transform, Quaternion> lastWorld = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<Transform, Quaternion> lastLocal = new Dictionary<Transform, Quaternion>();
        readonly Dictionary<string, Vector3> lastDir = new Dictionary<string, Vector3>();
        static readonly (string, HumanBodyBones, HumanBodyBones)[] Segments = {
            ("HipLine", HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg), ("ShoulderLine", HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm),
            ("SpineHead", HumanBodyBones.Hips, HumanBodyBones.Head), ("L.UpperArm", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm),
            ("R.UpperArm", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm), ("L.Forearm", HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand),
            ("R.Forearm", HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand), ("L.Thigh", HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg),
            ("R.Thigh", HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg), ("L.Shin", HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot),
            ("R.Shin", HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot) };
        static readonly HumanBodyBones[] Major = { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg };

        void Scene(string name)
        {
            // the previous part's camera (tagged MainCamera) and lights go, or the capture keeps rendering from them
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Object.DestroyImmediate(c.gameObject);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) Object.DestroyImmediate(l.gameObject);
            var scene = SceneManager.CreateScene(name); SceneManager.SetActiveScene(scene);
            cam = new GameObject("Film Camera", typeof(Camera)).GetComponent<Camera>(); cam.tag = "MainCamera"; cam.fieldOfView = 32;
            var key = new GameObject("Sun", typeof(Light)).GetComponent<Light>(); key.type = LightType.Directional;
            TennisLook.LightScene(key); TennisLook.SetupPost(cam);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.80f, .83f, .88f);
            var acd = cam.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ?? cam.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true; acd.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = new Vector3(4, 1, 4); floor.transform.position = new Vector3(0, 0, 4);
            floor.GetComponent<Renderer>().material.color = new Color(.30f, .45f, .62f);
            for (int z = -16; z <= 24; z++)
            {
                var line = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(line.GetComponent<Collider>());
                line.transform.position = new Vector3(0, .002f, z * .5f); line.transform.localScale = new Vector3(40, .002f, .015f);
                line.GetComponent<Renderer>().material.color = new Color(.92f, .94f, .96f);
                var col = GameObject.CreatePrimitive(PrimitiveType.Cube); Object.Destroy(col.GetComponent<Collider>());
                col.transform.position = new Vector3(z * .5f, .002f, 4); col.transform.localScale = new Vector3(.015f, .002f, 40);
                col.GetComponent<Renderer>().material.color = new Color(.92f, .94f, .96f);
            }
        }

        void Begin(string p)
        {
            part = p; frame = 0; lastWorld.Clear(); lastLocal.Clear(); lastDir.Clear();
            Directory.CreateDirectory(Path.Combine(Dir, part));
            csv = new StreamWriter(Path.Combine(Dir, part, "metrics.csv"));
            csv.WriteLine("frame,segment,toeSpeed,maxBoneDegPerFrame,maxBone,handDegPerFrame,hipsOffsetCm,transition,bodyLag,playing,og,lx,ly,lz,rx,ry,rz,pinCm,handBone");
        }

        IEnumerator Frame(Vector3 camFrom, Vector3 lookAt)
        {
            cam.transform.position = camFrom; cam.transform.LookAt(lookAt);
            yield return null;
            GameCapture.Save(Path.Combine(Dir, part, $"f{frame:D5}.png"), 1280, 720);
            // metrics on the pose drawn this frame
            // visible turns only: limb segment directions, spine to head, the shoulder and hip lines (a bone rolling about its own length is not seen)
            float maxBone = 0; string maxName = "";
            foreach (var (n, a, b) in Segments)
            {
                var ta = look.Bone(a); var tb = look.Bone(b); if (!ta || !tb) continue;
                var dir = (tb.position - ta.position).normalized;
                if (lastDir.TryGetValue(n, out var q)) { float ang = Vector3.Angle(q, dir); if (ang > maxBone) { maxBone = ang; maxName = n; } }
                lastDir[n] = dir;
            }
            float hand = 0; string handName = "";
            foreach (var b in new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                var t = look.Bone(b); if (!t) continue;
                if (lastLocal.TryGetValue(t, out var q)) { float a = Quaternion.Angle(q, t.localRotation); if (a > hand) { hand = a; handName = b.ToString(); } }
                lastLocal[t] = t.localRotation;
            }
            var hips = look.Bone(HumanBodyBones.Hips); var d = hips.position - spot.position; d.y = 0;
            string V(Transform t) { var p = t.position; return inv(p.x) + "," + inv(p.y) + "," + inv(p.z); }
            string inv(float f) => f.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            csv.WriteLine(string.Join(",", frame, segment, inv(anim ? anim.PlantedToeSpeed : -1), inv(maxBone), maxName, inv(hand), inv(d.magnitude * 100),
                anim ? anim.Transition ?? "" : "", anim ? inv(anim.BodyLag) : "", anim ? anim.Playing ?? "" : "", OgMoves.On,
                V(look.Bone(HumanBodyBones.LeftToes) ?? look.Bone(HumanBodyBones.LeftFoot)), V(look.Bone(HumanBodyBones.RightToes) ?? look.Bone(HumanBodyBones.RightFoot)),
                inv(anim ? new Vector2(anim.transform.localPosition.x, anim.transform.localPosition.z).magnitude * 100 : 0), handName));
            frame++;
        }

        [UnityTest, Timeout(3600000)]
        public IEnumerator OgMovesInGame()
        {
            LogAssert.ignoreFailingMessages = true;
            Time.captureFramerate = Fps;
            Directory.CreateDirectory(Dir);
            bool female = Female;
            File.WriteAllText(Path.Combine(Dir, "run.txt"), $"sex={(female ? "female" : "male")} OG_MOVES={OgMoves.On} hero1130={Hero1130Body.On}\n");

            if (Parts.Contains("bowling"))
            {
                Scene("OgBowling"); Begin("bowling");
                var parent = new GameObject("Alley").transform;
                var h = BowlingHero.Spawn(parent, female, Vector3.zero, 0);
                Assert.IsNotNull(h, "bowler not spawned");
                look = h.Look; anim = h.Anim; spot = h.transform;
                Assert.IsTrue(!OgMoves.On || anim.OgActive, "OG set not active on the bowler");
                var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); Object.Destroy(ball.GetComponent<Collider>());
                ball.transform.localScale = Vector3.one * BowlingLane.BallRadius * 2; ball.GetComponent<Renderer>().material.color = new Color(.05f, .15f, .6f); ball.SetActive(false);
                IEnumerator Shot(float seconds, string seg)
                {
                    segment = seg;
                    for (int i = 0; i < Mathf.RoundToInt(seconds * Fps); i++)
                    {
                        var p = h.transform.position;
                        yield return Frame(p + new Vector3(2.8f, 1.5f, -3.6f), p + Vector3.up * .9f);
                    }
                }
                IEnumerator Until(System.Func<bool> done, float max, string seg) { segment = seg; float t = 0; while (!done() && t < max) { t += 1f / Fps; var p = h.transform.position; yield return Frame(p + new Vector3(2.8f, 1.5f, -3.6f), p + Vector3.up * .9f); } }
                yield return Shot(2f, "idle");
                h.WalkTo(new Vector3(0, 0, 7), 0); yield return Until(() => h.Arrived, 8, "jog_start_stop"); yield return Shot(1.2f, "idle_after_stop");
                h.WalkTo(new Vector3(0, 0, 7), 135); yield return Shot(2.5f, "turn_right_135");
                h.WalkTo(new Vector3(0, 0, 7), -100); yield return Shot(3f, "turn_left_125");
                ball.SetActive(true); h.Ball = ball.transform; yield return Shot(2f, "hug_idle");
                h.WalkTo(new Vector3(3, 0, 2), 0); yield return Until(() => h.Arrived, 8, "hug_jog"); yield return Shot(1.2f, "hug_idle_after");
                h.Ball = null; ball.SetActive(false); yield return Shot(1f, "idle");
                h.WalkTo(new Vector3(3.6f, 0, 2), 0); yield return Until(() => h.Arrived, 4, "side_right"); yield return Shot(.8f, "idle");
                h.WalkTo(new Vector3(3.0f, 0, 2), 0); yield return Until(() => h.Arrived, 4, "side_left"); yield return Shot(1.5f, "idle_end");
                File.AppendAllText(Path.Combine(Dir, "run.txt"), $"bowling turns played {anim.TurnsPlayed}\n");
                csv.Close(); Object.Destroy(parent.gameObject); yield return null;
            }

            if (Parts.Contains("menu"))
            {
                Scene("OgMenu"); Begin("menu");
                var parent = new GameObject("Menu").transform;
                var p = HubPlayer.Spawn(parent, female, Vector3.zero, 180);
                yield return null;
                look = p.look; anim = p.hero; spot = p.transform; anim.GameTime = true;
                var at = Vector3.zero; var camAt = new Vector3(1.2f, 1.45f, -3.6f);
                IEnumerator Shot(float seconds, string seg) { segment = seg; for (int i = 0; i < Mathf.RoundToInt(seconds * Fps); i++) yield return Frame(camAt, at + Vector3.up * .95f); }
                yield return Shot(3f, "idle");
                anim.SetStance(3); yield return Shot(2.5f, "heroic_stance");
                anim.SetStance(-1); yield return Shot(2f, "idle");
                Assert.IsTrue(!OgMoves.On || anim.Play("Og_react_wave"), "no Og_react_wave on the menu hero");
                yield return Shot(2.6f, "react_wave"); yield return Shot(1f, "idle_end");
                csv.Close(); Object.Destroy(parent.gameObject); yield return null;
            }

            if (Parts.Contains("golf"))
            {
                Scene("OgGolf"); Begin("golf");
                var parent = new GameObject("Course").transform;
                var gl = GolferView.Look.Player; var hl = GolferStyle.Hero; hl.Female = female; gl.Hero = hl;
                var g = GolferView.CreatePlayer(parent, gl);
                g.Perform("Idle");
                yield return null;
                look = g.GetComponentInChildren<MatchHeroLook>(true); anim = null; spot = g.transform;
                Assert.IsNotNull(look, "golfer hero missing");
                // the camera in front of the hero, a little to its right
                var l = look.Bone(HumanBodyBones.LeftUpperLeg).position; var r = look.Bone(HumanBodyBones.RightUpperLeg).position;
                var fwd = Vector3.Cross(r - l, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, fwd);
                var camAt = g.transform.position + fwd * 4.2f + right * 1.6f + Vector3.up * 1.5f;
                IEnumerator Shot(float seconds, string seg) { segment = seg; for (int i = 0; i < Mathf.RoundToInt(seconds * Fps); i++) yield return Frame(camAt, g.transform.position + Vector3.up * 1f); }
                yield return Shot(3f, "idle");
                // the post-hole tiers exactly as GolfGame.HoleOutReaction picks them (strokes, to par)
                foreach (var (strokes, toPar, tier) in new[] { (1, -2, "ace"), (3, -2, "eagle"), (3, -1, "birdie"), (4, 0, "par"), (5, 1, "bogey"), (6, 2, "double_bogey") })
                {
                    string move = OgMoves.On ? OgMoves.GolfReaction(strokes, toPar) : HoleOutShipped(strokes, toPar);
                    if (tier == "eagle" || tier == "par") continue;   // same clip as the ace / birdie row (mapping logged)
                    File.AppendAllText(Path.Combine(Dir, "run.txt"), $"golf {tier}: {move} has={g.HasMove(move)}\n");
                    Assert.IsTrue(g.Perform(move, loop: false), "golfer has no " + move);
                    yield return Shot(g.MoveLength(move) + 1.4f, "react_" + tier + "_" + move);
                }
                csv.Close(); Object.Destroy(parent.gameObject); yield return null;
            }
            Time.captureFramerate = 0;
        }

        /// The shipped GolfGame.HoleOutReaction table (for OG_MOVES=0 before films).
        static string HoleOutShipped(int strokes, int toPar) => strokes == 1 ? "Emote_Victory" : toPar <= -2 ? "Emote_JumpJoy" : toPar <= 0 ? "Emote_FistPump" : toPar == 1 ? "Emote_Slump" : "Emote_Stomp";
    }
}
