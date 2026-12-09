using UnityEngine;

namespace GolfArcade.Game
{
    /// 12-07: the match's stall count (StallLedger) for the app's match_performance event. The app says when the match is on screen
    /// ("stallsReset", the moment its own frame meter starts); from then on the count so far goes to the app every few seconds ("stalls"),
    /// so the latest one is at hand however the match ends.
    public sealed partial class NativeSportsSession
    {
        const float StallsEvery = 5f;
        string tennisPhase = "";
        float stallsNextAt = -1;

        void StallsReset() { StallLedger.Reset(); stallsNextAt = Time.realtimeSinceStartup + StallsEvery; }

        void StallsTick()
        {
            if (stallsNextAt < 0 || Time.realtimeSinceStartup < stallsNextAt) return;
            stallsNextAt = Time.realtimeSinceStartup + StallsEvery;
            var summary = StallLedger.Summary();
            if (summary.Length > 0) Emit("stalls", summary);
        }

        /// Which part of the game a stall happened in: golf's state ("Address", "Flight", "Loading"…), tennis's phase, bowling.
        string StallMoment()
        {
            if (paused) return "paused";
            if (golf) return golf.NativeState;
            if (tennis) return string.IsNullOrEmpty(tennisPhase) ? "tennis" : tennisPhase;
            if (bowling) return "bowling";
            return "";
        }
    }
}
