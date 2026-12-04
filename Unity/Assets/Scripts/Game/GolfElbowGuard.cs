using System;
using UnityEngine;

namespace GolfArcade.Game
{
    /// GOLF ELBOWS 12-02: the elbows-out pass (GolfSwingClearance.KeepElbowsOut) as the LAST arm pass of the frame, after HeroGripPolish's
    /// late golf hand seat (order 1160), which re-solves the arms and undid a pass run inside GolferView's evaluate (measured: the held
    /// finish kept 1.7-2.2 cm of trail arm in the chest / neck). Hands and club are untouched by the swivel.
    [DefaultExecutionOrder(1170)]
    public sealed class GolfElbowGuard : MonoBehaviour
    {
        GolfSwingClearance clearance; Func<bool> active, finish; Func<float> rescue;
        // (A/B, Editor diagnostics: GOLF_ELBOW_GUARD=0 no pass, GOLF_FINISH_RESCUE=0 no shoulder / grip rescue)
        static readonly bool Off = Environment.GetEnvironmentVariable("GOLF_ELBOW_GUARD") == "0", NoRescue = Environment.GetEnvironmentVariable("GOLF_FINISH_RESCUE") == "0";
        public GolfElbowGuard Init(GolfSwingClearance c, Func<bool> isActive, Func<bool> isFinish, Func<float> rescueScale = null) { clearance = c; active = isActive; finish = isFinish; rescue = rescueScale; return this; }
        void LateUpdate()
        {
            if (clearance == null || active == null || !active()) return;
            if (Off) return;
            clearance.KeepElbowsOut(!NoRescue && finish != null && finish(), rescue != null ? Mathf.Clamp01(rescue()) : 1);
        }
    }
}
