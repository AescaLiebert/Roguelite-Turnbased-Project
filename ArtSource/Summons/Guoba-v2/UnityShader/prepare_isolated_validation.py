"""Build a private validation project from existing local package-cache paths.

This does not edit the source project's Assets, Packages or ProjectSettings.
Run this helper with the source project root as --project. It emits only paths.
Launch the returned Unity project with the installed editor in hidden batch mode.
No registry package is requested: every non-engine dependency must exist locally.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import shutil
import tempfile
from pathlib import Path


def prepare(project: Path, artifacts: Path, reuse: Path | None = None) -> dict:
    source = Path(__file__).resolve().parent
    cache = project / "Library/PackageCache"
    packages = {}
    for package_json in cache.glob("*/package.json"):
        data = json.loads(package_json.read_text(encoding="utf-8-sig"))
        packages[data["name"]] = (package_json.parent.resolve(), data)
    dependencies = {}
    pending = ["com.unity.render-pipelines.universal"]
    while pending:
        name = pending.pop()
        if name in dependencies:
            continue
        if name.startswith("com.unity.modules."):
            dependencies[name] = "1.0.0"
            continue
        if name not in packages:
            raise RuntimeError(f"Missing local dependency {name}; no network install attempted")
        folder, data = packages[name]
        dependencies[name] = "file:" + folder.as_posix()
        pending.extend(data.get("dependencies", {}))
    if reuse is not None:
        isolated = reuse.resolve()
        temp_root = Path(tempfile.gettempdir()).resolve()
        if isolated.parent != temp_root or not isolated.name.startswith("CodexGuobaShaderValidation_"):
            raise RuntimeError("Reuse target must be this helper's private project directly under OS Temp")
        if not isolated.is_dir():
            raise RuntimeError("Reuse project does not exist")
    else:
        isolated = Path(tempfile.mkdtemp(prefix="CodexGuobaShaderValidation_"))
    (isolated / "Packages").mkdir(exist_ok=True)
    (isolated / "ProjectSettings").mkdir(exist_ok=True)
    (isolated / "Assets/GuobaShader").mkdir(parents=True, exist_ok=True)
    (isolated / "Assets/Editor").mkdir(exist_ok=True)
    (isolated / "Packages/manifest.json").write_text(json.dumps({"dependencies": dependencies}, indent=2), encoding="utf-8")
    shutil.copy2(project / "ProjectSettings/ProjectVersion.txt", isolated / "ProjectSettings/ProjectVersion.txt")
    hashes = {}
    for pattern in ("*.shader", "*.hlsl"):
        for path in source.glob(pattern):
            shutil.copy2(path, isolated / "Assets/GuobaShader" / path.name)
            hashes[path.name] = hashlib.sha256(path.read_bytes()).hexdigest()
    for path in source.glob("*.cs"):
        shutil.copy2(path, isolated / "Assets/Editor" / path.name)
    artifacts.mkdir(parents=True, exist_ok=True)
    report = {
        "isolated_project": str(isolated),
        "source_project": str(project.resolve()),
        "shader_source_sha256": hashes,
        "package_paths": dependencies,
        "validation_report": str((artifacts / "compile_validation.json").resolve()),
        "editor_log": str((artifacts / "isolated_editor.log").resolve()),
        "network_package_install": False,
    }
    (artifacts / "isolated_validation_manifest.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", required=True, type=Path)
    parser.add_argument("--artifacts", required=True, type=Path)
    parser.add_argument("--reuse-isolated", type=Path, help="Reuse this helper's private Temp project after its editor exits")
    args = parser.parse_args()
    print(json.dumps(prepare(args.project, args.artifacts, args.reuse_isolated), indent=2))
