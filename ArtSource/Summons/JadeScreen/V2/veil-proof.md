# Step 3: energy veil proof

Run `python ArtSource/Summons/JadeScreen/V2/textures.py` with Pillow. The generator samples the retained normalized cubic curves directly; it never reads or copies screenshot pixels. Its output is a numeric RGBA 4096 × 1024 PNG. The central emblem retains its source dimensions as the veil expands to 14 m. Cloud lines use the same span transform as the clay trace. This is a material/graphic proof, with the low-resolution reference trace's artistic uncertainty retained; final painting is a later stage.

| Channel | Meaning |
| --- | --- |
| R | Flowing central emblem and mirrored lower cloud artwork |
| G | Continuous curved outer/lower border |
| B | Three dark interior divisions, forming four fields |
| A | Inside coverage, including the curved lower corners |

Import as **Default texture, sRGB off, alphaIsTransparency off, Clamp, Trilinear, mipmaps on, max size 4096**. Keep uncompressed for this proof; compression and smaller platform variants require later closeup/mip review. `alphaIsTransparency` must stay off because RGB contains independent numeric masks and A contains coverage. No alpha dilation or color-space transfer should alter them. No normal-map or screenshot interpretation applies.

## Mesh / UV contract

Use one two-sided curved-boundary veil sheet and remove the clay graphic/divider ribbon meshes. Preserve UV0 across FBX axis conversion. Blender source x is width, z is height:

`U = (source_x + 7) / 14`

`V = (source_z - 0.3182266009852217) / 2.896551724137931`

V increases upward; PNG row zero is the top. Unity handles the image row convention during texture import. Do not flip V additionally. The texture has non-square texel density; the specified world rectangle restores physical artwork proportions. Object rotation, team side and the presentation root's fixed yaw do not change UV0. The rear naturally sees the reverse face of the same artwork.

`FightingAllstar/JadeScreenVeil` uses UV0 by default. `_UseObjectSpaceUV=1` is an optional **local XY** diagnostic fallback only; its rectangle defaults to `(-7, 0.3182266, 14, 2.8965517)`. It must only be used after source axes are applied into Unity-local XY. It is unsuitable for a Blender-axis child that relies on an unapplied FBX conversion transform.

## Shader / instance contract

One `UniversalForwardOnly` pass uses ordinary SrcAlpha/OneMinusSrcAlpha blending, Cull Off, ZTest LEqual and ZWrite Off. It has no opaque-color/depth texture dependency and no shadow/depth pass. The architecture uses a separate opaque material. Shared materials are supported; set instance values using a MaterialPropertyBlock, never by creating materials each frame.

- `_VeilMask`: packed numeric texture; no tiling/offset transform.
- `_BaseOpacity`: faint broad veil, independent from `_GraphicColor.a`, `_BorderColor.a` and `_DividerColor.a`. Default .055 keeps allies and battle effects readable.
- `_BaseColor` and `_Color`: multiplicative RGBA instance tints, both default white. Either legacy or current caller can set its known tint; setting both multiplies them.
- `_Visibility`: the presenter's 0–1 visibility envelope. `_Pulse`: the current nonblocking absorb envelope, a restrained line accent. Both retain existing property names.
- `_Reveal`: bottom-up coverage, exactly hidden at 0 and complete at 1; `_RevealFeather` controls the transition. Defaults show the complete idle asset.
- `_HitPosition.xy`: normalized veil UV; `_HitStrength`, `_HitRadius` define an optional localized stationary ring. `_UvWorldSize.xy` keeps the hit ring circular in meters. A future effect can drive its envelope; no animation/timer is created here.
- `_Breakup`: deterministic cell removal, 0 complete / 1 hidden, with `_BreakupScale` in cells per meter. This does not move vertices or affect authoritative gameplay.
- `_EmissionStrength`: small graphic boost. It does not convert the broad veil into an additive full-screen glow.

No automatic shader animation or geometry displacement is present. The fixed team root, duration, absorption and resolver remain independent. The proof builder owns material assignment, texture import and Unity capture validation. Review transparent overlap from both team cameras, including two screens, allies and effects, before final material acceptance.
