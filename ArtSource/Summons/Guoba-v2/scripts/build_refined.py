"""Guoba stages 3-4: early EEVEE palette proof and connected broad-form cages.

Run in an isolated Blender 5.1 process:
blender --background --factory-startup --python-exit-code 1 --python build_refined.py -- --render
"""
from __future__ import annotations

import argparse
import hashlib
import importlib.util
import json
import math
import os
import shutil
import sys
import uuid
from pathlib import Path

import bpy
from mathutils import Vector

SOURCE = Path(__file__).resolve().parents[1]
PROJECT = SOURCE.parents[2]
ARTIFACTS = PROJECT / "Artifacts/Summons/Guoba-v2/Stage03-04"


def module(name, filename):
    spec = importlib.util.spec_from_file_location(name, SOURCE / "scripts" / filename)
    result = importlib.util.module_from_spec(spec)
    sys.modules[name] = result
    spec.loader.exec_module(result)
    return result


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--render", action="store_true")
    parser.add_argument("--quick", action="store_true", help="Render seated front/three-quarter only")
    parser.add_argument("--output", type=Path, default=SOURCE / "guoba_refined.blend")
    parser.add_argument("--artifacts", type=Path, default=ARTIFACTS)
    parser.add_argument("--config", type=Path, default=SOURCE / "config/guoba_refined.json")
    parser.add_argument("--shader-config", type=Path, default=SOURCE / "config/guoba_preview_shader.json")
    return parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])


def fingerprint(paths):
    hashes = {str(path.relative_to(SOURCE)): hashlib.sha256(path.read_bytes()).hexdigest() for path in paths}
    return {"files": hashes, "generation_sha256": hashlib.sha256(json.dumps(hashes, sort_keys=True).encode()).hexdigest()}


def active_scene(entry):
    bpy.context.window.scene = entry["scene"]
    bpy.context.view_layer.update()


def exact_bounds(parts):
    graph = bpy.context.evaluated_depsgraph_get()
    low = [float("inf")] * 3
    high = [float("-inf")] * 3
    for obj in parts:
        ev = obj.evaluated_get(graph)
        mesh = ev.to_mesh()
        for vertex in mesh.vertices:
            point = ev.matrix_world @ vertex.co
            for axis in range(3):
                low[axis] = min(low[axis], point[axis])
                high[axis] = max(high[axis], point[axis])
        ev.to_mesh_clear()
    return {"min": low, "max": high}


def normalize_entries(entries, height):
    neutral = entries[0]
    active_scene(neutral)
    bounds = exact_bounds([o for o in neutral["parts"] if not o.hide_render])
    size = bounds["max"][2] - bounds["min"][2]
    scale_factor = height / size
    for entry in entries:
        entry["scale"] = float(entry.get("scale", 1.0)) * scale_factor
        entry["root"].scale *= scale_factor
        active_scene(entry)
        bounds = exact_bounds([o for o in entry["parts"] if not o.hide_render])
        entry["root"].location.z -= bounds["min"][2]
        for obj in entry["scene"].objects:
            if obj.name.startswith("Ground_Contact_Plan") and obj.parent == entry["root"]:
                obj.location.z = -entry["root"].location.z / entry["root"].scale.z
        active_scene(entry)


def configure_studio(entry, block_cfg, refined_cfg, base):
    active_scene(entry)
    base.studio(entry["scene"], entry["scale"], entry["pose"], block_cfg)
    scene = entry["scene"]
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = refined_cfg["render"]["samples"]
    scene.eevee.shadow_ray_count = refined_cfg["render"]["shadow_ray_count"]
    scene.eevee.use_raytracing = False
    scene.render.resolution_x = scene.render.resolution_y = refined_cfg["render"]["resolution"]
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    # A controlled dominant key permits a readable chromatic terminator.
    for obj in scene.objects:
        if obj.type == "LIGHT":
            if "Fill" in obj.name:
                obj.data.energy *= .22
            elif "Rim" in obj.name:
                obj.data.energy *= .16
    scene.world.node_tree.nodes["Background"].inputs["Strength"].default_value = .08
    entry["key_light"] = next(obj for obj in scene.objects if obj.type == "LIGHT" and "Key" in obj.name)
    camera_view(entry, "three_quarter", base)


def camera_view(entry, view, base):
    base.camera_view(entry, "front" if view == "face" else view)
    # Use actual height so seated refinements stay vertically centered.
    active_scene(entry)
    bbox = exact_bounds([obj for obj in entry["parts"] if not obj.hide_render])
    center_z = (bbox["min"][2] + bbox["max"][2]) * .5
    target = Vector((0, -.025 * entry["scale"], center_z))
    camera = entry["scene"].camera
    if view in ("front", "side", "back"):
        camera.location.z = center_z
    base.aim(camera, target)
    if view == "face":
        anchor = entry.get("anchors", {}).get("head")
        if isinstance(anchor, bpy.types.Object):
            target = anchor.matrix_world.translation
        elif "head_center" in entry.get("anchors", {}):
            target = entry["root"].matrix_world @ Vector(entry["anchors"]["head_center"])
        else:
            target.z = bbox["max"][2] - (bbox["max"][2] - bbox["min"][2]) * .25
        camera.location = target + Vector((.12, -4.0, .12)) * entry["scale"]
        camera.data.type = "ORTHO"
        camera.data.ortho_scale = 1.45 * entry["scale"]
        base.aim(camera, target)


def maximum_detail(parts):
    states = []
    for obj in parts:
        for mod in obj.modifiers:
            if mod.type in ("SUBSURF", "MULTIRES"):
                states.append((mod, mod.levels))
                mod.levels = max(mod.render_levels, getattr(mod, "sculpt_levels", 0))
    bpy.context.view_layer.update()
    return states


def restore_detail(states):
    for mod, level in states:
        mod.levels = level
    bpy.context.view_layer.update()


def triangle_report(entry, budget):
    active_scene(entry)
    states = maximum_detail(entry["parts"])
    graph = bpy.context.evaluated_depsgraph_get()
    rows = []
    for obj in entry["parts"]:
        if obj.hide_render:
            continue
        ev = obj.evaluated_get(graph)
        mesh = ev.to_mesh()
        mesh.calc_loop_triangles()
        rows.append({"name": obj.name, "cage_vertices": len(obj.data.vertices), "cage_faces": len(obj.data.polygons),
                     "cage_quads": sum(len(p.vertices) == 4 for p in obj.data.polygons),
                     "evaluated_triangles": len(mesh.loop_triangles), "vertex_groups": [g.name for g in obj.vertex_groups]})
        ev.to_mesh_clear()
    total = sum(item["evaluated_triangles"] for item in rows)
    if total > budget:
        raise ValueError(f"{entry['pose']} exceeds triangle budget: {total}")
    bbox = exact_bounds([obj for obj in entry["parts"] if not obj.hide_render])
    restore_detail(states)
    if abs(bbox["min"][2]) > 1e-5:
        raise ValueError("Ground mismatch for " + entry["pose"])
    return {"pose": entry["pose"], "scene": entry["scene"].name, "evaluated_triangles": total,
            "budget_triangles": budget, "evaluation_mode": "Maximum render/sculpt subdivision, including visible prop", "actual_bounds_m": bbox, "parts": rows, "topology": entry.get("topology", {}), "pass": True}


def sculpt_master(neutral, config, clay, base):
    """A separate low-cage Multires scene for broad sculpt corrections."""
    scene = bpy.data.scenes.new("GuobaV2_Sculpt_Master")
    col = bpy.data.collections.new("GuobaV2_Sculpt_Master_Geometry")
    scene.collection.children.link(col)
    bpy.context.window.scene = scene
    parts = []
    for original in neutral["parts"]:
        if original.hide_render:
            continue
        obj = original.copy()
        obj.data = original.data.copy()
        obj.parent = None
        obj.matrix_world = original.matrix_world.copy()
        obj.name = "SculptMaster_" + original.name
        col.objects.link(obj)
        obj.modifiers.clear()
        obj.data.materials.clear()
        obj.data.materials.append(clay)
        for p in obj.data.polygons:
            p.material_index = 0
        # Chili/nose/eyes remain ordinary subdivision; the broad skin cage is sculptable.
        skin = (original.get("guoba_role", "") in ("body", "head", "torso", "head_skin", "body_skin") or
                any(term in original.name.lower() for term in ("skin", "body", "head", "torso"))) and len(original.data.polygons) > 100
        if skin:
            multi = obj.modifiers.new("Broad_Form_Multires", "MULTIRES")
            bpy.context.view_layer.objects.active = obj
            obj.select_set(True)
            for _ in range(config["sculpt_master"]["levels"]):
                bpy.ops.object.multires_subdivide(modifier=multi.name, mode="CATMULL_CLARK")
            multi.levels = config["sculpt_master"]["viewport_levels"]
            multi.sculpt_levels = config["sculpt_master"]["levels"]
            multi.render_levels = config["sculpt_master"]["levels"]
            obj.select_set(False)
        else:
            mod = obj.modifiers.new("Small_Part_Subdivision", "SUBSURF")
            mod.levels = mod.render_levels = config["subdivision_levels"]
        obj["scope"] = "Editable broad-form sculpt master; no fur, pores or surface noise"
        parts.append(obj)
    root = base.empty(col, "SculptMaster_Root", (0, 0, 0), .12)
    entry = {"scene": scene, "parts": parts, "root": root, "scale": neutral["scale"], "pose": "neutral", "guides": []}
    # Objects already have their normalized world transforms; do not parent or rescale.
    scene["scope"] = "Separate Multires master; previews are in Neutral and Seated scenes"
    active_scene(entry)
    states = maximum_detail(parts)
    bottom = exact_bounds(parts)["min"][2]
    for obj in parts:
        obj.location.z -= bottom
    active_scene(entry)
    restore_detail(states)
    return entry


def append_blockout_proof():
    """Demonstrate step 3 on the approved cage without changing its source file."""
    path = SOURCE / "guoba_blockout.blend"
    with bpy.data.libraries.load(str(path), link=False) as (available, loaded):
        loaded.scenes = [name for name in available.scenes if "Seated" in name]
    if len(loaded.scenes) != 1:
        raise ValueError("Expected one preserved seated blockout scene")
    scene = loaded.scenes[0]
    scene.name = "GuobaV2_Blockout_Shader_Proof"
    root = next(obj for obj in scene.objects if obj.type == "EMPTY" and "seated_Root" in obj.name)
    parts = [obj for obj in scene.objects if obj.type == "MESH"]
    scene["scope"] = "Step 3 preview materials on the approved step 2 blockout"
    return {"scene": scene, "parts": parts, "root": root, "scale": float(root.scale.x), "pose": "seated", "guides": [], "anchors": {}}


def render_one(entry, filename, manifest, provenance, kind, view, render_dir):
    entry["scene"].render.filepath = str(render_dir / filename)
    bpy.ops.render.render(write_still=True, scene=entry["scene"].name)
    manifest[filename] = {"generation_sha256": provenance["generation_sha256"], "pose": entry["pose"], "kind": kind, "view": view}
    print("RENDER_OK", filename, flush=True)


def set_show_base(entry, value):
    seen = set()
    for obj in entry["parts"]:
        for mat in obj.data.materials:
            if mat and mat.use_nodes and mat.name not in seen:
                seen.add(mat.name)
                for node in mat.node_tree.nodes:
                    if node.type == "GROUP" and "Show Base" in node.inputs:
                        node.inputs["Show Base"].default_value = value


def topology_plate(entry, base):
    """Temporarily display the actual unsubdivided control cage and its edges."""
    changes = []
    edge_objects = []
    edge_mat = bpy.data.materials.new("GuobaV2_Actual_Cage_Edges")
    edge_mat.use_nodes = True
    edge_nodes = edge_mat.node_tree.nodes
    edge_nodes.clear()
    edge_emit = edge_nodes.new("ShaderNodeEmission")
    edge_emit.inputs["Color"].default_value = (.008, .014, .023, 1)
    edge_out = edge_nodes.new("ShaderNodeOutputMaterial")
    edge_mat.node_tree.links.new(edge_emit.outputs[0], edge_out.inputs["Surface"])
    mat = bpy.data.materials.new("GuobaV2_Actual_Cage_Review")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Color"].default_value = (.28, .34, .39, 1)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    for obj in entry["parts"]:
        if obj.hide_render:
            continue
        mats = list(obj.data.materials)
        indices = [p.material_index for p in obj.data.polygons]
        levels = [(mod, mod.show_render) for mod in obj.modifiers]
        obj.data.materials.clear()
        obj.data.materials.append(mat)
        for poly in obj.data.polygons:
            poly.material_index = 0
        for mod, _ in levels:
            mod.show_render = False
        changes.append((obj, mats, indices, levels))
        # Draw data.edges, not the Wireframe shader's tessellated triangles.
        # These temporary edge curves are deleted before saving the asset.
        data = bpy.data.curves.new("Actual_Quad_Cage_Edges_" + obj.name, "CURVE")
        data.dimensions = "3D"
        data.resolution_u = 1
        data.bevel_depth = .0013 * entry["scale"]
        data.bevel_resolution = 0
        data.materials.append(edge_mat)
        for edge in obj.data.edges:
            spline = data.splines.new("POLY")
            spline.points.add(1)
            for point, index in zip(spline.points, edge.vertices):
                vertex = obj.data.vertices[index]
                world = obj.matrix_world @ (vertex.co + vertex.normal * .0015)
                point.co = (*world, 1)
        edge_obj = bpy.data.objects.new(data.name, data)
        entry["scene"].collection.objects.link(edge_obj)
        edge_objects.append(edge_obj)
    return changes, edge_objects


def restore_topology(changes):
    parts, edge_objects = changes
    for obj in edge_objects:
        data = obj.data
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.curves.remove(data)
    for obj, materials, indices, modifiers in parts:
        obj.data.materials.clear()
        for mat in materials:
            obj.data.materials.append(mat)
        for poly, index in zip(obj.data.polygons, indices):
            poly.material_index = index
        for mod, state in modifiers:
            mod.show_render = state


def main():
    opt = arguments()
    block_path = SOURCE / "config/guoba_blockout.json"
    block_cfg = json.loads(block_path.read_text())
    refined_cfg = json.loads(opt.config.read_text())
    shader_cfg = json.loads(opt.shader_config.read_text())
    paths = [block_path, opt.config, opt.shader_config, SOURCE / "guoba_blockout.blend"] + [SOURCE / "scripts" / name for name in
            ("build_blockout.py", "build_refined.py", "guoba_refined_topology.py", "guoba_preview_shader.py")]
    provenance = fingerprint(paths)
    base = module("guoba_blockout_helpers", "build_blockout.py")
    topology = module("guoba_refined_topology", "guoba_refined_topology.py")
    preview = module("guoba_preview_shader", "guoba_preview_shader.py")
    opt.artifacts.mkdir(parents=True, exist_ok=True)
    render_dir = opt.artifacts / "Renders"
    render_dir.mkdir(exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    clay = base.material("GuobaV2_Refined_Clay", block_cfg["clay"]["color_srgb"], .9)
    entries = []
    for pose in ("neutral", "seated"):
        scene = bpy.data.scenes.new("GuobaV2_" + pose.title() + "_Refined")
        bpy.context.window.scene = scene
        entry = topology.build_refined_character(scene, block_cfg, refined_cfg, pose, clay)
        entry.setdefault("guides", [])
        entries.append(entry)
    normalize_entries(entries, block_cfg["nominal_standing_height_m"])
    shader_reports = []
    for entry in entries:
        configure_studio(entry, block_cfg, refined_cfg, base)
        result = preview.apply_preview(entry, block_cfg, shader_cfg)
        shader_reports.append(result.get("report", {}))
        base.reference_planes(entry)
    proof = append_blockout_proof()
    # The appended scene keeps its own studio objects; reuse them rather than adding duplicate lights.
    active_scene(proof)
    proof["scene"].render.engine = "BLENDER_EEVEE"
    proof["scene"].eevee.taa_render_samples = refined_cfg["render"]["samples"]
    proof["scene"].eevee.shadow_ray_count = refined_cfg["render"]["shadow_ray_count"]
    proof["scene"].render.resolution_x = proof["scene"].render.resolution_y = refined_cfg["render"]["resolution"]
    for obj in proof["scene"].objects:
        if obj.type == "LIGHT":
            if "Fill" in obj.name:
                obj.data.energy *= .22
            elif "Rim" in obj.name:
                obj.data.energy *= .16
    proof["scene"].world.node_tree.nodes["Background"].inputs["Strength"].default_value = .08
    shader_reports.append(preview.apply_preview(proof, block_cfg, shader_cfg).get("report", {}))
    reports = [triangle_report(entry, refined_cfg["budget_triangles"]) for entry in entries]
    sculpt = None
    if refined_cfg["sculpt_master"]["enabled"]:
        sculpt = sculpt_master(entries[0], refined_cfg, clay, base)
        configure_studio(sculpt, block_cfg, refined_cfg, base)
        sculpt_report = triangle_report(sculpt, refined_cfg["budget_triangles"])
        reports.append(sculpt_report)
    manifest = {}
    if opt.render:
        if not opt.quick:
            camera_view(proof, "three_quarter", base)
            render_one(proof, "blockout_early_shader_proof.png", manifest, provenance, "step03_on_approved_blockout", "three_quarter", render_dir)
        for entry in entries:
            if opt.quick and entry["pose"] != "seated":
                continue
            views = ("front", "three_quarter") if opt.quick else ("front", "side", "back", "three_quarter")
            if entry["pose"] == "seated" and not opt.quick:
                views += ("reference", "face")
            for view in views:
                camera_view(entry, view, base)
                render_one(entry, f"{entry['pose']}_{view}_preview.png", manifest, provenance, "early_toon", view, render_dir)
            if not opt.quick:
                camera_view(entry, "three_quarter", base)
                if entry["pose"] == "seated":
                    set_show_base(entry, 1)
                    render_one(entry, f"{entry['pose']}_unlit_palette.png", manifest, provenance, "unlit_palette", "three_quarter", render_dir)
                    set_show_base(entry, 0)
                entry["scene"].view_layers[0].material_override = clay
                try:
                    render_one(entry, f"{entry['pose']}_clay_refined.png", manifest, provenance, "refined_clay", "three_quarter", render_dir)
                finally:
                    entry["scene"].view_layers[0].material_override = None
                changes = topology_plate(entry, base)
                try:
                    render_one(entry, f"{entry['pose']}_topology.png", manifest, provenance, "actual_control_cage", "three_quarter", render_dir)
                finally:
                    restore_topology(changes)
                key = entry["key_light"]
                original = key.location.copy()
                for degrees in refined_cfg["review"]["rotate_light_degrees"] if entry["pose"] == "seated" else ():
                    theta = math.radians(degrees)
                    x, y, z = original
                    key.location = (x * math.cos(theta) - y * math.sin(theta), x * math.sin(theta) + y * math.cos(theta), z)
                    base.aim(key, Vector((0, 0, 1.0)) * entry["scale"])
                    render_one(entry, f"{entry['pose']}_light_{degrees:+d}.png", manifest, provenance, "rotated_light", "three_quarter", render_dir)
                key.location = original
                base.aim(key, Vector((0, 0, 1.0)) * entry["scale"])
            camera_view(entry, "three_quarter", base)
    # Default file opens on the primary seated preview.
    active_scene(entries[1])
    owned_scenes = [entry["scene"] for entry in entries] + [proof["scene"]]
    if sculpt:
        owned_scenes.append(sculpt["scene"])
    for scene in list(bpy.data.scenes):
        if scene not in owned_scenes and not scene.objects:
            bpy.data.scenes.remove(scene)
    config_text = bpy.data.texts.new("GuobaV2_Stage03_04_Config.json")
    config_text.write(json.dumps({"blockout": block_cfg, "refined": refined_cfg, "preview_shader": shader_cfg, "provenance": provenance}, indent=2))
    notes = bpy.data.texts.new("READ_ME_Stage03_04")
    notes.write("Guoba v2 / STAGES 3-4\nEarly EEVEE shader proof; procedural color placement is not final texture painting.\nConnected joint cages and a closed muzzle without a visible mouth, matching the user's correction.\nThe fire emission socket is an invisible planning marker. Sculpt master is a separate scene.\nNo final UVs, baked textures, rig, animation or Unity integration.\nSee README_stage03-04.md next to the file.\n")
    if opt.output.exists():
        previous = opt.artifacts / "Previous"
        previous.mkdir(exist_ok=True)
        shutil.copy2(opt.output, previous / "guoba_refined.previous.blend")
    staging = opt.output.with_name(opt.output.stem + ".build-" + uuid.uuid4().hex[:8] + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=str(staging))
    os.replace(staging, opt.output)
    report = {"asset": "Guoba-v2", "stage": "03-04", "blend": str(opt.output), "blender": bpy.app.version_string,
              "provenance": provenance, "scenes": reports, "shaders": shader_reports,
              "scope": refined_cfg["scope"], "scope_checks": {"armatures": len(bpy.data.armatures), "actions": len(bpy.data.actions),
              "material_image_nodes": sum(node.type == "TEX_IMAGE" for mat in bpy.data.materials if mat.use_nodes for node in mat.node_tree.nodes)}}
    (opt.artifacts / "refined_validation.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    (opt.artifacts / "render_manifest.json").write_text(json.dumps({"provenance": provenance, "renders": manifest}, indent=2), encoding="utf-8")
    print("REFINED_COMPLETE", json.dumps({"blend": str(opt.output), "counts": {r["scene"]: r["evaluated_triangles"] for r in reports}}), flush=True)


if __name__ == "__main__":
    main()
