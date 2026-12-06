using System;
using System.Collections;
using System.IO;
using GolfArcade.Game;
using GolfArcade.Hub;
using GolfArcade.Hub.Menu;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace GolfArcade.Tests
{
    /// PROGRESSION tab (12-05, MenuHud.Progress.cs) on the TV menu at 1920x1080: Home with your level on the chip and your plate, your hero
    /// clicked (emotes + the LV · PROGRESSION button), that button landing on the Progression screen, and its FEATS tickets. The phone's
    /// menuProgressState JSON is stood in for. MP_OUT = output folder.
    public class MenuProgressCapture
    {
        static string Dir => Environment.GetEnvironmentVariable("MP_OUT");
        GameObject host;
        [TearDown] public void Clean() { HubWorld.EditorDriven = false; if (host) Object.DestroyImmediate(host); }

        static IEnumerator Shot(HubWorld hub, string name)
        {
            yield return new WaitForEndOfFrame();
            int W = 1920, H = Mathf.RoundToInt(1920f * UnityEngine.Screen.height / Mathf.Max(1, UnityEngine.Screen.width));   // the live aspect: bottom-anchored chrome stays put
            var cam = hub.Camera; var canvas = hub.Hud.Canvas;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            float aspect = cam.aspect; cam.aspect = (float)W / H; cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; cam.aspect = aspect;
            var ui = new GameObject("Proof UI camera").AddComponent<Camera>();
            ui.clearFlags = CameraClearFlags.Nothing; ui.cullingMask = 1 << 5; ui.orthographic = true; ui.targetTexture = rt; ui.aspect = (float)W / H;
            var mode = canvas.renderMode; int layer = canvas.gameObject.layer;
            SetLayer(canvas.transform, 5);
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = ui; canvas.planeDistance = 1;
            Canvas.ForceUpdateCanvases(); ui.Render();
            canvas.renderMode = mode; canvas.worldCamera = null; SetLayer(canvas.transform, layer);
            RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Dir, name + ".jpg"), tex.EncodeToJPG(90));
            Object.DestroyImmediate(ui.gameObject); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
            yield return null;
        }
        static void SetLayer(Transform t, int layer) { foreach (var c in t.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = layer; }
        int presses;
        IEnumerator Press(MenuHud hud, string id)
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Vector2 at = default;
                for (int i = 0; i < 8; i++) { Assert.IsTrue(hud.TryCentre(id, out at), "no item " + id + " on " + hud.Screen); hud.PointAt(at, false, presses); yield return null; }
                bool lit = hud.Hovered == id;
                if (lit) { presses++; hud.PointAt(at, true, presses); yield return null; hud.PointAt(at, false, presses); yield return null; }
                Debug.Log($"[MenuProgressCapture] {id} attempt {attempt} at {at}: hovered {hud.Hovered}, screen {hud.Screen}, last {(hud.Activated.Count > 0 ? hud.Activated[hud.Activated.Count - 1] : "-")}");
                if (lit) yield break;
            }
        }
        static IEnumerator Wait(float s) { for (float t = 0; t < s; t += Time.unscaledDeltaTime) yield return null; }

        const string State = "{\"level\":48,\"stars\":0,\"into\":4500,\"per\":10000,\"tier\":4,\"tierName\":\"Semi-Pro\",\"season\":\"SEASON 0\",\"title\":\"Semi-Pro\"," +
            "\"totalXP\":474500,\"careerXP\":512300,\"streak\":12,\"bestStreak\":31,\"banner\":\"fairway\",\"unlocked\":7,\"next\":\"Pro badge at Level 50\"," +
            "\"tickets\":[{\"id\":\"first\",\"unlocked\":true},{\"id\":\"baseline\",\"unlocked\":true},{\"id\":\"fairway\",\"unlocked\":true},{\"id\":\"founder\",\"unlocked\":true}," +
            "{\"id\":\"fire7\",\"unlocked\":true},{\"id\":\"fire30\",\"unlocked\":true},{\"id\":\"ace\",\"unlocked\":true}]}";

        [UnityTest, Timeout(600000)] public IEnumerator Capture()
        {
            if (string.IsNullOrEmpty(Dir)) { Assert.Ignore("MP_OUT not set"); yield break; }
            Directory.CreateDirectory(Dir); AudioListener.volume = 0;
            LogAssert.ignoreFailingMessages = true;
            HubWorld.EditorDriven = true;
            host = new GameObject("NativeSportsSession"); Object.DontDestroyOnLoad(host);
            var bridge = host.AddComponent<NativeSportsSession>();
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "menu-progress", action = "start", sport = "hub", menu = true, leader = true, playerName = "Adnan", female = false, touch = true, shirt = "1F5BD8", shorts = "24345E", accent = "FFFFFF", back = "racket_back" }));
            for (int i = 0; i < 1500 && !bridge.Ready; i++) yield return null;
            var hub = HubWorld.Find(); Assert.IsNotNull(hub?.Hud, "menu mode");
            var hud = hub.Hud;
            bridge.Receive(JsonUtility.ToJson(new NativeSportsSession.Message { version = 1, session = "menu-progress", action = "menuProgressState", mode = State }));
            hub.StartArrival(); yield return Wait(3f);
            Assert.AreEqual(48, hud.MyLevel);
            yield return Shot(hub, "01_home_level");
            yield return Press(hud, "my-hero"); yield return Wait(.8f);
            yield return Shot(hub, "02_hero_clicked");
            yield return Press(hud, "hero-progression"); yield return Wait(1.6f);
            Assert.AreEqual(MenuHud.Progress, hud.Screen);
            yield return Shot(hub, "03_progression");
            yield return Press(hud, "prog-section-feats"); yield return Wait(1.4f);
            yield return Shot(hub, "04_progression_feats");
            yield return Press(hud, "tab-" + MenuHud.Home); yield return Wait(.6f);
            yield return Press(hud, "tab-" + MenuHud.Progress); yield return Wait(1.4f);
            Assert.AreEqual(MenuHud.Progress, hud.Screen, "the PROGRESSION tab opens it");
        }
    }
}
