using GolfArcade.Baseball;
using GolfArcade.Tennis;
using UnityEngine;

namespace GolfArcade.Game
{
    /// The `baseball` session (PLAN_Baseball.md §3, §7). Same bridge as the other sports: the phone's motion samples stream in on
    /// the binary channel (the bat swing and the throw are read in Unity, BaseballMotion) and buttons arrive as commands.
    ///
    ///   phone -> Unity   start{sport:"baseball", mode: "exhibition" (you are the visitors) | "exhibition-home" | "pass:<away name>|<home name>", games: innings, difficulty: the
    ///                          computer's skill 0..1, shirt: the player's team colour}
    ///                    bbPitch{value: 0 FB, 1 CB, 2 SL, 3 CH}  bbAim{value: x, value2: y, -1..1 across / up the target pad}
    ///                    bbLock{value: 1 the aim is locked (a throw from the set now pitches), 0 aim again}
    ///                    bbThrow{value: 1 thumb down (start the windup) / 0 up}  bbSwing (touch play's swing)  bbSkip  latency{value: TV delay, s}
    ///                    bbTouch{value: 1 buttons only, 0 motion}  bbSuper{value: 1 arm / 0 disarm the super pitch or swing}
    ///                    bbCharge{value: 1 held / 0 let go}  bbDive (the clutch catch: dive / leap; in the chase a dive)
    ///                    bbSteal (the runner goes) bbPickoff (the pitcher throws over)
    ///                    bbThrowTo{value: 1..3 a base, 4 home, 0 the best play} (the fielder has the ball)
    ///                    bbRun{value: x, value2: y} (the chase: the pad steering the player's fielder, -1..1, y away from the plate)
    ///   Unity -> phone   baseball(phase|role|inning|top|outs|balls|strikes|bases|awayRuns|homeRuns|away|home|pitch|grade|mph|sticker|batter|meter|
    ///                    passTo|starsAway|starsHome|armed|charge|clutch), 4 a second; bbCue(windup | thrown:<FB|CB|SL|CH, the pitch the throw made> | release:<grade> |
    ///                    contact:<quality>[:super|:charged] | strike | ball | half | stepoff | super:on|off | charged | clutch:dive|leap|throw|watch|caught|missed | chase:on|caught|missed)
    ///                    as it happens;
    ///                    baseballGame("runs=..;hits=..;...") when the game is over, for XP
    public sealed partial class NativeSportsSession
    {
        BaseballGame baseball;

        void BaseballLoaded(Message m)
        {
            baseball.Clock = SportsClock;
            baseball.SetPaused(paused);
            baseball.MotionInput = !m.touch;
            baseball.Cue -= BaseballCue; baseball.Cue += BaseballCue;
            baseball.GameFinished -= BaseballOver; baseball.GameFinished += BaseballOver;
            if (!string.IsNullOrEmpty(m.network)) return;   // SportsMultiplayer.Configure sets the teams up (BaseballGame.Network)
            baseball.Innings = Mathf.Clamp(m.games, 1, 9);
            if (m.difficulty >= 0) baseball.CpuSkill = Mathf.Clamp01(m.difficulty);
            var skin = !string.IsNullOrEmpty(m.skinHex) ? HeroKit.Hex(m.skinHex) : (Color?)null;
            string me = string.IsNullOrEmpty(m.playerName) ? "You" : m.playerName;
            if (!string.IsNullOrEmpty(m.mode) && m.mode.StartsWith("pass:"))
            {
                // pass the phone: two people, one bats each half; the fielding side's pitches are the computer's
                var names = m.mode.Substring(5).Split('|');
                baseball.Control[0] = baseball.Control[1] = BaseballGame.Side.Human;
                baseball.PassThePhone = true;
                baseball.Player[0] = names.Length > 0 && names[0].Length > 0 ? names[0] : me;
                baseball.Player[1] = names.Length > 1 && names[1].Length > 0 ? names[1] : "Player 2";
            }
            int you = 0;
            if (string.IsNullOrEmpty(m.mode) || !m.mode.StartsWith("pass:"))
            {
                // 12-09: solo, the player picks a side: "exhibition" = the visitors (bat first), "exhibition-home" = the home team
                // (pitch first, bat last). Their team is the Gulls in their shirt either way; the computer is the Parrots.
                you = m.mode == "exhibition-home" ? 1 : 0;
                baseball.Control[you] = BaseballGame.Side.Human; baseball.Control[1 - you] = BaseballGame.Side.Cpu;
                baseball.PassThePhone = false;
                baseball.Player[you] = me; baseball.Player[1 - you] = "";
                baseball.TeamNames[you] = "Gulls"; baseball.TeamNames[1 - you] = "Parrots";
                baseball.TeamShirt[you] = BaseballCpu.Teams[0].Shirt; baseball.TeamShirt[1 - you] = BaseballCpu.Teams[1].Shirt;
                baseball.ClearPlayerLook(1 - you);
            }
            else { baseball.TeamNames[0] = "Gulls"; baseball.TeamNames[1] = "Parrots"; baseball.TeamShirt[0] = BaseballCpu.Teams[0].Shirt; baseball.TeamShirt[1] = BaseballCpu.Teams[1].Shirt; baseball.ClearPlayerLook(1); }
            // the player's team plays in their locker shirt colour, if they picked one
            if (!string.IsNullOrEmpty(m.shirt)) baseball.TeamShirt[you] = HeroKit.Hex(m.shirt);
            baseball.NewGame();
            baseball.SetPlayerLook(you, m.female, skin);
            baseball.NewGame();
        }

        void BaseballCue(string cue)
        {
            Emit("bbCue", cue);
            // (12-11 b) cues come in bursts and the phone sees only the last of a burst: the chase and the throw pick also ride on the
            // state line, sent at once here so the stick (or the bases) come up without waiting for the next quarter-second update
            if (cue == "chase:on" || cue == "throw:pick" || cue.StartsWith("chase:") || cue.StartsWith("throw:")) Emit("baseball", baseball.NativeState);
        }
        void BaseballOver(string summary) => Emit("baseballGame", summary);

        bool BaseballReceive(Message m)
        {
            if (!baseball) return false;
            switch (m.action)
            {
                case "bbPitch": if (!paused && !float.IsNaN(m.value)) baseball.SelectPitch(Mathf.RoundToInt(m.value)); return true;
                case "bbAim": if (!paused) baseball.SetAim(m.value, m.value2); return true;
                case "bbLock": if (!paused) baseball.LockAim(m.value > 0); return true;
                case "bbThrow": if (!paused) baseball.PlayerThrow(m.value > 0); return true;
                case "bbSwing": if (!paused) baseball.PlayerSwingTap(); return true;
                case "bbSkip": if (!paused) baseball.Skip(); return true;
                case "bbSuper": if (!paused) baseball.PlayerSuper(m.value > .5f); return true;
                case "bbCharge": if (!paused) baseball.PlayerCharge(m.value > .5f); return true;
                case "bbDive": if (!paused) baseball.PlayerDive(); return true;
                case "bbSteal": if (!paused) baseball.PlayerSteal(); return true;
                case "bbPickoff": if (!paused) baseball.PlayerPickoff(); return true;
                case "bbThrowTo": if (!paused && !float.IsNaN(m.value)) baseball.PlayerThrowTo(Mathf.RoundToInt(m.value)); return true;
                case "bbRun": if (!paused) baseball.SetChaseInput(m.value, m.value2); return true;
                // the phone's "buttons only" switch: The Show's three taps and a swing button instead of the motion
                case "bbTouch": baseball.MotionInput = !touch && m.value < .5f; return true;
                case "latency": baseball.DisplayLatency = Mathf.Clamp(m.value, 0, .5f); return true;
            }
            return false;
        }

        void BaseballSample(in Sample s)
        {
            if (baseball && !paused && !touch && s.valid) baseball.NativeMotion(s.time, s.qx, s.qy, s.qz, s.qw, s.rx, s.ry, s.rz);
        }
    }
}
