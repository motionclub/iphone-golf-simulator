using System;
using System.Collections;
using System.Collections.Generic;
using GolfArcade.Course;
using GolfArcade.UI;
using UnityEngine;

namespace GolfArcade.Game
{
    /// The wait between two holes. Building a hole takes the main thread for a second or three, so the next hole
    /// is started behind a loading screen (UI/HoleLoadingCover.cs): the screen goes up first and is drawn, and only
    /// then is the hole built, slice by slice (StartHoleSteps), the screen drawing between the slices.
    public sealed partial class GolfGame
    {
        /// The least a loading screen stays up, so a quick hole does not make it flash (seconds, unscaled). The tests set it to 0.
        public static float LoadCoverMinimum = 0.9f;
        /// How long the screen is up and drawn before the first slice of the build, so the TV's and the phone's own
        /// covers are up too (seconds, unscaled).
        public static float LoadCoverLead = 0.3f;

        HoleLoadingCover loadingCover;
        bool loadingHole, coverNextRoundStart;
        bool deferFirstHole; System.Collections.Generic.IEnumerator<float> firstHoleSteps;

        /// The next hole is being built behind the loading screen: the game's frame loop stands still till it is done.
        public bool LoadingHole => loadingHole;
        public HoleLoadingCover LoadingCover => loadingCover;
        /// What the last hole load did: the progress it had reached and the milliseconds the slice before it took.
        public readonly List<(float progress, double ms)> HoleLoadLog = new();
        public double LastHoleLoadMilliseconds { get; private set; }
        public double LongestLoadSliceMilliseconds { get; private set; }
        /// The state the phone is told: "Loading" while the screen is up.
        public string NativeState => loadingHole ? "Loading" : NativePhase;

        /// Starts a hole of the round behind the loading screen; holeIndex etc. follow when it is built. A game that is
        /// not running (a test that never drew a frame) starts it at once.
        void StartHoleBehindCover(int index)
        {
            if (loadingHole) return;
            if (!isActiveAndEnabled || !rig) { StartHole(index); return; }
            StartCoroutine(LoadHole(index));
        }

        HoleLoadingCover.Info InfoFor(int index)
        {
            var next = course.Holes[index];
            // a round linking courses names the one the hole is on ("WILD ISLES" for its 13th), not the whole tour
            bool linked = course.Key != null && (course.Key.IndexOf('+') > 0 || course.Key == DailyHoleInOne.CourseKey);   // (the Daily Hole in One's holes are dealt from every course)
            var info = new HoleLoadingCover.Info
            {
                Hole = next, Course = linked ? Course.Course.Containing(next.Number)?.Name ?? course.Name : course.Name, Name = next.Name, Blurb = next.Blurb,
                Ordinal = index + 1, Count = course.Holes.Length, Par = next.Par, Yards = next.Length,
            };
            // the Daily Challenge's own screen: which shot, the points so far, its own tips (GolfGame.HoleInOne.cs)
            return HoleInOne ? DailyLoadingInfo(info, index) : info;
        }

        /// What the bar says while the hole is built ("Cutting today's cup…" in the Daily Challenge).
        string LoadWords(float p) => HoleInOne
            ? (p < 0.3f ? "Setting up today's shot…" : p < 0.85f ? "Cutting today's cup…" : "Finding your spot…")
            : WordsFor(p);
        static string WordsFor(float p) =>
            p < 0.1f ? "Packing the clubs…" : p < 0.3f ? "Shaping the fairway…" : p < 0.55f ? "Rolling out the greens…"
            : p < 0.85f ? "Planting the trees…" : p < 0.97f ? "Calling in the gallery…" : "Teeing it up…";

        IEnumerator LoadHole(int index)
        {
            loadingHole = true;
            HoleLoadLog.Clear(); LongestLoadSliceMilliseconds = 0;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            hud.HideScorecard();
            shotResultPanel?.gameObject.SetActive(false);
            if (!loadingCover) loadingCover = HoleLoadingCover.Create(rig.Camera);
            loadingCover.Show(InfoFor(index));
            loadingCover.SetProgress(0.04f, LoadWords(0));
            // up and drawn before the main thread is busy: the cover fully opaque, a moment longer for the
            // phone's and the TV's own covers, and one more frame so it is on the glass
            float until = Time.unscaledTime + LoadCoverLead;
            yield return null;
            while (!loadingCover.Opaque || Time.unscaledTime < until) yield return null;
            yield return null;
            holeOutCard?.Hide();   // the last hole's result stays up until the cover is over it

            HolePreload.Stop();   // (whatever is still loading finishes on the spot as the build reads it)
            var steps = StartHoleSteps(index);
            double previous = watch.Elapsed.TotalMilliseconds;
            while (true)
            {
                bool more = false; float progress = 0; Exception failure = null;
                try { more = steps.MoveNext(); if (more) progress = steps.Current; }
                catch (Exception e) { failure = e; }
                double now = watch.Elapsed.TotalMilliseconds;
                if (failure != null)
                {
                    Debug.LogException(failure);
                    loadingHole = false; loadingCover.Hide(true);
                    hud.Notice("Something went wrong — back to the menu", 2.5f);
                    SafeMenu();
                    yield break;
                }
                if (more) HoleLoadLog.Add((progress, now - previous));
                LongestLoadSliceMilliseconds = Math.Max(LongestLoadSliceMilliseconds, now - previous);
                previous = now;
                if (!more) break;
                loadingCover.SetProgress(progress, LoadWords(progress));
                yield return null;   // drawn: the ball rolls on, the next slice can take its turn
            }
            LastHoleLoadMilliseconds = watch.Elapsed.TotalMilliseconds;
            Debug.Log($"[HoleLoad] hole {hole.Number}: {LastHoleLoadMilliseconds:F0} ms in {HoleLoadLog.Count} slices, longest {LongestLoadSliceMilliseconds:F0} ms");
            loadingCover.SetProgress(1f, LoadWords(1));
            yield return null;
            while (loadingCover.ShownFor < LoadCoverMinimum) yield return null;
            loadingHole = false;
            loadingCover.Hide();
            PreloadNextHole();
        }

        /// 12-07: the next hole's models start loading now, in the background, while this one is played (Course/HolePreload.cs).
        void PreloadNextHole()
        {
            int next = holeIndex + 1;
            if (course?.Holes == null || next >= course.Holes.Length) { HolePreload.Stop(); return; }
            HolePreload.Start(course.Holes[next]);
        }
    }
}
