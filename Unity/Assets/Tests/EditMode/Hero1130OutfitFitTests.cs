using GolfArcade.Tennis;
using NUnit.Framework;
using UnityEngine;

namespace GolfArcade.Tests
{
    /// MENU FACES 12-02 (work/menu-lod-1202): every installed sport outfit's hidden-skin list belongs to the body installed next to it.
    /// The list is body-vertex indices; a body re-install that changes Unity's vertex split (the 12-02 21:33 tee-band fix) left the old
    /// outfit files cutting random triangles out of the new bodies (holes over the men's faces on the menu, skin through the women's
    /// dress). Hero1130Body now refuses such a list at runtime (plain kit); this test makes the stale file fail here first.
    public sealed class Hero1130OutfitFitTests
    {
        static readonly string[] Sports = { "tennis", "golf", "bowling", "kit" };   // ROUND 3 (sport outfits): the plain kit is an outfit too

        [Test]
        public void InstalledOutfitsFitTheInstalledBodies()
        {
            int checkedSets = 0;
            foreach (var id in Hero1130Body.Ids)
            {
                var mesh = Resources.Load<Mesh>($"Hero1130/{id}/Hero1130_{id}_Mesh");
                if (!mesh) continue;
                foreach (var sport in Sports)
                {
                    if (!Resources.Load<TextAsset>($"Hero1130/{id}/Hero1130_{id}_{sport}_Outfit")) continue;
                    checkedSets++;
                    Assert.IsNull(Hero1130Body.OutfitMismatch(mesh, id, sport), $"{id} {sport}: the outfit's hidden list does not fit the installed body (re-install the outfit on this body)");
                }
            }
            if (checkedSets == 0) Assert.Ignore("no sport outfits installed");
        }
    }
}
