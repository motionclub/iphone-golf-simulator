# Hero hand remake reference

Inspect both heroes in the same hand-centred view, then use the open sculpts for modeling and the pose studies for deformation targets.

| Sheet | What to inspect |
|---|---|
| [Current form and remake target](proof/00_current_vs_target.png) | Right hands at equal scale from the palm and thumb side |
| [Current hands in 3D](proof/01_current_meshes.png) | Both sides on each hero, before and after skinning |
| [Male form](proof/02_male_form.png) | Broad palm, digit taper, thumb web and wrist sections |
| [Female form](proof/03_female_form.png) | Smaller palm, finger depth and the same connected thumb anatomy |
| [Pose studies](proof/04_pose_studies.png) | Relaxed hand, closed fist and racket grip from two angles |
| [Unity motion details](proof/05_unity_motion_details.png) | Stand, run, an open gesture and the victory pose using the game’s materials |

## What the current hands are doing

| Area | Male | Female |
|---|---|---|
| Palm and wrist | The broad silhouette reads at game scale. The forearm-to-hand angle and the convex thumb side are most apparent in profile. | The palm is physically smaller. The wrist line pulls farther off-axis in the isolated right ready sample, making the base of the hand look narrower under bend. |
| Fingers and joints | The fingertips read individually. Close-up shows abrupt steps and flat strips across the bend, with similar widths and gaps across several digits. | The current runtime transfer gives her fuller fingers than the authored mesh. They still kink unevenly. The radial view shows a sharp fingertip hook and very little relief in the web on the thumb side. |
| Thumb base | The thumb has a strong rounded mass. Its roots and the thumb-index web can read as a separate lump as the hand closes. | The base folds sharply in the ready sample, with overlapping triangular folds on the palm side. Smaller discontinuities are already visible in the bind capture. The asymmetry is especially clear when the two hands are lined up. |
| Closing | The run and victory frames keep the four fingers readable, with large gaps and only partial closure in the sampled frames. | The running hand bunches in close-up. In the victory frame the finger positions and thumb leave the fist silhouette open. |
| Surface | Dark knuckle and palm patches in Unity flatten the finger volumes. | Dark creases amplify the folding around the base of the thumb. The neutral geometry views isolate the underlying fold. |

The current body bind places the middle knuckle about **106 mm** from the male wrist and **93 mm** from the female wrist. Index-to-little knuckle span is **89–94 mm** on the male and **73–74 mm** on the female. Unity’s transfer reported a **23.4 mm left / 24.4 mm right** worst joint fit, both at the thumb proximal joint. These are current rig measurements from the prepared meshes. The open reference sculpts are a new anatomical interpretation, with a projected wrist-to-middle-tip length of about **200 mm male / 179 mm female**. [Unity landmarks](proof/unity_landmarks.json) · [Sculpt landmarks](proof/sculpt_landmarks.json) · [Current hand transfer code](../../../Unity/Assets/Scripts/Tennis/HeroArmTransplant.cs)

The current bake comes from the working tree’s Unity 6000.3.24f1 tennis prefabs in an isolated editor scene. The bind images use the mesh after character setup. The ready images use the skinned mesh after the driver runs. Each hand is centred on its wrist and the left side is reflected for comparison. Original mesh normals are retained. The cut at the lower forearm is the crop boundary. The separate motion sheet uses frames from the November 23 Unity audit. Its Contact AO toggle test attributes much of the grain to screen-space occlusion, while the isolated right ready pose also shows physical folds. [Male capture log](../../../work/everyday-audit-1123/film/nf2/unity.log) · [Female capture log](../../../work/everyday-audit-1123/film/nf3/unity.log) · [Contact AO comparison](../../../work/everyday-audit-1123/film/grain_check3.jpg)

## What to build from the reference

- **Wrist and palm.** Start with the continuous forearm-to-palm taper. Keep the palmar heel full and the back of the hand subdued. Match the join to each hero’s forearm at the real wrist location.
- **Thumb.** Give the base a broad pad with a continuous web into the index side. Set the thumb in opposition so its pad can cross the curled fingers. Verify that the thumb base stays full through the change from open to grip.
- **Knuckles and digit roots.** Follow the sloping knuckle row from the middle finger to the little finger. Design the web depths and spacing from the palm and back together. Place deformation loops around each joint, with extra room on the side that compresses when the joint bends.
- **Fingers and nails.** Carry fullness through the first segment, then taper through the distal segment into a rounded pad. Keep the middle finger longest and the little finger distinctly shorter. Seat the nails against the dorsal surface and keep their contrast low for the soft-plastic finish.
- **Relaxed, fist and grip.** Use a slightly stronger curl toward the little-finger side at rest. In a fist, let the fingertips roll inward with a gentle convergence and the thumb close over the adjacent digits. In the grip, check the palm and end-on views together for pad contact and room between fingers. The study handle is a **29 mm diameter proxy**. Check the real racket and both hands during production.
- **Left and right.** Use the modeling reference in mirror, then fit and weight each side against its actual joints. Check both thumb webs and both wrist transitions through the same pose sequence.

The open and relaxed references use the rounded, understated silhouettes of the bald authority plates. The full-body plates establish hand mass and pose, with individual finger and palm details supplied by the 3D study. The local plate copies match the SHA-256 entries in the base-lock manifest. The October detail board guided the grip and soft-plastic finish. [Male authority plate](../../style/alive/male-reference-pack-2026-10-17/sources/male_body_plain.jpg) · [Female authority plate](../../style/alive/neutral-reference-pack-2026-10-15/sources/female_body_plain.jpg) · [Base-lock manifest](../base_lock/plate-measurements.json) · [October detail board](../targets-2026-10-12/tier1/05_details_hands_shoes_skirt_skin.jpg)

## Blender file

The scene opens on the male open hand. The Outliner contains named collections for each hero and pose, paired handle collections, and the eight Unity inspection meshes. The orthographic cameras provide palm, back, thumb side, little-finger side and three-quarter views. The sculpts are dense static references, one model per pose. A future game implementation needs deformation topology, weights and in-game verification. [Blender studio](proof/hero_hand_reference.blend) · [Individual renders](proof/views/)
