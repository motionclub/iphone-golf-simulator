using UnityEngine;

namespace GolfArcade.Baseball
{
    /// The arcade layer on top of real baseball (PLAN_Baseball.md §10): each team's star meter and what it buys (super pitches and
    /// super swings), the charged swing, the clutch catch (a dive or a leap at the wall, decided by the fielding side's timing in
    /// slow motion), and the game's own clock for the play (hit-stop, slow motion). Everything that changes the score is decided
    /// from data every phone has (the pitch and swing packets, the play, the clutch packet), so the meters agree everywhere.
    public sealed partial class BaseballGame
    {
        // ---------------------------------------------------------------- the star meters
        public const int MaxStars = 3;
        /// Each team's stars (0..3; a whole star buys a super pitch or a super swing). Both start the game with one.
        public readonly float[] Stars = { 1, 1 };
        public const float PerfectStar = .25f, StrikeoutStar = 1, HitStar = .5f, BigHitStar = 1, CatchStar = 1, DoublePlayStar = .5f;

        void ResetArcade()
        {
            Stars[0] = Stars[1] = 1;
            armedPitch = armedSwing = false; charge = 0; chargeHeld = false; remoteArmed = false;
            for (int t = 0; t < 2; t++) for (int i = 0; i < 9; i++) { AtBats[t, i] = HitsBy[t, i] = HomersBy[t, i] = RbiBy[t, i] = 0; }
            clutch = ClutchState.None; robbedPlay = null;
            Time.timeScale = 1;
        }

        void Award(int team, float stars) { if (team >= 0 && team < 2) Stars[team] = Mathf.Min(MaxStars, Stars[team] + stars); }
        void Spend(int team) { if (team >= 0 && team < 2) Stars[team] = Mathf.Max(0, Stars[team] - 1); }
        public bool CanSuper(int team) => team >= 0 && team < 2 && Stars[team] >= 1;

        /// A big spot for the computer's super moves: a runner in scoring position from the 2nd inning on, or the last inning close.
        bool BigSpot => Rules != null && ((Rules.On(2) || Rules.On(3)) && Rules.Inning >= 2 || Rules.Inning >= Rules.Innings && Mathf.Abs(Rules.Runs[0] - Rules.Runs[1]) <= 2);

        // ---------------------------------------------------------------- super moves and the charge (this phone's player)
        bool armedPitch, armedSwing, chargeHeld, remoteArmed;
        float charge;
        /// This phone's player has a super move ready: the next pitch (pitching) or the next swing (batting).
        public bool SuperArmed => HumanPitching ? armedPitch : HumanBatting && armedSwing;
        /// The batter's charge 0..1 (held: full after 0.6 s).
        public float Charge => charge;
        public const float ChargeTime = .6f;
        /// The batter about to swing has a super swing ready (this phone's player, the computer's plan, or the other phone's).
        public bool BatterSuper => (HumanBatting && armedSwing) || (cpuSwingPlanned && pendingCpuSwing.power == 2 && !swingResolved) || (RemoteBats && remoteArmed);
        public bool BatterCharged => (HumanBatting && charge >= 1) || (cpuSwingPlanned && pendingCpuSwing.power == 1 && !swingResolved);

        /// The phone's SUPER button: arms (or disarms) the next pitch or swing, when the team has a star.
        public void PlayerSuper(bool on)
        {
            if (HumanPitching && (Flow == Phase.PrePitch || Flow == Phase.Intro || Flow == Phase.Switch || Flow == Phase.Result))
            {
                bool was = armedPitch;
                armedPitch = on && CanSuper(Rules.Fielding);
                if (armedPitch && !was) SuperCutIn(true);
                Cue?.Invoke(armedPitch ? "super:on" : "super:off");
            }
            else if (HumanBatting && (Flow != Phase.Play && Flow != Phase.GameOver) && !(Flow == Phase.Pitch && swingResolved))
            {
                bool was = armedSwing;
                armedSwing = on && CanSuper(Rules.Batting);
                if (armedSwing && !was) SuperCutIn(false);
                Cue?.Invoke(armedSwing ? "super:on" : "super:off");
                if (Networked) Send(new NetMsg { kind = "arm", number = PitchNumber, caught = armedSwing });
            }
        }

        /// The phone's CHARGE (held with the thumb while swinging; in buttons mode, the SWING button held down).
        public void PlayerCharge(bool down)
        {
            if (!HumanBatting) { chargeHeld = false; return; }
            chargeHeld = down;
            if (!down && Flow != Phase.Pitch) charge = 0;
        }

        void UpdateCharge(float dt)
        {
            bool can = HumanBatting && (Flow == Phase.PrePitch || Flow == Phase.Windup || (Flow == Phase.Pitch && !swingResolved));
            if (!can || !chargeHeld) { if (!can) charge = 0; return; }
            float was = charge;
            charge = Mathf.Min(1, charge + dt / ChargeTime);
            if (was < 1 && charge >= 1) Cue?.Invoke("charged");
        }

        /// The power of the swing this phone's player is making (and the charge and the super are used up by it).
        int TakeSwingPower()
        {
            int power = armedSwing && CanSuper(Rules.Batting) ? 2 : charge >= 1 ? 1 : 0;
            armedSwing = false; charge = 0;
            return power;
        }

        // ---------------------------------------------------------------- per-player lines (the walk-up card)
        public readonly int[,] AtBats = new int[2, 9], HitsBy = new int[2, 9], HomersBy = new int[2, 9], RbiBy = new int[2, 9];
        /// "1 for 2, HR, 2 RBI" for a lineup slot ("" before the first at bat).
        public string GameLine(int team, int slot)
        {
            if (AtBats[team, slot] == 0 && RbiBy[team, slot] == 0) return "First at bat today";
            var line = $"{HitsBy[team, slot]} for {AtBats[team, slot]}";
            if (HomersBy[team, slot] > 0) line += HomersBy[team, slot] > 1 ? $", {HomersBy[team, slot]} HR" : ", HR";
            if (RbiBy[team, slot] > 0) line += $", {RbiBy[team, slot]} RBI";
            return line;
        }

        /// The game's best line on the winning side (both sides in a tie): "PLAYER OF THE GAME  KAI · 2 for 3, HR, 3 RBI".
        public string PlayerOfTheGame
        {
            get
            {
                if (Rules == null) return "";
                int w = Rules.Winner, bestT = -1, bestS = -1; float best = -1;
                for (int t = 0; t < 2; t++)
                {
                    if (w >= 0 && t != w) continue;
                    for (int i = 0; i < 9; i++)
                    {
                        float score = HitsBy[t, i] + 2 * HomersBy[t, i] + RbiBy[t, i] + .01f * (9 - i);
                        if (score > best) { best = score; bestT = t; bestS = i; }
                    }
                }
                if (bestT < 0 || best < 1) return "";
                return $"PLAYER OF THE GAME   {Lineup[bestT][bestS].Name.ToUpperInvariant()}  ·  {GameLine(bestT, bestS)}";
            }
        }

        // ---------------------------------------------------------------- the play's clock: hit-stop and slow motion
        /// Seconds into the play as shown: runs at PlaySpeed in game time, so slow motion (Time.timeScale) slows the play with the
        /// heroes; held still at a clutch chance until it is decided.
        float playClock;
        float hitStopUntil = -1, bigSlowUntil = -1;
        /// The hit-stop for a hit of this power and quality (seconds of real time the picture holds on contact).
        static float HitStop(in BaseballHit h) => h.power == 2 ? .16f : .05f + .07f * Mathf.Clamp01(h.quality);

        bool trotCut;
        void StartPlayClock(in BaseballHit hit, BaseballPlay p)
        {
            playClock = 0; trotCut = false;
            hitStopUntil = BaseballHudArt.Now + HitStop(hit);
            bigSlowUntil = p.HomeRun || hit.power == 2 || hit.exitMph > 104 ? .55f : -1;
        }

        void AdvancePlayClock()
        {
            playClock += Time.deltaTime * PlaySpeed;
            // a home run: after the shot of it landing, the TV cuts ahead to the batter coming down the line to the plate
            if (LastPlay.HomeRun && LastPlay.Path.Count > 0 && !trotCut && playClock > LastPlay.Path[LastPlay.Path.Count - 1].T + 1.4f)
            {
                trotCut = true;
                foreach (var l in LastPlay.Legs) if (l.Runner == 0 && l.To == 4) playClock = Mathf.Max(playClock, l.Start + (l.End - l.Start) * .45f);
            }
            if (clutch == ClutchState.Waiting && LastPlay.Clutch.HasValue) playClock = Mathf.Min(playClock, LastPlay.Clutch.Value.T);
            if (ThrowPick || WaitingTheirThrow) playClock = Mathf.Min(playClock, pickT);       // (12-11) held while a phone picks the throw
            // (12-11 d) the other phone's chase: this one's play waits where the outcome is needed (the ball down, or a grounder
            // past where his fielder could have it) until that phone says how it ended
            if (chaseRemote && chase == ChaseState.Running && LastPlay != null)
            {
                float hold = chaseGround ? LastPlay.FieldT + 2.4f : LastPlay.LandT > 0 ? LastPlay.LandT + .15f : LastPlay.FieldT + 2.4f;
                if (playClock >= hold) { playClock = hold; if (chaseHoldSince < 0) chaseHoldSince = Clock(); }
            }
        }

        /// The game's time scale this frame: frozen for the hit-stop, slowed for a big hit and around a clutch chance.
        void ApplyTimeScale()
        {
            float want = 1;
            if (Flow == Phase.Play)
            {
                if (BaseballHudArt.Now < hitStopUntil) want = .03f;
                else if (InClutchSlow) want = .3f;
                else if (ThrowPick || WaitingTheirThrow) want = .3f;
                else if (chase == ChaseState.Running && playClock > .25f) want = chaseTouched || chaseRemote ? ChaseSlow : ChaseWaitSlow;
                else if (playClock < bigSlowUntil) want = .4f;
            }
            if (!Mathf.Approximately(Time.timeScale, want)) Time.timeScale = want;
        }

        void OnDestroy() { Time.timeScale = 1; ReleaseInset(); }

        // ---------------------------------------------------------------- the clutch catch
        public enum ClutchState { None, Waiting, Caught, Missed }
        ClutchState clutch;
        BaseballPlay robbedPlay;
        int playField;              // the team in the field for the play
        bool clutchPressed, clutchCued; float clutchDecidedAt = -1; double clutchHeldSince = -1;
        /// How close to the moment (play seconds, as the TV shows it) the press must be, and how early the prompt opens.
        public const float ClutchWindow = .12f, ClutchLead = .75f;

        public ClutchState Clutch => clutch;
        /// This phone's player decides the clutch chance (their team is in the field).
        bool ClutchMine => playField >= 0 && Control[playField] == Side.Human && !PassThePhone;
        bool ClutchCpuHere => playField >= 0 && (Control[playField] == Side.Cpu || (Control[playField] == Side.Human && PassThePhone)) && (!Networked || HostPhone);
        bool InClutchSlow => LastPlay != null && LastPlay.Clutch.HasValue && clutch != ClutchState.None
            && playClock >= LastPlay.Clutch.Value.T - ClutchLead && (clutch == ClutchState.Waiting || playClock < clutchDecidedAt + .35f);
        /// The prompt is up for this phone's player: "dive" or "leap" ("" when not).
        public string ClutchPrompt => clutch == ClutchState.Waiting && ClutchMine && !clutchPressed && playClock >= LastPlay.Clutch.Value.T - ClutchLead ? ChanceKind(LastPlay.Clutch.Value) : "";
        /// What the chance asks for: "leap" at the wall, "dive" for a ball dropping in, "throw" on a bang-bang play at first.
        static string ChanceKind(in BaseballPlay.Chance c) => c.Throw ? "throw" : c.Leap ? "leap" : "dive";
        /// 1 when the prompt opens .. 0 at the moment to press (the TV's closing ring).
        public float ClutchRing => LastPlay != null && LastPlay.Clutch.HasValue ? Mathf.Clamp01((LastPlay.Clutch.Value.T - playClock) / ClutchLead) : 0;

        void BeginClutch(in BaseballHit hit, int bases, int outs)
        {
            playField = Rules.Fielding;
            clutchPressed = clutchCued = false; clutchDecidedAt = -1; clutchHeldSince = -1;
            clutch = LastPlay.Clutch.HasValue ? ClutchState.Waiting : ClutchState.None;
            robbedPlay = clutch == ClutchState.Waiting ? BaseballPlay.Resolve(hit, ContactPoint, bases, outs, robbed: true, chase: chase == ChaseState.Running) : null;
        }

        /// The phone's DIVE / LEAP / THROW button (or a lunge or flick of the phone while the prompt is up).
        public void PlayerDive()
        {
            if (chase == ChaseState.Running) { ChaseDive(); return; }
            if (clutch != ClutchState.Waiting || !ClutchMine || clutchPressed || LastPlay?.Clutch == null) return;
            var c = LastPlay.Clutch.Value;
            if (playClock < c.T - ClutchLead) return;   // (no prompt yet)
            clutchPressed = true;
            DecideClutch(Mathf.Abs(ShownClutchTime() - c.T) <= ClutchWindow);
        }

        /// The play time the TV shows now (its picture is behind by the AirPlay delay); held at the chance, it goes on counting at
        /// the slow-motion rate, so a press after the ring has closed is late.
        float ShownClutchTime()
        {
            const float slow = .3f;
            if (clutchHeldSince >= 0) return LastPlay.Clutch.Value.T + ((float)(Clock() - clutchHeldSince) - DisplayLatency) * slow * PlaySpeed;
            return playClock - DisplayLatency * Time.timeScale * PlaySpeed;
        }

        void UpdateClutch()
        {
            if (clutch != ClutchState.Waiting || LastPlay?.Clutch == null) return;
            var c = LastPlay.Clutch.Value;
            if (!clutchCued && playClock >= c.T - ClutchLead) { clutchCued = true; Cue?.Invoke(ClutchMine ? "clutch:" + ChanceKind(c) : "clutch:watch"); }
            if (ClutchMine)
            {
                // no press by the end of the window as the TV shows it: it gets away
                if (!clutchPressed && ShownClutchTime() > c.T + ClutchWindow) { clutchPressed = true; DecideClutch(false); }
            }
            else if (ClutchCpuHere && playClock >= c.T - .3f) { DecideClutch(ForceClutch ?? BaseballCpu.MakesClutchCatch(CpuSkill, c.Leap, seed * 31 + PitchNumber * 7 + 5)); ForceClutch = null; }
            else if (Control[playField] == Side.Remote && clutchHeldSince >= 0 && Clock() - clutchHeldSince > 6) DecideClutch(false);   // (the other phone never said)
            if (clutch == ClutchState.Waiting && playClock >= c.T && clutchHeldSince < 0) clutchHeldSince = Clock();
        }

        void DecideClutch(bool caught)
        {
            if (clutch != ClutchState.Waiting) return;
            if (Networked && (ClutchMine || ClutchCpuHere)) Send(new NetMsg { kind = "clutch", number = PitchNumber, caught = caught });
            ApplyClutch(caught);
        }

        void ApplyClutch(bool caught)
        {
            if (clutch != ClutchState.Waiting) return;
            clutch = caught ? ClutchState.Caught : ClutchState.Missed;
            clutchDecidedAt = playClock;
            if (caught && robbedPlay != null) { LastPlay = robbedPlay; Sticker = robbedPlay.Outcome.Call; Called?.Invoke(Sticker); }
            Cue?.Invoke(caught ? "clutch:caught" : "clutch:missed");
            OnClutchDecided(caught);
        }
    }
}
