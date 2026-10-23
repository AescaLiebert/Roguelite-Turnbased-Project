# Jade Screen v2 — reference blueprint and team-wide clay blockout

This source bundle implements **workflow Steps 1–2 only**. It is a proportion and
placement review asset. It does not replace the live Jade Screen, and its diagnostic
clay materials and geometry graphics are not production textures/shaders.

## Editable source

- `author_reference_trace.py` contains the manually placed Bézier/path control points.
- `reference_landmarks.json` preserves normalized commands, semantic part roles,
  symmetry, span policy, reference provenance and unresolved interpretation.
- `shape_config.json` owns the initial arena dimensions and depth tiers.
- `jade_screen_v2_blockout.blend` contains the export collection and a separate hidden
  `Editable_Source_Curves` collection. Unhide that collection for direct curve edits.
  Durable regeneration edits belong in the JSON/control-point source; changes to the
  evaluated mesh alone do not survive a rebuild.

## Rebuild

From the repository root, using Blender 5.1.1:

```powershell
python ArtSource/Summons/JadeScreen/V2/author_reference_trace.py
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' --background --python ArtSource/Summons/JadeScreen/V2/build_jade_screen.py
```

The first command regenerates the normalized trace only when the authored control
points change. To preserve manual normalized-JSON edits, run the Blender command
without the first command. No random seed or scene dependency is used.

Outputs are confined to this source folder,
`Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_blockout.fbx`, and
`Artifacts/Summons/JadeScreen-v2/Blueprint/`. The `.blend` stays outside `Assets`.
Existing Unity `.meta` files are preserved. No live profile is changed by this script.

## Reference and team span

The supplied 572×248 frontal reference is traced in source-image coordinates and
normalized in JSON. The source-scale blueprint has a **7.645 m** opening; the team
variant extends it to **14 m**. The source shape is not stretched as one finished
object. The left/right ornaments translate outward, the central crest/emblem remain
fixed in proportion, and the rails/veil fields acquire additional central span.

Starting dimension choices are explicitly provisional: source scale 0.0197044 m/pixel,
lowest ornament about 0.2 m above the placement root, crest near 4.2 m high, and a
14 m maximum opening. The resulting total width is about 17.575 m. Neutral preview
renders show the front, rear, side thickness and a three-quarter view. The source
reference-width blueprint and the wider arena blueprint remain separate SVGs.

There are three interior divisions, giving **four veil fields**. The lower edge curves
up at the corners; the lower ornaments and upper diamonds remain suspended. There
are no invented full-height posts, feet or a solid lower rail. The fine white cloud
line in the clay preview is only a graphic trace, not a structural bottom beam.

## Coverage and import checks

`manifest.json` reports evaluated triangles, dimensions, source/export hash, part
counts and horizontal veil cross sections. A 14 m maximum opening does not imply
14 m width at every height: check the rounded lower corners against all three slot
volumes in Unity. The runtime envelope supplied for review is 13.44 m; the .8–2.2 m
torso/head band must clear it. Ground-level feet sit below the suspended veil.

Blender source coordinates are +Z up and -Y front. FBX uses explicit -Z forward and
+Y up export settings, all positive scales. Confirm the imported model normal and
dimensions in Unity and apply a fixed model orientation correction if required.
Only the gameplay placement root defines team facing; the source contains no clips.

The complete model is far below the approved 1.5 million-triangle ceiling because
this step is a blockout. Additional subdivision is not a quality gate at this stage.

### Distinct source/imported triangle counts

The evaluated Blender source and FBX round-trip contain **32,428** loop triangles,
including **1,800 zero-area tessellation triangles**. Unity imports **30,636**
triangles: its importer removes 896 zero-area triangles in each of
`CornerScrollUpper_Left` and `CornerScrollUpper_Right`. Every other part's count
matches. Eight zero-area source triangles elsewhere remain after import. This was
verified per mesh in `source-triangle-audit.json` and `unity-mesh-counts.json`.
The Blender manifest count was correct for that pipeline stage; it must not be
presented as the Unity mesh count. The manifest now records both with the FBX hash.
The generator resets the imported count to unknown after a rebuild, pending an
import audit of the new FBX. This audit did not re-export or modify geometry.

## Known limits before Step 3

- Emblem, cloud and relief traces are hand interpretations of the supplied limited
  resolution images; they preserve the flowing motifs and can be refined later.
- Rear carving and depth are inferred. The current rear exists as volume but has no
  bespoke final relief. The rear clay veil is intentionally opaque.
- Gold response, energy transmission, normals, UVs, textures, sculpting, entry clips,
  animated bounds and final performance work are outside Steps 1–2.
- The source overlay should be reviewed as a proportion trace, not as pixel-perfect
  reproduction or an extracted original mesh.
