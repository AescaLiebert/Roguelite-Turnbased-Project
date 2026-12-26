# UX/UI Icon Standard

**Status:** Initial production standard  
**Scope:** Functional interface icons for Fighting Allstar  
**Default asset format:** SVG

## Core standard

- **Canvas:** `128 × 128` units with `viewBox="0 0 128 128"`.
- **Background:** Transparent. Do not draw a badge, tile, or backdrop into the icon file.
- **Default color:** Flat white (`#FFFFFF`) for icons used over the project's dark UI surfaces. Use a single flat color per icon unless a documented UI state requires otherwise.
- **Style:** Modern minimalism: simple geometry, clear silhouette, few details, consistent stroke weight, and no decorative texture, gradients, shadows, or 3D effects.
- **Readability:** The symbol should remain identifiable at small UI sizes. Prefer familiar conventions and remove details that blur or merge when scaled down.
- **Bounds:** Keep visible artwork inside a roughly 12-unit inset from the canvas edge. Center the visual mass and leave intentional breathing room.
- **Construction:** Use clean paths and rounded joins/caps where appropriate. Avoid unnecessarily complex path data and embedded raster images.

## Meaning and accessibility

- Use one primary concept per icon. If a symbol combines concepts, make the combined action or state unambiguous; add a text label or tooltip when meaning could be unclear.
- Do not use color as the only way to communicate state. Pair state changes with a shape, label, position, or other visible cue.
- Provide an accessible name for icon-only controls, such as `Settings` or `Pause`.
- Keep the icon's visual treatment consistent with the UI: icons sit on the interface surface; backgrounds and button states belong to the UI component.

## SVG delivery

- Include an explicit `width`, `height`, and `viewBox` of `128`, `128`, and `0 0 128 128`.
- Use vector shapes only and preserve transparency outside the artwork.
- Use explicit fill/stroke values; the default white icon uses `#FFFFFF`.
- Give each file a concise, lowercase, hyphenated name that describes its meaning, for example `setting-pause.svg`.
- Keep the SVG self-contained so it can be previewed and reused without external assets.

## Reference implementation

[`settings.svg`](./settings.svg) uses a symmetric eight-tooth gear outline with an open center. [`pause.svg`](./pause.svg) is a separate, standalone pause symbol. [`backpack.png`](./backpack.png) and [`book.png`](./book.png) are generated 128×128 raster exceptions, based closely on their supplied reference silhouettes. The icons use white artwork on transparent canvases. The attached images serve as visual direction for high-contrast, compact utility icons; they do not override the production rules above.

## Review checklist

- [ ] Canvas is `128 × 128` with the correct viewBox.
- [ ] Background remains transparent.
- [ ] Artwork is white, flat, and within the safe bounds.
- [ ] Shape is legible at the intended small display size.
- [ ] Meaning is clear and has an accessible name wherever interactive.
- [ ] No unnecessary effects, raster assets, or external references are present.
