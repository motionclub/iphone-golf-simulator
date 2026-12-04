using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// OG MOVES 12-02 (work/og-moves-install-1202; clips from work/tripo-anims-1201/og, approved by Adnan 12-01): the hand-built OG-style
    /// movement set, baked for the game's rig by Editor/OgMovesBake into Resources/HeroMovesOG/<Sex>/Og_<clip>.anim (+ OgMoves.json:
    /// speeds, loops, turn yaws). One shared grammar: idle / walk / jog / side-steps / back-step, start / stop / step-turns, hold variants
    /// (ball hug, racket ready) and outcome reactions.
    ///   OG_MOVES=0            the shipped clips everywhere (kill switch; also PlayerPrefs "og_moves" = 0)
    /// TENNIS stays as shipped (Adnan 12-02 after the A/B, work/og-moves-install-1202/tennis_ab: "as shipped better"); the tennis wiring
    /// (OG_MOVES_TENNIS, racket-ready loops) lives only in the test clone ~/ogmoves-1202.
    /// Strokes, swings, putts, the bowling approach / throw / release and the emote wheel are never touched.
    public static class OgMoves
    {
        public static bool? Force;
        public static bool On => Force ?? (Environment.GetEnvironmentVariable("OG_MOVES") is string e && e.Length > 0 ? e != "0" : PlayerPrefs.GetInt("og_moves", 1) == 1);

        [Serializable] public class Info { public string name; public float seconds; public bool loop; public float natural_speed_mps; public string hold; public float end_yaw_deg; public float exit_jog_phase; }
        [Serializable] class Table { public List<Info> clips = new List<Info>(); }
        public sealed class Set
        {
            public readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>();
            public readonly Dictionary<string, Info> info = new Dictionary<string, Info>();
            public AnimationClip Clip(string name) => clips.TryGetValue(name, out var c) ? c : null;
            public float Speed(string name, float fallback) => info.TryGetValue(name, out var i) && i.natural_speed_mps > 0 ? i.natural_speed_mps : fallback;
            public float Yaw(string name) => info.TryGetValue(name, out var i) ? i.end_yaw_deg : 0;
            public float ExitPhase(string name) => info.TryGetValue(name, out var i) ? i.exit_jog_phase : 0;
            public bool Complete => clips.Count > 0;
        }
        static readonly Set[] cache = new Set[2];
        /// The baked set for a body (names without the "Og_" prefix: "idle", "jog", "react_win"...). Empty when not baked.
        public static Set For(bool female)
        {
            int k = female ? 1 : 0; if (cache[k] != null) return cache[k];
            var s = new Set(); string sex = female ? "Female" : "Male";
            foreach (var c in Resources.LoadAll<AnimationClip>("HeroMovesOG/" + sex))
                if (c.name.StartsWith("Og_")) s.clips[c.name.Substring(3)] = c;
            var js = Resources.Load<TextAsset>("HeroMovesOG/" + sex + "/OgMoves");
            if (js) foreach (var i in JsonUtility.FromJson<Table>(js.text).clips) s.info[i.name] = i;
            return cache[k] = s;
        }

        // ---- golf (GolferView / GolfGame.HoleOut): Adnan 12-01, big win = the golf fist pump react_win, not a jump; no club-hold idle
        public const string GolfIdle = "Og_idle";
        /// The post-hole reaction tier: ace / eagle -> react_win, birdie / par -> react_good, bogey -> react_meh, double bogey or worse -> react_bad.
        public static string GolfReaction(int strokes, int toPar) =>
            strokes == 1 || toPar <= -2 ? "Og_react_win" : toPar <= 0 ? "Og_react_good" : toPar == 1 ? "Og_react_meh" : "Og_react_bad";
        public static bool IsOg(string move) => move != null && move.StartsWith("Og_");
    }
}
