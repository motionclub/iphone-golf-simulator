using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Baseball
{
    /// Baseball (PLAN_Baseball.md): builds Harbor Park and two teams of match heroes, and plays a game pitch by pitch through the
    /// real systems: The Show–style pitch select / target / meter driven by the throwing motion, the pitch integrator, the Wii-style
    /// motion swing, the contact model, the automatic fielding play and the rules. Each team's side is played by this phone's
    /// player, the computer, or another phone (BaseballGame.Network).
    ///
    /// Controller-agnostic: the phone drives it through NativeSportsSession.Baseball (commands + motion samples); the editor and the
    /// proof tools let the computer play both sides (`Control` = Cpu for both).
    public sealed partial class BaseballGame : MonoBehaviour
    {
        public enum Phase { Intro, PrePitch, Windup, Pitch, Play, Result, Switch, GameOver }
        public enum Side { Cpu, Human, Remote }

        public struct Member { public string Name; public bool Female; public Color Skin; public string Hero; }

        /// MIXED HEROES 12-07: the six heroes (Hero1130Body.Ids) round the lineup, the same on every phone (team and slot only).
        static readonly string[] Looks = { "white", "black", "hispanic" };
        /// Each sex counts through the three looks down the order (a team's three women: one of each; its six men: each twice).
        public static string HeroFor(int team, int slot, bool female)
        {
            int k = 0; for (int i = 0; i < slot; i++) if (((i + team) % 3 == 1) == female) k++;   // (FillLineup's women: (slot + team) % 3 == 1)
            return Looks[(k + team) % 3] + (female ? "_female" : "_male");
        }

        // ---------------------------------------------------------------- setup
        public int Innings = 3;
        public readonly string[] TeamNames = { "Gulls", "Parrots" };
        public readonly string[] TeamShort = { "GUL", "PAR" };
        public readonly Color[] TeamShirt = { BaseballCpu.Teams[0].Shirt, BaseballCpu.Teams[1].Shirt };
        public readonly Color[] TeamPants = { new Color(.93f, .92f, .88f), new Color(.80f, .82f, .85f) };
        public readonly Side[] Control = { Side.Human, Side.Cpu };
        public readonly Member[][] Lineup = { new Member[9], new Member[9] };
        /// The person's name on each team (pass the phone: two names; online: the seated players), "" for a computer team.
        public readonly string[] Player = { "You", "" };
        public float CpuSkill = .5f;
        /// True when the phone's motion measures the swing and the throw (false: touch taps, the keyboard or autoplay).
        public bool MotionInput;
        /// Seconds the TV shows a frame after Unity draws it (AirPlay); swings and releases are judged against the picture.
        public float DisplayLatency;
        public Func<double> Clock = () => Time.realtimeSinceStartupAsDouble;
        /// Pass the phone: the batting side holds the phone and the fielding side's pitches are the computer's.
        public bool PassThePhone;

        // ---------------------------------------------------------------- state
        public BaseballRules Rules { get; private set; }
        public Phase Flow { get; private set; }
        public bool Initialized { get; private set; }
        public int PitchNumber { get; private set; }
        public BaseballPitch.Thrown LastPitch { get; private set; }
        public BaseballHit LastHit { get; private set; }
        public BaseballPlay LastPlay { get; private set; }
        public string Sticker { get; private set; } = "";
        public string PlayText { get; private set; } = "";
        public event Action<string> Cue;
        /// The game is over: one "key=value;..." line for this phone's player (Swift BaseballGameStats).
        public event Action<string> GameFinished;
        /// A pitch result to show and say: "STRIKE", "BALL", "HOME RUN!"...
        public event Action<string> Called;

        // the human pitcher's choices (the phone's pitch buttons and target pad)
        public PitchType Selected = PitchType.Fastball;
        public Vector2 Aim = new Vector2(0, .78f);
        /// (12-11) A little over a ball's width past the zone's edges (it is ±.253 m, .42–1.11 m): a pitch can be aimed just off the
        /// corner for a ball, never way out (was ±.50, .25–1.35).
        public const float MissPast = .08f;
        public static readonly Vector2 AimMin = new Vector2(-.36f, .32f), AimMax = new Vector2(.36f, 1.22f);

        double phaseAt, windupAt = -1, releaseAt = -1, playAt = -1;
        bool thumbDown, thrown; double throwPeak = -1; float throwEffort;
        /// Motion play: the pitch the throw made (BaseballPitch.ReadThrow), how cleanly, and how long the pitcher has held at the top.
        PitchType readPitch; float readClean; double cockedSince = -1;
        /// (12-10, Wii Sports' buttons) The pitch the player picked by tapping its card on the phone (-1: none, the throw's shape
        /// picks it). It stays picked until tapped again; the throw then only sets the speed.
        public int PickedPitch { get; private set; } = -1;
        /// (12-10) Batting with the phone: the bat follows small moves of the phone (BatWiggle, -1..1), the phone held level and still
        /// squares to bunt (Bunting), a swing that stops short is a check swing (no swing; the batter shows a half swing).
        public Vector2 BatWiggle { get; private set; }
        public bool Bunting { get; private set; }
        public double CheckSwingAt { get; private set; } = -9;
        Vector3 batNeutral = Vector3.up; double levelSince = -1, uprightSince = -1;
        float batElevNeutral = 65, batHeading; bool batHeadingSet;
        /// The phone's long axis within this of level (its z share) counts as level for the bunt; past UprightZ it is a bat again.
        const float LevelZ = .38f, UprightZ = .62f, BuntHold = .3f;
        /// Motion play: the pitch comes from the throw itself (no pitch buttons, no yellow line).
        public bool MotionPitching => HumanPitching && MotionInput;
        /// Where the motion windup holds, set, until the throw (seconds into the windup: just before the arm comes through), and how
        /// long it holds before the pitcher steps off.
        public const float Cocked = BaseballPitch.Windup - .14f, CockedHold = 6f;
        // touch fallback meter: taps (start, effort at the top, release on the line)
        int meterTaps; double effortTap = -1;
        BallState launch; BaseballPitch.Arrival arrival;
        bool swingResolved, swingStarted; double swingStartAt = -1;
        BaseballSwing pendingCpuSwing; bool cpuSwingPlanned;
        readonly BaseballMotion motion = new BaseballMotion();
        System.Random rng = new System.Random(1);
        int seed = 1;
        int[] strikeouts = new int[2], walks = new int[2], homers = new int[2];
        int humanHits, humanHomers, humanStrikeoutsPitched, humanRbi, humanAtBats;

        public bool HumanPitching => Rules != null && IsLocalHuman(Rules.Fielding) && !(PassThePhone);
        public bool HumanBatting => Rules != null && IsLocalHuman(Rules.Batting);
        bool IsLocalHuman(int team) => Control[team] == Side.Human;
        bool CpuPitches => Rules != null && (Control[Rules.Fielding] == Side.Cpu || (PassThePhone && Control[Rules.Fielding] == Side.Human));
        bool RemotePitches => Rules != null && Control[Rules.Fielding] == Side.Remote;
        bool RemoteBats => Rules != null && Control[Rules.Batting] == Side.Remote;
        bool CpuBats => Rules != null && Control[Rules.Batting] == Side.Cpu;

        // ---------------------------------------------------------------- lifecycle
        void Start()
        {
            BuildScene();
            if (Rules == null) NewGame();
            else if (Flow == Phase.Intro) LineUp();
            Initialized = true;
        }

        /// A fresh game with the current setup.
        public void NewGame()
        {
            PickedPitch = -1;     // (the phone's pitch cards start unpicked too)
            ClearSteal(); pickSeq = 0; faced = new int[2, 9];
            Bunting = false; BatWiggle = Vector2.zero;
            Rules = new BaseballRules(Innings);
            Rules.HalfInningOver += _ => halfOver = true;
            Rules.GameOver += () => { };
            PitchNumber = 0; seed = 1 + (int)(Clock() * 1000) % 100000; rng = new System.Random(seed);
            strikeouts = new int[2]; walks = new int[2]; homers = new int[2];
            humanHits = humanHomers = humanStrikeoutsPitched = humanRbi = humanAtBats = 0;
            for (int t = 0; t < 2; t++) FillLineup(t);
            ResetArcade();
            if (built) Dress();
            EnterHalf(true);
        }
        bool halfOver;

        void FillLineup(int team)
        {
            var r = new System.Random(team * 977 + 31);
            Color[] skins = { new Color(.96f, .80f, .68f), new Color(.85f, .64f, .48f), new Color(.66f, .46f, .32f), new Color(.45f, .30f, .20f), new Color(.98f, .86f, .76f) };
            string[] first = { "Ace", "Bo", "Cal", "Dee", "Eli", "Fay", "Gus", "Hana", "Ira", "Jo", "Kai", "Lou", "Mo", "Nia", "Oz", "Pip", "Quin", "Rae", "Sol", "Tia" };
            for (int i = 0; i < 9; i++)
            {
                Lineup[team][i] = new Member { Name = first[r.Next(first.Length)], Female = (i + team) % 3 == 1, Skin = skins[r.Next(skins.Length)] };
                Lineup[team][i].Hero = HeroFor(team, i, Lineup[team][i].Female);
            }
            if (!string.IsNullOrEmpty(Player[team])) Lineup[team][0].Name = Player[team];
            // (the phone's player keeps their own look through every new game: NewGame refilled the lineup after SetPlayerLook)
            if (own[team] is { } o) { Lineup[team][0].Female = o.female; if (o.skin.HasValue) Lineup[team][0].Skin = o.skin.Value; Lineup[team][0].Hero = null; }
        }
        readonly (bool female, Color? skin)?[] own = new (bool, Color?)?[2];

        /// This phone's player's look on their own slot (0) of their team.
        public void SetPlayerLook(int team, bool female, Color? skin)
        {
            if (team < 0 || team > 1) return;
            own[team] = (female, skin);
            Lineup[team][0].Female = female;
            Lineup[team][0].Hero = null;   // this phone's own hero (the Locker's pick)
            if (skin.HasValue) Lineup[team][0].Skin = skin.Value;
        }

        /// That team's slot 0 is a computer player again (the phone's player moved to the other side).
        public void ClearPlayerLook(int team) { if (team >= 0 && team < 2) own[team] = null; }

        // ---------------------------------------------------------------- the flow
        void EnterHalf(bool first)
        {
            halfOver = false;
            Flow = first ? Phase.Intro : Phase.Switch; phaseAt = Clock();
            Sticker = ""; PlayText = first ? $"{TeamNames[0]} at {TeamNames[1]}" : $"{(Rules.Top ? "Top" : "Bottom")} of the {Ordinal(Rules.Inning)}: {TeamNames[Rules.Batting]} batting";
            if (built) { if (first) LineUp(); else PlaceForPitch(true); }
            Cue?.Invoke("half");
        }

        void EnterPrePitch()
        {
            Flow = Phase.PrePitch; phaseAt = Clock(); AimLocked = false;
            windupAt = releaseAt = -1; thumbDown = false; thrown = false; throwPeak = -1; meterTaps = 0; effortTap = -1;
            swingResolved = false; swingStarted = false; swingStartAt = -1; cpuSwingPlanned = false;
            motion.Reset();
            clutch = ClutchState.None; Time.timeScale = 1;
            chase = ChaseState.None; chaseFielder = -1; chaseInput = Vector2.zero;
            // a new batter walks up (the TV's walk-up shot and card); his super, if armed, was for the last one
            int key = Rules.Batting * 16 + Rules.Batter[Rules.Batting] + Rules.PlateAppearances * 64;
            WalkUp = key != walkUpKey; walkUpKey = key;
            if (WalkUp) { armedSwing = false; remoteArmed = false; faced[Rules.Batting, Rules.Batter[Rules.Batting]]++; }
            if (built) PlaceForPitch(false);
        }
        /// The first pitch of a plate appearance: the TV opens on the batter (BaseballGame.Cinema).
        public bool WalkUp { get; private set; }
        int walkUpKey = -1;
        /// How long the walk-up holds the computer's first pitch.
        public const float WalkUpTime = 1.6f;

        /// The session paused (the phone's pause screen): the game's clock stops with it.
        public void SetPaused(bool on)
        {
            if (on && pausedAt < 0) pausedAt = Clock();
            else if (!on && pausedAt >= 0)
            {
                double dt = Clock() - pausedAt; pausedAt = -1;
                phaseAt += dt; if (clutchHeldSince >= 0) clutchHeldSince += dt; if (windupAt >= 0) windupAt += dt; if (releaseAt >= 0) releaseAt += dt; if (playAt >= 0) playAt += dt;
                if (throwPeak >= 0) throwPeak += dt; if (swingStartAt >= 0) swingStartAt += dt; if (pendingResult != null) pendingResultAt += dt;
            }
        }
        double pausedAt = -1;

        void Update()
        {
            if (Rules == null || !built || pausedAt >= 0) return;
            double now = Clock();
            float since = (float)(now - phaseAt);
            NetworkUpdate();
            KeyboardInput();
            UpdateCharge(Time.unscaledDeltaTime);
            float cpuWait = 1.3f + (WalkUp ? WalkUpTime : 0);
            if (Flow == Phase.PrePitch || Flow == Phase.Windup) UpdateStealCpu(now);
            switch (Flow)
            {
                case Phase.Intro: if (since > IntroTime) EnterPrePitch(); break;
                case Phase.Switch: if (since > SwitchTime) EnterPrePitch(); break;
                case Phase.PrePitch:
                    if (CpuPitches && since > cpuWait && !Networked) CpuThrow(now);
                    else if (CpuPitches && Networked && HostPhone && since > cpuWait) CpuThrow(now);
                    else if (RemotePitches && remoteWindup && since > .3f) { remoteWindup = false; StartWindup(now); }
                    break;
                case Phase.Windup: UpdateWindup(now); break;
                case Phase.Pitch: UpdatePitch(now); break;
                case Phase.Play: UpdatePlay(now); break;
                case Phase.Result: if (since > ResultHold) AfterResult(); break;
                case Phase.GameOver: break;
            }
            ApplyTimeScale();
            UpdateChaseRing();
            Present(now);
        }
        /// The opening (the flyover, the teams on the lines, PLAY BALL!) and the change of sides.
        public const float IntroTime = 6.4f, SwitchTime = 3.2f;
        float ResultHold = 1.1f;

        // ---------------------------------------------------------------- pitching
        /// The phone's THROW button: down starts the windup (pressed in the set), up before the throw steps off.
        public void PlayerThrow(bool down)
        {
            if (!HumanPitching) return;
            double now = Clock();
            if (!MotionInput) { if (down) MeterTap(now); return; }
            if (down && Flow == Phase.PrePitch) { thumbDown = true; StartWindup(now); return; }
            if (!down) thumbDown = false;
            // (12-09 phone test, "pitching doesnt work": a tap, or letting go before the arm came through, stepped off the rubber and
            // nothing was pitched. Now the button only starts the windup; he waits at the top for the throw, and steps off only
            // when no throw comes (CockedHold).)
        }

        /// The pitcher steps off the rubber: no pitch (the other phone's pitcher steps off with him).
        void StepOff()
        {
            Cue?.Invoke("stepoff");
            if (Networked) Send(new NetMsg { kind = "stepoff", number = PitchNumber });
            EnterPrePitch();
        }

        /// Touch play: tap to start the meter, tap at the top for effort, tap on the yellow line to throw (The Show's three presses).
        void MeterTap(double now)
        {
            if (Flow == Phase.PrePitch) { StartWindup(now); meterTaps = 1; return; }
            if (Flow != Phase.Windup || thrown) return;
            if (meterTaps == 1) { effortTap = now; meterTaps = 2; return; }
            if (meterTaps == 2)
            {
                float top = (float)(effortTap - windupAt) - BaseballPitch.MeterTop;
                throwEffort = Mathf.Clamp(1.1f - Mathf.Abs(top) * 2.2f, .45f, 1.1f);
                throwPeak = now; thrown = true; meterTaps = 3;
            }
        }

        public void SelectPitch(int type)
        {
            if (thrown && Flow == Phase.Windup) return;
            if (Flow != Phase.PrePitch && Flow != Phase.Result && Flow != Phase.Switch && Flow != Phase.Intro && Flow != Phase.Windup) return;
            if (type < 0) { PickedPitch = -1; return; }
            if (type < 4) { Selected = (PitchType)type; if (MotionInput) PickedPitch = type; }
        }
        /// (12-11 c, "aim with the phone, then pitch the motion after") The phone aims first and locks the target; only a locked
        /// target takes a throw from the set (the aiming wobble, or the arm going back, never throws a pitch or moves the target).
        /// How much help this batter gets (BaseballContact): a person against the computer's pitcher the most.
        float BatAssist => !HumanBatting ? 1 : Control[Rules.Fielding] == Side.Cpu ? BaseballContact.VsCpuAssist : BaseballContact.HumanAssist;
        public bool AimLocked { get; private set; }
        /// Off for proof tools and the editor's keys (they throw with no phone to lock).
        public static bool RequireAimLock = true;
        /// The phone: the target is locked (true) or the pitcher aims again (false).
        public void LockAim(bool locked)
        {
            if (!HumanPitching || Flow != Phase.PrePitch) return;
            if (AimLocked != locked) Debug.Log($"[Baseball] aim {(locked ? "locked" : "unlocked")} at {Aim.x:0.00},{Aim.y:0.00}");
            AimLocked = locked;
        }

        public void SetAim(float x, float y)
        {
            if (float.IsNaN(x) || float.IsNaN(y)) return;
            // (12-09) aimed by pointing the phone: once the windup is on, the arm going back must not drag the target with it
            if (Flow != Phase.PrePitch || AimLocked) return;
            Aim = new Vector2(Mathf.Lerp(AimMin.x, AimMax.x, (Mathf.Clamp(x, -1, 1) + 1) / 2), Mathf.Lerp(AimMin.y, AimMax.y, (Mathf.Clamp(y, -1, 1) + 1) / 2));
        }

        void StartWindup(double now)
        {
            Flow = Phase.Windup; phaseAt = now; windupAt = now; thrown = false; throwPeak = -1; throwEffort = 0; cockedSince = -1;
            motion.Reset();
            Cue?.Invoke("windup");
        }

        /// The yellow line, as the TV shows it: the release frame of the windup plus the picture's delay.
        double YellowLine => windupAt + BaseballPitch.Windup + DisplayLatency;

        void UpdateWindup(double now)
        {
            float t = (float)(now - windupAt);
            if (MotionPitching && !thrown && t > Cocked)
            {
                // set at the top until the arm comes through: the windup (and the TV) wait for the throw; held too long, he steps off
                if (cockedSince < 0) cockedSince = now;
                windupAt = now - Cocked; t = Cocked;
                if (now - cockedSince > CockedHold) { StepOff(); return; }
            }
            // the other phone's pitcher holds at the top too, until his pitch comes in
            if (RemotePitches && !pendingPitch.HasValue && t > Cocked) { windupAt = now - Cocked; t = Cocked; }
            if (HumanPitching && !MotionInput && !thrown && t > BaseballPitch.Windup + .6f) { thrown = true; throwPeak = now; throwEffort = .6f; }
            if (Flow == Phase.Windup && HumanPitching && thrown && t >= BaseballPitch.Windup) ReleaseHuman(now);
            if (Flow == Phase.Windup && (CpuPitches || RemotePitches) && t >= BaseballPitch.Windup && pendingPitch.HasValue) { var p = pendingPitch.Value; pendingPitch = null; Release(p, now); }
        }

        /// A motion sample while this phone's player pitches or bats.
        public void NativeMotion(double time, float qx, float qy, float qz, float qw, float rx, float ry, float rz)
        {
            if (Rules == null) return;
            if (Flow == Phase.Play && chase == ChaseState.Running)
            {
                if (motion.Ingest(time, qx, qy, qz, qw, rx, ry, rz, out _)) ChaseDive();   // a lunge of the phone lays out for it
                return;
            }
            if (Flow == Phase.Play && ClutchPrompt != "")
            {
                if (motion.Ingest(time, qx, qy, qz, qw, rx, ry, rz, out _)) PlayerDive();
                return;
            }
            // (12-09: a throw in the set, no button, is the pitch too: the windup starts and the throw is already in, Wii-easy)
            bool set = HumanPitching && MotionInput && Flow == Phase.PrePitch && pausedAt < 0 && Clock() - phaseAt > 1.0 && (AimLocked || !RequireAimLock);   // (not the last play's follow-through)
            bool pitching = HumanPitching && (Flow == Phase.Windup || set) && !thrown;
            bool batting = HumanBatting && (Flow == Phase.Pitch || Flow == Phase.Windup || Flow == Phase.PrePitch);
            if (!pitching && !batting) { motion.Reset(); return; }
            bool was = motion.Busy;
            if (motion.Ingest(time, qx, qy, qz, qw, rx, ry, rz, out var burst))
            {
                if (pitching && burst.Rate < BaseballMotion.MinThrow) motion.Rearm();   // the arm going back, not the throw: keep waiting
                else if (pitching)
                {
                    if (Flow == Phase.PrePitch) { StartWindup(Clock()); Debug.Log("[Baseball] thrown from the set"); }
                    thrown = true; throwPeak = burst.Peak; throwEffort = Mathf.Clamp(burst.Rate / BaseballMotion.FullThrow, .3f, 1.25f);
                    // the throw's shape is the pitch (and how cleanly it was made, its grade)
                    readPitch = BaseballPitch.ReadThrow(throwEffort, burst.Sweep, burst.Twist, out readClean);
                    if (PickedPitch >= 0) readPitch = (PitchType)PickedPitch;     // picked on the phone: the throw is only the speed
                    Selected = readPitch;
                    Debug.Log($"[Baseball] throw read {readPitch} picked={PickedPitch} clean={readClean:0.00} effort={throwEffort:0.00} sweep={burst.Sweep:0.00} twist={burst.Twist:0.00} rate={burst.Rate:0.0}");
                    Cue?.Invoke("thrown:" + BaseballPitch.Of(readPitch).Short);
                }
                else if (batting && Bunting) { }      // squared to bunt: the bat stays out over the plate
                else if (batting && (burst.Turn < BaseballMotion.FullTurn || burst.Rate < BaseballMotion.FullRate))
                {
                    // a check swing: he starts it and holds up (no swing called; the umpire calls the pitch)
                    CheckSwingAt = Clock();
                    if (Flow == Phase.Pitch && !swingResolved) { swingStarted = false; swingStartAt = -1; }
                    Debug.Log($"[Baseball] check swing turn={burst.Turn:0.00} rate={burst.Rate:0.0}");
                    Cue?.Invoke("checkswing");
                }
                else if (batting) HumanSwing(burst.Peak, Mathf.Clamp(burst.Rate / BaseballMotion.FullSwing, .2f, 1.2f), burst.Plane);
            }
            else if (batting && !was && motion.Busy && Flow == Phase.Pitch && !Bunting) { swingStarted = true; swingStartAt = Clock(); }
            if (batting) FollowBat(time);
        }

        /// The bat follows the phone: the long axis against a slowly following middle (so however the player stands, small moves of
        /// the phone show), and the phone held level and still squares around to bunt; held up like a bat again, he swings away.
        void FollowBat(double time)
        {
            var a = motion.Along;
            if (motion.Busy) return;
            // (12-11, Wii Sports) the bat floats with the phone, 1:1 and at once: its tilt is the phone's own (from gravity: no drift;
            // the phone tipped forward lays the bat flat, held up stands it up), and side to side follows the phone's turn against a
            // heading that settles slowly (the room's direction is not known). The old way (small moves against a middle that
            // followed in ~1.5 s) showed a wiggle but let a held tilt fade away.
            float elev = Mathf.Asin(Mathf.Clamp(a.z, -1, 1)) * Mathf.Rad2Deg;
            batElevNeutral = Mathf.Clamp(Mathf.Lerp(batElevNeutral, elev, .002f), 45, 80);   // (~8 s: however this player stands)
            float horiz = Mathf.Sqrt(a.x * a.x + a.y * a.y), side = 0;
            if (horiz > .2f)
            {
                float heading = Mathf.Atan2(a.y, a.x) * Mathf.Rad2Deg;
                if (!batHeadingSet) { batHeading = heading; batHeadingSet = true; }
                batHeading += Mathf.DeltaAngle(batHeading, heading) * .006f;   // (~3 s)
                side = Mathf.DeltaAngle(batHeading, heading) / 45f * Mathf.Clamp01((horiz - .2f) * 3);
            }
            var want = new Vector2(Mathf.Clamp(side, -1, 1), Mathf.Clamp((batElevNeutral - elev) / 45f, -1, 1));
            BatWiggle = Vector2.Lerp(BatWiggle, want, .6f);
            batNeutral = a;
            float z = Mathf.Abs(a.z);
            bool level = z < LevelZ && motion.Rate < 2.5f, upright = a.z > UprightZ;
            levelSince = level ? (levelSince < 0 ? time : levelSince) : -1;
            uprightSince = upright ? (uprightSince < 0 ? time : uprightSince) : -1;
            if (!Bunting && levelSince >= 0 && time - levelSince > BuntHold && (Flow != Phase.Pitch || !swingResolved)) { Bunting = true; Cue?.Invoke("bunt:on"); Debug.Log("[Baseball] squared to bunt"); }
            else if (Bunting && uprightSince >= 0 && time - uprightSince > .12f) { Bunting = false; Cue?.Invoke("bunt:off"); }
        }

        void ReleaseHuman(double now)
        {
            float error = (float)(throwPeak - YellowLine);
            var grade = BaseballPitch.Grade(error);
            float effort = throwEffort;
            if (MotionPitching)
            {
                // motion play: no yellow line; the grade is how cleanly the pitch was thrown, and a changeup's soft arm is its whole range
                error = 0; grade = PickedPitch >= 0 ? BaseballPitch.PickedGrade(readPitch, throwEffort) : BaseballPitch.ShapeGrade(readClean); Selected = readPitch;
                if (readPitch == PitchType.Changeup) effort = Mathf.Clamp01(throwEffort / BaseballPitch.ChangeupEffort);
            }
            var miss = BaseballPitch.Miss(grade, effort, error, seed * 131 + PitchNumber * 17);
            if (MotionPitching) miss *= BaseballPitch.MotionMiss;
            // (12-11) a person's pitch, missed or not, ends up at most a little past the aim box (a ball, never one in the dirt
            // or over the batter's head)
            miss.x = Mathf.Clamp(Aim.x + miss.x, AimMin.x - MissPast, AimMax.x + MissPast) - Aim.x;
            miss.y = Mathf.Clamp(Aim.y + miss.y, AimMin.y - MissPast, AimMax.y + MissPast) - Aim.y;
            bool super = armedPitch && CanSuper(Rules.Fielding); armedPitch = false;
            var p = new BaseballPitch.Thrown
            {
                number = PitchNumber, type = (int)Selected, tx = Aim.x, ty = Aim.y, grade = (int)grade,
                mph = BaseballPitch.Mph(Selected, effort) + (super && Selected == PitchType.Fastball ? BaseballPitch.RocketMph : 0), mx = miss.x, my = miss.y,
                super = super,
            };
            Release(p, now);
            Cue?.Invoke("release:" + grade.ToString().ToLowerInvariant());
        }

        BaseballPitch.Thrown? pendingPitch;
        /// Proof tools: the computer's next pitch / swing, instead of its own choice (used once); the next batted ball itself and
        /// how the next clutch chance goes.
        public BaseballPitch.Thrown? ForcePitch; public BaseballSwing? ForceSwing; public BaseballHit? ForceHit; public bool? ForceClutch;
        void CpuThrow(double now)
        {
            var p = ForcePitch ?? BaseballCpu.Pitch(PitchNumber, Rules.BallsCount, Rules.StrikesCount, CpuSkill, rng, false, CanSuper(Rules.Fielding), BigSpot, Stars[Rules.Fielding] >= MaxStars,
                toPerson: Control[Rules.Batting] != Side.Cpu);
            ForcePitch = null; p.number = PitchNumber;
            pendingPitch = p;
            if (p.super) SuperCutIn((PitchType)p.type);
            StartWindup(now);
        }

        /// The ball leaves the pitcher's hand (every phone flies the same pitch from here).
        void Release(BaseballPitch.Thrown p, double now)
        {
            LastPitch = p;
            // the meters: a perfect release earns a little, a super pitch spends a star (every phone, from the packet)
            if (p.Grade == ReleaseGrade.Perfect) Award(Rules.Fielding, PerfectStar);
            if (p.super) Spend(Rules.Fielding);
            launch = BaseballPitch.Launch(p);
            arrival = BaseballPitch.Arrive(launch, BaseballPitch.LiftFor(p));
            releaseAt = now; Flow = Phase.Pitch; phaseAt = now;
            swingResolved = false; swingStarted = false; cpuSwingPlanned = false;
            if (Networked && (HumanPitching || (CpuPitches && HostPhone))) SendPitch(p);
            // the computer batter decides early in the flight, as a person would
            if (CpuBats && (!Networked || HostPhone))
            {
                pendingCpuSwing = ForceSwing ?? BaseballCpu.Swing(arrival.Judge.P, p, Rules.BallsCount, Rules.StrikesCount, CpuSkill, rng, CanSuper(Rules.Batting), BigSpot, Stars[Rules.Batting] >= MaxStars);
                if (pendingCpuSwing.power == 2 && !CanSuper(Rules.Batting)) pendingCpuSwing.power = 0;
                ForceSwing = null;
                cpuSwingPlanned = true;
            }
            OnRelease();
            // a runner going: off with the pitch
            if (StealFrom > 0 && built) { var r = Hero(Rules.Batting, onBase[StealFrom]); if (r) r.RunTo(Diamond.Base(StealFrom + 1), 7f); }
        }

        /// When the ball is at the contact point in Unity's time, and as the TV shows it.
        double ContactAt => releaseAt + arrival.Contact.T;
        double ContactSeen => ContactAt + DisplayLatency;
        /// Proof tools: when this pitch reaches the bat as the TV shows it (on the game's clock).
        public double ContactTime => Flow == Phase.Pitch ? ContactSeen : -1;

        void HumanSwing(double peak, float speed, float plane)
        {
            if (swingResolved || Flow != Phase.Pitch) { pracSwing = Clock(); return; }
            var s = new BaseballSwing { swung = true, timing = (float)(peak - ContactSeen), speed = speed, plane = plane, power = TakeSwingPower() };
            ResolveSwing(s);
        }
        double pracSwing = -9;

        /// Touch play's swing button.
        public void PlayerSwingTap()
        {
            if (!HumanBatting) return;
            double now = Clock();
            if (Flow != Phase.Pitch || swingResolved) { pracSwing = now; return; }
            swingStarted = true; swingStartAt = now;
            ResolveSwing(new BaseballSwing { swung = true, timing = (float)(now + .06f - ContactSeen), speed = .85f, plane = 0, power = TakeSwingPower() });
        }

        void UpdatePitch(double now)
        {
            if (!swingResolved && cpuSwingPlanned)
            {
                var s = pendingCpuSwing;
                if (s.swung && !swingStarted && now >= ContactAt + s.timing - .16f) { swingStarted = true; swingStartAt = now; }
                if (now >= ContactAt + (s.swung ? s.timing : BaseballContact.Window + .05f)) ResolveSwing(s);
            }
            // (12-10) squared to bunt: the bat meets the pitch wherever it comes (the bunt reads only its place)
            if (!swingResolved && HumanBatting && Bunting && now >= ContactSeen - .02)
                ResolveSwing(new BaseballSwing { swung = true, bunt = true, timing = 0, speed = .2f, plane = BatWiggle.x });
            // nobody swung: a take, once the swing window as the TV shows it has closed
            if (!swingResolved && !RemoteBats && !motion.Busy && now > ContactSeen + BaseballContact.WidestFor(LastPitch.mph) * BatAssist + .12f) ResolveSwing(BaseballSwing.Take);
            if (!swingResolved && RemoteBats && remoteSwing != null && remoteSwing.number == LastPitch.number) { var r = remoteSwing; remoteSwing = null; ApplyRemoteSwing(r); }
            if (Flow == Phase.Pitch && pendingResult != null && now >= pendingResultAt) { var a = pendingResult; pendingResult = null; a(); }
        }

        Action pendingResult; double pendingResultAt;

        /// The swing (or the take) meets the pitch: decide what happened. The batter's own phone decides it (the network sends it).
        void ResolveSwing(in BaseballSwing s)
        {
            if (swingResolved) return;
            swingResolved = true;
            var at = arrival.Contact.P;
            var hit = BaseballContact.Resolve(s, at, LastPitch.mph, false, seed * 7 + PitchNumber * 101 + 3, LastPitch.super, BatAssist);
            // (12-11) his hot and cold spots: a ball met in a hot one goes harder, in a cold one weaker
            hit = BaseballZones.Apply(hit, ZoneOf(arrival.Judge.P));
            if (ForceHit.HasValue && s.swung) { hit = ForceHit.Value; ForceHit = null; }
            LastHit = hit;
            if (s.swung) { swingStarted = true; if (swingStartAt < 0) swingStartAt = Clock(); }
            if (Networked && (HumanBatting || (CpuBats && HostPhone))) SendSwing(LastPitch.number, hit);
            ApplyHit(hit);
        }

        void ApplyHit(BaseballHit hit)
        {
            LastHit = hit;
            double now = Clock();
            // a super swing spends its star whatever it hits (every phone, from the swing packet)
            if (hit.power == 2 && hit.Kind != ContactKind.Take) { Spend(Rules.Batting); remoteArmed = false; }
            switch (hit.Kind)
            {
                case ContactKind.Take:
                    {
                        mittHasBall = true;
                        bool strike = BaseballPitch.InZone(arrival.Judge.P);
                        pendingResultAt = Math.Max(now, releaseAt + arrival.Judge.T + .35f);
                        int n = PitchNumber;
                        pendingResult = () => { if (strike) { Rules.Strike(false); Call(Rules.LastCall == "CALLED THIRD STRIKE" ? "STRIKEOUT" : "STRIKE", strike); } else { Rules.Ball(); Call(Rules.LastCall == "WALK" ? "WALK" : "BALL", false); } CountedPitch(strike, false); SettleSteal(n); };
                        break;
                    }
                case ContactKind.Miss:
                    mittHasBall = true;
                    pendingResultAt = Math.Max(now, releaseAt + arrival.Judge.T + .3f);
                    { int n = PitchNumber; pendingResult = () => { Rules.Strike(true); Call(Rules.LastCall == "STRIKEOUT" ? "STRIKEOUT" : "SWING AND A MISS", true); CountedPitch(true, true); SettleSteal(n); }; }
                    break;
                case ContactKind.FoulBack:
                    RunnerBack();
                    pendingResultAt = now + .5f; OnContact(hit, true);
                    pendingResult = () => { Rules.Foul(); Call("FOUL", true); CountedPitch(true, true); };
                    break;
                default:
                    ClearSteal();
                    StartPlay(hit, now);
                    break;
            }
        }

        void CountedPitch(bool strike, bool swung)
        {
            PitchNumber++; pickSeq = 0;
            int pitched = 1 - BattedTeam, slot = (Rules.Batter[BattedTeam] + 8) % 9;
            if (Rules.LastCall == "STRIKEOUT" || Rules.LastCall == "CALLED THIRD STRIKE")
            {
                strikeouts[pitched]++; if (IsLocalHuman(pitched)) humanStrikeoutsPitched++; if (IsLocalHuman(BattedTeam)) humanAtBats++;
                AtBats[BattedTeam, slot]++; Award(pitched, StrikeoutStar);
            }
            if (Rules.LastCall == "WALK") { walks[BattedTeam]++; ForceWalk(); }
            Flow = Phase.Result; phaseAt = Clock(); ResultHold = Rules.LastCall == "STRIKEOUT" || Rules.LastCall == "WALK" || Rules.LastCall == "CALLED THIRD STRIKE" ? 1.6f : .9f;
        }
        /// The team that was batting for the pitch just settled (Rules may already have switched sides).
        int BattedTeam => halfOver ? Rules.Fielding : Rules.Batting;

        void Call(string what, bool strike)
        {
            Sticker = what; Called?.Invoke(what);
            // a called pitch clears the last play's line (the batter who walked has already been passed in the order)
            PlayText = what == "WALK" ? $"{Lineup[BattedTeam][(Rules.Batter[BattedTeam] + 8) % 9].Name} walks" : "";
            Cue?.Invoke(strike ? "strike" : "ball");
            if (built) OnCall(what);
        }

        // ---------------------------------------------------------------- plays
        void StartPlay(BaseballHit hit, double now)
        {
            LastPlay = ResolvePlay(hit, Rules.Bases, Rules.Outs);
            BeginClutch(hit, Rules.Bases, Rules.Outs);
            playAt = now; Flow = Phase.Play; phaseAt = now;
            StartPlayClock(hit, LastPlay);
            OnContact(hit, false);
            OnPlayStart(LastPlay);
            Cue?.Invoke("contact:" + hit.quality.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + (hit.power == 2 ? ":super" : hit.power == 1 ? ":charged" : ""));
        }
        public Vector3 ContactPoint => arrival.Contact.P;

        /// Seconds into the play as shown (the play runs a little quicker than real time, as broadcasts cut it).
        public const float PlaySpeed = 1.15f;
        float PlayTime(double now) => playClock;

        void UpdatePlay(double now)
        {
            AdvancePlayClock();
            UpdateChase();
            UpdateThrowPick();
            UpdateClutch();
            if (clutch == ClutchState.Waiting || ThrowPick || WaitingTheirThrow || (chaseRemote && chase == ChaseState.Running)) { skipPlay = false; return; }
            if (skipPlay || playClock >= LastPlay.Duration) { skipPlay = false; FinishPlay(); }
        }
        bool skipPlay;
        public void Skip()
        {
            if (Flow == Phase.Play && playClock > 1.2f && clutch != ClutchState.Waiting && chase != ChaseState.Running && !ThrowPick && !WaitingTheirThrow) skipPlay = true;
            else if (Flow == Phase.Result) phaseAt -= 5;
            else if (Flow == Phase.Intro || Flow == Phase.Switch) phaseAt -= 30;
        }

        void FinishPlay()
        {
            var p = LastPlay;
            int team = Rules.Batting, slot = Rules.Batter[team];
            Time.timeScale = 1;
            if (p.Foul) { Rules.Foul(); Call("FOUL", true); RunnerBack(); }
            else
            {
                Rules.Play(p.Outcome);
                Sticker = p.Outcome.Call; Called?.Invoke(p.Outcome.Call);
                if (p.HomeRun) homers[team]++;
                if (IsLocalHuman(team)) { humanAtBats++; if (p.Outcome.Hit) humanHits++; if (p.HomeRun) humanHomers++; humanRbi += p.Outcome.Runs; }
                AtBats[team, slot]++; RbiBy[team, slot] += p.Outcome.Runs;
                if (p.Outcome.Hit) HitsBy[team, slot]++;
                if (p.HomeRun) HomersBy[team, slot]++;
                // the meters: hits for the batting side, the highlight catch and the double play for the fielders
                if (p.Outcome.Hit) Award(team, p.HomeRun || p.Outcome.BatterReached >= 2 ? BigHitStar : HitStar);
                if (p.Robbed) Award(1 - team, CatchStar);
                if (p.Outcome.OutsMade >= 2) Award(1 - team, DoublePlayStar);
            }
            PlayText = p.Description;
            PitchNumber++; pickSeq = 0;
            OnPlayEnd(p);
            resultAfterPlay = !p.Foul; strikeoutShot = false;
            Flow = Phase.Result; phaseAt = Clock(); ResultHold = p.Foul ? .7f : p.HomeRun ? 1.8f : 1.4f;
        }

        void AfterResult()
        {
            Sticker = "";
            if (Rules.Over) { EnterGameOver(); return; }
            if (halfOver) { EnterHalf(false); return; }
            EnterPrePitch();
        }

        void EnterGameOver()
        {
            Flow = Phase.GameOver; phaseAt = Clock();
            int w = Rules.Winner;
            Sticker = w < 0 ? "TIE GAME" : Rules.WalkOff ? "WALK-OFF!" : $"{TeamNames[w].ToUpperInvariant()} WIN";
            PlayText = $"Final: {TeamNames[0]} {Rules.Runs[0]}, {TeamNames[1]} {Rules.Runs[1]}" + (Rules.MercyEnded ? " (mercy rule)" : "");
            OnGameOver();
            int me = LocalTeam;
            if (me >= 0) GameFinished?.Invoke(Summary(me));
            NetworkGameOver();
        }

        /// The team this phone's player is on (-1: none, a spectator or computer vs computer).
        public int LocalTeam => Networked ? localTeam : Control[0] == Side.Human ? 0 : Control[1] == Side.Human ? 1 : -1;

        /// "key=value;..." for the phone's XP (Swift BaseballGameStats).
        public string Summary(int team)
        {
            int other = 1 - team;
            bool won = Rules.Winner == team;
            return string.Join(";", "runs=" + Rules.Runs[team], "allowed=" + Rules.Runs[other], "won=" + (won ? 1 : 0), "tie=" + (Rules.Winner < 0 ? 1 : 0),
                "hits=" + humanHits, "homers=" + humanHomers, "rbi=" + humanRbi, "atbats=" + humanAtBats, "strikeouts=" + humanStrikeoutsPitched,
                "innings=" + Rules.LastInning, "walkoff=" + (Rules.WalkOff && won ? 1 : 0), "team=" + TeamNames[team], "opponent=" + TeamNames[other]);
        }

        // ---------------------------------------------------------------- the phone's state line
        /// "phase|role|inning|top|outs|balls|strikes|bases|awayRuns|homeRuns|away|home|pitch|grade|mph|sticker|batter|meter|passTo|
        /// starsAway|starsHome|armed|charge|clutch|canSteal|stealFrom|zones|canPickoff|throwPick|chasing|chaseDifficulty (0 green, 1 yellow, 2 red)|theirFielding (1 the other phone's fielder is running, 2 picking his throw)" (4 a second; throwPick: the
        /// fielder has the ball and the phone picks the base; canSteal / canPickoff: the
        /// STEAL / THROW OVER buttons; stealFrom: the base a runner is stealing from, 0 none; zones: the batter's hot (h) / cold (c)
        /// grid once it shows, row by row from the top as the catcher sees it; passTo: pass the phone, the person whose team bats now; armed: this
        /// player's super move is ready; clutch: "dive" / "leap" while this player's dive prompt is up).
        public string NativeState
        {
            get
            {
                if (Rules == null) return "";
                string role = HumanPitching ? "pitch" : HumanBatting ? "bat" : "watch";
                string meter = Flow == Phase.Windup && windupAt >= 0 ? ((float)(Clock() - windupAt) / BaseballPitch.Windup).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "";
                string batter = Lineup[Rules.Batting][Rules.Batter[Rules.Batting]].Name;
                return string.Join("|", Flow.ToString().ToLowerInvariant(), role, Rules.Inning, Rules.Top ? 1 : 0, Rules.Outs, Rules.BallsCount, Rules.StrikesCount, Rules.Bases,
                    Rules.Runs[0], Rules.Runs[1], TeamNames[0], TeamNames[1], (int)Selected, Flow >= Phase.Pitch ? ((ReleaseGrade)LastPitch.grade).ToString() : "",
                    Flow >= Phase.Pitch ? LastPitch.mph.ToString("0") : "", Sticker, batter, meter,
                    PassThePhone ? Player[Rules.Batting] : "",
                    Stars[0].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), Stars[1].ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
                    SuperArmed ? 1 : 0, charge.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), ClutchPrompt,
                    CanSteal ? 1 : 0, StealFrom, ZonesLine, CanPickoff ? 1 : 0, ThrowPick ? 1 : 0, chase == ChaseState.Running && !chaseRemote ? 1 : 0, ChaseDifficulty, TheirFielding);
            }
        }

        // ---------------------------------------------------------------- editor keys (proofs use autoplay: Control = Cpu, Cpu)
        void KeyboardInput()
        {
#if UNITY_EDITOR
            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectPitch(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SelectPitch(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SelectPitch(2);
            if (Input.GetKeyDown(KeyCode.Alpha4)) SelectPitch(3);
            if (Input.GetKeyDown(KeyCode.Space)) { if (HumanPitching) { bool m = MotionInput; MotionInput = false; PlayerThrow(true); MotionInput = m; } else PlayerSwingTap(); }
            if (Input.GetKeyDown(KeyCode.Return)) Skip();
            if (Input.GetKeyDown(KeyCode.S)) PlayerSuper(!SuperArmed);
            if (Input.GetKeyDown(KeyCode.D)) PlayerDive();
            if (Input.GetKeyDown(KeyCode.G)) PlayerSteal();
            if (Input.GetKeyDown(KeyCode.F1)) PlayerThrowTo(1);
            if (Input.GetKeyDown(KeyCode.F2)) PlayerThrowTo(2);
            if (Input.GetKeyDown(KeyCode.F3)) PlayerThrowTo(3);
            if (Input.GetKeyDown(KeyCode.F4)) PlayerThrowTo(4);
            if (Input.GetKeyDown(KeyCode.P)) PlayerPickoff();
            if (Input.GetKeyDown(KeyCode.C)) PlayerCharge(true);
            if (Input.GetKeyUp(KeyCode.C)) PlayerCharge(false);
#endif
        }

        static string Ordinal(int n) => n + (n % 100 >= 11 && n % 100 <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
    }
}
