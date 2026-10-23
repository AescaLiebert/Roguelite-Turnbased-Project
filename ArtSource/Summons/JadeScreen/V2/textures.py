"""Deterministic Step 3 traced veil mask. Python 3 + Pillow; no Blender required.

Run from any working directory: python ArtSource/Summons/JadeScreen/V2/textures.py
Normalized source curves remain the durable artwork. This module rasterizes only
the retained curves; it never composites reference pixels, HUD or backgrounds.
"""
from pathlib import Path
import hashlib
import json
from PIL import Image, ImageDraw, ImageChops

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
ASSET = ROOT / "Assets/Project/Art/Summons/JadeScreen/V2/Textures/Proof"
EVIDENCE = ROOT / "Artifacts/Summons/JadeScreen-v2/MaterialProof"
CONFIG = json.loads((HERE / "shape_config.json").read_text())
TRACE = json.loads((HERE / "reference_landmarks.json").read_text())
WIDTH, HEIGHT, SUPERSAMPLE = 4096, 1024, 2
SOURCE_WIDTH, SOURCE_HEIGHT = 572, 248
SCALE = CONFIG["source_units_per_pixel"]
EXTRA = CONFIG["usable_veil_width"] - 388 * SCALE
BOTTOM = (217 - 211) * SCALE + CONFIG["lowest_point_height"]
TOP = (217 - 64) * SCALE + CONFIG["lowest_point_height"]
RECT = (-7.0, BOTTOM, 14.0, TOP - BOTTOM)


def sample(commands):
    points, previous, cursor = [], None, 0
    while cursor < len(commands):
        command = commands[cursor]
        cursor += 1
        if command == "Z":
            continue
        count = {"M": 2, "L": 2, "C": 6, "Q": 4}[command]
        values = commands[cursor:cursor + count]
        cursor += count
        controls = [(values[i] * SOURCE_WIDTH, values[i + 1] * SOURCE_HEIGHT)
                    for i in range(0, count, 2)]
        if command in ("M", "L"):
            previous = controls[0]
            points.append(previous)
            continue
        first = previous
        # Dense sampling is independent of mesh tessellation/LOD.
        for index in range(1, 49):
            t, u = index / 48, 1 - index / 48
            if command == "Q":
                points.append(tuple(first[k] * u*u + controls[0][k] * 2*u*t
                                    + controls[1][k] * t*t for k in (0, 1)))
            else:
                points.append(tuple(first[k] * u**3 + controls[0][k] * 3*u*u*t
                                    + controls[1][k] * 3*u*t*t + controls[2][k] * t**3
                                    for k in (0, 1)))
        previous = controls[-1]
    return points


def world(point, zone, mirrored=False):
    x, y = point
    if mirrored:
        x = SOURCE_WIDTH - x
    offset = 0
    if zone in ("span", "cloud"):
        offset = EXTRA / 2 * min(1, max(0, (abs(x - 286) - 36) / 122)) * (-1 if x < 286 else 1)
    elif zone == "veil":
        offset = EXTRA / 2 * min(1, abs(x - 286) / 138) * (-1 if x < 286 else 1)
    # 'center' intentionally has no wide-span deformation.
    return ((x - 286) * SCALE + offset, (217 - y) * SCALE + CONFIG["lowest_point_height"])


def pixel(point):
    x, z = point
    return ((x - RECT[0]) / RECT[2] * WIDTH * SUPERSAMPLE,
            (1 - (z - RECT[1]) / RECT[3]) * HEIGHT * SUPERSAMPLE)


def main():
    ASSET.mkdir(parents=True, exist_ok=True)
    EVIDENCE.mkdir(parents=True, exist_ok=True)
    size = WIDTH * SUPERSAMPLE, HEIGHT * SUPERSAMPLE
    layers = {name: Image.new("L", size, 0) for name in ("artwork", "border", "dividers", "coverage")}
    names = []
    for entry in TRACE["paths"]:
        role, name = entry["role"], entry["name"]
        if role not in ("graphic", "divider", "veil"):
            continue
        channel = ("coverage" if role == "veil" else "dividers" if role == "divider"
                   else "border" if name == "VeilBorder" else "artwork")
        draw = ImageDraw.Draw(layers[channel])
        for mirrored in ([False, True] if entry["mirror"] else [False]):
            points = [pixel(world(point, entry["zone"], mirrored)) for point in sample(entry["commands"])]
            if entry["closed"]:
                draw.polygon(points, fill=255)
            else:
                # Width expressed in source world units, never widened with the span.
                width = max(1, round(entry["stroke_width_normalized"] * SOURCE_WIDTH * SCALE
                                     * WIDTH / RECT[2] * SUPERSAMPLE))
                draw.line(points, fill=255, width=width, joint="curve")
                r = width / 2
                for x, y in (points[0], points[-1]):
                    draw.ellipse((x-r, y-r, x+r, y+r), fill=255)
            names.append(name + ("_mirrored" if mirrored else ""))
    layers = {key: value.resize((WIDTH, HEIGHT), Image.Resampling.LANCZOS)
              for key, value in layers.items()}
    for key in ("artwork", "border", "dividers"):
        layers[key] = ImageChops.multiply(layers[key], layers["coverage"])
    packed = Image.merge("RGBA", [layers[key] for key in ("artwork", "border", "dividers", "coverage")])
    destination = ASSET / "JadeScreenVeilMask.png"
    packed.save(destination, optimize=True)
    # Contact previews are separate artifacts, never source textures.
    for name, value in layers.items():
        value.save(EVIDENCE / ("veil-mask-" + name + ".png"), optimize=True)
    preview_width = 1800
    preview_height = round(preview_width * RECT[3] / RECT[2])
    preview = Image.new("RGBA", (preview_width, preview_height), (29, 39, 51, 255))
    for name, color, strength in (("coverage", (126, 142, 155), .075), ("dividers", (30, 22, 23), .38),
                                  ("artwork", (222, 226, 220), .56), ("border", (230, 226, 207), .64)):
        alpha = layers[name].resize(preview.size, Image.Resampling.LANCZOS).point(lambda x: round(x * strength))
        layer = Image.new("RGBA", preview.size, color + (255,))
        layer.putalpha(alpha)
        preview = Image.alpha_composite(preview, layer)
    preview.convert("RGB").save(EVIDENCE / "veil-graphic-preview.png")
    manifest = {
        "stage": "Step 3 veil graphic/material proof; final paint and animation pending",
        "texture": str(destination.relative_to(ROOT)).replace("\\", "/"),
        "size": [WIDTH, HEIGHT], "numeric_data": True, "sRGB": False,
        "channels": {"R": "retained flowing emblem + mirrored cloud artwork",
                     "G": "curved outer/lower border", "B": "three dark panel dividers",
                     "A": "veil coverage, including curved lower corners"},
        "uv0": {"U": "(source Blender x + 7) / 14", "V": "(source Blender z - bottom) / height",
                "source_world_rect_xywh": list(RECT), "V_increases": "up",
                "png_row0": "top (Unity importer handles image row convention)",
                "aspect_note": "4096x1024 non-square texel density; UV/world rectangle restores artwork proportions"},
        "paths": names, "trace_sha256": hashlib.sha256((HERE / "reference_landmarks.json").read_bytes()).hexdigest(),
        "mask_sha256": hashlib.sha256(destination.read_bytes()).hexdigest(),
        "import": {"wrap": "Clamp", "filter": "Trilinear", "mipmaps": True,
                   "alphaIsTransparency": False, "maxTextureSize": 4096,
                   "compression": "Uncompressed for proof; evaluate compressed platform variants later"},
        "limitations": ["Retained emblem is a manual trace approximation from low-resolution references.",
                        "No background, screenshot pixels, HUD, watermark or baked scene illumination.",
                        "No final opaque UV/bakes/paint, animation or runtime timing authored here."]
    }
    (ASSET / "JadeScreenVeilMask.channels.json").write_text(json.dumps(manifest, indent=2) + "\n")
    (EVIDENCE / "veil-mask-manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
    print(json.dumps({"texture": manifest["texture"], "size": manifest["size"], "uv0": manifest["uv0"],
                      "sha256": manifest["mask_sha256"]}, indent=2))


if __name__ == "__main__":
    main()
