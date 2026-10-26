# Guoba v2 — steps 3–4

This revision adds an early EEVEE shading proof and refines the approved clay blockout into connected broad-form cages. The earlier `guoba_blockout.blend` remains the reference checkpoint.

## Review files

- `guoba_refined.blend`: refined neutral/seated scenes, a separate Multires sculpt master, and the approved seated blockout with early preview materials.
- `config/guoba_refined.json`: subdivision, sculpt-master and review settings.
- `config/guoba_preview_shader.json`: editable lit/shadow palettes, lighting threshold and procedural marking placement.
- `scripts/guoba_refined_topology.py`: connected mesh construction and named joint/muzzle loop groups.
- `scripts/guoba_preview_shader.py`: reusable early EEVEE toon group and procedural palette guides.
- `scripts/build_refined.py`: build, grounding, material application, review renders, provenance and budget reports.
- `scripts/compose_refined_review.py`: visual review plates.
- `Artifacts/Summons/Guoba-v2/Stage03-04/`: renders, plates, numerical validation and independent QA relative to the project root.

## Step 3: early shader proof

The preserved blockout receives the same proof materials as the refined model. This makes it possible to distinguish a lighting/color issue from a geometry change.

The EEVEE preview uses a **white Diffuse → Shader to RGB → softened lighting threshold → authored lit/shadow palette → Emission** chain. Gold shifts to saturated amber/orange in shadow; ivory shifts toward neutral warm beige; cocoa remains readable. Lighting and palette inputs are separate. The control group supports unlit base-color and clay diagnostics.

Face, belly, ears, limb bands, soles and pepper colors are analytic procedural placement guides in root-local coordinates. They are neither final painted textures nor UV-dependent artwork. Material instances are isolated per scene so preview changes do not leak between the preserved blockout and refined model. Packed supplied images are viewport references only.

This is an authored visual approximation. It does not establish Genshin's original shader implementation. The Blender node graph is EEVEE-specific and must be rebuilt for the final Unity material stage.

Official technical references: [Shader to RGB](https://docs.blender.org/manual/en/5.1/render/shader_nodes/color/shader_to_rgb.html), [Multiresolution](https://docs.blender.org/manual/en/latest/modeling/modifiers/generate/multiresolution.html).

## Step 4: broad forms and topology

The major skins use explicit quad lofts and socket bridges. Arms, hands, legs and feet continue the torso's shoulder/hip boundary loops. Ears and the shallow muzzle continue the head surface. The head remains a separate major skin at the short neck overlap. Independent eye surfaces, nose and the held pepper remain appropriate separate objects.

The cream muzzle is closed, with no visible mouth line, opening or interior. This follows the user's correction to the earlier draft. The forehead guide is a broad cream arch, and the small tilted brow marks are separate from the curved cocoa eye mask. Named groups identify joint, socket and muzzle regions for later rigging. A hidden fire-emission marker provides a future effect origin without adding visible mouth geometry.

Neutral and seated cages preserve vertex/face ordering. The seated scene is a compatible construction layout, not a completed animation or a tested skinning solution. The joint routes and foot placement are refined from the blockout to clear the torso and avoid folded surfaces; the original checkpoint is preserved for comparison. The separate sculpt-master scene uses Multires on the major skins, preserving the base cage for broad manual corrections. Surface noise, realistic fur and pores are excluded from this style pass.

The Multires master is a sculptable refinement source. Its presence does not imply that a final detailed sculpt, texture bake or rig has been completed.

## Rebuild

Use an isolated Blender 5.1 process from the project root:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --factory-startup --python-exit-code 1 --python 'ArtSource/Summons/Guoba-v2/scripts/build_refined.py' -- --render

& 'C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe' 'ArtSource/Summons/Guoba-v2/scripts/compose_refined_review.py'
```

`--quick --render` builds all source scenes but renders only the seated front/three-quarter previews. Omit `--render` to rebuild source and numerical reports only. `--output`, `--artifacts`, `--config` and `--shader-config` support alternate studies.

Save manual mesh/sculpt changes to a separate review file before regenerating. The builder creates a new staging blend and then replaces its own output. It preserves the most recently replaced refined file in `Artifacts/.../Previous/guoba_refined.previous.blend`.

The generation fingerprint covers the source blockout, all build modules and the relevant configuration files. The plate composer rejects missing or mixed-generation renders.

## Validation and limits

- Evaluate actual mesh vertices for scale and ground contact, including rotated feet.
- Count the maximum render/sculpt subdivision, including visible pepper geometry, against **1,500,000 triangles per version**. Viewport density is reported separately by independent QA where relevant.
- Check connected components, manifold edges, winding, finite coordinates, zero-area faces, surface intersections and true joint/muzzle loop connectivity.
- Compare neutral/seated vertex and face indices before beginning shape-key or rig work.
- Review clay, unlit colors, actual control cages, and rotating-light renders separately.

All palette colors, thresholds, dimensions and subdivision choices are starting settings. Correct visible shape/placement errors at the cage or mask level before adding density. If the lighting becomes flat or too dark, adjust the lighting threshold before changing the albedo palette. If bands chatter during a later animated test, widen the transition conservatively and compare at gameplay size.

The reference limitations from `references/reference_bible.md` still apply. Standing proportions, hidden markings, exact side depth and canonical world scale remain provisional. The old reference notes about future mouth construction are superseded by the user's closed-muzzle correction.

Final UVs and painted textures are step 5; full shader matching is step 6; rigging/animation and Unity export follow. These files do not change Unity scenes, prefabs or gameplay assets.
