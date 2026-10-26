"""Compose stages 05-06 review boards from verified current-generation assets.

This does not render or alter Guoba. Missing full-generation renders are errors;
the composer never substitutes another stage or an earlier render generation.
"""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont, ImageOps

SOURCE = Path(__file__).resolve().parents[1]
PROJECT = SOURCE.parents[2]
DEFAULT = PROJECT / "Artifacts/Summons/Guoba-v2/Stage05-06"
BG, PANEL, TEXT, MUTED, GOLD, CYAN = "#101b2a", "#1b2b40", "#edf2f8", "#b7c7da", "#f7c764", "#83d7ea"


def sha256(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def font(size, bold=False):
    return ImageFont.truetype("C:/Windows/Fonts/" + ("segoeuib.ttf" if bold else "segoeui.ttf"), size)


def line(board, text, x, y, size=26, color=TEXT, bold=False):
    ImageDraw.Draw(board).text((x, y), text, fill=color, font=font(size, bold))


def header(board, title, subtitle):
    line(board, "GUOBA  /  STAGES 05-06  /  UV PAINT AND FINAL SHADER", 60, 28, 24, GOLD, True)
    line(board, title, 56, 74, 56, TEXT, True)
    line(board, subtitle, 60, 151, 26, MUTED)


def footer(board, first, second=""):
    y = board.height - (122 if second else 82)
    ImageDraw.Draw(board).line((60, y, board.width - 60, y), fill="#34465e", width=2)
    line(board, first, 60, y + 16, 23, MUTED)
    if second:
        line(board, second, 60, y + 52, 23, MUTED)


def fit(board, source, box, pad=25, crop_alpha=True):
    x, y, width, height = box
    ImageDraw.Draw(board).rounded_rectangle((x, y, x + width, y + height), radius=18, fill=PANEL)
    image = source.copy() if isinstance(source, Image.Image) else Image.open(source)
    image = image.convert("RGBA")
    if crop_alpha:
        bounds = image.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
        if bounds:
            image = image.crop(bounds)
    image = ImageOps.contain(image, (width - 2 * pad, height - 2 * pad), Image.Resampling.LANCZOS)
    board.paste(image, (x + (width - image.width) // 2, y + (height - image.height) // 2), image)


def uv_overlay(path, layout_path):
    """Draw the saved cage UVs over the actual colour atlas; no invented UVs."""
    image = Image.open(path).convert("RGBA")
    image.thumbnail((1400, 1400), Image.Resampling.LANCZOS)
    overlay = Image.new("RGBA", image.size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    width, height = image.size
    layout = json.loads(layout_path.read_text(encoding="utf-8"))
    count = 0
    for item in layout:
        for a, b in item["edges"]:
            draw.line((a[0] * width, (1 - a[1]) * height, b[0] * width, (1 - b[1]) * height), fill=(220, 242, 255, 128), width=1)
            count += 1
    if count == 0:
        raise ValueError("Saved UV layout has no edges")
    return Image.alpha_composite(image, overlay)


def validate(folder, names):
    report = json.loads((folder / "textured_validation.json").read_text(encoding="utf-8"))
    manifest = json.loads((folder / "render_manifest.json").read_text(encoding="utf-8"))
    generation = report["provenance"]["generation_sha256"]
    if manifest["provenance"]["generation_sha256"] != generation:
        raise ValueError("Render manifest and saved textured validation have different generations")
    for name in names:
        if not (folder / "Renders" / name).is_file():
            raise FileNotFoundError("Full render is missing: " + name)
        if manifest["renders"].get(name, {}).get("generation_sha256") != generation:
            raise ValueError("Stale or missing render provenance: " + name)
    for relative, expected in report["provenance"]["files"].items():
        if sha256(SOURCE / relative) != expected:
            raise ValueError("Source changed since these renders were built: " + relative)
    for name in ("BaseColor", "ShadowColor", "ControlMap"):
        actual_path = Path(report["maps"][name]["path"])
        expected = report["paint"]["texture_sha256"][name]
        if sha256(actual_path) != expected:
            raise ValueError("Paint atlas changed since this generation: " + name)
    return report, manifest


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--artifacts", type=Path, default=DEFAULT)
    opt = parser.parse_args()
    folder, renders = opt.artifacts, opt.artifacts / "Renders"
    names = ["neutral_base.png", "seated_base.png", "neutral_uv_checker.png", "seated_front_textured.png", "seated_three_quarter_textured.png",
             "seated_face_textured.png", "seated_light_-65.png", "seated_light_+0.png", "seated_light_+65.png"]
    report, render_manifest = validate(folder, names)
    uv_path = folder / "uv_layout.json"
    if not uv_path.is_file():
        raise FileNotFoundError("Cannot compose actual UV overlay without " + str(uv_path))
    paths = {name: Path(report["maps"][name]["path"]) for name in ("BaseColor", "ShadowColor", "ControlMap")}
    resolution = report["paint"]["resolution"]
    padding = report["paint"]["padding_pixels"]
    board = Image.new("RGB", (2800, 2500), BG)
    header(board, "Unique UV atlas and authored paint", f"{resolution:,} x {resolution:,} maps; {padding}-pixel edge padding. Neutral bind-pose paint is shared by both poses.")
    for i, (name, label) in enumerate((("BaseColor", "BASECOLOR  /  ACTUAL UV CAGE OVERLAY"), ("ShadowColor", "SHADOWCOLOR  /  sRGB SHADOW PALETTE"), ("ControlMap", "CONTROLMAP  /  LINEAR RGB"))):
        x = 60 + i * 930
        line(board, label, x, 230, 27, GOLD if i < 2 else CYAN, True)
        # Control alpha stores an outline weight, not transparency. Strip it
        # explicitly so the RGB diagnostic also shows the zero-outline eyes.
        source = uv_overlay(paths[name], uv_path) if name == "BaseColor" else Image.open(paths[name]).convert("RGB")
        fit(board, source, (x, 285, 900, 830), crop_alpha=False)
    line(board, "Control R: occlusion (1 = open)    G: rim weight    B: specular weight    A: outline weight; alpha is not shown here.", 60, 1146, 25, MUTED)
    line(board, "SURFACE PLACEMENT AND UV CHECKER", 60, 1230, 32, CYAN, True)
    panels = [("NEUTRAL  /  UNLIT BASECOLOR", renders / "neutral_base.png"),
              ("SEATED  /  UNLIT BASECOLOR", renders / "seated_base.png"),
              ("NEUTRAL  /  UV CHECKER", renders / "neutral_uv_checker.png")]
    for i, (label, source) in enumerate(panels):
        x = 60 + i * 930
        line(board, label, x, 1300, 27, GOLD if i < 2 else CYAN, True)
        fit(board, source, (x, 1355, 900, 940))
    footer(board, "Face policy: closed cream muzzle, small coral nose, no visible mouth, mouth line or cavity.",
           "Back spiral, belly knot, shoulder marks and cuff curls use the supplied fanart; they remain provisional.")
    paint_path = folder / "05_uv_and_paint_review.png"
    board.save(paint_path)

    board = Image.new("RGB", (2800, 2430), BG)
    header(board, "Final UV driven soft cel shader", "EEVEE: independent painted lit/shadow palettes, gentle terminator, restrained rim and no glossy fur.")
    for i, (label, name) in enumerate((("FRONT", "seated_front_textured.png"), ("THREE-QUARTER", "seated_three_quarter_textured.png"), ("FACE  /  CLOSED MUZZLE", "seated_face_textured.png"))):
        x = 60 + i * 930
        line(board, label, x, 240, 29, GOLD, True)
        fit(board, renders / name, (x, 298, 900, 925))
    line(board, "ROTATING WHITE KEY LIGHT  /  SAME PAINT AND SHADER", 60, 1280, 32, CYAN, True)
    line(board, "Only the key direction changes. Standard view transform, fixed exposure 0, gamma 1.", 60, 1335, 26, MUTED)
    for i, degrees in enumerate((-65, 0, 65)):
        x = 60 + i * 930
        line(board, f"KEY {degrees:+d} DEGREES", x, 1400, 27, CYAN, True)
        fit(board, renders / f"seated_light_{degrees:+d}.png", (x, 1450, 900, 715))
    counts = "   |   ".join(f"{item['scene'].replace('GuobaV2_', '').replace('_Textured', '').replace('_', ' ')}: {item['evaluated_triangles']:,} tris" for item in report["scenes"])
    line(board, counts, 60, 2210, 25, MUTED)
    footer(board, "Closed cream muzzle; no visible mouth. Back and shoulder motifs remain provisional fanart interpretations.",
           "Unity URP shader source is supplied separately. These images show Blender EEVEE; rigging, animation and model export follow.")
    shader_path = folder / "06_final_shader_review.png"
    board.save(shader_path)
    inputs = {str(renders / name): sha256(renders / name) for name in names}
    inputs.update({str(path): sha256(path) for path in paths.values()})
    inputs[str(uv_path)] = sha256(uv_path)
    result = {"generation_sha256": report["provenance"]["generation_sha256"], "inputs_sha256": inputs,
              "boards": [{"path": str(path), "sha256": sha256(path)} for path in (paint_path, shader_path)],
              "source_generation_verified": True, "texture_hashes_verified": True,
              "render_generations_verified": True, "face_policy": report["face_policy"],
              "provisional_motifs": report["paint"]["provisional_motifs"]}
    (folder / "review_board_manifest.json").write_text(json.dumps(result, indent=2), encoding="utf-8")
    print(json.dumps(result, indent=2), flush=True)


if __name__ == "__main__":
    main()
