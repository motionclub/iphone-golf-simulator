using System.Collections.Generic;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// The rooftop made real: every tower becomes real architecture (TennisRealTower: reflective curtain walls with
    /// interior-mapped offices lit at dusk, precast and brick with punched windows), the toy coral/gold/teal trim becomes
    /// concrete, anodised bronze and dark glass, the deck is concrete pavers (Poly Haven large_square_pattern_01, CC0),
    /// the cloud sea is a sunset cloud deck melting into the photographed sky, and the cartoon cloud cones go.
    public sealed partial class TennisRealism
    {
        readonly List<Material> towerMats = new();

        partial void RooftopParts()
        {
            var shader = Resources.Load<Shader>("Tennis/Shaders/TennisRealTower");
            Material Tower(string name, Vector2 module, Color glass, Color frame, Color spandrel, float spandrelFrac, float mullion, float masonry, Color wall, float window, float lit, float seed)
            {
                var m = new Material(shader) { name = "Real tower " + name }; owned.Add(m); towerMats.Add(m); skyReflectors.Add(m);
                if (refl) m.SetTexture("_SkyMap", refl);
                m.SetVector("_Module", module); m.SetColor("_Glass", glass); m.SetColor("_Frame", frame); m.SetColor("_Spandrel", spandrel);
                m.SetFloat("_SpandrelFrac", spandrelFrac); m.SetFloat("_MullionW", mullion); m.SetFloat("_Masonry", masonry); m.SetColor("_Wall", wall);
                m.SetFloat("_WindowW", window); m.SetFloat("_LitShare", lit); m.SetFloat("_Seed", seed); m.SetFloat("_Glow", 2.4f);
                return m;
            }
            var byFamily = new Dictionary<string, Material>
            {
                ["blue glass"] = Tower("blue glass", new Vector2(1.5f, 3.9f), new Color(.07f, .11f, .15f), new Color(.40f, .42f, .45f), new Color(.05f, .06f, .08f), .26f, .05f, 0, default, .5f, .42f, 1),
                ["cream stone"] = Tower("precast", new Vector2(1.9f, 3.9f), new Color(.10f, .11f, .12f), new Color(.5f, .5f, .5f), default, .2f, .05f, 1, new Color(.60f, .56f, .49f), .52f, .5f, 2),
                ["terracotta brick"] = Tower("brick", new Vector2(1.7f, 3.6f), new Color(.10f, .11f, .12f), new Color(.5f, .5f, .5f), default, .2f, .05f, 1, new Color(.36f, .19f, .13f), .5f, .55f, 3),
                ["mint ribbon"] = Tower("ribbon glass", new Vector2(1.3f, 3.7f), new Color(.09f, .13f, .13f), new Color(.55f, .57f, .56f), new Color(.46f, .47f, .46f), .42f, .04f, 0, default, .5f, .4f, 4),
                ["charcoal gold"] = Tower("dark glass", new Vector2(1.5f, 4.0f), new Color(.05f, .055f, .065f), new Color(.30f, .24f, .16f), new Color(.04f, .04f, .05f), .22f, .07f, 0, default, .5f, .35f, 5),
                ["lavender coral"] = Tower("white precast", new Vector2(1.8f, 3.8f), new Color(.10f, .11f, .12f), new Color(.5f, .5f, .5f), default, .2f, .05f, 1, new Color(.66f, .66f, .64f), .6f, .45f, 6),
            };
            Material Lit(string name, Color c, float smooth, float metal)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name }; owned.Add(m);
                m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal); return m;
            }
            var concrete = Lit("Real tower concrete", new Color(.42f, .42f, .41f), .2f, 0);
            var bronze = Lit("Real anodised bronze", new Color(.26f, .20f, .13f), .55f, .8f);
            var darkMetal = Lit("Real dark metal", new Color(.10f, .10f, .11f), .45f, .6f);
            var darkGlass = Lit("Real dark glass", new Color(.04f, .05f, .06f), .9f, .2f);
            var planting = Lit("Real terrace planting", new Color(.06f, .11f, .045f), .08f, 0);
            var pavers = PhotoMat("Real rooftop pavers", "TennisPavers", new Color(.21f, .195f, .161f), new Color(.42f, .42f, .41f), .55f, .25f, .9f);
            pavers.SetFloat("_TopOnly", 1);
            var coping = PhotoMat("Real precast coping", "TennisStucco", new Color(.681f, .652f, .629f), new Color(.62f, .62f, .60f), .8f, .2f, 1);
            int towers = 0, trim = 0;
            foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name;
                Material to = null;
                if (n.StartsWith("Towers "))
                {
                    var fam = n.Substring(7);
                    if (byFamily.TryGetValue(fam, out var tm)) { to = tm; towers++; }
                }
                else if (n == "Deck tower") { to = byFamily["charcoal gold"]; towers++; }
                else if (n == "Tower trim" || n == "Deck tower ledges") to = concrete;
                else if (n == "Tower gold" || n == "Deck tower fins") to = bronze;
                else if (n == "Tower coral" || n == "Deck tower bands" || n.StartsWith("Band ")) to = darkMetal;
                else if (n == "Tower teal") to = darkGlass;
                else if (n == "Tower gardens") to = planting;
                else if (n == "Rooftop deck") to = pavers;
                else if (n.StartsWith("Coping ")) to = coping;
                if (!to) continue;
                var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = to; r.sharedMaterials = mats;
                if (to != pavers && to != coping) trim++;
            }
            // the cloud sea: a sunset cloud deck
            var deckShader = Resources.Load<Shader>("Tennis/Shaders/TennisRealCloudDeck");
            if (deckShader)
            {
                cloudDeck = new Material(deckShader) { name = "Real sunset cloud deck" }; owned.Add(cloudDeck); skyReflectors.Add(cloudDeck);
                if (refl) cloudDeck.SetTexture("_SkyMap", refl);
                cloudDeck.SetFloat("_Scale", 170);
            }
            CloudDeckSwap();
            Debug.Log($"[TennisRealism] rooftop: {towers} tower meshes on real facades, {trim} trim pieces re-made");
        }

        Material cloudDeck;
        void CloudDeckSwap()
        {
            if (!cloudDeck) return;
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.sharedMaterial) continue;
                string sh = r.sharedMaterial.shader ? r.sharedMaterial.shader.name : "";
                if (r.name == "Cloud sea surface" || sh == "GolfArcade/RenderedCloudSea" || sh == "GolfArcade/TennisCloudAtmosphere")
                {
                    if (r.name == "Wisp") { r.enabled = false; continue; }
                    if (r.sharedMaterial != cloudDeck) { var mats = r.sharedMaterials; for (int i = 0; i < mats.Length; i++) mats[i] = cloudDeck; r.sharedMaterials = mats; }
                }
            }
        }

        void RooftopSweep()
        {
            CloudDeckSwap();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && (r.name == "Majestic blimp" || r.name == "Majestic terrace dressing")) r.enabled = false;
        }
    }
}
