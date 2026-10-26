# Independent texture review — steps 05–06

The supplied close seated reference and gameplay are the primary targets. The
standing front/side/back image explicitly labels itself fanart; its hidden
markings are useful provisional design cues, not proof of in-game accuracy.

- Preserve the closed cream muzzle with a small coral nose. No visible mouth,
  lip line, dark mouth decal, or cavity. The user explicitly corrected this.
- Use two cocoa eye-mask lobes joined by a curved saddle bridge. Keep thick cocoa
  around the pale oval eyes; do not turn this into two thin circular spectacles.
- Forehead marking is an ivory arch, open at the bottom, with gold visible
  inside. Small detached, tilted cocoa ovals above the eye mask are brows.
- Inner ears should be muted amber/ochre, slightly darker than the gold base.
  Stage 03–04 orange centers read brighter than the close seated reference.
- Cheek orange is a broad softly painted patch. Do not sculpt puffiness or add
  fur noise, skin pores, or realistic roughness breakup.
- Belly is broad warm ivory. Keep shadows cream/beige, rather than neutral gray
  or black, and retain the pastel gold lit surface with saturated amber shadows.
- Distal arms/legs have cocoa areas with cream borders. White mitten-facing
  hand areas should remain readable underneath the chili.
- Soles have cream inset fields, one large cocoa pad, and four small cocoa toe
  pads. Keep these painted, broad, and legible at gameplay size.
- Side star, back terracotta emblem, lower-leg curls, and small belly infinity
  are secondary fanart cues. Keep them in an editable paint layer/mask and label
  their provenance; do not invent raised or engraved anatomy.
- Chili needs smooth orange-to-red color along its length, a green stem and
  darker red shadow. Avoid photoreal gloss, wrinkling, or skin speckle.

## Independent review procedure

1. Inspect the unlit base map first, in front/side/back/three-quarter poses, so
   lighting errors do not get painted into the albedo.
2. Render a UV checker and inspect the muzzle/eye mask, inner ears, hands, soles,
   and belly boundaries. Check even apparent square size and smooth flow, with
   seams routed away from focal areas when practical.
3. Check the same base and shadow atlases on neutral and seated models. The
   neutral bind-pose map should move with the mesh and stay fixed on anatomy.
4. Inspect back/head and underside UV seams under an unlit shader at close zoom,
   then at 128–256 px character height. Review seams with minified filtering as
   well as original-resolution maps; padding must prevent island color bleed.
5. Rotate one dominant key light through front, side and rear. Markings must
   remain fixed while only the shade band moves. No crawling procedural masks.
6. Compare Blender and Unity with matched camera, white key direction, exposure,
   and color-space settings. These tests establish an authored match; they do not
   establish the original game's shader internals.

The adjacent `independent_texture_qa.py` checks the actual saved Blender file
without importing implementation code. It verifies UV validity, exact overlap,
image wiring/file existence/color space, identical UV transfer, triangle cap,
and explicit closed-muzzle policy metadata. Seam sampling is diagnostic because
an intentional painted color boundary can fall on an edge. Visual review remains
necessary for likeness, painted region layout, and mouth-free appearance.
