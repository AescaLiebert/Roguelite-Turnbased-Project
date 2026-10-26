"""Assemble reviewed stage 3-4 plates without modifying model or source images."""
from __future__ import annotations
import argparse
import hashlib
import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps

SOURCE = Path(__file__).resolve().parents[1]
PROJECT = SOURCE.parents[2]
DEFAULT = PROJECT / "Artifacts/Summons/Guoba-v2/Stage03-04"
BG, PANEL, TEXT, MUTED, GOLD, CYAN = "#101b2a", "#1b2b40", "#edf2f8", "#b7c7da", "#f7c764", "#83d7ea"


def font(size, bold=False):
    return ImageFont.truetype("C:/Windows/Fonts/" + ("segoeuib.ttf" if bold else "segoeui.ttf"), size)


def line(board, text, x, y, size=26, color=TEXT, bold=False):
    ImageDraw.Draw(board).text((x, y), text, fill=color, font=font(size, bold))


def header(board, title, subtitle):
    line(board, "GUOBA  /  STAGES 03-04  /  SHADING AND FORM", 60, 28, 24, GOLD, True)
    line(board, title, 56, 74, 56, TEXT, True)
    line(board, subtitle, 60, 151, 26, MUTED)


def footer(board, text):
    y = board.height - 72
    ImageDraw.Draw(board).line((60, y, board.width - 60, y), fill="#34465e", width=2)
    line(board, text, 60, y + 16, 22, MUTED)


def fit(board, path, box, pad=28):
    x, y, width, height = box
    ImageDraw.Draw(board).rounded_rectangle((x, y, x + width, y + height), radius=18, fill=PANEL)
    image = Image.open(path).convert("RGBA")
    bounds = image.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
    if bounds:
        image = image.crop(bounds)
    image = ImageOps.contain(image, (width - pad * 2, height - pad * 2), Image.Resampling.LANCZOS)
    board.paste(image, (x + (width - image.width) // 2, y + (height - image.height) // 2), image)


def validate(folder, names):
    report = json.loads((folder / "refined_validation.json").read_text())
    manifest = json.loads((folder / "render_manifest.json").read_text())
    generation = report["provenance"]["generation_sha256"]
    for name in names:
        if not (folder / "Renders" / name).is_file():
            raise FileNotFoundError(name)
        if manifest["renders"].get(name, {}).get("generation_sha256") != generation:
            raise ValueError("Stale or missing render provenance: " + name)
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--artifacts", type=Path, default=DEFAULT)
    opt = parser.parse_args()
    folder, renders = opt.artifacts, opt.artifacts / "Renders"
    names = ["seated_front_preview.png", "seated_three_quarter_preview.png", "seated_unlit_palette.png",
             "seated_light_-65.png", "seated_light_+0.png", "seated_light_+65.png", "neutral_topology.png",
             "seated_topology.png", "neutral_clay_refined.png", "seated_clay_refined.png", "blockout_early_shader_proof.png"]
    report = validate(folder, names)
    baseline_folder = PROJECT / "Artifacts/Summons/Guoba-v2/Stage01-02"
    baseline_name = "seated_three_quarter_clay.png"
    baseline_report = json.loads((baseline_folder / "blockout_validation.json").read_text())
    baseline_manifest = json.loads((baseline_folder / "render_manifest.json").read_text())
    if baseline_manifest.get(baseline_name, {}).get("config_sha256") != baseline_report["config_sha256"]:
        raise ValueError("Preserved clay baseline has mismatched generation metadata")
    baseline_path = baseline_folder / "Renders" / baseline_name
    baseline_sha = hashlib.sha256(baseline_path.read_bytes()).hexdigest()
    counts = {item["scene"]: item["evaluated_triangles"] for item in report["scenes"]}
    board = Image.new("RGB", (2800, 2260), BG)
    header(board, "Early toon preview", "Soft lit colors, saturated chromatic shadows, and procedural placement guides for visual review.")
    line(board, "FRONT", 60, 240, 29, GOLD, True)
    line(board, "THREE-QUARTER", 990, 240, 29, GOLD, True)
    line(board, "UNLIT PALETTE DIAGNOSTIC", 1920, 240, 29, CYAN, True)
    for i, name in enumerate(names[:3]):
        fit(board, renders / name, (60 + i * 930, 298, 900, 925))
    line(board, "ROTATING KEY LIGHT", 60, 1280, 32, CYAN, True)
    line(board, "The same shader and palette remain active; only the key light direction changes.", 60, 1335, 26, MUTED)
    for i, degrees in enumerate((-65, 0, 65)):
        x = 60 + i * 930
        line(board, f"KEY {degrees:+d} DEGREES", x, 1400, 27, CYAN, True)
        fit(board, renders / f"seated_light_{degrees:+d}.png", (x, 1450, 900, 660))
    footer(board, "Stage 3 proof: no painted texture maps or final engine shader. Unity shader parity and final grading belong to later stages.")
    board.save(folder / "03_early_toon_preview.png")

    board = Image.new("RGB", (2800, 2240), BG)
    header(board, "Broad forms and connected cages", "Connected shoulder/hip bridges, round ears and a closed muzzle replace disconnected construction volumes.")
    panels = [("NEUTRAL REFINED CLAY", "neutral_clay_refined.png"), ("SEATED REFINED CLAY", "seated_clay_refined.png"),
              ("NEUTRAL ACTUAL CONTROL CAGE", "neutral_topology.png"), ("SEATED ACTUAL CONTROL CAGE", "seated_topology.png")]
    for i, (title, name) in enumerate(panels):
        x = 60 + (i % 2) * 1370
        y = 252 + (i // 2) * 912
        line(board, title, x, y, 29, GOLD if i < 2 else CYAN, True)
        fit(board, renders / name, (x, y + 58, 1310, 795))
    count_text = "  |  ".join(f"{scene.replace('GuobaV2_', '').replace('_', ' ')}: {number:,} tris" for scene, number in counts.items())
    line(board, count_text, 60, 2102, 24, MUTED)
    footer(board, "Stage 4: editable control cages and separate Multires master. UVs, painted textures, weighting and animation are subsequent work.")
    board.save(folder / "04_form_and_topology_review.png")

    board = Image.new("RGB", (2800, 1650), BG)
    header(board, "Approved blockout to refined preview", "Step 3 is also demonstrated on the preserved blockout; topology refinement is a separate operation.")
    panels = [("APPROVED CLAY BLOCKOUT", baseline_path),
              ("STEP 3: BLOCKOUT WITH PREVIEW COLORS", renders / "blockout_early_shader_proof.png"),
              ("STEP 4: CONNECTED REFINED MODEL", renders / "seated_three_quarter_preview.png")]
    for i, (title, path) in enumerate(panels):
        x = 60 + i * 930
        line(board, title, x, 252, 26, GOLD if i == 0 else CYAN, True)
        fit(board, path, (x, 312, 900, 1190))
    footer(board, "Images are framed for shape review. Color guides are editable procedural masks; the original stage 1-2 model remains preserved.")
    board.save(folder / "03_04_progression.png")
    board_manifest = {"refined_generation_sha256": report["provenance"]["generation_sha256"],
                      "baseline": {"path": str(baseline_path), "sha256": baseline_sha, "config_sha256": baseline_report["config_sha256"]}}
    (folder / "review_board_manifest.json").write_text(json.dumps(board_manifest, indent=2), encoding="utf-8")
    print(json.dumps({"generation_sha256": report["provenance"]["generation_sha256"], "boards": [str(folder / name) for name in
                      ("03_early_toon_preview.png", "04_form_and_topology_review.png", "03_04_progression.png")]}, indent=2))


if __name__ == "__main__":
    main()
