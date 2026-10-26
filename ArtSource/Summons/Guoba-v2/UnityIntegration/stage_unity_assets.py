"""Stage only generated non-script GuobaV2 art assets into the live project.

The Editor test runs in OS Temp. No refresh, scene open, play-mode toggle or
ProjectSettings write is performed on the live project.
"""
from __future__ import annotations
import argparse
import hashlib
import json
import os
import re
import shutil
import tempfile
from pathlib import Path

ALLOWED = {".meta", ".fbx", ".shader", ".hlsl", ".png", ".mat", ".anim", ".controller", ".prefab", ".unity"}
RELATIVE = Path("Assets/Project/Art/Summons/GuobaV2")


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def stage(project: Path, isolated: Path, artifacts: Path) -> dict:
    project, isolated = project.resolve(), isolated.resolve()
    if isolated.parent != Path(tempfile.gettempdir()).resolve() or not isolated.name.startswith("CodexGuobaRigValidation_"):
        raise RuntimeError("Source must be the private Guoba rig validation project")
    source, target = isolated / RELATIVE, project / RELATIVE
    validation = json.loads((artifacts / "unity_import_validation.json").read_text(encoding="utf-8-sig"))
    if validation["status"] != "PASS_REQUIRES_VISUAL_REVIEW":
        raise RuntimeError("Private Unity rig import has not passed")
    delivery = json.loads((artifacts / "unity_delivery_validation.json").read_text(encoding="utf-8"))
    if delivery['status'] != 'PASS' or not delivery['checks']['visual_review_recorded']:
        raise RuntimeError("Final source/content and visual review checks have not passed")
    files = [file for file in source.rglob("*") if file.is_file()]
    if not files or any(file.suffix.lower() not in ALLOWED for file in files):
        raise RuntimeError("Empty output or unexpected/script asset in staging tree")
    hashes = {str(file.relative_to(source)).replace("\\", "/"): sha(file) for file in files}
    manifest_path = artifacts / "staged_asset_manifest.json"
    if target.exists():
        # A repeat is safe only if our previous delivery is byte-identical. Never
        # overwrite a user's edits in an already-generated asset directory.
        if not manifest_path.exists():
            raise RuntimeError("Target already exists without an owned delivery manifest")
        previous = json.loads(manifest_path.read_text(encoding="utf-8"))
        old = previous["asset_sha256"]
        actual = {str(f.relative_to(target)).replace("\\", "/"): sha(f) for f in target.rglob("*") if f.is_file()}
        if actual != old:
            raise RuntimeError("Staged target has changed since delivery; preserve user edits")
        for relative in hashes:
            (target / relative).parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source / relative, target / relative)
        for relative in set(old) - set(hashes):
            # Only a verified, unchanged generated file can be removed.
            (target / relative).unlink()
    else:
        staging = project / "ArtSource/Summons/Guoba-v2/UnityIntegration/GeneratedAssetStaging"
        if staging.exists():
            raise RuntimeError("Unexpected prior staging directory; inspect it before reuse")
        shutil.copytree(source, staging)
        parent_meta = source.with_suffix(".meta")
        if not parent_meta.exists():
            raise RuntimeError("Root folder metadata is missing")
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(parent_meta, target.with_suffix(".meta"))
        os.replace(staging, target)
    # Check every serialized, non-built-in GUID against the delivered .meta files.
    guids = set()
    for file in target.rglob("*.meta"):
        match = re.search(r"^guid: ([0-9a-f]{32})$", file.read_text(encoding="utf-8-sig"), re.M)
        if match:
            guids.add(match.group(1))
    unknown = set()
    for extension in ("*.mat", "*.anim", "*.controller", "*.prefab", "*.unity"):
        for file in target.rglob(extension):
            for value in re.findall(r"guid: ([0-9a-f]{32})", file.read_text(encoding="utf-8-sig")):
                if value not in guids and not value.startswith("0000000000000000"):
                    unknown.add(value)
    package_references = {}
    if unknown:
        for file in (project / "Library/PackageCache").rglob("*.meta"):
            text = file.read_text(encoding="utf-8-sig")
            for value in tuple(unknown):
                if "guid: " + value in text:
                    package_references[value] = str(file.relative_to(project)).replace("\\", "/")
                    unknown.remove(value)
            if not unknown:
                break
    if unknown:
        raise RuntimeError(f"Unresolved external asset GUIDs in staged art: {sorted(unknown)}")
    report = {"status": "PASS", "target": str(target), "isolated_project": str(isolated), "asset_sha256": hashes,
              "file_count": len(hashes), "script_count": 0, "unresolved_external_guids": [],
              "verified_existing_package_references": package_references,
              "main_editor_commands": [], "main_project_settings_modified": False,
              "legacy_asset_replaced": False, "gameplay_scene_modified": False}
    manifest_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--isolated", required=True, type=Path)
    parser.add_argument("--artifacts", required=True, type=Path)
    args = parser.parse_args()
    result = stage(args.project,args.isolated,args.artifacts)
    print(json.dumps({key: value for key,value in result.items() if key != "asset_sha256"},indent=2))
