"""Read-only independent geometry QA for the saved Guoba stages 3-4 file.
Run through isolated Blender. Only independent_qa.json is written; no .blend save.
"""
from pathlib import Path
from datetime import datetime, timezone
from collections import Counter, defaultdict
from itertools import chain
import hashlib
import json
import math
import bpy
import bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import intersect_ray_tri

PROJECT = Path(r"E:/Program Files/Unity/RogueliteTurnbasedProject")
SOURCE = PROJECT / "ArtSource/Summons/Guoba-v2"
ARTIFACTS = Path(__file__).resolve().parent
BLEND = SOURCE / "guoba_refined.blend"
REPORT = ARTIFACTS / "independent_qa.json"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def components(mesh):
    adjacency = [set() for _ in mesh.vertices]
    for edge in mesh.edges:
        a, b = edge.vertices
        adjacency[a].add(b)
        adjacency[b].add(a)
    remaining = set(range(len(mesh.vertices)))
    sizes = []
    while remaining:
        stack = [remaining.pop()]
        size = 0
        while stack:
            index = stack.pop()
            size += 1
            adjacent = adjacency[index] & remaining
            remaining.difference_update(adjacent)
            stack.extend(adjacent)
        sizes.append(size)
    return sorted(sizes, reverse=True)


def inspect_mesh(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.normal_update()
    comp = components(mesh)
    row = {"vertices": len(mesh.vertices), "faces": len(mesh.polygons),
           "component_count": len(comp), "component_sizes": comp,
           "non_manifold_edges": sum(not e.is_manifold for e in bm.edges),
           "non_contiguous_edges": sum(not e.is_contiguous for e in bm.edges),
           "zero_area_faces": sum(f.calc_area() < 1e-12 for f in bm.faces),
           "signed_local_volume": bm.calc_volume(signed=True),
           "finite_vertices": all(math.isfinite(c) for v in bm.verts for c in v.co),
           "quad_ratio": sum(len(p.vertices) == 4 for p in mesh.polygons) / max(1, len(mesh.polygons))}
    row["pass"] = (len(comp) == 1 and row["non_manifold_edges"] == 0
                   and row["non_contiguous_edges"] == 0 and row["zero_area_faces"] == 0
                   and row["signed_local_volume"] > 0 and row["finite_vertices"])
    bm.free()
    return row


def self_intersections(mesh, sample_limit=24, region_names=None):
    """Per-skin nonadjacent triangle crossings, excluding shared-vertex adjacency.

    Different objects are deliberately not compared: the head overlaps its
    neck and inset eye/prop objects have separate planned contact surfaces.
    """
    mesh.calc_loop_triangles()
    triangles = [tuple(tri.vertices) for tri in mesh.loop_triangles]
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], triangles, all_triangles=True, epsilon=0.0)
    count = 0
    candidates = 0
    region_pairs = Counter()
    examples = []
    def coplanar_candidates():
        # Blender's triangle BVH omits exactly coplanar overlaps. Group matching
        # triangle planes, then sweep 2D bounds to supply that missing broad phase.
        buckets = defaultdict(list)
        for index, tri in enumerate(triangles):
            points = [mesh.vertices[i].co for i in tri]
            normal = (points[1]-points[0]).cross(points[2]-points[0])
            if normal.length < 1e-12:
                continue
            normal.normalize()
            axis = max(range(3), key=lambda i: abs(normal[i]))
            if normal[axis] < 0:
                normal = -normal
            key = tuple(round(c, 5) for c in normal) + (round(normal.dot(points[0]), 5), axis)
            u, v = (axis + 1) % 3, (axis + 2) % 3
            buckets[key].append((min(p[u] for p in points), max(p[u] for p in points),
                                 min(p[v] for p in points), max(p[v] for p in points), index))
        for bucket in buckets.values():
            if len(bucket) < 2:
                continue
            active = []
            for current in sorted(bucket):
                active = [old for old in active if old[1] >= current[0]]
                for old in active:
                    if old[3] >= current[2] and current[3] >= old[2]:
                        yield min(old[4], current[4]), max(old[4], current[4])
                active.append(current)
    def crosses(first, second):
        for source, target in ((first, second), (second, first)):
            for start, end in zip(source, source[1:] + source[:1]):
                delta = end - start
                if delta.length_squared < 1e-18:
                    continue
                hit = intersect_ray_tri(*target, delta, start, True)
                if hit is not None:
                    t = (hit - start).dot(delta) / delta.length_squared
                    if 1e-6 < t < 1 - 1e-6:
                        return True
        return False
    def coplanar_area_overlap(first, second):
        normal = (first[1] - first[0]).cross(first[2] - first[0])
        other = (second[1] - second[0]).cross(second[2] - second[0])
        if normal.length < 1e-12 or other.length < 1e-12:
            return False
        normal.normalize()
        other.normalize()
        if normal.cross(other).length > 1e-6 or abs((second[0] - first[0]).dot(normal)) > 1e-7:
            return False
        axis = max(range(3), key=lambda i: abs(normal[i]))
        def project(p):
            return tuple(p[i] for i in range(3) if i != axis)
        a, b = [project(p) for p in first], [project(p) for p in second]
        def orient(p, q, r):
            return (q[0]-p[0])*(r[1]-p[1]) - (q[1]-p[1])*(r[0]-p[0])
        def strict_inside(point, tri):
            signs = [orient(p,q,point) for p,q in zip(tri,tri[1:]+tri[:1])]
            return min(signs) > 1e-12 or max(signs) < -1e-12
        for p,q in zip(a,a[1:]+a[:1]):
            for r,s in zip(b,b[1:]+b[:1]):
                if orient(p,q,r)*orient(p,q,s) < -1e-20 and orient(r,s,p)*orient(r,s,q) < -1e-20:
                    return True
        ca = tuple(sum(p[i] for p in a)/3 for i in range(2))
        cb = tuple(sum(p[i] for p in b)/3 for i in range(2))
        return (any(strict_inside(p,b) for p in a) or any(strict_inside(p,a) for p in b)
                or strict_inside(ca,b) or strict_inside(cb,a))
    seen = set()
    for a, b in chain(tree.overlap(tree), coplanar_candidates()):
        if a >= b or set(triangles[a]) & set(triangles[b]):
            continue
        if (a, b) in seen:
            continue
        seen.add((a, b))
        candidates += 1
        first = [mesh.vertices[i].co for i in triangles[a]]
        second = [mesh.vertices[i].co for i in triangles[b]]
        crossing = crosses(first, second)
        coplanar = not crossing and coplanar_area_overlap(first, second)
        if not crossing and not coplanar:
            continue
        count += 1
        pa, pb = mesh.loop_triangles[a].polygon_index, mesh.loop_triangles[b].polygon_index
        slots = [mesh.polygons[pa].material_index, mesh.polygons[pb].material_index]
        labels = [region_names[i] if region_names and i < len(region_names) else str(i) for i in slots]
        region_pairs[" / ".join(sorted(labels))] += 1
        if len(examples) < sample_limit:
            examples.append({"triangles": [a, b], "polygons": [pa, pb],
                             "intersection_kind": "segment_crossing" if crossing else "coplanar_area_overlap",
                             "material_regions": labels,
                             "local_centroids": [list(sum((mesh.vertices[i].co for i in triangles[t]), Vector()) / 3) for t in (a, b)]})
    return {"nonadjacent_bvh_candidates": candidates, "nonadjacent_intersecting_triangle_pairs": count,
            "region_pair_counts": dict(region_pairs), "examples": examples,
            "method": "Per-object zero-epsilon BVH plus matching-plane 2D sweep candidates; finite edge/triangle crossings with interior segment t in (1e-6,1-1e-6), plus projected coplanar area overlap; shared-vertex adjacency excluded",
            "pass": count == 0}


def intersection_predicate_self_test():
    first = [(0, 0, 0), (1, 0, 0), (0, 1, 0)]
    cases = [
        ("noncoplanar_crossing", [(.25, .25, -1), (.25, .25, 1), (.75, .25, 0)], 1),
        ("parallel_separated", [(.1, .1, .1), (.8, .1, .1), (.1, .8, .1)], 0),
        ("coplanar_disjoint_with_overlapping_aabbs", [(.8, .8, 0), (1.8, .8, 0), (.8, 1.8, 0)], 0),
        ("coplanar_area_overlap", [(.2, .2, 0), (.6, .2, 0), (.2, .6, 0)], 1),
        ("coplanar_point_contact_only", [(1, 0, 0), (2, 0, 0), (1, 1, 0)], 0),
    ]
    results = []
    for name, second, expected in cases:
        mesh = bpy.data.meshes.new("QA_Predicate_" + name)
        mesh.from_pydata(first + second, [], [(0, 1, 2), (3, 4, 5)])
        mesh.update()
        count = self_intersections(mesh, sample_limit=0)["nonadjacent_intersecting_triangle_pairs"]
        bpy.data.meshes.remove(mesh)
        results.append({"case": name, "expected_pairs": expected, "actual_pairs": count, "pass": count == expected})
    return results


def graph_signature(mesh):
    data = {"vertices": len(mesh.vertices),
            "faces": [list(p.vertices) for p in mesh.polygons],
            "edges": [list(e.vertices) for e in mesh.edges]}
    return hashlib.sha256(json.dumps(data, separators=(",", ":")).encode()).hexdigest()


def loops_report(obj):
    loops = json.loads(obj.get("topology_loops", "{}"))
    mesh = obj.data
    edges = {tuple(sorted(e.vertices)) for e in mesh.edges}
    rows = []
    for name, ids in loops.items():
        valid_indices = all(0 <= i < len(mesh.vertices) for i in ids)
        cycle_edges = [tuple(sorted((a, b))) for a, b in zip(ids, ids[1:] + ids[:1])]
        present = sum(e in edges for e in cycle_edges)
        rows.append({"name": name, "vertices": len(ids), "cycle_edges_present": present,
                     "pass": valid_indices and len(ids) >= 8 and len(set(ids)) == len(ids) and present == len(ids)})
    def strip(first, second):
        a, b = set(loops.get(first, [])), set(loops.get(second, []))
        union = a | b
        faces = sum(len(p.vertices) == 4 and set(p.vertices) <= union
                    and len(set(p.vertices) & a) == 2 and len(set(p.vertices) & b) == 2 for p in mesh.polygons)
        return {"first": first, "second": second, "bridge_quads": faces,
                "pass": bool(a) and len(a) == len(b) and not a & b and faces == len(a)}
    sequences = []
    if obj.name.startswith("Torso_"):
        for side in ("L", "R"):
            sequences += [[n + "." + side for n in ("Shoulder_Socket", "Shoulder_Support", "Shoulder_Transition", "Upper_Arm", "Elbow_Upper_Support", "Elbow", "Elbow_Lower_Support", "Forearm", "Wrist_Upper_Support", "Wrist", "Palm_Heel", "Palm")],
                          [n + "." + side for n in ("Hip_Socket", "Hip_Upper_Support", "Hip_Transition", "Thigh", "Knee_Upper_Support", "Knee", "Knee_Lower_Support", "Shin", "Ankle_Upper_Support", "Ankle", "Foot_Ankle_Support", "Foot_Upper")]]
        sequences += [["Tail_Socket", "Tail_Base_Support", "Tail_Fullness"]]
    elif obj.name.startswith("Head_"):
        sequences += [["Muzzle_Socket", "Muzzle_Outer", "Muzzle_Edge_Support", "Muzzle_Pad"]]
        for side in ("L", "R"):
            sequences += [[n + "." + side for n in ("Ear_Socket", "Ear_Base_Support", "Ear_Lower_Round", "Ear_Fullness")]]
    # Routing curves have intermediate support rings. Verify complete direct
    # quad strips between every actual ring, and paths between named joints.
    sets = {name: frozenset(ids) for name, ids in loops.items()}
    representatives = {}
    for name, ids in sets.items():
        representatives.setdefault(ids, name)
    ring_names = list(representatives.values())
    ring_adjacency = {name: set() for name in ring_names}
    vertex_ring = {}
    for ids, name in representatives.items():
        for vertex in ids:
            vertex_ring.setdefault(vertex, set()).add(name)
    bridge_counts = Counter()
    for poly in mesh.polygons:
        if len(poly.vertices) != 4:
            continue
        counts = Counter(name for vertex in poly.vertices for name in vertex_ring.get(vertex, ()))
        candidates = [name for name, count in counts.items() if count == 2]
        for index, first in enumerate(candidates):
            for second in candidates[index + 1:]:
                if not sets[first] & sets[second] and set(poly.vertices) <= sets[first] | sets[second]:
                    bridge_counts[tuple(sorted((first, second)))] += 1
    strips = []
    for (first, second), count in bridge_counts.items():
        check = {"first": first, "second": second, "bridge_quads": count,
                 "pass": count == len(sets[first]) == len(sets[second])}
        if check["pass"]:
            strips.append(check)
            ring_adjacency[first].add(second)
            ring_adjacency[second].add(first)
    paths = []
    for sequence in sequences:
        for first, second in zip(sequence[:-1], sequence[1:]):
            a, b = representatives.get(sets.get(first)), representatives.get(sets.get(second))
            visited, pending = set(), [a] if a else []
            while pending:
                current = pending.pop()
                if current in visited:
                    continue
                visited.add(current)
                pending.extend(ring_adjacency[current] - visited)
            paths.append({"first": first, "second": second, "connected_by_complete_quad_strips": b in visited,
                          "pass": a is not None and b is not None and b in visited})
    muzzle_policy = None
    if obj.name.startswith("Head_"):
        regions = json.loads(obj.get("guoba_material_regions", "[]"))
        assigned = {regions[p.material_index] for p in mesh.polygons if p.material_index < len(regions)}
        forbidden_regions = sorted(tag for tag in assigned if "mouth" in tag.lower() or "throat" in tag.lower())
        forbidden_loops = sorted(name for name in loops if "lip" in name.lower() or "mouth" in name.lower() or "throat" in name.lower())
        dark_mouth_materials = sorted({mesh.materials[p.material_index].name for p in mesh.polygons
                                     if p.material_index < len(mesh.materials) and mesh.materials[p.material_index]
                                     and ("mouth" in mesh.materials[p.material_index].name.lower()
                                          or "throat" in mesh.materials[p.material_index].name.lower())})
        cavity_depth = float(obj.get("mouth_cavity_depth_design", 0))
        muzzle_policy = {"user_direction": "Closed cream muzzle and nose; no visible mouth opening or interior",
                         "assigned_regions": sorted(assigned), "forbidden_assigned_regions": forbidden_regions,
                         "forbidden_lip_cavity_loops": forbidden_loops,
                         "assigned_dark_mouth_materials": dark_mouth_materials,
                         "cavity_depth_metadata": cavity_depth,
                         "hidden_emitter_socket_allowed": True,
                         "pass": not forbidden_regions and not forbidden_loops and not dark_mouth_materials
                                 and cavity_depth == 0 and "muzzle" in assigned}
    return {"loop_count": len(rows), "cycles": rows, "support_strips": strips, "joint_ring_paths": paths,
            "closed_muzzle_policy": muzzle_policy,
            "pass": bool(rows) and all(r["pass"] for r in rows) and all(s["pass"] for s in strips) and all(p["pass"] for p in paths)
                    and (muzzle_policy is None or muzzle_policy["pass"])}


def evaluate(scene, max_levels=False, geometry_quality=False):
    bpy.context.window.scene = scene
    states = []
    objects = [o for o in scene.objects if o.type == "MESH" and not o.hide_render]
    if max_levels:
        for obj in objects:
            for mod in obj.modifiers:
                if mod.type in ("SUBSURF", "MULTIRES"):
                    states.append((mod, mod.levels))
                    mod.levels = max(mod.render_levels, mod.sculpt_levels if mod.type == "MULTIRES" else 0)
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    total = 0
    minimum = [float("inf")] * 3
    maximum = [float("-inf")] * 3
    rows = []
    for obj in objects:
        ev = obj.evaluated_get(graph)
        mesh = ev.to_mesh()
        mesh.calc_loop_triangles()
        total += len(mesh.loop_triangles)
        for vert in mesh.vertices:
            world = ev.matrix_world @ vert.co
            for axis in range(3):
                minimum[axis] = min(minimum[axis], world[axis])
                maximum[axis] = max(maximum[axis], world[axis])
        if geometry_quality:
            row = inspect_mesh(mesh)
            row["name"] = obj.name
            row["self_intersections"] = self_intersections(mesh, region_names=json.loads(obj.get("guoba_material_regions", "[]")))
            row["pass"] = row["pass"] and row["self_intersections"]["pass"]
            rows.append(row)
        ev.to_mesh_clear()
    for mod, level in states:
        mod.levels = level
    bpy.context.view_layer.update()
    return {"evaluated_triangles": total, "bounds_m": {"min": minimum, "max": maximum},
            "height_m": maximum[2] - minimum[2], "mesh_quality": rows}


def main():
    before = sha(BLEND)
    bpy.ops.wm.open_mainfile(filepath=str(BLEND))
    embedded = json.loads(bpy.data.texts["GuobaV2_Stage03_04_Config.json"].as_string())
    external = {"blockout": json.loads((SOURCE / "config/guoba_blockout.json").read_text()),
                "refined": json.loads((SOURCE / "config/guoba_refined.json").read_text()),
                "preview_shader": json.loads((SOURCE / "config/guoba_preview_shader.json").read_text())}
    provenance = embedded["provenance"]
    source_matches = {path: sha(SOURCE / path) == expected for path, expected in provenance["files"].items()}
    results = {"created_utc": datetime.now(timezone.utc).isoformat(), "blend": str(BLEND),
               "blend_sha256_before": before, "blender": bpy.app.version_string,
               "config_matches": {key: value == embedded[key] for key, value in external.items()},
               "source_fingerprints_match": source_matches,
               "armatures": len(bpy.data.armatures), "actions": len(bpy.data.actions),
               "scenes": [], "pose_index_compatibility": [],
               "limitations": ["Separate head at the neck is deliberate; eye/nose/prop meshes are allowed independent components",
                               "Self-intersection scan excludes shared-vertex triangle pairs and cross-object contact",
                               "No rig, weight or animation deformation test is claimed"]}
    results["intersection_predicate_self_test"] = intersection_predicate_self_test()
    budget = external["refined"]["budget_triangles"]
    signatures = {}
    refined_scenes = [s for s in bpy.data.scenes if s.name.endswith("_Refined")]
    selected_scenes = refined_scenes + [s for s in bpy.data.scenes if "Sculpt_Master" in s.name]
    for scene in selected_scenes:
        bpy.context.window.scene = scene
        bpy.context.view_layer.update()
        is_refined = scene in refined_scenes
        row = {"name": scene.name, "pose": scene.get("pose", "sculpt_master"),
               "viewport": evaluate(scene), "max_render_sculpt": evaluate(scene, True, True),
               "major_cages": []}
        if is_refined:
            pose = scene.get("pose")
            signatures[pose] = {}
            for prefix in ("Torso_Connected_", "Head_Connected_"):
                obj = next(o for o in scene.objects if o.name.startswith(prefix))
                cage = inspect_mesh(obj.data)
                cage["name"] = obj.name
                cage["quad_ratio_pass"] = cage["quad_ratio"] >= .90
                cage["self_intersections"] = self_intersections(obj.data, region_names=json.loads(obj.get("guoba_material_regions", "[]")))
                cage["loops"] = loops_report(obj)
                cage["pass"] = cage["pass"] and cage["quad_ratio_pass"] and cage["loops"]["pass"] and cage["self_intersections"]["pass"]
                signatures[pose][prefix] = {"graph_sha256": graph_signature(obj.data),
                                            "loop_metadata": obj.get("topology_loops")}
                row["major_cages"].append(cage)
        full = row["max_render_sculpt"]
        row["ground_pass"] = abs(full["bounds_m"]["min"][2]) < 1e-5
        row["height_pass"] = (abs(full["height_m"] - external["blockout"]["nominal_standing_height_m"]) < 1e-5
                              if is_refined and row["pose"] == "neutral" else True)
        row["pass"] = (full["evaluated_triangles"] <= budget and row["ground_pass"] and row["height_pass"]
                       and all(q["pass"] for q in full["mesh_quality"])
                       and all(c["pass"] for c in row["major_cages"]))
        results["scenes"].append(row)
    for prefix in ("Torso_Connected_", "Head_Connected_"):
        a = signatures.get("neutral", {}).get(prefix)
        b = signatures.get("seated", {}).get(prefix)
        results["pose_index_compatibility"].append({"role": prefix, "neutral": a, "seated": b,
                                                     "pass": a is not None and a == b})
    results["blend_sha256_after"] = sha(BLEND)
    results["blend_untouched"] = before == results["blend_sha256_after"]
    results["pass"] = (len(refined_scenes) == 2 and len(selected_scenes) == 3
                       and all(results["config_matches"].values()) and all(source_matches.values())
                       and results["blend_untouched"] and results["armatures"] == 0 and results["actions"] == 0
                       and all(s["pass"] for s in results["scenes"])
                       and all(t["pass"] for t in results["intersection_predicate_self_test"])
                       and all(p["pass"] for p in results["pose_index_compatibility"]))
    REPORT.write_text(json.dumps(results, indent=2), encoding="utf-8")
    print("INDEPENDENT_QA", json.dumps({"pass": results["pass"], "report": str(REPORT),
                                       "scenes": [{"name": s["name"], "pass": s["pass"], "max_triangles": s["max_render_sculpt"]["evaluated_triangles"]} for s in results["scenes"]],
                                       "index_compatibility": [p["pass"] for p in results["pose_index_compatibility"]]}), flush=True)


if __name__ == "__main__":
    main()
