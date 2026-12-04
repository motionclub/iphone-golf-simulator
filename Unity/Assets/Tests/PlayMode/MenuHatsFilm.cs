using System;
using System.Collections;
using System.IO;
using System.Linq;
using GolfArcade.Game;
using GolfArcade.Hub;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.Tests
{
    /// TENNIS VISOR 12-02 (work/tennis-visor-1202): the menu hero's headwear per locker kit and hat pick, on the real menu home screen.
    /// 12-02 later: no hat by default; "tennis_visor" puts it on with the tennis kit only (golf and bowling kits stay bare-headed); "none" takes it off;
    /// old saves ("golf_cap", "tennis_cap") resolve to the default / the visor. Frames HATS_OUT/<id>_<kit>_<pick>.jpg (menu frame) + _face.jpg (crop).
    public class MenuHatsFilm
    {
        static string Out => Environment.GetEnvironmentVariable("HATS_OUT");
        GameObject host;
        [TearDown] public void Clean() { HubWorld.EditorDriven = false; Hero1130Body.Force = null; Hero1130Body.ForceId = null; if (host) Object.DestroyImmediate(host); }

        IEnumerator Boot(bool female)
        {
            if (host) Object.DestroyImmediate(host);
            var old = HubWorld.Find(); if (old) Object.DestroyImmediate(old.gameObject);
            yield return null;
            HubWorld.EditorDriven = true;
            host = new GameObject("NativeSportsSession"); Object.DontDestroyOnLoad(host);
            var bridge = host.AddComponent<NativeSportsSession>();
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "menu-hats", action = "start", sport = "hub", menu = true, leader = true, playerName = "Adnan", female = female, touch = true, shirt = "E8505B", shorts = "24345E", accent = "FFFFFF", back = "racket_back" }));
            for (int i = 0; i < 1500 && !bridge.Ready; i++) yield return null;
            var hub = HubWorld.Find(); Assert.IsNotNull(hub?.Hud, "menu mode");
            hub.StartArrival();
            for (float t = 0; t < 3f; t += Time.unscaledDeltaTime) yield return null;
        }

        void Shot(HubWorld hub, string name)
        {
            var t = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Out, name + ".jpg"), t.EncodeToJPG(90));
            var head = hub.Player.look.GetComponentsInChildren<Transform>(true).First(x => x.name == "Head");
            var cam = hub.Camera;
            var c = cam.WorldToViewportPoint(head.position + Vector3.up * .08f);
            var top = cam.WorldToViewportPoint(head.position + Vector3.up * .30f); var bot = cam.WorldToViewportPoint(head.position - Vector3.up * .22f);
            int hpx = Mathf.Clamp(Mathf.RoundToInt((top.y - bot.y) * t.height), 100, t.height);
            int x0 = Mathf.Clamp(Mathf.RoundToInt(c.x * t.width) - hpx / 2, 0, t.width - hpx), y0 = Mathf.Clamp(Mathf.RoundToInt(bot.y * t.height), 0, t.height - hpx);
            var crop = new Texture2D(hpx, hpx, TextureFormat.RGB24, false); crop.SetPixels(t.GetPixels(x0, y0, hpx, hpx)); crop.Apply();
            File.WriteAllBytes(Path.Combine(Out, name + "_face.jpg"), crop.EncodeToJPG(92)); Object.Destroy(crop); Object.Destroy(t);
        }

        [UnityTest, Timeout(1800000)] public IEnumerator HatsPerKit()
        {
            if (string.IsNullOrEmpty(Out)) { Assert.Ignore("HATS_OUT not set"); yield break; }
            Directory.CreateDirectory(Out); AudioListener.volume = 0; LogAssert.ignoreFailingMessages = true;
            var ids = (Environment.GetEnvironmentVariable("HATS_IDS") is { Length: > 0 } e) ? e.Split(',') : Hero1130Body.Ids;
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "MenuHats 1080");
#endif
            var fails = new System.Collections.Generic.List<string>();
            foreach (var id in ids)
            {
                bool female = id.EndsWith("_female");
                Hero1130Body.Force = true; Hero1130Body.ForceId = id;
                for (int i = 0; i < 5; i++) yield return null;
                yield return Boot(female);
                var hub = HubWorld.Find();
                foreach (var (kit, pick, expect) in new[] { ("tennis", "", null), ("golf", "", null), ("bowling", "", null), ("tennis", "tennis_visor", "tennis_visor"), ("golf", "tennis_visor", null), ("bowling", "tennis_visor", null),
                                                            ("tennis", "none", null), ("golf", "golf_cap", null), ("tennis", "tennis_cap", "tennis_visor") })
                {
                    hub.ShowKit(kit); hub.Player.SetHat(pick);
                    for (float t = 0; t < 1.2f; t += Time.unscaledDeltaTime) yield return null;
                    yield return new WaitForEndOfFrame();
                    var got = HeroAccessories.For(hub.Player.look).Item(AccessorySlot.Headwear);
                    bool drawn = hub.Player.look.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.name == HeroVisor.Renderer && r.enabled);
                    Debug.Log($"[MenuHats] {id} kit {kit} pick '{pick}': headwear {got ?? "none"}, visor drawn {drawn}");
                    if (got != expect || drawn != (expect != null)) fails.Add($"{id} {kit} '{pick}': {got ?? "none"} (want {expect ?? "none"}), drawn {drawn}");
                    if (pick == "" || id == ids[0]) Shot(hub, $"{id}_{kit}_{(pick == "" ? "default" : pick)}");
                }
                hub.ShowKit("tennis"); hub.Player.SetHat("");
            }
            Assert.IsEmpty(fails, string.Join("\n", fails));
        }
    }
}
