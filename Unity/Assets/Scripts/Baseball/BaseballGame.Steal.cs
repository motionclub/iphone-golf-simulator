using UnityEngine;

namespace GolfArcade.Baseball
{
    /// (12-11) Stealing and the pickoff, and the batter's hot and cold zones (BaseballZones).
    ///
    /// The steal: with a runner on first (second empty) or on second (third empty), the batting side taps STEAL any time before the
    /// pitch leaves the hand. The TV and the pitcher's phone show RUNNER GOING!, and he runs with the pitch. A pitch that is put in
    /// play, fouled or walks him anyway cancels it; otherwise the catcher throws: safe or caught stealing, from the pitch (slow
    /// curves and changeups help the runner, a hard fastball helps the catcher) and the seed, so every phone gets the same.
    ///
    /// The pickoff: with a runner on, the pitcher can THROW OVER before the pitch. A runner who is going is picked off more often
    /// than not; one who is not going just gets back. Either way the pitch starts again (the steal is off). So the batter wants to go
    /// late, the pitcher wants to catch him early.
    ///
    /// Across phones the batting phone sends "steal" and the pitching phone "pickoff" (with its result); `pickSeq` counts the
    /// pickoffs on this pitch, so a steal sent before a pickoff the other phone already made is dropped on both.
    public sealed partial class BaseballGame
    {
        /// The base the runner is stealing from (1 or 2; 0: no steal on this pitch).
        public int StealFrom { get; private set; }
        int pickSeq; double stealAt = -1, cpuStealAt = -1, cpuPickAt = -1; bool cpuPickDecided;
        /// Times each batter (team, slot) has come up this game: his zones show from his second trip.
        int[,] faced = new int[2, 9];
        public const float PickoffCatch = .6f, CpuStealRate = .14f, CpuPickRate = .4f;

        /// The base a steal would be from now (0: none): the lead runner with the next base open.
        public int StealableFrom
        {
            get
            {
                if (Rules == null || Rules.Over) return 0;
                if (Rules.On(2) && !Rules.On(3)) return 2;
                if (Rules.On(1) && !Rules.On(2)) return 1;
                return 0;
            }
        }
        /// Before the pitch leaves the hand (on this phone's picture).
        bool BeforeRelease => Flow == Phase.PrePitch || (Flow == Phase.Windup && !(HumanPitching && thrown && (float)(Clock() - windupAt) >= BaseballPitch.Windup));
        public bool CanSteal => HumanBatting && StealFrom == 0 && StealableFrom > 0 && BeforeRelease;
        public bool CanPickoff => HumanPitching && Rules != null && (Rules.Bases & 7) != 0 && (Flow == Phase.PrePitch || (Flow == Phase.Windup && !thrown));

        // ---------------------------------------------------------------- the batting side
        /// The phone's STEAL button.
        public void PlayerSteal()
        {
            if (!CanSteal) return;
            DeclareSteal(StealableFrom);
            if (Networked) Send(new NetMsg { kind = "steal", number = PitchNumber, seq = pickSeq, from = StealFrom });
        }

        void DeclareSteal(int from)
        {
            if (StealFrom != 0 || from < 1 || from > 2 || !Rules.On(from) || Rules.On(from + 1)) return;
            StealFrom = from; stealAt = Clock(); cpuPickDecided = false;
            Say("RUNNER GOING!");
            Cue?.Invoke("steal:go");
            Debug.Log($"[Baseball] steal from {from} (pitch {PitchNumber})");
            if (built) { var r = Hero(Rules.Batting, onBase[from]); if (r) r.RunTo(Diamond.Base(from) + (Diamond.Base(from + 1) - Diamond.Base(from)).normalized * 3.6f, 4.5f); }
        }

        // ---------------------------------------------------------------- the pitching side
        /// The phone's THROW OVER button.
        public void PlayerPickoff()
        {
            if (!CanPickoff) return;
            bool caught = StealFrom > 0 && new System.Random(seed * 97 + PitchNumber * 13 + pickSeq * 5 + 1).NextDouble() < PickoffCatch;
            int from = StealFrom > 0 ? StealFrom : 0;
            if (Networked) Send(new NetMsg { kind = "pickoff", number = PitchNumber, seq = pickSeq, from = from, caught = caught });
            ApplyPickoff(from, caught);
        }

        /// Every phone: the throw over and what came of it. The pitch starts again.
        void ApplyPickoff(int from, bool caught)
        {
            pickSeq++;
            int lead = from > 0 ? from : Rules.On(2) ? 2 : Rules.On(1) ? 1 : 3;
            var r = built ? Hero(Rules.Batting, onBase[lead]) : null;
            if (caught)
            {
                onBase[lead] = -1;
                Rules.PickedOff(lead);
                Sticker = "PICKED OFF!"; Called?.Invoke(Sticker);
                PlayText = "Picked off " + (lead == 1 ? "first" : lead == 2 ? "second" : "third") + "!";
                if (r) r.Emote("EmoteSlump");
                Award(Rules.Fielding, CatchStar);
                Shake(.25f);
            }
            else
            {
                Say(from > 0 ? "BACK IN TIME!" : "THROW OVER");
                if (r) r.RunTo(Diamond.Base(lead), 6f);
            }
            Cue?.Invoke(caught ? "pickoff:out" : "pickoff:safe");
            ClearSteal();
            remoteWindup = false; pendingPitch = null;
            // the pitcher steps off: the throw over is its own little result, then the pitch again
            Flow = Phase.Result; phaseAt = Clock(); ResultHold = caught ? 1.6f : .8f;
            if (!caught) Sticker = "";
            Debug.Log($"[Baseball] pickoff from {lead}: {(caught ? "out" : "safe")}");
        }

        /// A foul (or a ball in play that comes back): the runner who was going walks back to his base.
        void RunnerBack()
        {
            if (StealFrom > 0 && built) { var r = Hero(Rules.Batting, onBase[StealFrom]); if (r) r.RunTo(Diamond.Base(StealFrom), 3f); }
            ClearSteal();
        }

        void ClearSteal() { StealFrom = 0; stealAt = -1; cpuStealAt = -1; cpuPickAt = -1; cpuPickDecided = false; }

        // ---------------------------------------------------------------- the computer
        /// Called every frame of the set and the windup: the computer's runner goes now and then, the computer's pitcher sometimes
        /// throws over at a runner he sees going (the host phone decides for the computer).
        void UpdateStealCpu(double now)
        {
            bool decide = !Networked || HostPhone;
            if (!decide || Rules == null) return;
            if (Flow == Phase.Windup && CpuBats && StealFrom == 0 && cpuStealAt < 0 && StealableFrom > 0 && Rules.Outs < 2)
            {
                var rnd = new System.Random(seed * 71 + PitchNumber * 19 + pickSeq * 3 + 7);
                cpuStealAt = rnd.NextDouble() < CpuStealRate ? windupAt + .25 + rnd.NextDouble() * .5 : double.MaxValue;
            }
            if (Flow == Phase.Windup && CpuBats && StealFrom == 0 && cpuStealAt > 0 && now >= cpuStealAt && cpuStealAt < double.MaxValue)
            {
                DeclareSteal(StealableFrom);
                if (StealFrom > 0 && Networked) Send(new NetMsg { kind = "steal", number = PitchNumber, seq = pickSeq, from = StealFrom });
            }
            if (StealFrom > 0 && CpuPitches && !cpuPickDecided && (Flow == Phase.Windup || Flow == Phase.PrePitch))
            {
                cpuPickDecided = true;
                cpuPickAt = new System.Random(seed * 89 + PitchNumber * 23 + pickSeq).NextDouble() < CpuPickRate ? now + .35 : -1;
            }
            if (cpuPickAt > 0 && now >= cpuPickAt && CpuPitches && (Flow == Phase.PrePitch || Flow == Phase.Windup) && !pendingPitchReleased(now))
            {
                cpuPickAt = -1;
                bool caught = StealFrom > 0 && new System.Random(seed * 97 + PitchNumber * 13 + pickSeq * 5 + 1).NextDouble() < PickoffCatch;
                int from = StealFrom;
                if (Networked) Send(new NetMsg { kind = "pickoff", number = PitchNumber, seq = pickSeq, from = from, caught = caught });
                ApplyPickoff(from, caught);
            }
        }
        bool pendingPitchReleased(double now) => Flow == Phase.Windup && (float)(now - windupAt) >= BaseballPitch.Windup - .05f;

        // ---------------------------------------------------------------- the pitch is settled
        /// After a taken pitch or a swing and a miss (every phone, from the same pitch): the catcher's throw.
        void SettleSteal(int number)
        {
            int from = StealFrom; ClearSteal();
            if (from == 0 || Rules.Over || halfOver || Rules.LastCall == "WALK" || !Rules.On(from) || Rules.On(from + 1)) return;
            bool safe = StealSafe(LastPitch, from, seed, number);
            int runner = onBase[from];
            var r = built ? Hero(Rules.Batting, runner) : null;
            Rules.Steal(from, safe);
            if (safe) { onBase[from + 1] = runner; onBase[from] = -1; }
            else onBase[from] = -1;
            Sticker = safe ? "STOLEN BASE!" : "CAUGHT STEALING!"; Called?.Invoke(Sticker);
            PlayText = safe ? $"{Lineup[Rules.Batting][Mathf.Max(0, runner)].Name} steals {(from == 1 ? "second" : "third")}" : "Caught stealing " + (from == 1 ? "second" : "third");
            if (safe) Award(Rules.Batting, HitStar); else Award(Rules.Fielding, CatchStar);
            if (r) { r.RunTo(Diamond.Base(from + 1), 7f); if (!safe) r.Emote("EmoteSlump"); }
            Cue?.Invoke(safe ? "steal:safe" : "steal:out");
            ResultHold = Mathf.Max(ResultHold, 1.6f);
            Debug.Log($"[Baseball] steal of {from + 1}: {(safe ? "safe" : "caught")}");
        }

        /// The catcher's throw against the runner: the pitch's speed and type, the base (third is the harder steal).
        public static bool StealSafe(BaseballPitch.Thrown p, int from, int seed, int number)
        {
            float chance = .62f;
            var t = (PitchType)p.type;
            if (t == PitchType.Changeup || t == PitchType.Curveball) chance += .14f;
            else if (t == PitchType.Slider) chance += .05f;
            chance -= Mathf.Max(0, p.mph - 86) * .012f;
            if (from == 2) chance -= .08f;
            return new System.Random(seed * 53 + number * 11 + from).NextDouble() < Mathf.Clamp(chance, .25f, .85f);
        }

        // ---------------------------------------------------------------- hot and cold zones
        int[] zonesCache; int zonesKey = -1;
        /// The batter up's zones (BaseballZones.For).
        public int[] BatterZones
        {
            get
            {
                if (Rules == null) return null;
                int team = Rules.Batting, slot = Rules.Batter[team], key = seed * 32 + team * 16 + slot;
                if (key != zonesKey) { zonesKey = key; zonesCache = BaseballZones.For(seed, team, slot); }
                return zonesCache;
            }
        }
        /// The zones show once the batter has been up before.
        public bool ZonesKnown => Rules != null && faced[Rules.Batting, Rules.Batter[Rules.Batting]] >= BaseballZones.RevealAt;
        /// For the phone: 9 characters when the zones show, "" otherwise.
        string ZonesLine => ZonesKnown ? BaseballZones.Line(BatterZones) : "";

        /// The hot / cold spot the pitch crossed in (0: neither, or off the zone).
        int ZoneOf(Vector3 at)
        {
            int cell = BaseballZones.Cell(at);
            return cell < 0 ? 0 : BatterZones[cell];
        }
    }
}
