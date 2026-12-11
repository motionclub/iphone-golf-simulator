using GolfArcade.Multiplayer;
using GolfArcade.UI;
using MotionClub.Brand;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace GolfArcade.Baseball
{
    /// (12-11) Two people, one TV: both the batter and the pitcher need their own view of the at-bat. Before, the TV showed whichever
    /// side the TV's own phone played: when it pitched, the batter had to hit from the pitcher's camera out behind the mound.
    /// Now the batter's box view fills the TV (the batter needs the big picture to time the swing) and the pitcher's view from behind
    /// the mound sits in an inset at the top right while the pitcher aims and winds up, with the pitcher's target in it (the target
    /// and the pitch menu are no longer drawn on the batter's view). The pitcher's phone sends where it is aiming ("aim", 10 a
    /// second) so the TV can show it whichever phone has the TV. Online, each phone already shows its own side's view.
    public sealed partial class BaseballGame
    {
        /// Films and tests: act as the phone with the shared TV.
        public static bool ForceSharedTv;
        bool SharedTv => ForceSharedTv || (Networked && net.LocalView == NetworkConfiguration.ViewSplit);
        /// Both sides are people looking at this one TV (a dropped phone hands its side to the computer: back to one view).
        public bool TwoPeopleOneTv => SharedTv && Rules != null && Control[0] != Side.Cpu && Control[1] != Side.Cpu;
        /// The pitcher's inset is on the TV now.
        public bool PitcherInsetShown => insetCam && insetCam.enabled;

        const float InsetWidth = .34f, InsetMargin = .018f;
        Camera insetCam; Canvas insetCanvas; RectTransform insetTarget; Text insetLabel;
        Vector2 remoteAim = new Vector2(0, .78f); bool remoteAimLocked; int remoteAimType;
        float nextAimSend;

        /// Where the pitcher is aiming: this phone's own aim, or the other phone's last word.
        Vector2 PitcherAim => HumanPitching ? Aim : remoteAim;

        /// The pitching phone tells the other where it is aiming (just for the shared TV's inset; the pitch itself still carries its
        /// own target).
        void SendAim()
        {
            if (!Networked || !HumanPitching || Flow != Phase.PrePitch && Flow != Phase.Windup) return;
            if (Time.unscaledTime < nextAimSend) return;
            nextAimSend = Time.unscaledTime + .1f;
            SendFast(new NetMsg { kind = "aim", number = PitchNumber, x = Aim.x, z = Aim.y, caught = AimLocked, from = (int)Selected });
        }

        /// (12-11) The batter's phone sends where its floating bat is (10 a second), so the other phone's picture moves it too.
        Vector2 remoteBat; float nextBatSend;
        void SendBat()
        {
            if (!Networked || !HumanBatting || !MotionInput || Flow != Phase.PrePitch && Flow != Phase.Windup && Flow != Phase.Pitch) return;
            if (Time.unscaledTime < nextBatSend) return;
            nextBatSend = Time.unscaledTime + .1f;
            SendFast(new NetMsg { kind = "bat", number = PitchNumber, x = BatWiggle.x, z = BatWiggle.y });
        }
        void ReceiveBat(NetMsg m) { if (RemoteBats) remoteBat = new Vector2(Mathf.Clamp(m.x, -1, 1), Mathf.Clamp(m.z, -1, 1)); }
        /// The bat's float as this phone draws it: its own player's, or the other phone's (eased between packets).
        Vector2 ShownBat(bool mine)
        {
            if (mine) return BatWiggle;
            shownRemoteBat = Vector2.Lerp(shownRemoteBat, RemoteBats ? remoteBat : Vector2.zero, 1 - Mathf.Exp(-Time.deltaTime * 12));
            return shownRemoteBat;
        }
        Vector2 shownRemoteBat;

        void ReceiveAim(NetMsg m)
        {
            if (!RemotePitches || m.number != PitchNumber) return;
            remoteAim = new Vector2(m.x, m.z); remoteAimLocked = m.caught; remoteAimType = m.from;
        }

        bool InsetWanted => TwoPeopleOneTv && built && (Flow == Phase.PrePitch && !(WalkUp && PhaseTime < WalkUpTime) || Flow == Phase.Windup);

        /// Each frame after the main camera is placed.
        void UpdateInset()
        {
            bool want = InsetWanted;
            if (!want) { if (insetCam) { insetCam.enabled = false; insetCanvas.enabled = false; } return; }
            if (!insetCam) BuildInset();
            insetCam.targetDisplay = cam.targetDisplay; insetCanvas.targetDisplay = cam.targetDisplay;
            // the TV's own shape: a 16:9 inset on a 16:9 picture
            float w = InsetWidth, h = InsetWidth;
            insetCam.rect = new Rect(1 - w - InsetMargin, 1 - h - InsetMargin * cam.aspect, w, h);
            insetCam.ResetAspect();
            insetCam.aspect = cam.aspect;
            var v = PitcherCam;
            insetCam.transform.SetPositionAndRotation(v.Pos, Quaternion.LookRotation(v.Look - v.Pos));
            insetCam.fieldOfView = v.Fov;
            insetCam.enabled = true; insetCanvas.enabled = true;

            string who = Rules != null ? Player[Rules.Fielding] : "";
            insetLabel.text = string.IsNullOrEmpty(who) ? "PITCHER" : "PITCHER · " + who.ToUpperInvariant();
            // the target, where the pitcher's camera sees it (the marks' canvas is drawn by the inset camera: its own picture)
            var sp = insetCam.WorldToScreenPoint(new Vector3(PitcherAim.x, PitcherAim.y, Diamond.JudgeZ));
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)insetCanvas.transform, sp, insetCam, out var local);
            insetTarget.anchoredPosition = local;
            bool locked = HumanPitching ? AimLocked : remoteAimLocked;
            int type = HumanPitching ? (int)Selected : remoteAimType;
            insetTarget.GetComponent<Image>().color = locked ? BaseballPitch.Of((PitchType)Mathf.Clamp(type, 0, 3)).Colour : BrandColors.Gold;
            insetTarget.sizeDelta = Vector2.one * (locked ? 22 : 28);
        }

        void BuildInset()
        {
            insetCam = new GameObject("Baseball pitcher inset").AddComponent<Camera>();
            insetCam.CopyFrom(cam); insetCam.targetTexture = null; insetCam.tag = "Untagged"; insetCam.depth = cam.depth + 1;
            insetCam.clearFlags = CameraClearFlags.SolidColor;
            var data = cam.GetUniversalAdditionalCameraData(); var other = insetCam.GetUniversalAdditionalCameraData();
            other.renderPostProcessing = data.renderPostProcessing; other.antialiasing = data.antialiasing; other.renderShadows = data.renderShadows;
            other.volumeLayerMask = data.volumeLayerMask; other.requiresDepthTexture = data.requiresDepthTexture;
            other.requiresColorTexture = data.requiresColorTexture; other.stopNaN = data.stopNaN; other.dithering = data.dithering;
            insetCam.transform.SetParent(transform, false);

            insetCanvas = new GameObject("Baseball pitcher inset marks").AddComponent<Canvas>();
            insetCanvas.transform.SetParent(transform, false);
            insetCanvas.renderMode = RenderMode.ScreenSpaceCamera; insetCanvas.worldCamera = insetCam; insetCanvas.planeDistance = .5f;
            var scaler = insetCanvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(640, 360); scaler.matchWidthOrHeight = .5f;
            var root = (RectTransform)insetCanvas.transform;

            // a navy frame round the picture's edge
            for (int i = 0; i < 4; i++)
            {
                var bar = new GameObject("Edge" + i).AddComponent<Image>(); bar.transform.SetParent(root, false); bar.raycastTarget = false;
                bar.color = BrandColors.NavyDeep;
                var b = bar.rectTransform; bool across = i < 2;
                b.anchorMin = across ? new Vector2(0, i) : new Vector2(i - 2, 0); b.anchorMax = across ? new Vector2(1, i) : new Vector2(i - 2, 1);
                b.pivot = new Vector2(across ? .5f : i - 2, across ? i : .5f);
                b.sizeDelta = across ? new Vector2(0, 8) : new Vector2(8, 0); b.anchoredPosition = Vector2.zero;
            }
            // the name tab across the top left
            var tab = new GameObject("Tab").AddComponent<Image>(); tab.transform.SetParent(root, false); tab.raycastTarget = false;
            tab.color = BrandColors.NavyDeep;
            var tr = tab.rectTransform; tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0, 1); tr.sizeDelta = new Vector2(250, 40); tr.anchoredPosition = Vector2.zero;
            insetLabel = new GameObject("Label").AddComponent<Text>(); insetLabel.transform.SetParent(tab.transform, false); insetLabel.raycastTarget = false;
            insetLabel.font = BrandFonts.ExtraBoldItalic(UiKit.Display); insetLabel.fontSize = 24; insetLabel.color = BrandColors.Gold;
            insetLabel.alignment = TextAnchor.MiddleCenter; insetLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            var lr = insetLabel.rectTransform; lr.anchorMin = Vector2.zero; lr.anchorMax = Vector2.one; lr.sizeDelta = Vector2.zero;

            var ring = new GameObject("Target").AddComponent<Image>(); ring.transform.SetParent(root, false); ring.raycastTarget = false;
            ring.sprite = UiKit.Ring; ring.color = BrandColors.Gold;
            insetTarget = ring.rectTransform; insetTarget.anchorMin = insetTarget.anchorMax = insetTarget.pivot = new Vector2(.5f, .5f);

            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        /// The batter's-box view hides the catcher and the umpire (they would stand in front of the zone); the pitcher's view needs
        /// them: each camera draws them as it wants.
        void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera c)
        {
            if (!insetCam || (c != insetCam && c != cam)) return;
            bool inset = c == insetCam;
            if (hiddenCatcher) SetDrawn(hiddenCatcher, inset);
            if (!umpShown && umpRenderers != null) foreach (var r in umpRenderers) if (r) r.enabled = inset;
        }

        void ReleaseInset()
        {
            if (insetCam) RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }
    }
}
