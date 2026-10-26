# Guoba presentation motion — step 7

The supplied recording supports the pose order and broad silhouette: an airborne tilted summon (recording 1.65 s), settle near the ground (2.05 s), seated attention (2.65 s), forward breath (3.25 s), and seated recovery (3.85 s). Disappearance is mostly hidden by the white effect near 9.1 s. These observations were read from the preserved recording timeline and enlarged crops in `Stage01-02/References`. They do not establish original game frame counts or motion curves.

The authored actions use the approved **seated** bind pose. The neutral standing construction view is not the animation rest pose. Hands and the pepper inherit the chest without independent offsets, keeping their reviewed contact. Feet remain in the seated arrangement. The cream muzzle stays closed in every action; the hidden `FireSocket` follows the head and provides an attachment for later effects.

| Action | Source frames at 30 fps | Starting duration | Presentation |
|---|---:|---:|---|
| Guoba_Idle | 1–61 | 2.0 s | Subtle periodic breathing, ear and tail response; exact loop seam |
| Guoba_Summon | 1–31 | 1.0 s | Airborne lift/tilt, drop, small uniform compression and recovery |
| Guoba_Attack | 1–46 | 1.5 s | Backward preparation, forward aim, restrained breath hold, recovery |
| Guoba_Despawn | 1–19 | 0.6 s | Small lift and uniform shrink, minimum scale 0.08 |

All timing, height, scale and angle values are **art-direction starting values** with an adjustment test plan in `config/guoba_animation.json`. These are newly authored clips, not extracted Genshin animation data.

`FireStart` at 0.48 s and `FireEnd` at 0.95 s are exact seconds for the Unity metadata. Blender's pose markers require whole frames and are rounded, so do not reconstruct the event seconds from those markers. `Land`, `Ready` and `Hide` mark presentation boundaries. They do not invoke damage, audio, VFX or scene changes.

`guoba_motion.py` samples the authored smooth temporal curve at every 30 fps frame and stores linear animation channels. This prevents interpolation overshoot between baked keys and ensures scale never passes through zero. Only Root uses uniform scale and vertical presentation travel. No object transform, mesh, skin weight or material is changed by the motion module.

The independent `test_motion.py` constructs a dummy rig in Blender 5.1.1 and checks all 157 source frames, finite matrices, exact idle endpoints and boundary slopes, exact summon/attack joins to idle, no independent hand/pepper channel motion, no nonuniform bone scale, preserved object/edit-bone transforms, exact fire-event seconds and idempotent rebuilding. Its passing report is `motion_api_smoke.json`. The full asset review must additionally inspect skin folding, floor contact and prop contact on the actual character; the dummy rig cannot validate those visual properties.
