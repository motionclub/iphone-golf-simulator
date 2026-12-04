using System.Collections.Generic;
using GolfArcade.Game;
using UnityEngine;

namespace GolfArcade.Tennis
{
    /// CANDY CANE (11-30): a racket skin is a look only. The standard racket stays the gameplay racket:
    ///   * Racket_Classic (racketGrip), its transform under Hand_Racket, the 1.3x match scale and the clips that key them are untouched;
    ///   * the standard StringBed / Grip / ButtCap objects stay in place (switched off, not removed), so HeroGripPolish and HeroRacketSeat
    ///     keep measuring the same handle, and MatchHeroLook.stringCentreLocal (the contact model HeroTennisDriver hits with) is unchanged;
    ///   * only the frame's mesh and material change: the skin mesh (Resources/CandyCane/Racket.bytes) was fitted in Blender to the classic
    ///     racket's own frame (grip centre at the origin, radius 17.5 mm over the same -99..+99 mm, head .285 m wide up to y .577, string-bed
    ///     centre at y .403; work/candy-cane-cosmetics/tools/build_racket.py), then moved here by the seat offset the hero's Grip mesh already carries.
    /// The mesh name ends in "(real)" so ClothesReal / RacketReal never rebuild it, and its material name has no Frame/Strings/Grip in it so
    /// ClothesReal.GearMode leaves its shader alone. HeroLod adopts the swapped mesh like any re-derived part.
    public sealed class HeroRacketSkin : MonoBehaviour
    {
        MatchHeroLook look;
        MeshFilter frame; Renderer frameRenderer;
        Mesh standardMesh; Material[] standardMaterials;
        readonly List<GameObject> parts = new();
        Material candy; Mesh seated;
        public string Current { get; private set; } = "standard";

        public static void Apply(MatchHeroLook look, string id)
        {
            if (!look || look.golfKit || !look.racketGrip) return;
            id = PartyCosmetics.ValidRacket(id);
            var skin = look.racketGrip.GetComponent<HeroRacketSkin>();
            if (!skin) { if (id == "standard") return; skin = look.racketGrip.gameObject.AddComponent<HeroRacketSkin>(); skin.look = look; }
            skin.Wear(id);
        }

        void Wear(string id)
        {
            if (!frame)
            {
                frame = look.racketGrip.GetComponent<MeshFilter>(); frameRenderer = look.racketGrip.GetComponent<Renderer>();
                if (!frame || !frameRenderer) return;
                foreach (var f in look.racketGrip.GetComponentsInChildren<MeshFilter>(true))
                    if (f != frame && f.GetComponent<Renderer>() && f.transform.parent == look.racketGrip) parts.Add(f.gameObject);
            }
            if (id == Current) { if (id != "standard" && frame.sharedMesh != seated) frame.sharedMesh = seated; return; }
            if (Current == "standard") { standardMesh = frame.sharedMesh; standardMaterials = frameRenderer.sharedMaterials; }
            if (id == "standard")
            {
                if (standardMesh) frame.sharedMesh = standardMesh;
                if (standardMaterials != null) frameRenderer.sharedMaterials = standardMaterials;
                foreach (var p in parts) if (p) p.SetActive(true);
                Current = id; return;
            }
            var mesh = PartyCosmetics.CosmeticMesh("CandyCane/Racket");
            var albedo = Resources.Load<Texture2D>("CandyCane/Racket_Albedo");
            if (!mesh || !albedo) { Debug.LogError("[HeroRacketSkin] candy cane racket assets missing"); return; }
            // the seat (HeroRacketSeat) moved the standard parts inside Racket_Classic: the skin's grip goes on the hero's measured handle axis
            var offset = SeatOffset();
            seated = Instantiate(mesh); seated.name = "Candy cane racket (real)"; seated.hideFlags = HideFlags.DontSave;
            var v = seated.vertices; for (int i = 0; i < v.Length; i++) v[i] += offset; seated.vertices = v; seated.RecalculateBounds();
            if (!candy)
            {
                candy = look.AccessoryMetal("Candy cane racket (hero)", Color.white);
                if (candy.HasProperty("_BaseMap")) candy.SetTexture("_BaseMap", albedo);
                if (candy.HasProperty("_Smoothness")) candy.SetFloat("_Smoothness", .78f);
                if (candy.HasProperty("_SpecularStrength")) candy.SetFloat("_SpecularStrength", 1f);
                if (candy.HasProperty("_EnvironmentStrength")) candy.SetFloat("_EnvironmentStrength", .35f);
                if (candy.HasProperty("_Saturation")) candy.SetFloat("_Saturation", 1f);
            }
            frame.sharedMesh = seated; frameRenderer.sharedMaterials = new[] { candy };
            foreach (var p in parts) if (p) p.SetActive(false);
            Current = id;
            Debug.Log($"[HeroRacketSkin] {(look.female ? "female" : "male")} {id}: {seated.vertexCount} vertices, seat offset {offset.x * 1000:0.0},{offset.y * 1000:0.0},{offset.z * 1000:0.0} mm, string centre {look.stringCentreLocal} (unchanged)");
        }

        /// The handle's centre now, in racketGrip space: the authored Grip is centred on the origin (y -99..+99 mm), so this is the seat offset.
        Vector3 SeatOffset()
        {
            foreach (var p in parts)
            {
                if (!p || p.name != "Grip" || !p.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) continue;
                var toGrip = look.racketGrip.worldToLocalMatrix * f.transform.localToWorldMatrix;
                return toGrip.MultiplyPoint3x4(f.sharedMesh.bounds.center);
            }
            return Vector3.zero;
        }

        void LateUpdate()
        {
            // RacketReal (ClothesReal.Apply) may still rebuild the frame for a few frames after the hero is attached: keep the skin on it
            if (Current != "standard" && frame && seated && frame.sharedMesh != seated)
            {
                if (!frame.sharedMesh || frame.sharedMesh.name != seated.name) standardMesh = frame.sharedMesh;
                frame.sharedMesh = seated; frameRenderer.sharedMaterials = new[] { candy };
            }
        }

        void OnDestroy() { if (seated) Destroy(seated); }
    }
}
