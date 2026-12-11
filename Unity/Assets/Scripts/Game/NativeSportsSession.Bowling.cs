using GolfArcade.Bowling;
using UnityEngine;

namespace GolfArcade.Game
{
    /// The `bowling` session (PLAN_Bowling.md §4, §11). Same bridge as golf and tennis: the phone's
    /// motion samples stream in on the binary channel and buttons arrive as commands.
    ///
    ///   phone -> Unity   start{sport:"bowling", mode: players "Ana|Sam" (one lane, turns; "cpu:<skill>:<name>" = a computer bowler)}  bowlMove{value: boards, + = left}
    ///                    bowlBoard{value: the board to stand on, 3..37 (the lane slider)}  bowlHold{value: 1 ball held / 0 thumb lifted}  bowlAim{value: degrees, + = right; the phone aims with its swing since 10-27}  bowlSkip (a walk, or the ball pickup)  bowlEmote{value: equipped slot 0..2, a player who is not up}
    ///                    latency{value: TV delay, s}  end
    ///   Unity -> phone   bowling(phase|player|frame|ball|board|grade|mph|hook°|rpm|standing pins|mine|walking|aim° (the last ball's)|canEmote), 4 a second
    ///                    bowlCue(top | bottom | crash:<pins>): the self-timed swing's haptic confirmations and the pin crash, the moment they happen
    ///                    bowlingGame("score=..;strikes=..;..."): the game is over (the phone's player), for XP
    public sealed partial class NativeSportsSession
    {
        BowlingGame bowling;

        static string SceneFor(string sport) => sport == "tennis" ? "Tennis" : sport == "bowling" ? "Bowling" : sport == "baseball" ? "Baseball" : "Golf";

        void BowlingLoaded(Message m)
        {
            bowling.Clock = SportsClock;
            bowling.MotionInput = !m.touch;
            bowling.Cue -= BowlingCue; bowling.Cue += BowlingCue;
            bowling.GameFinished -= BowlingOver; bowling.GameFinished += BowlingOver;
            bowling.CardReady -= BowlingCard; bowling.CardReady += BowlingCard;
            var players = string.IsNullOrEmpty(m.mode) ? new[] { string.IsNullOrEmpty(m.playerName) ? "You" : m.playerName } : m.mode.Split('|');
            // exhibition: a computer bowler is "cpu:<skill 0..1>:<name>"
            bowling.CpuSkill.Clear();
            for (int i = 0; i < players.Length; i++)
            {
                var part = players[i].Split(new[] { ':' }, 3);
                if (part.Length == 3 && part[0] == "cpu" && float.TryParse(part[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float skill))
                { players[i] = part[2]; while (bowling.CpuSkill.Count < i) bowling.CpuSkill.Add(-1); bowling.CpuSkill.Add(Mathf.Clamp01(skill)); }
            }
            // the phone's own player (seat 0) wears its locker look; computer bowlers and pass-the-phone friends keep the kit
            bowling.PlayerFemale.Clear(); bowling.PlayerFemale.Add(m.female);
            bowling.PlayerLook.Clear(); bowling.PlayerLook.Add((m.skinHex, m.shirt, m.shorts, m.accent));
            bowling.PlayerBall.Clear(); bowling.PlayerBall.Add(PartyCosmetics.BowlingBallSkin);   // the phone's own player's ball; the others bowl the club ball
            bowling.NewGame(players);
            bowling.EquipEmotes(m.emotes);   // this phone's player's three (the others in a pass-the-phone game keep the defaults)
        }

        void BowlingCue(string cue) => Emit("bowlCue", cue);
        // every bowler's sheet at the end, for the app's post-game on the TV (BowlingGame.NativePostGame)
        void BowlingCard(string card) { if (!GolfArcade.Bowling.BowlingLesson.Running) Emit("bowlingCard", card); }
        // (a lesson that outlasts ten frames racks up a new game instead of ending: BowlingLesson)
        void BowlingOver(string summary) { if (!GolfArcade.Bowling.BowlingLesson.Running) Emit("bowlingGame", summary); }

        bool BowlingReceive(Message m)
        {
            if (!bowling) return false;
            switch (m.action)
            {
                case "bowlMove": if (!paused && !float.IsNaN(m.value)) bowling.PlayerMove(Mathf.Clamp(m.value, -39, 39)); return true;
                case "bowlBoard": if (!paused && !float.IsNaN(m.value)) bowling.PlayerBoard(Mathf.Clamp(m.value, 1, 39)); return true;
                case "bowlHold": if (!paused) bowling.PlayerHold(m.value > 0); return true;
                case "bowlAim": if (!paused && !float.IsNaN(m.value)) bowling.PlayerAim(Mathf.Clamp(m.value, -BowlingGame.MaxAim * 2, BowlingGame.MaxAim * 2)); return true;
                case "bowlSkip": if (!paused) bowling.SkipWalks(); return true;
                case "bowlEmote": if (!paused && m.value == Mathf.Floor(m.value)) bowling.PlayerEmote((int)m.value); return true;   // a player who is not up (11-22)
                case "latency": bowling.DisplayLatency = Mathf.Clamp(m.value, 0, .5f); return true;
            }
            return false;
        }

        void BowlingSample(in Sample s)
        {
            if (bowling && !paused && !touch && s.valid) bowling.NativeMotion(s.time, s.qx, s.qy, s.qz, s.qw, s.rx, s.ry, s.rz);
        }
    }
}
