# Step 4 geometry review

Neutral clay evidence uses the same retained source shape, placement scale and studio
lighting as the blockout. The material proof and actual battle captures are separate
evidence; these views isolate geometry quality.

- `clay-front.png`: full silhouette, open canopy, paired crest, corners, suspended
  pendants and four-field veil composition using the packed Step 3 diagnostic mask.
- `clay-rear.png`: physical rear thickness and restrained counterpart relief.
- `clay-side.png`: real thickness and separation of caps, relief, backing and veil.
- `clay-three-quarter.png`: depth tiers and no invented posts/feet/lower beam.
- `clay-crest-grazing.png` vs `blockout-crest-matched.png`: rounded domed leaf relief,
  retained open lobes and a continuous carved inner channel compared at the same pose.
- `clay-corner-grazing.png` vs `blockout-corner-matched.png`: layered meander rim,
  dark inset depth and sculpted scroll lobes instead of a flat plate.
- `clay-pendant-close.png`: separate upper facets, stepped cap and lower inset V.

The final manifest contains the measured evaluated counts, positive-scale/static-root
contract, per-mesh material-slot roles, zero-degenerate and closed-solid checks. The
only nonmanifold mesh is the intentional open single veil sheet. Review the imported
Unity triangle count separately after import; evaluated Blender count alone cannot
prove imported triangles or scene performance.

The original normalized trace, blockout master, source FBX and diagnostic blueprint
files remain untouched by this stage. This is not final texture/animation delivery.

Import proof: Unity and an independent Blender FBX round-trip both report 314,350
triangles, matching the evaluated source. `fbx-round-trip-audit.json` verifies the
exact FBX hash, 111 meshes, zero degenerate triangles, positive scales, a single veil,
UV0 error below 0.00000004, and no camera/light/animation payload.
