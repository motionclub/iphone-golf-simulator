using System;
using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// ARM-TORSO BAKE 12-03 (work/armtorso-1202): the strokes' arm-out-of-torso fix solved OFFLINE (ArmTorsoBakeTests scores every frame of every
    /// affected clip on all three bodies of the sex; tools/bake.py picks the smoothest path through time under hard rate limits) and played back
    /// here by clip time: an upper-torso turn (yaw / roll spread over the spine) and an elbow swivel per arm, the wrists and hands exactly where the
    /// clip has them (HeroArmTorso.ApplyFix), and where a straight arm crosses the chest the shoulders brought a little forward (pro). Nothing is searched at runtime, so nothing pops; HeroArmTorsoGuard stays as a slow safety net.
    /// Tracks: Resources/ArmTorsoBake/<Female|Male>.json, keyed by the clip's own name (the six heroes share one rig per sex, so one track per
    /// sex keeps every body's hands). ARM_TORSO_BAKE=0 (environment) switches it off.
    public static class HeroArmTorsoBake
    {
        public static bool Enabled = Environment.GetEnvironmentVariable("ARM_TORSO_BAKE") != "0";

        [Serializable] public class Track { public string clip; public float fps = 60; public float[] yaw, roll, swL, swR, pro; }
        [Serializable] class Set { public Track[] tracks; }
        static Dictionary<string, Track> tracks;

        static void Load()
        {
            tracks = new Dictionary<string, Track>();
            foreach (var sex in new[] { "Female", "Male" })
            {
                // (tests: ARM_TORSO_BAKE_DIR = a folder of freshly solved <Sex>.json, read without an asset import)
                var dir = Environment.GetEnvironmentVariable("ARM_TORSO_BAKE_DIR"); string text = null;
                if (!string.IsNullOrEmpty(dir)) { var f = System.IO.Path.Combine(dir, sex + ".json"); if (System.IO.File.Exists(f)) text = System.IO.File.ReadAllText(f); }
                else { var ta = Resources.Load<TextAsset>("ArmTorsoBake/" + sex); if (ta) text = ta.text; }
                if (text == null) continue;
                try { var set = JsonUtility.FromJson<Set>(text); if (set?.tracks != null) foreach (var t in set.tracks) if (t != null && !string.IsNullOrEmpty(t.clip)) tracks[sex + "/" + t.clip] = t; }
                catch (Exception e) { Debug.LogWarning($"[ArmTorsoBake] {sex}: {e.Message}"); }
            }
        }
        /// Tests: reload after writing new tracks.
        public static void Reload() => tracks = null;
        public static bool Has(bool female, string clip) { if (tracks == null) Load(); return clip != null && tracks.ContainsKey((female ? "Female/" : "Male/") + clip); }

        static float At(float[] a, float f)
        {
            if (a == null || a.Length == 0) return 0;
            f = Mathf.Clamp(f, 0, a.Length - 1); int i = Mathf.Min((int)f, a.Length - 2); if (i < 0) return a[0];
            return Mathf.Lerp(a[i], a[i + 1], f - i);
        }
        public struct Fix { public float yaw, roll, swL, swR, pro; public bool Any => Mathf.Abs(yaw) + Mathf.Abs(roll) + Mathf.Abs(swL) + Mathf.Abs(swR) + Mathf.Abs(pro) > 1e-3f; }
        /// The fix of one clip at time t (s), x weight; false when the clip has no track.
        public static bool Get(bool female, string clip, float t, float w, ref Fix fix)
        {
            if (!Enabled || w <= 0 || string.IsNullOrEmpty(clip)) return false;
            if (tracks == null) Load();
            if (!tracks.TryGetValue((female ? "Female/" : "Male/") + clip, out var tr)) return false;
            float f = t * tr.fps;
            fix.yaw += w * At(tr.yaw, f); fix.roll += w * At(tr.roll, f); fix.swL += w * At(tr.swL, f); fix.swR += w * At(tr.swR, f); fix.pro += w * At(tr.pro, f);
            return true;
        }
        /// The weighted fix of the clips on screen (clip name, clip time s, weight 0..1: the caller's mix).
        public static Fix Mix(bool female, List<(string clip, float t, float w)> mix)
        {
            var fix = new Fix(); if (mix == null) return fix;
            foreach (var (clip, t, w) in mix) Get(female, clip, t, w, ref fix);
            return fix;
        }
    }
}
