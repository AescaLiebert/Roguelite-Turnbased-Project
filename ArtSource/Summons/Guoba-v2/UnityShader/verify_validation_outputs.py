"""Check real Unity shader reports and GPU palette readback after both batches."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path

from PIL import Image, ImageChops


def verify(artifacts: Path) -> dict:
    source = Path(__file__).resolve().parent
    manifest = json.loads((artifacts / "isolated_validation_manifest.json").read_text())
    compile_report = json.loads((artifacts / "compile_validation.json").read_text())
    proof = json.loads((artifacts / "visual_proof.json").read_text())
    isolated = Path(manifest["isolated_project"])
    checks = {}
    checks["compile_status_pass"] = compile_report["status"] == "PASS"
    checks["all_shaders_supported_without_messages"] = all(
        item["supported"] and not item["hasError"] and not item["messages"]
        for item in compile_report["shaders"]
    )
    checks["pass_counts"] = [item["passCount"] for item in compile_report["shaders"]] == [4, 1]
    checks["linear_color_space"] = compile_report["colorSpace"] == "Linear"
    checks["source_matches_compiled_private_copy"] = all(
        hashlib.sha256((source / name).read_bytes()).hexdigest() == expected
        == hashlib.sha256((isolated / "Assets/GuobaShader" / name).read_bytes()).hexdigest()
        for name, expected in manifest["shader_source_sha256"].items()
    )
    checks["gpu_render_completed"] = proof["status"] in ("RENDERED_REQUIRES_VISUAL_REVIEW", "PASS") and not proof["exception"]
    centers = (250, 616, 983, 1349)
    palette = ((.965,.738,.365),(.995,.978,.905),(.326,.239,.141),(.962,.283,.271))
    expected_rgb = [tuple(round(v * 255) for v in color) for color in palette]
    base = Image.open(artifacts / "urp_swatches_unlit_base.png").convert("RGB")
    front = Image.open(artifacts / "urp_swatches_front.png").convert("RGB")
    base_samples = [base.getpixel((x, 300)) for x in centers]
    front_samples = [front.getpixel((x, 300)) for x in centers]
    checks["srgb_base_roundtrip_within_one_8bit_step"] = all(
        abs(a-b) <= 1 for actual, expected in zip(base_samples, expected_rgb) for a, b in zip(actual, expected)
    )
    checks["front_light_reaches_authored_lit_palette"] = all(
        abs(a-b) <= 1 for actual, expected in zip(front_samples, expected_rgb) for a, b in zip(actual, expected)
    )
    left = Image.open(artifacts / "urp_swatches_left.png").convert("RGB")
    right = Image.open(artifacts / "urp_swatches_right.png").convert("RGB")
    checks["moving_light_changes_each_swatch"] = all(
        ImageChops.difference(left.crop((x-150,150,x+150,450)), right.crop((x-150,150,x+150,450))).getbbox() is not None
        for x in centers
    )
    report = {
        "status": "PASS" if all(checks.values()) else "FAIL",
        "checks": checks,
        "expected_srgb_8bit": expected_rgb,
        "base_samples_srgb_8bit": base_samples,
        "front_lit_samples_srgb_8bit": front_samples,
        "shader_source_sha256": manifest["shader_source_sha256"],
        "images_sha256": {name: hashlib.sha256((artifacts / name).read_bytes()).hexdigest() for name in proof["images"]},
        "scope": "Desktop D3D11 compilation, real-URP GPU readback and source provenance. No exported character, gameplay integration, timing, animation or cross-engine visual parity claim.",
    }
    (artifacts / "shader_delivery_qa.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("artifacts", type=Path)
    args = parser.parse_args()
    result = verify(args.artifacts)
    print(json.dumps(result, indent=2))
    raise SystemExit(0 if result["status"] == "PASS" else 1)
