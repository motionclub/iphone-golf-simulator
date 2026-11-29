using System;
using System.Collections.Generic;
using GolfArcade.Game;
using GolfArcade.Profile;
using MotionSports.Brand;
using UnityEngine;
using UnityEngine.UI;

namespace GolfArcade.UI
{
    /// A queued unlock in the upper-right safe area. The native TV result window mirrors the same award.
    public sealed class UnlockToast : MonoBehaviour
    {
        [Serializable]
        public sealed class Notice
        {
            public string player, title, detail, icon;
        }

        public static event Action<Notice> Changed;

        static readonly Vector2 UpperRight = Vector2.one;
        const float Width = 446, Height = 132;
        const float HoldSeconds = 2.6f;
        static readonly Vector2 Landing = new(-34, -32);
        readonly Queue<(string who, Reward reward)> waiting = new();
        RectTransform root;
        CanvasGroup fade;
        Image panel, medal, icon;
        Text label, title, detail;
        MapSkin skin;
        float elapsed;

        public string Showing => root && root.gameObject.activeSelf ? title.text : null;

        public static UnlockToast Create(Transform parent)
        {
            var toast = Club.Box(parent, "Unlock toast", UpperRight, UpperRight, UpperRight, Landing, new Vector2(Width, Height));
            var t = toast.gameObject.AddComponent<UnlockToast>();
            t.root = toast;
            t.fade = toast.gameObject.AddComponent<CanvasGroup>();
            t.fade.blocksRaycasts = false;
            t.fade.interactable = false;
            var map = MapSkin.Golf(null);
            t.panel = map.CardSurface(toast, "Achievement surface", 30);
            var seal = BrandUi.Box(toast, "Medal", 18, 28, 74, 74);
            t.medal = Club.Paint(seal, "Fill", map.Accent, 37);
            t.icon = Icons.Place(seal, "trophy", map.Ink, new Vector2(.5f, .5f), Vector2.zero, 43);
            t.label = Line(toast, "Eyebrow", 9, 32, 23, BrandUi.SemiBold);
            t.title = Line(toast, "Reward", 38, 56, 42, BrandUi.ExtraBoldItalic);
            t.detail = Line(toast, "Requirement", 94, 31, 24, BrandUi.Medium);
            t.ApplySkin(map);
            toast.gameObject.SetActive(false);
            return t;
        }

        static Text Line(Transform root, string name, float y, float h, int size, Font font)
        {
            var text = Club.Words(BrandUi.Box(root, name, 106, y, Width - 124, h), "Text", "", font, size, Color.white, TextAnchor.MiddleLeft);
            Icons.Fit(text, 16, size);
            return text;
        }

        public void ApplySkin(MapSkin map)
        {
            if (skin == map) return;
            skin = map;
            skin.DressCard(panel);
            label.color = medal.color = skin.Accent;
            title.color = detail.color = skin.Cream;
            icon.color = skin.Ink;
        }

        static string IconFor(RewardKind kind) => kind switch
        {
            RewardKind.Course => "trophy",
            RewardKind.Outfit => "shirt",
            RewardKind.Trail => "sparkle",
            RewardKind.Club => "iron",
            _ => "ball",
        };

        public void Announce(IEnumerable<(string who, Reward reward)> rewards)
        {
            foreach (var reward in rewards) waiting.Enqueue(reward);
            if (!root.gameObject.activeSelf && waiting.Count > 0) Next();
        }

        void Next()
        {
            if (waiting.Count == 0)
            {
                root.gameObject.SetActive(false);
                Changed?.Invoke(null);
                return;
            }
            var (who, reward) = waiting.Dequeue();
            var notice = new Notice { player = who, title = Gear.Title(reward), detail = reward.How, icon = IconFor(reward.Kind) };
            label.text = string.IsNullOrEmpty(who) ? "UNLOCKED" : $"{who.ToUpperInvariant()} UNLOCKED";
            title.text = notice.title;
            detail.text = notice.detail;
            icon.sprite = Icons.Get(notice.icon);
            root.gameObject.SetActive(true);
            transform.SetAsLastSibling();
            elapsed = 0;
            Pose(0);
            ClubSound.Play("pop", .55f);
            Changed?.Invoke(notice);
        }

        void Update()
        {
            // A scene-load hitch must not consume the time this award is readable.
            elapsed += Mathf.Min(Time.unscaledDeltaTime, .1f);
            if (elapsed > HoldSeconds + .26f) { Next(); return; }
            Pose(elapsed);
        }

        void Pose(float time)
        {
            float enter = Mathf.Clamp01(time / .24f);
            float exit = Mathf.Clamp01((time - HoldSeconds) / .26f);
            float movement = PresentationPolicy.Constrained ? 0 : 56 * (Mathf.Pow(1 - enter, 3) + exit);
            root.anchoredPosition = Landing + new Vector2(movement, 0);
            var area = (RectTransform)root.parent;
            var size = area.rect.size;
            float preferredWidth = size.x * (size.x > size.y ? .24f : .45f);
            root.localScale = Vector3.one * Mathf.Clamp(preferredWidth / Width, .55f, 1.7f);
            fade.alpha = Mathf.Min(enter * 2, 1 - exit);
        }
    }
}
