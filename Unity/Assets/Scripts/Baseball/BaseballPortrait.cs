using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace GolfArcade.Baseball
{
    /// The TV's portrait camera (PLAN_Baseball.md §12): a head-and-shoulders close-up of one hero, drawn into a small texture for
    /// the HUD's cut-ins (a super pitch or swing gets the hero's face in a slanted band across the screen). It renders only while a
    /// portrait is wanted, by hand after the game has posed everyone, so it costs nothing the rest of the time.
    public sealed class BaseballPortrait : MonoBehaviour
    {
        public const int Width = 640, Height = 400;
        public RenderTexture Texture { get; private set; }
        Camera cam;
        BaseballHero subject;
        float until = -1, side = 1;
        Vector3 pos, look; bool placed;

        public static BaseballPortrait Create(Transform parent)
        {
            var go = new GameObject("BaseballPortrait"); go.transform.SetParent(parent, false);
            var p = go.AddComponent<BaseballPortrait>();
            p.Texture = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { name = "BaseballPortrait", antiAliasing = 1 };
            p.Texture.Create();
            p.cam = go.AddComponent<Camera>();
            p.cam.enabled = false;   // drawn by hand (LateUpdate) only while showing
            p.cam.targetTexture = p.Texture;
            p.cam.fieldOfView = 24; p.cam.nearClipPlane = .08f; p.cam.farClipPlane = 600;
            p.cam.clearFlags = CameraClearFlags.SolidColor; p.cam.backgroundColor = new Color(.62f, .76f, .92f);
            var data = p.cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.None; data.renderShadows = false;
            return p;
        }

        /// Frames `hero` for `seconds` of unscaled time (from the side of his face that `side` picks: +1 his left, -1 his right).
        public void Show(BaseballHero hero, float seconds, float faceSide = 1)
        {
            subject = hero; until = BaseballHudArt.Now + seconds; side = faceSide; placed = false;
        }

        public bool Showing => subject && BaseballHudArt.Now < until;

        void LateUpdate()
        {
            if (!Showing || !subject.HeadBone) return;
            var head = subject.HeadBone;
            // the way the face points: where the eyes go (the batter at the pitcher), else the way the body faces
            var face = subject.LookAt.HasValue ? subject.LookAt.Value - head.position : subject.transform.forward; face.y = 0;
            if (face.sqrMagnitude < .01f) face = subject.transform.forward;
            face.Normalize();
            var right = Vector3.Cross(Vector3.up, face);
            var at = head.position + Vector3.down * .08f;
            var wantPos = at + face * 1.5f + right * (.55f * side) + Vector3.up * .02f;
            var wantLook = at + right * (-.12f * side);
            // a slow push in while it shows (and no jitter from the pose)
            float k = placed ? 1 - Mathf.Exp(-BaseballHudArt.Dt * 10) : 1;
            pos = Vector3.Lerp(pos, wantPos, k); look = Vector3.Lerp(look, wantLook, k); placed = true;
            float left = Mathf.Clamp01((until - BaseballHudArt.Now) / 1.2f);
            var p = Vector3.Lerp(look, pos, .9f + .1f * left);
            cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(look - p));
            cam.Render();
        }

        void OnDestroy() { if (Texture) { Texture.Release(); Destroy(Texture); } }
    }
}
