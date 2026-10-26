"""Independent read-only .blend inspection plus isolated in-memory parameter tests.
Only writes independent_qa.json next to this script; never saves Blender data.
"""
from pathlib import Path
from datetime import datetime, timezone
import copy
import hashlib
import json
import math
import runpy
import bpy
import bmesh
from mathutils import Vector

PROJECT = Path(r"E:/Program Files/Unity/RogueliteTurnbasedProject")
SOURCE = PROJECT / "ArtSource/Summons/Guoba-v2"
ARTIFACTS = Path(__file__).resolve().parent
BLEND = SOURCE / "guoba_blockout.blend"
BUILDER = SOURCE / "scripts/build_blockout.py"
CONFIG = SOURCE / "config/guoba_blockout.json"
REPORT = ARTIFACTS / "independent_qa.json"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def evaluated_points(obj, graph):
    ev = obj.evaluated_get(graph)
    mesh = ev.to_mesh()
    points = [ev.matrix_world @ v.co for v in mesh.vertices]
    ev.to_mesh_clear()
    return points


def point_bounds(points):
    return {"min": [min(p[i] for p in points) for i in range(3)],
            "max": [max(p[i] for p in points) for i in range(3)]}


def mesh_quality(obj, graph):
    ev = obj.evaluated_get(graph)
    mesh = ev.to_mesh()
    mesh.calc_loop_triangles()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    result = {"name": obj.name, "triangles": len(mesh.loop_triangles),
              "non_manifold_edges": sum(not e.is_manifold for e in bm.edges),
              "boundary_edges": sum(e.is_boundary for e in bm.edges),
              "non_contiguous_edges": sum(not e.is_contiguous for e in bm.edges),
              "zero_area_faces": sum(f.calc_area() < 1e-12 for f in bm.faces),
              "signed_local_volume": bm.calc_volume(signed=True),
              "finite_vertices": all(math.isfinite(c) for v in bm.verts for c in v.co)}
    result["pass"] = (result["non_manifold_edges"] == 0 and result["non_contiguous_edges"] == 0
                      and result["zero_area_faces"] == 0 and result["signed_local_volume"] > 0
                      and result["finite_vertices"])
    bm.free()
    ev.to_mesh_clear()
    return result


def guides_quality(scene, graph):
    guides = [o for o in scene.objects if o.name.startswith("GUIDE_")]
    for obj in guides:
        obj.hide_viewport = False
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    head = next(o for o in scene.objects if o.type == "MESH" and o.name.startswith("Head_"))
    ev = head.evaluated_get(graph)
    inv = ev.matrix_world.inverted()
    rows = []
    for obj in guides:
        gaps, missing = [], 0
        for spline in obj.data.splines:
            for pt in spline.points:
                world = obj.matrix_world @ Vector(pt.co[:3])
                local = inv @ world
                found, pos, normal, _ = ev.ray_cast(Vector((local.x, -3, local.z)), Vector((0, 1, 0)))
                if found:
                    surface = ev.matrix_world @ pos
                    gaps.append(surface.y - world.y)
                else:
                    missing += 1
        rows.append({"name": obj.name, "points": len(gaps), "projection_misses": missing,
                     "buried_points": sum(g < -1e-5 for g in gaps),
                     "front_gap_range_m": [min(gaps), max(gaps)] if gaps else None,
                     "pass": missing == 0 and bool(gaps) and min(gaps) > 0})
    return rows


def run_saved_file():
    config = json.loads(CONFIG.read_text(encoding="utf-8-sig"))
    if BLEND.stat().st_mtime < max(BUILDER.stat().st_mtime, CONFIG.stat().st_mtime):
        raise RuntimeError("Saved blend is older than builder/config; final build not ready")
    file_hash = sha(BLEND)
    bpy.ops.wm.open_mainfile(filepath=str(BLEND))
    embedded = json.loads(bpy.data.texts["GuobaV2_Blockout_Configuration.json"].as_string())
    builder_report = json.loads((ARTIFACTS / "blockout_validation.json").read_text(encoding="utf-8"))
    results = {"created_utc": datetime.now(timezone.utc).isoformat(), "blend": str(BLEND),
               "blend_sha256_before": file_hash, "config_sha256": sha(CONFIG),
               "config_match": embedded == config,
               "builder_report_hash_match": builder_report["config_sha256"] == sha(CONFIG),
               "blender": bpy.app.version_string, "scene_count": len(bpy.data.scenes),
               "armatures": len(bpy.data.armatures), "actions": len(bpy.data.actions),
               "material_image_nodes": sum(n.type == "TEX_IMAGE" for m in bpy.data.materials if m.use_nodes for n in m.node_tree.nodes),
               "images": [], "scenes": []}
    reference_images = {o.data for scene in bpy.data.scenes for o in scene.objects
                        if o.type == "EMPTY" and o.empty_display_type == "IMAGE" and o.data}
    for image in bpy.data.images:
        if image.name in ("Render Result", "Viewer Node"):
            continue
        results["images"].append({"name": image.name, "packed": image.packed_file is not None,
                                  "reference_only": image in reference_images,
                                  "filepath": image.filepath})
    for scene in bpy.data.scenes:
        bpy.context.window.scene = scene
        bpy.context.view_layer.update()
        graph = bpy.context.evaluated_depsgraph_get()
        meshes = [o for o in scene.objects if o.type == "MESH"]
        visible = [o for o in meshes if not o.hide_render]
        character = [o for o in visible if not o.name.startswith("Chili_")]
        bbox = point_bounds([p for obj in character for p in evaluated_points(obj, graph)])
        height = bbox["max"][2] - bbox["min"][2]
        quality = [mesh_quality(obj, graph) for obj in meshes]
        total = sum(row["triangles"] for row in quality if not scene.objects[row["name"]].hide_render)
        row = {"scene": scene.name, "pose": scene.get("pose"), "actual_world_bounds_m": bbox,
               "actual_height_m": height, "ground_pass": abs(bbox["min"][2]) < 1e-5,
               "visible_triangles": total, "triangle_budget_pass": total <= config["budget_triangles"],
               "meshes": quality, "guides": guides_quality(scene, graph)}
        row["height_pass"] = abs(height - config["nominal_standing_height_m"]) < 1e-5 if row["pose"] == "neutral" else True
        row["pass"] = (row["ground_pass"] and row["height_pass"] and row["triangle_budget_pass"]
                       and all(m["pass"] for m in quality) and all(g["pass"] for g in row["guides"]))
        results["scenes"].append(row)
    results["blend_sha256_after"] = sha(BLEND)
    results["blend_untouched"] = results["blend_sha256_after"] == file_hash
    return results, config


def run_sensitivity(config):
    # No builder.main(), file exports, or saving; each case exists in process memory only.
    module = runpy.run_path(str(BUILDER), run_name="independent_parameter_inspection")
    cases = [("head_width", "head", "width", "Head_Broad_Cheek_Cage", 0),
             ("belly_fullness", "body", "belly_fullness", "Torso_Pear_Belly_Cage", 0),
             ("arm_length", "limbs", "arm_length", "Arm_Tapered_Volume.L", 2),
             ("foot_length", "limbs", "foot_length", "Foot_Flat_Sole_Rounded_Toe.L", 1)]
    baseline = {}
    rows = []
    for name, group, key, prefix, axis in [("baseline", None, None, None, None)] + cases:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        cfg = copy.deepcopy(config)
        if group:
            cfg[group][key] *= 1.1
        scene = bpy.data.scenes.new("Parameter_" + name)
        bpy.context.window.scene = scene
        clay = module["material"]("Parameter_Clay", (.7, .7, .7))
        entry = module["build_character"](scene, cfg, "neutral", clay, clay)
        if name == "baseline":
            for _, _, _, obj_prefix, ax in cases:
                obj = next(o for o in entry["parts"] if o.name.startswith(obj_prefix))
                vals = [v.co[ax] for v in obj.data.vertices]
                baseline[obj_prefix] = max(vals) - min(vals)
        else:
            obj = next(o for o in entry["parts"] if o.name.startswith(prefix))
            vals = [v.co[axis] for v in obj.data.vertices]
            changed = max(vals) - min(vals)
            before = baseline[prefix]
            ratio = changed / before
            # Loft caps add two fixed .002 pole extensions. Remove them only
            # for the arm's intended length-response metric, retaining raw data.
            fixed_cap_extension = .004 if name == "arm_length" else 0.0
            intended_before = before - fixed_cap_extension
            intended_changed = changed - fixed_cap_extension
            intended_ratio = intended_changed / intended_before
            rows.append({"parameter": name, "input_factor": 1.1, "measured_object": obj.name,
                         "measurement": "local cage extent", "axis": axis,
                         "baseline_extent": before, "changed_extent": changed,
                         "raw_extent_ratio": ratio,
                         "fixed_cap_extension_removed": fixed_cap_extension,
                         "intended_baseline_extent": intended_before,
                         "intended_changed_extent": intended_changed,
                         "adjusted_metric_ratio": intended_ratio,
                         "metric_note": "Arm segment metric excludes fixed .002 pole extension at each end; other dimensions use their raw cage extent",
                         "pass": abs(intended_ratio - 1.1) < 1e-4})
    return rows


def main():
    results, config = run_saved_file()
    results["parameter_sensitivity"] = run_sensitivity(config)
    results["pass"] = (results["config_match"] and results["builder_report_hash_match"]
                       and results["blend_untouched"] and results["scene_count"] == 2
                       and results["armatures"] == 0 and results["actions"] == 0
                       and results["material_image_nodes"] == 0
                       and len(results["images"]) == 2
                       and all(i["packed"] and i["reference_only"] for i in results["images"])
                       and all(s["pass"] for s in results["scenes"])
                       and all(s["pass"] for s in results["parameter_sensitivity"]))
    REPORT.write_text(json.dumps(results, indent=2), encoding="utf-8")
    print("INDEPENDENT_QA", json.dumps({"pass": results["pass"], "report": str(REPORT),
                                       "poses": [{k: s[k] for k in ("pose", "actual_height_m", "visible_triangles", "pass")} for s in results["scenes"]],
                                       "sensitivity": results["parameter_sensitivity"]}), flush=True)


if __name__ == "__main__":
    main()
