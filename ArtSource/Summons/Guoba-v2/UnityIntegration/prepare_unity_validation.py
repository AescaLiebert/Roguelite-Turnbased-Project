"""Prepare offline Unity rig validation without touching the open editor."""
from __future__ import annotations
import argparse
import hashlib
import json
import shutil
import tempfile
from pathlib import Path


def main(project: Path, artifacts: Path, reuse: Path | None = None) -> dict:
    project = project.resolve()
    source = project / "ArtSource/Summons/Guoba-v2"
    cache = {}
    for file in (project / "Library/PackageCache").glob("*/package.json"):
        data = json.loads(file.read_text(encoding="utf-8-sig"))
        cache[data["name"]] = (file.parent, data)
    dependencies = {}
    pending = ["com.unity.render-pipelines.universal", "com.unity.modules.animation", "com.unity.modules.particlesystem", "com.unity.modules.imageconversion"]
    while pending:
        name = pending.pop()
        if name in dependencies:
            continue
        if name.startswith("com.unity.modules."):
            dependencies[name] = "1.0.0"
            continue
        if name not in cache:
            raise RuntimeError(f"Local package missing: {name}")
        folder, data = cache[name]
        dependencies[name] = "file:" + folder.as_posix()
        pending.extend(data.get("dependencies", {}))
    isolated = reuse.resolve() if reuse else Path(tempfile.mkdtemp(prefix="CodexGuobaRigValidation_"))
    if isolated.parent != Path(tempfile.gettempdir()).resolve() or not isolated.name.startswith("CodexGuobaRigValidation_"):
        raise RuntimeError("Private project must be directly inside OS Temp")
    for relative in ("Packages", "ProjectSettings", "Assets/Editor"):
        (isolated / relative).mkdir(parents=True, exist_ok=True)
    (isolated / "Packages/manifest.json").write_text(json.dumps({"dependencies": dependencies}, indent=2), encoding="utf-8")
    shutil.copy2(project / "ProjectSettings/ProjectVersion.txt", isolated / "ProjectSettings/ProjectVersion.txt")
    shutil.copy2(source / "UnityIntegration/GuobaV2Import.cs", isolated / "Assets/Editor/GuobaV2Import.cs")
    # Linear color space for authored sRGB endpoints, configured only in private project.
    settings = """%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!129 &1
PlayerSettings:
  m_ObjectHideFlags: 0
  serializedVersion: 28
  colorSpace: 1
  m_ActiveColorSpace: 1
  companyName: CodexLocalReview
  productName: GuobaRigValidation
"""
    (isolated / "ProjectSettings/ProjectSettings.asset").write_text(settings, encoding="utf-8")
    artifacts.mkdir(parents=True, exist_ok=True)
    files = list((source / "UnityIntegration").glob("*.cs")) + list((source / "UnityIntegration").glob("*.shader"))
    model = source / "Export/GuobaV2.fbx"
    if model.exists():
        files.append(model)
    report = {"isolated_project": str(isolated), "source_project": str(project), "source_sha256": {str(f.relative_to(source)): hashlib.sha256(f.read_bytes()).hexdigest() for f in files}, "offline_package_paths": dependencies, "main_editor_mutated": False}
    (artifacts / "isolated_unity_manifest.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--artifacts", required=True, type=Path)
    parser.add_argument("--reuse", type=Path)
    args = parser.parse_args()
    print(json.dumps(main(args.project,args.artifacts,args.reuse),indent=2))
