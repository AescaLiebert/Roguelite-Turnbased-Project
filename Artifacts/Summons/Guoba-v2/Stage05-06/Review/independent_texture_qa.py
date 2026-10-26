"""Independent, read-only saved-file checks for Guoba stages 05-06.

Run: blender --background --factory-startup --python-exit-code 1 --python
independent_texture_qa.py -- --blend PATH [--output PATH]

No implementation module is imported. No .blend is saved. UV overlap is tested
by exact convex clipping after a UV grid broad phase; boundary-only contact is
excluded. Cross-scene copies are not treated as overlaps. Texture seam samples
are diagnostic because intentional painted discontinuities need visual review.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import re
import sys
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path

import bpy
import numpy as np

PROJECT = Path(r"E:/Program Files/Unity/RogueliteTurnbasedProject")
DEFAULT_BLEND = PROJECT / "ArtSource/Summons/Guoba-v2/guoba_textured.blend"
SCENES = ("GuobaV2_Neutral_Textured", "GuobaV2_Seated_Textured")
MAPS = ("BaseColor", "ShadowColor", "ControlMap")


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def canonical(name):
    return re.sub(r"\.\d{3}$", "", name)


def orient(a, b, c):
    return (b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0])


def signed_area(poly):
    return sum(p[0]*q[1]-p[1]*q[0] for p, q in zip(poly, poly[1:]+poly[:1])) * .5


def overlap_area(first, second):
    """Sutherland-Hodgman clipping, accepting clockwise or CCW triangles."""
    poly = [tuple(p) for p in first]
    clip = list(second)
    if signed_area(clip) < 0:
        clip.reverse()
    for a, b in zip(clip, clip[1:]+clip[:1]):
        result = []
        if not poly:
            return 0.0
        previous = poly[-1]
        dp = orient(a, b, previous)
        for current in poly:
            dc = orient(a, b, current)
            pin, cin = dp >= 0, dc >= 0
            if pin != cin:
                denom = dp-dc
                t = dp/denom if abs(denom) > 1e-30 else 0.0
                result.append((previous[0]+(current[0]-previous[0])*t,
                               previous[1]+(current[1]-previous[1])*t))
            if cin:
                result.append(current)
            previous, dp = current, dc
        poly = result
    return abs(signed_area(poly)) if len(poly) >= 3 else 0.0


def predicate_self_test():
    tri = [(0., 0.), (1., 0.), (0., 1.)]
    cases = [
        ("disjoint_overlapping_AABB", [(1., 1.), (1., .6), (.6, 1.)], False),
        ("shared_edge_only", [(1., 0.), (0., 1.), (1., 1.)], False),
        ("shared_point_only", [(1., 0.), (2., 0.), (1., 1.)], False),
        ("contained", [(.1, .1), (.2, .1), (.1, .2)], True),
        ("crossing", [(.2, -.2), (.2, .8), (.8, .2)], True),
        ("same_reversed", list(reversed(tri)), True),
    ]
    return [{"case": name, "area": overlap_area(tri, other),
             "pass": (overlap_area(tri, other) > 1e-12) == expected}
            for name, other, expected in cases]


def material_images(material):
    found = {}
    if material and material.use_nodes:
        for node in material.node_tree.nodes:
            if node.type == "TEX_IMAGE" and node.image:
                for key in MAPS:
                    if canonical(node.name) == key or node.label == key:
                        found[key] = node.image
    return found


def visible_meshes(scene):
    return [obj for obj in scene.objects if obj.type == "MESH" and not obj.hide_render
            and obj.name not in {"Studio_Ground", "Ground", "Backdrop"}]


def uv_island_count(mesh, uv):
    parent = list(range(len(mesh.polygons)))
    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a
    edges = defaultdict(list)
    for polygon in mesh.polygons:
        loops = list(polygon.loop_indices)
        for a, b in zip(loops, loops[1:]+loops[:1]):
            va, vb = mesh.loops[a].vertex_index, mesh.loops[b].vertex_index
            sample = {va: tuple(uv[a].uv), vb: tuple(uv[b].uv)}
            edges[tuple(sorted((va, vb)))].append((polygon.index, sample))
    for entries in edges.values():
        if len(entries) != 2:
            continue
        (pa, a), (pb, b) = entries
        if all(max(abs(a[k][i]-b[k][i]) for i in range(2)) < 1e-7 for k in a):
            parent[find(pa)] = find(pb)
    return len({find(i) for i in range(len(parent))}), edges


def overlap_check(triangles):
    # Each triangle is {uv, object, polygon, triangle}. Grid bounds are inclusive,
    # and exact clipping excludes neighbors which only meet at a border.
    bins = defaultdict(list)
    pairs = set()
    overlaps = []
    area = 0.0
    resolution = 64
    for i, tri in enumerate(triangles):
        points = tri["uv"]
        low = [int(math.floor(min(p[a] for p in points)*resolution)) for a in range(2)]
        high = [int(math.floor(max(p[a] for p in points)*resolution)) for a in range(2)]
        for u in range(max(-1, low[0]), min(resolution+1, high[0])+1):
            for v in range(max(-1, low[1]), min(resolution+1, high[1])+1):
                for other in bins[(u, v)]:
                    pairs.add((other, i))
                bins[(u, v)].append(i)
    for a, b in sorted(pairs):
        x, y = triangles[a], triangles[b]
        value = overlap_area(x["uv"], y["uv"])
        # 1e-11 is about 0.00017 pixel squared on a 4096 map, permitting float
        # contact noise while detecting any visually meaningful overlap.
        if value > 1e-11:
            area += value
            overlaps.append({"first": {k: x[k] for k in ("object", "polygon", "triangle")},
                             "second": {k: y[k] for k in ("object", "polygon", "triangle")},
                             "uv_area": value})
    return {"triangle_count": len(triangles), "candidate_pairs": len(pairs),
            "overlap_pair_count": len(overlaps), "summed_pair_overlap_uv_area": area,
            "examples": overlaps[:24], "pass": not overlaps}


def sample_pixel(pixels, uv):
    h, w = pixels.shape[:2]
    x, y = min(w-1, max(0, uv[0]*w-.5)), min(h-1, max(0, uv[1]*h-.5))
    a, b = int(x), int(y)
    c, d = min(w-1, a+1), min(h-1, b+1)
    fx, fy = x-a, y-b
    return (pixels[b, a]*(1-fx)*(1-fy) + pixels[b, c]*fx*(1-fy)
            + pixels[d, a]*(1-fx)*fy + pixels[d, c]*fx*fy)[:3]


def seam_samples(mesh, edges, mats, pixels_cache):
    samples = []
    for vertices, entries in edges.items():
        if len(entries) != 2:
            continue
        (pa, a), (pb, b) = entries
        if max(abs(a[k][i]-b[k][i]) for k in a for i in range(2)) < 1e-7:
            continue
        p, q = mesh.polygons[pa], mesh.polygons[pb]
        if p.material_index != q.material_index:
            continue  # explicit material borders can deliberately change color
        material = mats[p.material_index] if p.material_index < len(mats) else None
        if not material:
            continue
        maps = material_images(material)
        for key in ("BaseColor", "ShadowColor"):
            image = maps.get(key)
            if not image:
                continue
            if image.name not in pixels_cache:
                data = np.empty(len(image.pixels), dtype=np.float32)
                image.pixels.foreach_get(data)
                pixels_cache[image.name] = data.reshape(image.size[1], image.size[0], image.channels)
            pixels = pixels_cache[image.name]
            for t in (.25, .5, .75):
                uvs = [tuple(e[vertices[0]][i]*(1-t) + e[vertices[1]][i]*t for i in range(2))
                       for e in (a, b)]
                delta = np.abs(sample_pixel(pixels, uvs[0])-sample_pixel(pixels, uvs[1]))
                samples.append({"map": key, "edge": list(vertices), "t": t,
                                "max_channel_delta_linear": float(delta.max())})
    by_map = {}
    for key in ("BaseColor", "ShadowColor"):
        rows = [s for s in samples if s["map"] == key]
        values = [s["max_channel_delta_linear"] for s in rows]
        by_map[key] = {"sample_count": len(values),
                       "p95_max_channel_delta_linear": float(np.percentile(values, 95)) if values else None,
                       "max_channel_delta_linear": max(values) if values else None,
                       "largest_examples": sorted(rows, key=lambda r: r["max_channel_delta_linear"], reverse=True)[:12]}
    return {"status": "diagnostic_requires_visual_review", "maps": by_map,
            "method": "Bilinear linear-space RGBA image sampling at matching 3D edge positions (t=.25,.5,.75), UV discontinuities only; material borders excluded."}


def render_triangles(scene, meshes):
    bpy.context.window.scene = scene
    changed = []
    try:
        for obj in meshes:
            for mod in obj.modifiers:
                if mod.type in {"SUBSURF", "MULTIRES"}:
                    changed.append((mod, mod.levels, mod.show_viewport))
                    mod.levels = max(mod.levels, mod.render_levels,
                                     getattr(mod, "sculpt_levels", 0))
                    mod.show_viewport = mod.show_render
        bpy.context.view_layer.update()
        graph = bpy.context.evaluated_depsgraph_get()
        count = 0
        for obj in meshes:
            evaluated = obj.evaluated_get(graph)
            mesh = evaluated.to_mesh()
            count += sum(max(0, len(p.vertices)-2) for p in mesh.polygons)
            evaluated.to_mesh_clear()
        return count
    finally:
        for modifier, level, show in changed:
            modifier.levels, modifier.show_viewport = level, show
        bpy.context.view_layer.update()


def inspect_scene(scene, pixels_cache):
    meshes = visible_meshes(scene)
    row = {"scene": scene.name, "objects": [], "atlas_overlap": {}}
    triangles_by_image = defaultdict(list)
    signatures = {}
    for obj in meshes:
        mesh = obj.data
        uv_layer = mesh.uv_layers.active
        detail = {"object": obj.name, "region": obj.get("guoba_region"),
                  "polygons": len(mesh.polygons), "uv_layers": list(mesh.uv_layers.keys())}
        detail["has_uv"] = bool(uv_layer)
        if not uv_layer:
            detail["pass"] = False
            row["objects"].append(detail)
            continue
        uv = uv_layer.data
        points = [tuple(p.uv) for p in uv]
        detail["finite_uv"] = all(math.isfinite(c) for p in points for c in p)
        detail["in_0_1"] = all(-1e-7 <= c <= 1+1e-7 for p in points for c in p)
        detail["islands"], edge_data = uv_island_count(mesh, uv)
        detail["materials"] = []
        for material in mesh.materials:
            images = material_images(material)
            detail["materials"].append({"material": material.name if material else None,
                                         "maps": {k: im.name for k, im in images.items()},
                                         "all_three_maps": all(k in images for k in MAPS)})
        mesh.calc_loop_triangles()
        zero = 0
        for triangle in mesh.loop_triangles:
            texcoords = [tuple(uv[i].uv) for i in triangle.loops]
            zero += abs(signed_area(texcoords)) < 1e-14
            polygon = mesh.polygons[triangle.polygon_index]
            mat = mesh.materials[polygon.material_index] if polygon.material_index < len(mesh.materials) else None
            image = material_images(mat).get("BaseColor")
            if image:
                triangles_by_image[image.name].append({"uv": texcoords, "object": obj.name,
                                                       "polygon": polygon.index, "triangle": triangle.index})
        detail["zero_area_uv_triangles"] = zero
        detail["texture_seam_samples"] = seam_samples(mesh, edge_data, mesh.materials, pixels_cache)
        graph = {"vertices": len(mesh.vertices), "faces": [list(p.vertices) for p in mesh.polygons]}
        signatures[canonical(obj.name)] = {"graph": hashlib.sha256(json.dumps(graph, separators=(",", ":")).encode()).hexdigest(),
                                           "uv": hashlib.sha256(np.array(points, dtype=np.float32).tobytes()).hexdigest(),
                                           "loop_count": len(points)}
        detail["pass"] = (detail["finite_uv"] and detail["in_0_1"] and zero == 0
                           and all(m["all_three_maps"] for m in detail["materials"]))
        row["objects"].append(detail)
    for image, triangles in triangles_by_image.items():
        row["atlas_overlap"][image] = overlap_check(triangles)
    row["max_render_sculpt_triangles"] = render_triangles(scene, meshes)
    row["under_1_5_million"] = row["max_render_sculpt_triangles"] <= 1_500_000
    row["pass"] = (all(o["pass"] for o in row["objects"])
                   and all(v["pass"] for v in row["atlas_overlap"].values()) and row["under_1_5_million"])
    return row, signatures


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--blend", type=Path, default=DEFAULT_BLEND)
    parser.add_argument("--output", type=Path, default=Path(__file__).with_name("independent_texture_qa.json"))
    parser.add_argument("--self-test-only", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    tests = predicate_self_test()
    if args.self_test_only:
        print(json.dumps(tests, indent=2))
        assert all(t["pass"] for t in tests)
        return
    before = sha(args.blend)
    bpy.ops.wm.open_mainfile(filepath=str(args.blend.resolve()))
    report = {"created_utc": datetime.now(timezone.utc).isoformat(), "blend": str(args.blend),
              "blend_sha256_before": before, "blender": bpy.app.version_string,
              "uv_overlap_predicate_tests": tests,
              "scenes": [], "images": [], "limitations": [
                  "UV overlap examines editable control cages. Evaluated subdivision UV edge behavior also requires checker renders.",
                  "No-visible-mouth metadata is a policy check, not visual proof; review front and three-quarter face renders.",
                  "Seam samples are reported for visual review; a painted region boundary exactly on a seam can intentionally differ.",
                  "Does not claim Blender/Unity pixel equivalence; Unity shader validation is a separate check."]}
    cache, signatures = {}, {}
    for name in SCENES:
        scene = bpy.data.scenes.get(name)
        if not scene:
            report["scenes"].append({"scene": name, "pass": False, "error": "Missing required scene"})
            continue
        row, sig = inspect_scene(scene, cache)
        report["scenes"].append(row)
        signatures[name] = sig
    first, second = (signatures.get(name, {}) for name in SCENES)
    compared = []
    # Canonical names remain stable when Blender appends .001 on the seated copy.
    # Props can differ by pose, so compare every common topology-compatible name.
    for name in sorted(first.keys() & second.keys()):
        same_graph = first[name]["graph"] == second[name]["graph"]
        compared.append({"object": name, "graph_compatible": same_graph,
                         "uv_identical": first[name]["uv"] == second[name]["uv"]})
    report["neutral_seated_uv_transfer"] = {"compared": compared,
        "pass": bool(compared) and all(r["uv_identical"] for r in compared if r["graph_compatible"])}
    materials = {slot.material for name in SCENES if name in bpy.data.scenes
                 for obj in visible_meshes(bpy.data.scenes[name]) for slot in obj.material_slots if slot.material}
    used_images = {im for material in materials for im in material_images(material).values()}
    control_images = {material_images(material).get("ControlMap") for material in materials} - {None}
    for image in sorted(used_images, key=lambda im: im.name):
        external = Path(bpy.path.abspath(image.filepath)) if image.filepath else None
        packed = bool(image.packed_file or image.packed_files)
        exists = bool(external and external.is_file())
        row = {"image": image.name, "size": list(image.size), "channels": image.channels,
               "color_space": image.colorspace_settings.name, "packed": packed,
               "external_path": str(external) if external else None, "external_exists": exists,
               "external_sha256": sha(external) if exists else None,
               "is_control_map": image in control_images}
        row["pass"] = (list(image.size) == [4096, 4096] and image.channels >= 3 and (packed or exists)
                       and (image not in control_images or image.colorspace_settings.name == "Non-Color"))
        report["images"].append(row)
    policies = []
    for block in list(bpy.data.scenes) + list(bpy.data.objects) + list(materials):
        for key in block.keys():
            value = block[key]
            if isinstance(value, str) and any(w in key.lower() for w in ("face", "mouth", "policy")):
                policies.append({"block": block.name, "key": key, "value": value})
    policy_pass = any("no visible mouth" in p["value"].lower() and "closed" in p["value"].lower() for p in policies)
    forbidden = [obj.name for name in SCENES if name in bpy.data.scenes
                 for obj in visible_meshes(bpy.data.scenes[name])
                 if any(tag in obj.name.lower() for tag in ("mouth_cavity", "mouth_dark", "mouth_interior", "mouth_line"))]
    forbidden += [material.name for material in materials
                  if any(tag in material.name.lower() for tag in ("mouth_cavity", "mouth_dark", "mouth_interior", "mouth_line"))]
    report["closed_muzzle_policy"] = {"metadata": policies, "no_visible_mouth_metadata_present": policy_pass,
                                       "forbidden_visible_object_or_material_names": forbidden,
                                       "pass": policy_pass and not forbidden}
    report["blend_sha256_after"] = sha(args.blend)
    report["blend_file_unchanged"] = before == report["blend_sha256_after"]
    report["pass"] = (all(t["pass"] for t in tests) and all(s["pass"] for s in report["scenes"])
                       and bool(report["images"]) and all(i["pass"] for i in report["images"])
                       and report["neutral_seated_uv_transfer"]["pass"]
                       and report["closed_muzzle_policy"]["pass"] and report["blend_file_unchanged"])
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps({"output": str(args.output), "pass": report["pass"],
                      "scenes": [{"name": s["scene"], "pass": s["pass"]} for s in report["scenes"]]}, indent=2))
    if not report["pass"]:
        raise RuntimeError("Independent texture QA found a required check failure; inspect report.")


if __name__ == "__main__":
    main()
