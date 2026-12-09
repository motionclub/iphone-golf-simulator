using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Course
{
    /// 12-07: the next hole's models read from disk while this one is played, so building it behind the loading screen
    /// (HoleView.BuildSteps) finds them in memory instead of reading them then. A load still under way when the build asks
    /// is finished on the spot by Resources.Load, as before.
    ///
    /// Reads run at ThreadPriority.Low (Unity spends at most ~2 ms a frame bringing them in) and the previous priority comes back
    /// when they are done or the round ends: golf otherwise runs at Normal (~10 ms a frame), which could itself make a stall.
    public static class HolePreload
    {
        static readonly List<ResourceRequest> requests = new();
        static ThreadPriority? before;
        public static int Pending { get { int n = 0; foreach (var r in requests) if (!r.isDone) n++; return n; } }

        /// What building `hole` reads from Resources (HoleView.BuildSteps, GolfCoastalComposition.Model, GolfLandmarkFinish.Apply).
        public static IEnumerable<string> Paths(Hole hole)
        {
            yield return $"Course/hole_{hole.Number:00}";
            if (hole.Number is 9 or 12 && GolfCoastalComposition.Enabled) yield return $"Course/Resort/ReferenceHole{hole.Number:00}";
            yield return $"Course/Resort/Finish_{hole.Number:00}";
        }

        public static void Start(Hole hole)
        {
            Stop();
            if (hole == null) return;
            before = Application.backgroundLoadingPriority;
            Application.backgroundLoadingPriority = ThreadPriority.Low;
            foreach (var path in Paths(hole)) requests.Add(Resources.LoadAsync<GameObject>(path));
        }

        /// Called every frame by the game: the priority goes back once everything is in.
        public static void Tick() { if (before.HasValue && Pending == 0) Restore(); }

        /// The round is over or the next hole is being built: let go of the requests (the assets stay loaded while used).
        public static void Stop() { requests.Clear(); Restore(); }

        static void Restore()
        {
            if (before.HasValue && Application.backgroundLoadingPriority == ThreadPriority.Low) Application.backgroundLoadingPriority = before.Value;
            before = null;
        }
    }
}
