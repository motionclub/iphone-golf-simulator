using System.Linq;
using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// ACCESSORIES (work/accessories): cap, glove and bag are their own pieces on named sockets; swapping or removing one never touches the body, the kit or another slot.
    public class HeroAccessoriesTests
    {
        const string PrefabDir = "Assets/Resources/Tennis/Customization/";

        static GameObject Hero(string sex, bool golf)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Player" + sex + (golf ? "GolfKit" : "") + ".prefab");
            Assert.IsNotNull(prefab, "hero prefab " + sex + (golf ? " golf" : ""));
            return Object.Instantiate(prefab);
        }

        [Test]
        public void EveryItemHasDataForBothBodies([ValueSource(nameof(Ids))] string id, [Values("Male", "Female")] string sex)
        {
            var json = Resources.Load<TextAsset>($"Accessories/{sex}/{id}/item");
            Assert.IsNotNull(json, $"Resources/Accessories/{sex}/{id}/item.json (run work/accessories/unity_iter.sh install)");
            var item = JsonUtility.FromJson<ItemProbe>(json.text);
            Assert.AreEqual(id, item.item); Assert.AreEqual(sex, item.sex);
            Assert.IsNotEmpty(item.pieces);
            foreach (var p in item.pieces)
            {
                var mesh = Resources.Load<Mesh>($"Accessories/{sex}/{id}/{p.mesh}");
                Assert.IsNotNull(mesh, p.mesh); Assert.IsTrue(mesh.isReadable, p.mesh + " must stay readable (the lobby export skins it on the CPU)");
                Assert.AreEqual(mesh.vertexCount, mesh.boneWeights.Length, p.mesh);
                Assert.AreEqual(p.bones.Length, mesh.bindposes.Length, p.mesh);
                Assert.IsNotNull(Resources.Load<Texture2D>($"Accessories/{sex}/{id}/Acc_{sex}_{id}_{p.maps}_N"), p.maps + " normal map");
                Assert.IsNotNull(Resources.Load<Texture2D>($"Accessories/{sex}/{id}/Acc_{sex}_{id}_{p.maps}_M"), p.maps + " mask map");
            }
        }
        // racket_back has no item data: it is built from the hero's own racket (RacketOnTheBackSwapsWithTheBag)
        // (cigar is built by HeroCigar; tennis_visor has per-hero data for the six heroes: SixHeroesHaveAVisorFit)
        static string[] Ids => HeroAccessories.Catalog.Select(d => d.id).Where(id => id != "racket_back" && id != "cigar" && id != HeroVisor.Item).ToArray();

        /// TENNIS VISOR 12-02: every one of the six heroes has its own visor fit (Resources/Accessories/Hero1130/tennis_visor/<id>.bytes), one Head-skinned
        /// piece in two submeshes, light enough for a phone, and its hair squeeze (if any) was made against the installed body mesh.
        [Test]
        public void SixHeroesHaveAVisorFit([ValueSource(typeof(Hero1130Body), nameof(Hero1130Body.Ids))] string id)
        {
            var d = HeroVisor.Load(id);
            Assert.IsNotNull(d, id);
            Assert.AreEqual(2, d.mesh.subMeshCount, "base + trim");
            Assert.AreEqual(1, d.mesh.bindposes.Length, "Head only");
            int tris = d.mesh.triangles.Length / 3;
            Assert.That(tris, Is.InRange(2000, 20000), "visor triangles");
            var body = Resources.Load<Mesh>($"Hero1130/{id}/Hero1130_{id}_Mesh");
            Assert.IsNotNull(body, id + " body");
            Assert.AreEqual(body.vertexCount, d.bodyVertices, "the fit was made on the installed body (refit with work/tennis-visor-1202 after a body change)");
            var v = body.vertices;
            for (int i = 0; i < d.hairIndex.Length; i += 97) Assert.Less((v[d.hairIndex[i]] - d.hairFrom[i]).magnitude, 1e-3f, "hair vertex " + d.hairIndex[i]);
        }

        /// TENNIS VISOR 12-02: the locker's hat pick per kit: no hat unless the visor is picked (12-02 later: no default visor), the old cap saves map
        /// to the visor / none, and the classic heroes (no visor fit) wear the tennis cap where a six hero would wear the visor.
        [TestCase(false, "", null)]
        [TestCase(false, "tennis_visor", "tennis_cap")]
        [TestCase(false, "tennis_cap", "tennis_cap")]
        [TestCase(false, "golf_cap", null)]
        [TestCase(false, "none", null)]
        [TestCase(true, "", null)]
        [TestCase(true, "golf_cap", null)]
        [TestCase(true, "tennis_visor", null)]   // 12-02: the visor is for tennis only (Adnan: "visor can only play for tennis")
        [TestCase(true, "tennis_cap", null)]
        [TestCase(true, "none", null)]
        public void HatPicksResolvePerKit(bool golf, string pick, string expected)
        {
            var go = Hero("Male", golf);
            try { Assert.AreEqual(expected, HeroAccessories.ResolveHat(go.GetComponent<MatchHeroLook>(), pick)); }
            finally { Object.DestroyImmediate(go); }
        }

        /// MENU HERO (work/menu-hero): the locker's back pick. racket_back is the hero's own racket on the Back_Racket socket under UpperChest, the hand
        /// racket is untouched, and the bag and the racket replace each other in the BackCarry slot.
        [TestCase("Male")]
        [TestCase("Female")]
        public void RacketOnTheBackSwapsWithTheBag(string sex)
        {
            var go = Hero(sex, false);
            try
            {
                var look = go.GetComponent<MatchHeroLook>(); var acc = HeroAccessories.For(look);
                var handRacket = look.racketGrip.GetComponentsInChildren<MeshRenderer>(true).Where(r => !r.name.StartsWith("Collider")).ToArray();
                var handPose = look.racketGrip.localToWorldMatrix;
                acc.SetCarry(true, "racket_back");
                Assert.AreEqual("racket_back", acc.Item(AccessorySlot.BackCarry));
                var back = go.GetComponentsInChildren<Transform>(true).First(t => t.name == HeroAccessories.BackRacketRenderer);
                Assert.AreEqual(HeroAccessories.SocketBackRacket, back.parent.name);
                Assert.AreEqual("UpperChest", back.parent.parent.name);
                var drawn = back.GetComponentsInChildren<MeshRenderer>(true);
                Assert.AreEqual(handRacket.Length, drawn.Length, "frame, strings, grip, butt cap");
                Assert.IsTrue(drawn.All(r => r.enabled));
                Assert.AreEqual(handPose, look.racketGrip.localToWorldMatrix, "the racket in the hand does not move");
                // the string bed is behind the chest, and the grip end is above the bed (the handle points up)
                var chest = back.parent.parent; var centre = back.TransformPoint(look.stringCentreLocal); var butt = back.position;
                Assert.Less(go.transform.InverseTransformPoint(centre).z, go.transform.InverseTransformPoint(chest.position).z, "racket behind the hero");
                Assert.Greater(go.transform.InverseTransformPoint(butt).y, go.transform.InverseTransformPoint(centre).y, "handle up");
                acc.SetCarry(true, "golf_bag");
                Assert.AreEqual("golf_bag", acc.Item(AccessorySlot.BackCarry));
                Assert.IsTrue(acc.IsVisible(AccessorySlot.BackCarry));
                acc.SetCarry(false);
                Assert.IsFalse(acc.IsVisible(AccessorySlot.BackCarry));
                acc.SetCarry(true);
                Assert.AreEqual("golf_bag", acc.Item(AccessorySlot.BackCarry), "the pick is kept");
            }
            finally { Object.DestroyImmediate(go); }
        }

        [System.Serializable] class PieceProbe { public string name, mesh, maps; public string[] bones; }
        [System.Serializable] class ItemProbe { public string item, sex; public PieceProbe[] pieces; }

        /// 12-02: nobody wears a hat by default; a picked cap sits on its socket and nothing else changes.
        [TestCase("Male", false, "tennis_cap")]
        [TestCase("Female", false, "tennis_cap")]
        public void APickedCapSitsOnItsSocketAndNothingElseChanges(string sex, bool golf, string expected)
        {
            var go = Hero(sex, golf);
            try
            {
                var look = go.GetComponent<MatchHeroLook>();
                var bodyMesh = look.body.sharedMesh; int kitCount = look.kit.Length; var kitMeshes = look.kit.Select(k => k.sharedMesh).ToArray();
                HeroAccessories.Setup(look);
                var acc = HeroAccessories.For(look);
                Assert.IsNull(acc.Item(AccessorySlot.Headwear), "no hat by default");
                Assert.IsTrue(acc.Equip(AccessorySlot.Headwear, expected));
                Assert.AreEqual(expected, acc.Item(AccessorySlot.Headwear));
                var cap = acc.Renderers(AccessorySlot.Headwear).Single();
                Assert.AreEqual("Acc_Cap", cap.name);
                var socket = go.GetComponentsInChildren<Transform>(true).Single(t => t.name == HeroAccessories.SocketHeadwear);
                Assert.AreEqual("Head", socket.parent.name, "the cap socket hangs off the head bone");
                Assert.IsNotNull(go.GetComponentsInChildren<Transform>(true).SingleOrDefault(t => t.name == HeroAccessories.SocketHair && t.parent == socket.parent), "the hair socket waits next to it");
                Assert.IsTrue(cap.bones.Contains(socket), "the cap follows the socket");
                // the body, the head and the clothes are as they were (in golf the glove's hand is hidden under it: the same body,
                // the gloved hand's skin left out so it never shows through in a swing)
                if (golf) Assert.AreEqual(bodyMesh.name + " (accessory cover)", look.body.sharedMesh.name);
                else Assert.AreSame(bodyMesh, look.body.sharedMesh);
                var dressed = look.body.sharedMesh;
                Assert.AreEqual(kitCount, look.kit.Length);
                CollectionAssert.AreEqual(kitMeshes, look.kit.Select(k => k.sharedMesh).ToArray());
                // swap, then remove: one cap at a time, the socket stays, the body is untouched
                string other = golf ? "tennis_cap" : "golf_cap";
                Assert.IsTrue(acc.Equip(AccessorySlot.Headwear, other));
                Assert.AreEqual(other, acc.Item(AccessorySlot.Headwear));
                Assert.AreEqual(1, go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.name == "Acc_Cap"));
                acc.Unequip(AccessorySlot.Headwear);
                Assert.IsNull(acc.Item(AccessorySlot.Headwear));
                Assert.AreEqual(0, go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.name == "Acc_Cap"));
                Assert.AreSame(dressed, look.body.sharedMesh, "a cap on or off changes nothing on the body");
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// TENNIS VISOR 12-02 (Adnan: "get rid of the golf hats"): a golf kit hero is bare-headed by default.
        [TestCase("Male")]
        [TestCase("Female")]
        public void GolfKitHeroesWearNoHatByDefault(string sex)
        {
            var go = Hero(sex, true);
            try
            {
                var look = go.GetComponent<MatchHeroLook>();
                HeroAccessories.Setup(look);
                Assert.IsNull(HeroAccessories.For(look).Item(AccessorySlot.Headwear));
                Assert.AreEqual(0, go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r => r.name == "Acc_Cap" || r.name == HeroVisor.Renderer));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void ASlotTakesItsOwnColoursAndCanBeHidden()
        {
            var go = Hero("Male", false);
            try
            {
                var look = go.GetComponent<MatchHeroLook>();
                HeroAccessories.Setup(look);
                var acc = HeroAccessories.For(look);
                acc.Equip(AccessorySlot.Headwear, "tennis_cap");   // (12-02: no hat by default)
                var cap = acc.Renderers(AccessorySlot.Headwear).Single();
                var cloth = cap.sharedMaterials.First(m => m.shader.name.EndsWith("TennisCloth"));
                var before = cloth.GetColor("_BaseColor");
                acc.SetColours(AccessorySlot.Headwear, Color.red, null);
                Assert.AreNotEqual(before, cloth.GetColor("_BaseColor"), "the cap's own colour pick reaches its material");
                acc.SetVisible(AccessorySlot.Headwear, false);
                Assert.IsFalse(cap.enabled, "hidden = disabled (still listed, never drawn)");
                Assert.IsFalse(acc.IsVisible(AccessorySlot.Headwear));
                acc.SetVisible(AccessorySlot.Headwear, true);
                Assert.IsTrue(cap.enabled);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
