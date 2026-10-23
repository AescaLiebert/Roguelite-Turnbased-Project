# Jade Screen v2 — Step 4 architecture and controlled sculpt relief

This stage preserves the approved editable reference trace and blockout. It produces
a separate detailed model, not a regenerated or overwritten Step 2 source. Unity
materials, entity placement, profiles and animation remain owned by their existing
pipelines.

## What changed

- Dense geometry is concentrated on the paired crest and scroll relief. A retained
  analytic sculpt profile raises rounded leaf ridges and carves a broad inner channel
  inside the original traced contours. No random noise or generic spiral generator
  changes the motif. X/Z points never move during sculpt displacement, retaining the
  silhouette and openings.
- Architectural solids gain controlled bevels, layered lips, dark recessed fields,
  front/rear rims and secondary cap depth tiers. Long flat rail faces remain simple.
- Suspended diamonds have a chamfer tier and true front/rear facets. Lower pointed
  ornaments retain the source V inset and gain stepped cap depth and fine rim profiles.
- The veil is one actual sheet with the approved UV0 convention. Emblem, clouds,
  divisions and border live in the Step 3 proof mask instead of dense mesh detail.

The output is **314,350 evaluated triangles**, well below the 1.5 million ceiling.
Unity import and an independent FBX round-trip both verify exactly **314,350**
triangles across 111 mesh renderers, with zero near-zero-area triangles. The export
audit also verifies one veil, UV0 error below 0.00000004, positive scales, and no
animation actions, cameras or lights. Only one intact detailed entity is exported;
there are no overlapping LODs, animation
copies, breakup copies or additional debris. Imported Unity count is recorded only
after verification of this FBX. Old hidden blockout/source curves in the master are
authoring references, excluded from export and rendering.

## Source and rebuild

`detailed_shape_config.json` holds the sculpt heights, channel falloff, grid density,
bevel widths, depth tiers and triangle ceiling. `geometry.py` owns valid closed solids,
domain-clipped tessellation, profile rims, sheet UVs and cleanup. `relief.py` owns the
controlled sculpt shape. `build_detailed_jade_screen.py` loads the retained blockout
and trace, builds the separate detailed collection, validates it, and renders evidence.

Blender 5.1.1 uses Python 3.13. The geometry preprocessor requires Shapely 2.1.2. Its
temporary install is outside source/output assets:

```powershell
python -m pip install --disable-pip-version-check --target Temp/JadeGeometryDependencies shapely==2.1.2
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/build_detailed_jade_screen.py -- --evaluate-only
```

Evaluation writes only `Artifacts/Summons/JadeScreen-v2/DetailedGeometry/`, retaining
the previous final FBX. After the material proof and clay geometry review, finalize:

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/build_detailed_jade_screen.py -- --finalize
```

The production output paths are:

- `jade_screen_master.blend` — detailed collection, retained blockout, editable curves,
  analytic sculpt parameters, matched neutral cameras and packed diagnostic veil mask.
- `Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_detailed.fbx` — only the
  detailed export collection and its static root, no camera/light/animation.
- `detailed.manifest.json` and `Artifacts/.../DetailedGeometry/manifest.json` — source
  trace hash, evaluated counts, material slot roles, closed-solid validation, measured
  bounds, UV contract and FBX hash.

## Geometry validation and corrections

The final source has zero near-zero-area triangles. Every solid mesh is manifold.
The single veil intentionally has 112 boundary edges; closing it would introduce an
unwanted second shell. A four-micrometer pinch found during evaluation in one crest
cap was welded at a ten-micrometer tolerance and revalidated.

An early narrow, discretely colored carved channel produced jagged shading in the
matched closeups. It was rejected. The final channel is a continuous rounded surface
with a broader sculpt falloff and finer mesh spacing. Neutral closeups show the
physical depth and smooth silhouette rather than a triangle-colored stripe.

The traced source proportions and 14 m veil are unchanged. The detailed outer edge is
about 17.5845 m wide, approximately 9.6 mm wider than the first clay mesh because of
rounded line caps. This is not a global width scale. The highest sampled crest point
is about 4.219 m above the placement root. The root remains identity and all object
scales are positive. Blender +Z-up / -Y-front exports with explicit -Z-forward / +Y-up;
the existing fixed import-axis correction must remain a child of the gameplay root.

## Material slots and remaining scope

`parts[].used_material_slot_roles` is authoritative for imported Unity submeshes.
`material_slot_roles` preserves the full source slot list, including unused slots;
`material_slot_triangle_counts` identifies which source slots actually emit triangles.
Unity removes unused slots, so never allocate an extra renderer material for them.
Fourteen carved meshes have two source slots but only their gold slot is used.
Roles are `gold`,
`edge`, `dark`, `veil`; FBX material names are `DETAIL_PROOF_Gold`,
`DETAIL_PROOF_GoldEdge`, `DETAIL_PROOF_DarkRecess`, `DETAIL_PROOF_Veil`. Preserve all
slots when replacing the diagnostic materials with Unity materials. A renderer can
have two slots, notably the faceted ornaments.

The Blender veil's packed proof mask is used only to make the reference motifs visible
in neutral clay screenshots. It is not a claim that the Blender node material exports
as the Unity shader. Unity owns the approved transparent material proof.

Final UV packing, normal/AO/curvature bakes and painted maps are Step 5; final entry
animation is Step 6. Rear relief is a conservative reduced-depth use of the same source
motifs because no authoritative rear reference is available. Target-device performance
is not established by this geometry stage.
