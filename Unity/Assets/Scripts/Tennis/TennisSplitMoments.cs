using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.Tennis
{
    /// 12-05 (PLAN_SplitScreen_Tennis_1205.md, step 3): the moments a shared TV leaves the split for one camera, as the motion tennis
    /// games do (Switch Sports, Mario Tennis Fever / Aces): the intro, game, set and match go full screen, then the split comes back.
    /// The layout never cuts while you can see it: two shutters close from the outer edges to the seam, the layout changes behind
    /// them, and they open again (0.25 s in all).
    public sealed class SplitLayoutSwitch
    {
        /// Shutters closing (the layout changes when they meet), then opening.
        public const float Close = .12f, Open = .13f, Length = Close + Open;
        bool started;
        float t = -1;
        /// The layout on screen: true = the two halves.
        public bool Split { get; private set; } = true;
        /// How far the shutters are closed, 0 (open) to 1 (met at the seam).
        public float Cover { get; private set; }
        public bool Switching => t >= 0;

        /// One frame: `wantSplit` is the layout the game wants now. The first frame takes it without a wipe (the match loading).
        public bool Step(bool wantSplit, float dt)
        {
            if (!started) { started = true; Split = wantSplit; Cover = 0; return Split; }
            if (t < 0 && wantSplit != Split) t = 0;
            else if (t >= 0) t += Mathf.Max(0, dt);
            if (t >= 0)
            {
                // (the layout changes once, when they meet, to what is wanted then)
                if (t >= Close && t - Mathf.Max(0, dt) < Close) Split = wantSplit;
                if (t >= Length) { t = -1; Cover = 0; }
                else Cover = t < Close ? Smooth(t / Close) : 1 - Smooth((t - Close) / Open);
            }
            return Split;
        }
        /// Take `split` at once, with no wipe (before the match has begun: the intro starts on a whole screen, not by wiping into it).
        public void Reset(bool split) { started = true; Split = split; t = -1; Cover = 0; }
        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }
    }

    /// Where a camera stands for one team's moment: in front of them, from the net side, a little to one side and above, the
    /// winners filling the picture (the whole screen for a game or the match, their own half for an ace or winner cut-in).
    public static class TennisSplitShots
    {
        public const float Fov = 30, MaxFov = 50, Height = 1.6f, LookHeight = 1.05f;

        /// `a` (and `b`, a doubles partner) in world space; `nearEnd`: the team plays from the near end (z < 0) and faces +z.
        /// `push` 0..1 eases the camera in over the moment.
        public static TennisSplitCamera.Placement Winners(Vector3 a, Vector3? b, bool nearEnd, float aspect, bool tight, float push = 0)
        {
            // in the near team's frame (facing +z): the far team's moment is the same shot turned half way round
            if (!nearEnd) { a = new Vector3(-a.x, a.y, -a.z); if (b.HasValue) b = new Vector3(-b.Value.x, b.Value.y, -b.Value.z); }
            Vector3 centre = b.HasValue ? (a + b.Value) * .5f : a; centre.y = 0;
            // Both players head to foot inside the picture: first a wider lens (up to MaxFov), then further back, so a spread doubles
            // team is not shot from over the net through the other team. A partner at the net stands nearer the camera than one at the
            // baseline, so the shot is checked point by point, not by the team's width alone.
            aspect = Mathf.Max(.3f, aspect);
            float dist = tight ? 3.8f : 5.2f, fov = Fov;
            float side = centre.x > 0 ? -1 : 1;   // (from the middle of the court's side of them)
            var look = centre + new Vector3(0, LookHeight, 0);
            Vector3 position = default;
            for (int step = 0; step < 40; step++)
            {
                position = centre + new Vector3(side * dist * .28f, Height, dist);
                var trial = new TennisSplitCamera.Placement { position = position, look = look, fov = fov };
                if (Holds(trial, aspect, a) && (!b.HasValue || Holds(trial, aspect, b.Value))) break;
                if (fov < MaxFov) fov = Mathf.Min(MaxFov, fov + 4); else dist *= 1.08f;
            }
            dist *= 1 - .08f * Mathf.Clamp01(push);
            position = centre + new Vector3(side * dist * .28f, Height, dist);
            if (!nearEnd) { position = new Vector3(-position.x, position.y, -position.z); look = new Vector3(-look.x, look.y, -look.z); }
            return new TennisSplitCamera.Placement { position = position, look = look, fov = fov };
        }
        /// A player's feet and head (and an arm's reach either side) inside the picture, with room to spare.
        static bool Holds(TennisSplitCamera.Placement c, float aspect, Vector3 p)
        {
            p.y = 0;
            for (int k = 0; k < 4; k++)   // (no array: this runs every frame of a moment)
            {
                var q = p + new Vector3(k % 2 == 0 ? -.8f : .8f, k < 2 ? .05f : 1.9f, 0);
                if (!TennisSplitCamera.Project(c, aspect, q, out float x, out float y, out _) || Mathf.Abs(x) > .86f || Mathf.Abs(y) > .86f) return false;
            }
            return true;
        }
    }

    /// The shutters drawn over the whole TV (above every HUD) while the layout switches.
    public sealed class TennisSplitWipe : MonoBehaviour
    {
        RectTransform left, right;
        public static TennisSplitWipe Create(int display)
        {
            var canvas = new GameObject("Tennis split wipe").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 40; canvas.targetDisplay = display;
            var scaler = canvas.gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720);
            var wipe = canvas.gameObject.AddComponent<TennisSplitWipe>();
            wipe.left = wipe.Shutter((RectTransform)canvas.transform, 0); wipe.right = wipe.Shutter((RectTransform)canvas.transform, 1);
            wipe.Show(0);
            return wipe;
        }
        RectTransform Shutter(RectTransform root, int i)
        {
            var panel = new GameObject(i == 0 ? "Left shutter" : "Right shutter").AddComponent<Image>();
            panel.transform.SetParent(root, false); panel.raycastTarget = false; panel.color = TennisHud.NavyDeep;
            var edge = new GameObject("Edge").AddComponent<Image>(); edge.transform.SetParent(panel.transform, false); edge.raycastTarget = false;
            edge.color = i == 0 ? TennisSplitHud.LeftColor : TennisSplitHud.RightColor;
            var e = edge.rectTransform; e.anchorMin = new Vector2(1 - i, 0); e.anchorMax = new Vector2(1 - i, 1); e.pivot = new Vector2(1 - i, .5f);
            e.sizeDelta = new Vector2(10, 0); e.anchoredPosition = Vector2.zero;
            return panel.rectTransform;
        }
        /// 0: open (nothing drawn); 1: the two shutters meet at the seam.
        public void Show(float cover)
        {
            bool on = cover > .001f;
            if (gameObject.activeSelf != on) gameObject.SetActive(on);
            if (!on) return;
            float w = .5f * Mathf.Clamp01(cover) + .002f;   // (a hair over half each: no gap at the seam when they meet)
            left.anchorMin = Vector2.zero; left.anchorMax = new Vector2(w, 1); left.offsetMin = left.offsetMax = Vector2.zero;
            right.anchorMin = new Vector2(1 - w, 0); right.anchorMax = Vector2.one; right.offsetMin = right.offsetMax = Vector2.zero;
        }
    }
}
