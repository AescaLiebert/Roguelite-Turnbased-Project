"""Guoba v2 stages 1-2: deterministic, editable clay construction only.

Run in an isolated Blender process (not an unsaved interactive scene):
blender --background --factory-startup --python build_blockout.py -- --render

Head/body profile cages remain low resolution with unapplied subdivision.
Neutral and seated are construction previews, not an animation rig.
"""
from __future__ import annotations

import argparse
import hashlib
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
DEFAULT_ARTIFACTS = PROJECT / "Artifacts/Summons/Guoba-v2/Stage01-02"
OWNER = "GuobaV2_Stage02"


def args():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, default=SOURCE / "config/guoba_blockout.json")
    parser.add_argument("--output", type=Path, default=SOURCE / "guoba_blockout.blend")
    parser.add_argument("--artifacts", type=Path, default=DEFAULT_ARTIFACTS)
    parser.add_argument("--render", action="store_true")
    parser.add_argument("--pose", choices=["all", "neutral", "seated"], default="all")
    parser.add_argument("--view", choices=["all", "front", "side", "back", "three_quarter", "reference"], default="all")
    return parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])


def srgb_to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def material(name, color, roughness=0.9):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    rgba = (*[srgb_to_linear(c) for c in color], 1.0)
    mat.diffuse_color = rgba
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = rgba
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Specular IOR Level"].default_value = 0.12
    mat["scope"] = "Neutral review clay; not final look development"
    return mat


def collection(scene, name):
    col = bpy.data.collections.new(name)
    scene.collection.children.link(col)
    col["generator"] = OWNER
    return col


def mesh_object(col, name, vertices, faces, mat, levels=2):
    data = bpy.data.meshes.new(name + "_Cage")
    data.from_pydata(vertices, [], faces)
    data.update()
    obj = bpy.data.objects.new(name, data)
    col.objects.link(obj)
    obj["generator"] = OWNER
    obj["stage"] = "02 / construction mesh; not production deformation topology"
    obj.data.materials.append(mat)
    for face in data.polygons:
        face.use_smooth = True
    if levels:
        mod = obj.modifiers.new("Editable_Silhouette_Subdivision", "SUBSURF")
        mod.subdivision_type = "CATMULL_CLARK"
        mod.levels = levels
        mod.render_levels = levels
    return obj


def signed_power(value, exponent):
    return math.copysign(abs(value) ** exponent, value)


def profile_volume(col, name, center, profile, mat, segments, levels, exponent=1.0):
    """Closed quad ring loft. Profile rows are z, radius_x, radius_y, center_y."""
    verts = []
    for z, rx, ry, cy in profile:
        for j in range(segments):
            a = j * math.tau / segments
            verts.append((rx * signed_power(math.cos(a), exponent), cy + ry * signed_power(math.sin(a), exponent), z))
    faces = []
    for row in range(len(profile) - 1):
        for j in range(segments):
            a = row * segments + j
            b = row * segments + (j + 1) % segments
            faces.append((a, b, b + segments, a + segments))
    bottom = len(verts)
    verts.append((0, profile[0][3], profile[0][0] - 0.002))
    top = len(verts)
    verts.append((0, profile[-1][3], profile[-1][0] + 0.002))
    for j in range(segments):
        faces.append((bottom, (j + 1) % segments, j))
        faces.append((top, (len(profile) - 1) * segments + j, (len(profile) - 1) * segments + (j + 1) % segments))
    obj = mesh_object(col, name, verts, faces, mat, levels)
    obj.location = center
    return obj


def ellipsoid(col, name, center, radius, mat, levels=1, exponent=1.0, flatten_bottom=False):
    profile = []
    for i in range(1, 12):
        a = -math.pi / 2 + i * math.pi / 12
        z = signed_power(math.sin(a), exponent)
        if flatten_bottom:
            z = max(z, -0.70)
        r = abs(math.cos(a)) ** exponent
        profile.append((z * radius[2], r * radius[0], r * radius[1], 0.0))
    return profile_volume(col, name, center, profile, mat, 24, levels, exponent)


def orient_between(obj, start, end):
    obj.location = (Vector(start) + Vector(end)) * 0.5
    obj.rotation_euler = (Vector(end) - Vector(start)).to_track_quat("Z", "Y").to_euler()


def limb(col, name, start, end, rx, ry, mat, levels):
    length = (Vector(end) - Vector(start)).length
    profile = [
        (-length * .55, rx * .28, ry * .28, 0),
        (-length * .48, rx * .74, ry * .74, 0),
        (-length * .30, rx * .98, ry * .98, 0),
        (length * .12, rx, ry, 0),
        (length * .40, rx * .85, ry * .85, 0),
        (length * .52, rx * .50, ry * .50, 0),
        (length * .55, rx * .18, ry * .18, 0),
    ]
    obj = profile_volume(col, name, (0, 0, 0), profile, mat, 24, levels)
    orient_between(obj, start, end)
    return obj


def empty(col, name, location, size=.08, parent=None):
    obj = bpy.data.objects.new(name, None)
    col.objects.link(obj)
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = size
    obj.location = location
    obj.parent = parent
    obj["generator"] = OWNER
    return obj


def chili_volume(col, cfg, center, mat, stem_mat, levels):
    prop = empty(col, "Chili_Independent_Pivot", center)
    prop["note"] = "Separate prop; attach to hands in a later rigging stage. Not a scarf."
    length = cfg["length"]
    girth = cfg["girth"]
    curve = cfg["curve"]
    # A broad asymmetric curved pepper: rounded stem end, fuller belly, long fine tip.
    rings = [(0, .16), (.025, .58), (.08, .86), (.18, 1), (.32, .98), (.48, .86), (.64, .66), (.78, .43), (.90, .22), (.98, .055), (1, .008)]
    verts = []
    sides = 24
    for t, r in rings:
        x = (t - .5) * length
        z = -curve * math.sin(t * math.pi) + .065 * t
        y = -.025 * math.sin(t * math.pi)
        for j in range(sides):
            a = j * math.tau / sides
            verts.append((x, y + girth * .42 * r * math.cos(a), z + girth * .50 * r * math.sin(a)))
    faces = []
    for i in range(len(rings) - 1):
        for j in range(sides):
            faces.append((i * sides + j, i * sides + (j + 1) % sides, (i + 1) * sides + (j + 1) % sides, (i + 1) * sides + j))
    faces.append(tuple(reversed(range(sides))))
    faces.append(tuple((len(rings) - 1) * sides + j for j in range(sides)))
    obj = mesh_object(col, "Chili_Pepper_Blockout", verts, faces, mat, levels)
    obj.parent = prop
    stem = limb(col, "Chili_Stem_Blockout", (-length * .5, 0, 0), (-length * .55, .005, .17), .034, .029, stem_mat, 1)
    stem.parent = prop
    for sign, label in [(-1, "L"), (1, "R")]:
        x = sign * cfg["hand_attachment_x"]
        t = x / length + .5
        marker = empty(col, "Chili_Hand_Attachment." + label, (x, .055, -curve * math.sin(t * math.pi) - .03), parent=prop)
        marker["note"] = "Positional planning marker, not a constraint or bone"
    return prop


def surface_guides(col, center, cfg, mat):
    """Optional construction lines projected onto the head. Not painted textures."""
    guides = []
    width = cfg["width"] * .5
    height = cfg["height"] * .5
    depth = cfg["depth"] * .5

    def head_front(x, z):
        q = max(.04, 1 - (x / (width * 1.04)) ** 2 - ((z - center[2]) / (height * 1.06)) ** 2)
        return center[1] - depth * math.sqrt(q) * cfg["front_flattening"] - .014

    def ellipse_curve(name, cx, cz, rx, rz):
        curve = bpy.data.curves.new(name, "CURVE")
        curve.dimensions = "3D"
        curve.resolution_u = 1
        curve.bevel_depth = .006
        curve.bevel_resolution = 2
        spline = curve.splines.new("POLY")
        spline.points.add(63)
        for i, p in enumerate(spline.points):
            a = math.tau * i / 64
            x = cx + rx * math.cos(a)
            z = cz + rz * math.sin(a)
            p.co = (x, head_front(x, z), z, 1)
        spline.use_cyclic_u = True
        obj = bpy.data.objects.new(name, curve)
        col.objects.link(obj)
        curve.materials.append(mat)
        obj["generator"] = OWNER
        obj["scope"] = "Optional removable placement guide, not finished facial marking"
        guides.append(obj)

    for sign, label in [(-1, "L"), (1, "R")]:
        ellipse_curve("GUIDE_Eye_Placement." + label, sign * cfg["eye_spacing"] / 2, center[2] - .035, .075, .09)
        ellipse_curve("GUIDE_Mask_Boundary." + label, sign * cfg["eye_spacing"] / 2, center[2] - .045, .155, .145)
    ellipse_curve("GUIDE_Forehead_Marking", 0, center[2] + .22, .105, .115)
    return guides


def build_character(scene, config, pose_name, clay, guide_mat):
    pose = config["poses"][pose_name]
    col = collection(scene, "GuobaV2_" + pose_name + "_Construction")
    guides_col = collection(scene, "GuobaV2_" + pose_name + "_Optional_Landmarks")
    helpers = collection(scene, "GuobaV2_" + pose_name + "_Helpers")
    parts = []
    levels = config["subdivision_levels"]
    segments = config["radial_segments"]
    h = config["head"]
    b = config["body"]
    l = config["limbs"]
    hc = pose["head_center"]
    bc = pose["body_center"]
    rx, ry, rz = h["width"] / 2, h["depth"] / 2, h["height"] / 2
    head_profile = [
        (-1.00, .14, .18, -.015), (-.93, .48, .54, -.018),
        (-.76, .78, .79, -.020), (-.49, .96, .96, -.012),
        (-.16, 1.02, 1.00, 0), (.18, .98, .97, .008),
        (.49, .88, .88, .012), (.74, .68, .70, .012),
        (.92, .41, .43, .008), (1.00, .12, .14, 0),
    ]
    hp = [(z * rz, x * rx * (h["cheek_fullness"] if z < 0 else 1), y * ry, cy) for z, x, y, cy in head_profile]
    head = profile_volume(col, "Head_Broad_Cheek_Cage", hc, hp, clay, segments, levels, .88)
    for v in head.data.vertices:
        if v.co.y < 0:
            v.co.y *= h["front_flattening"]
    parts.append(head)
    bx, by, bz = b["width"] / 2, b["depth"] / 2, b["height"] * pose["belly_compression"] / 2
    bp = [(-1, .13, .16, 0), (-.94, .48, .52, 0), (-.76, .78, .79, -.005),
          (-.47, .98, .95, -.018), (-.12, 1.02, 1, -.024), (.23, .95, .96, -.014),
          (.54, .77, .80, 0), (.80, .53, .60, .012), (.96, .30, .36, .012), (1, .10, .13, 0)]
    bp = [(z * bz, x * bx * (b["belly_fullness"] if z < .3 else 1), y * by, cy) for z, x, y, cy in bp]
    parts.append(profile_volume(col, "Torso_Pear_Belly_Cage", bc, bp, clay, segments, levels, .9))

    # One continuous shallow muzzle pad, with two soft lower lobes and no long snout.
    bpy.context.view_layer.update()
    evaluated_head = head.evaluated_get(bpy.context.evaluated_depsgraph_get())
    muzzle_z = hc[2] - rz * .49
    hit, head_front, _, _ = evaluated_head.ray_cast(Vector((0, -3, muzzle_z - hc[2])), Vector((0, 1, 0)))
    if not hit:
        raise ValueError("Cannot locate head surface for muzzle")
    muzzle_depth = h["muzzle_depth"]
    muzzle_center = (0, hc[1] + head_front.y + muzzle_depth - h["muzzle_projection"], muzzle_z)
    muzzle = ellipsoid(col, "Muzzle_Shallow_Lobed_Pad", muzzle_center,
                       (h["muzzle_width"] / 2, muzzle_depth, h["muzzle_height"] / 2), clay, levels, .85)
    for v in muzzle.data.vertices:
        if v.co.z < -.01:
            v.co.z += .020 * math.exp(-((v.co.x / .062) ** 2)) * min(1, -v.co.z / .08)
    parts.append(muzzle)
    nose = ellipsoid(col, "Nose_Small_Rounded_Triangle", (0, muzzle_center[1] - muzzle_depth * .98, muzzle_center[2] + .032), (.052, .022, .035), clay, 1)
    for v in nose.data.vertices:
        v.co.x *= .75 + .35 * (v.co.z / .035)
    parts.append(nose)

    for sign, label in [(-1, "L"), (1, "R")]:
        ear_center = (sign * h["ear_spread"], hc[1] + .012, hc[2] + rz * .86)
        ear = ellipsoid(col, "Ear_Shallow_Disc." + label, ear_center, (h["ear_diameter"] / 2, h["ear_thickness"] / 2, h["ear_diameter"] * .54), clay, levels, .82)
        ear.rotation_euler[1] = math.radians(sign * -11)
        ear.rotation_euler[2] = math.radians(sign * -10)
        parts.append(ear)

        if pose_name == "neutral":
            shoulder = (sign * bx * .755, -.005, bc[2] + bz * .53)
            arm_direction = Vector((sign * .38, -.025, -.925)).normalized()
            wrist = Vector(shoulder) + arm_direction * l["arm_length"]
            palm_center = wrist + Vector((sign * .015, -.02, -.035))
            foot_center = (sign * pose["feet_spread"], -.075, .145)
            hip = (sign * pose["feet_spread"], .015, .16 + l["leg_length"])
            ankle = (sign * pose["feet_spread"], -.005, .16)
        else:
            shoulder = (sign * bx * .764, -.015, bc[2] + bz * .53)
            wrist = (sign * .380, -.370 - pose["arm_reach_forward"] * .30, bc[2] + .035)
            palm_center = (sign * .345, -.540, bc[2] + .065)
            foot_center = (sign * pose["feet_spread"], -.365, .275)
            hip = (sign * .300, .025, .38)
            leg_direction = Vector((sign * .130, -.260, -.100)).normalized()
            ankle = Vector(hip) + leg_direction * l["leg_length"]
        parts.append(limb(col, "Arm_Tapered_Volume." + label, wrist, shoulder, l["arm_width"] / 2, l["arm_width"] * .48, clay, levels))
        palm = ellipsoid(col, "Hand_Palm_Blockout." + label, palm_center, (l["hand_width"] / 2, .115, .145), clay, levels, .82)
        palm.rotation_euler[1] = math.radians(sign * 10)
        parts.append(palm)
        parts.append(limb(col, "Leg_Short_Stub." + label, ankle, hip, .165, .155, clay, levels))
        foot = ellipsoid(col, "Foot_Flat_Sole_Rounded_Toe." + label, foot_center, (l["foot_width"] / 2, l["foot_length"] / 2, l["foot_height"] / 2), clay, levels, .72, True)
        foot.rotation_euler[0] = math.radians(pose["foot_pitch_degrees"])
        foot.rotation_euler[2] = math.radians(sign * -8 if pose_name == "seated" else sign * -4)
        parts.append(foot)
        empty(helpers, "Hand_Attachment_Plan." + label, palm_center)
    tail_cfg = config["tail"]
    parts.append(ellipsoid(col, "Tail_Low_Pelvis_Nub", (0, bc[1] + by * .97, bc[2] - bz * .49),
                           (tail_cfg["width"] / 2, tail_cfg["depth"] / 2, tail_cfg["height"] / 2), clay, levels, .85))

    if pose_name == "seated":
        chili_center = (0, -.555, bc[2] + .28)
        chili = chili_volume(col, config["chili"], chili_center, clay, clay, levels)
        parts.extend([obj for obj in col.objects if obj.type == "MESH" and obj not in parts])
    else:
        chili = chili_volume(col, config["chili"], (1.42, 0, .82), clay, clay, levels)
        # A parked prop remains editable but does not contaminate the neutral silhouette.
        for child in chili.children_recursive:
            child.hide_render = True
            child.hide_viewport = True
        chili.hide_viewport = True
    guides = surface_guides(guides_col, hc, h, guide_mat)
    for guide in guides:
        guide.hide_render = True
        guide.hide_viewport = True
    root = empty(helpers, "GuobaV2_" + pose_name + "_Root", (0, 0, 0), .15)
    root["config"] = "//config/guoba_blockout.json"
    root["pose_preview"] = "Independent construction layout; not a rig or animation"
    scale = config["nominal_standing_height_m"] / 2.36
    root.scale = (scale,) * 3
    for subcol in (col, guides_col, helpers):
        for obj in subcol.objects:
            if obj != root and obj.parent is None:
                obj.parent = root
    empty(helpers, "Ground_Contact_Plan", (0, 0, 0), .15, root)
    empty(helpers, "Mouth_Emission_Plan", (0, muzzle_center[1] - muzzle_depth - .03, muzzle_center[2] - .035), .07, root)
    scene["pose"] = pose_name
    scene["reference_confidence"] = "seated: game footage and image 1 / neutral: provisional fan-art guide"
    scene["scope"] = "Stages 1-2 clay construction only"
    return {"scene": scene, "parts": parts, "guides": guides, "root": root, "scale": scale, "pose": pose_name}


def aim(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat("-Z", "Y").to_euler()


def studio(scene, scale, pose_name, config):
    scene.render.engine = "CYCLES"
    scene.cycles.samples = config["render"]["samples"]
    scene.cycles.use_denoising = True
    scene.cycles.device = "CPU"
    # CPU Cycles is deterministic and avoids depending on workstation GPU selection.
    scene.render.resolution_x = config["render"]["resolution"]
    scene.render.resolution_y = config["render"]["resolution"]
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.film_transparent = config["render"]["transparent"]
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    world = bpy.data.worlds.new("GuobaV2_" + pose_name + "_StudioWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (.70, .75, .85, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = .28
    scene.world = world
    stage = collection(scene, "GuobaV2_" + pose_name + "_ReviewStudio")
    for name, pos, energy, size in [
        ("Key", (-3.5, -4.5, 6), 450, 4.0),
        ("Fill", (3.4, -2, 3.5), 220, 3.5),
        ("Rim", (1.0, 3.5, 4.2), 420, 3.0),
    ]:
        data = bpy.data.lights.new("Studio_" + name, "AREA")
        data.energy = energy * scale * scale
        data.shape = "DISK"
        data.size = size * scale
        obj = bpy.data.objects.new("Studio_" + name, data)
        stage.objects.link(obj)
        obj.location = Vector(pos) * scale
        aim(obj, Vector((0, 0, 1.0)) * scale)
    cam_data = bpy.data.cameras.new("GuobaV2_" + pose_name + "_ReviewCamera")
    cam = bpy.data.objects.new(cam_data.name, cam_data)
    stage.objects.link(cam)
    cam_data.clip_start = .01
    cam_data.clip_end = 100
    scene.camera = cam
    if bpy.context.window:
        bpy.context.window.scene = scene
        for area in bpy.context.screen.areas:
            if area.type == "VIEW_3D":
                area.spaces.active.region_3d.view_perspective = "CAMERA"
                area.spaces.active.shading.type = "MATERIAL"
    return cam


def camera_view(entry, view):
    cam = entry["scene"].camera
    seated = entry["pose"] == "seated"
    scale = entry["scale"]
    target = Vector((0, -.025, 1.04 if seated else 1.18)) * scale
    positions = {
        "front": (0, -7, target.z / scale),
        "side": (7, 0, target.z / scale),
        "back": (0, 7, target.z / scale),
        "three_quarter": (4.5, -7, 3.45 if seated else 3.7),
        "reference": (3.35, -7, 3.35),
    }
    cam.location = Vector(positions[view]) * scale
    aim(cam, target)
    cam.data.type = "PERSP" if view == "reference" else "ORTHO"
    cam.data.ortho_scale = (2.65 if seated else 2.80) * scale
    cam.data.lens = 64
    cam.data.sensor_width = 36


def bounds(objects, depsgraph):
    points = []
    for obj in objects:
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        points.extend(evaluated.matrix_world @ vertex.co for vertex in mesh.vertices)
        evaluated.to_mesh_clear()
    return {"min": [min(p[i] for p in points) for i in range(3)], "max": [max(p[i] for p in points) for i in range(3)]}


def normalize_and_ground(entries, config):
    """Keep the configured standing height exact and both poses on the ground."""
    neutral = entries[0]
    bpy.context.window.scene = neutral["scene"]
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    neutral_bounds = bounds(neutral["parts"], graph)
    actual_height = neutral_bounds["max"][2] - neutral_bounds["min"][2]
    correction = config["nominal_standing_height_m"] / actual_height
    for entry in entries:
        bpy.context.window.scene = entry["scene"]
        entry["scale"] *= correction
        entry["root"].scale = (entry["scale"],) * 3
        bpy.context.view_layer.update()
        graph = bpy.context.evaluated_depsgraph_get()
        bbox = bounds(entry["parts"], graph)
        entry["root"].location.z = -bbox["min"][2]
        entry["ground_offset_m"] = -bbox["min"][2]
        # Put the contact marker at world zero independently of the root offset.
        for obj in entry["scene"].objects:
            if obj.name.startswith("Ground_Contact_Plan"):
                obj.location.z = -entry["root"].location.z / entry["scale"]
        bpy.context.view_layer.update()


def project_guides(entry):
    """Place removable curves on the evaluated head rather than a proxy sphere."""
    bpy.context.window.scene = entry["scene"]
    for guide in entry["guides"]:
        guide.hide_viewport = False
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    head = next(obj for obj in entry["parts"] if obj.name.startswith("Head_"))
    evaluated = head.evaluated_get(graph)
    head_inverse = evaluated.matrix_world.inverted()
    for guide in entry["guides"]:
        guide_inverse = guide.matrix_world.inverted()
        for spline in guide.data.splines:
            for point in spline.points:
                local = head_inverse @ (guide.matrix_world @ Vector(point.co[:3]))
                found, location, normal, _ = evaluated.ray_cast(Vector((local.x, -3, local.z)), Vector((0, 1, 0)))
                if not found:
                    raise ValueError("Head projection missed for " + guide.name)
                position = guide_inverse @ (evaluated.matrix_world @ (location + normal * .008))
                point.co = (*position, 1)
    for guide in entry["guides"]:
        guide.hide_viewport = True
    bpy.context.view_layer.update()


def validate(entry, config):
    scene = entry["scene"]
    if bpy.context.window:
        bpy.context.window.scene = scene
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    counts = []
    for obj in entry["parts"]:
        ev = obj.evaluated_get(depsgraph)
        mesh = ev.to_mesh()
        mesh.calc_loop_triangles()
        counts.append({"name": obj.name, "cage_vertices": len(obj.data.vertices), "cage_faces": len(obj.data.polygons), "evaluated_triangles": len(mesh.loop_triangles)})
        if not all(math.isfinite(v) for vertex in mesh.vertices for v in vertex.co):
            raise ValueError("Non-finite geometry: " + obj.name)
        ev.to_mesh_clear()
    total = sum(row["evaluated_triangles"] for row in counts)
    if total > config["budget_triangles"]:
        raise ValueError(f"{entry['pose']} over budget: {total}")
    face_parts = [obj for obj in entry["parts"] if not obj.name.startswith("Chili_")]
    bbox = bounds(face_parts, depsgraph)
    if abs(bbox["min"][2]) > 1e-5:
        raise ValueError("Ground contact not normalized: " + entry["pose"])
    return {"pose": entry["pose"], "status": "PASS", "evaluated_triangles": total,
            "budget_triangles": config["budget_triangles"], "budget_includes": "All visible character and chili meshes after subdivision; no outline exists at this stage",
            "bounds_m": bbox, "ground_offset_m": entry["ground_offset_m"], "mesh_count": len(counts), "parts": counts,
            "production_topology": False, "rigged": False, "textures": 0,
            "known_limitations": ["Construction parts overlap; connected deformation topology belongs to stage 4", "Neutral anatomy and side/back proportions remain provisional", "Hand/chili contact is a placement study; not constraint-driven"]}


def reference_planes(entry):
    """Embed source images for viewport checking; never render them as model textures."""
    scene = entry["scene"]
    col = collection(scene, "GuobaV2_" + entry["pose"] + "_ReferenceImages")
    for name, path, x in [
        ("Reference_01_Seated_Primary", SOURCE / "references/originals/01_seated_color.png", -2.2),
        ("Reference_02_Turnaround_Fanart_Provisional", SOURCE / "references/originals/02_fanart_turnaround.png", 2.4),
    ]:
        # The reference-preparation module may finish after the first modeling run.
        if not path.exists():
            continue
        image = bpy.data.images.load(str(path), check_existing=True)
        image.pack()
        obj = bpy.data.objects.new(name, None)
        col.objects.link(obj)
        obj.empty_display_type = "IMAGE"
        obj.data = image
        obj.empty_display_size = 2.1 * entry["scale"]
        obj.rotation_euler = (math.pi / 2, 0, 0)
        obj.location = (x * entry["scale"], .8 * entry["scale"], 1.2 * entry["scale"])
        obj.hide_render = True
        obj["scope"] = "Reference image only; not a surface texture"


def main():
    opt = args()
    config = json.loads(opt.config.read_text(encoding="utf-8-sig"))
    if not 0 <= config["subdivision_levels"] <= 3:
        raise ValueError("Blockout subdivision must be between 0 and 3; use measured refinement at later stages")
    if config["nominal_standing_height_m"] <= 0 or config["radial_segments"] < 8:
        raise ValueError("Height must be positive and radial_segments must be at least 8")
    config_hash = hashlib.sha256(opt.config.read_bytes()).hexdigest()
    opt.artifacts.mkdir(parents=True, exist_ok=True)
    render_dir = opt.artifacts / "Renders"
    render_dir.mkdir(parents=True, exist_ok=True)
    opt.output.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    clay = material("GuobaV2_Review_Clay_Only", config["clay"]["color_srgb"], config["clay"]["roughness"])
    guide_mat = material("GuobaV2_Removable_Construction_Guide", (.26, .25, .23))
    entries = []
    reports = []
    for pose in ("neutral", "seated"):
        scene = bpy.data.scenes.new("GuobaV2_" + pose.title() + "_Clay")
        bpy.context.window.scene = scene
        entry = build_character(scene, config, pose, clay, guide_mat)
        entries.append(entry)
    normalize_and_ground(entries, config)
    for entry in entries:
        pose = entry["pose"]
        scene = entry["scene"]
        project_guides(entry)
        studio(scene, entry["scale"], pose, config)
        camera_view(entry, "three_quarter")
        reference_planes(entry)
        reports.append(validate(entry, config))
    # Remove only the empty startup scene in this isolated process.
    for scene in list(bpy.data.scenes):
        if scene not in [entry["scene"] for entry in entries] and not scene.objects:
            bpy.data.scenes.remove(scene)
    render_manifest_path = opt.artifacts / "render_manifest.json"
    render_manifest = json.loads(render_manifest_path.read_text()) if render_manifest_path.exists() else {}
    if opt.render:
        for entry in entries:
            if opt.pose not in ("all", entry["pose"]):
                continue
            views = ("front", "side", "back", "three_quarter")
            if entry["pose"] == "seated":
                views += ("reference",)
            for view in views:
                if opt.view not in ("all", view):
                    continue
                camera_view(entry, view)
                entry["scene"].render.filepath = str(render_dir / f"{entry['pose']}_{view}_clay.png")
                bpy.ops.render.render(write_still=True, scene=entry["scene"].name)
                render_manifest[Path(entry["scene"].render.filepath).name] = {"config_sha256": config_hash, "pose": entry["pose"], "view": view, "kind": "clay"}
                print("RENDER_OK", entry["pose"], view, flush=True)
            if opt.view == "all":
                camera_view(entry, "front")
                for guide in entry["guides"]:
                    guide.hide_render = False
                    guide.hide_viewport = False
                entry["scene"].render.filepath = str(render_dir / f"{entry['pose']}_front_landmarks.png")
                bpy.ops.render.render(write_still=True, scene=entry["scene"].name)
                render_manifest[Path(entry["scene"].render.filepath).name] = {"config_sha256": config_hash, "pose": entry["pose"], "view": "front", "kind": "removable_landmark_guides"}
                for guide in entry["guides"]:
                    guide.hide_render = True
                    guide.hide_viewport = True
            camera_view(entry, "three_quarter")
        render_manifest_path.write_text(json.dumps(render_manifest, indent=2), encoding="utf-8")
    bpy.context.window.scene = entries[1]["scene"]
    config_text = bpy.data.texts.new("GuobaV2_Blockout_Configuration.json")
    config_text.write(json.dumps(config, indent=2))
    notes = bpy.data.texts.new("READ_ME_Stage02")
    notes.write("Guoba v2 / STEP 2 CLAY BLOCKOUT\nTwo scenes: seated (primary reference), neutral (provisional).\nUnapplied subdivision on editable construction cages.\nNo final textures, toon shader, sculpt detail, rig or animation.\nOptional_Landmarks collections contain removable placement curves, hidden by default.\nChili is an independent parented prop with hand-planning empties.\nDimensions in config are starting values. Regenerate in a new Blender process.\nManual edits to generated file will be replaced on rebuilding; save a separate review copy.\nSee references/reference_bible.md and README.md alongside this file.\n")
    # Save to a new same-directory file first; then replace atomically. This avoids
    # Windows/Blender overwrite-rename errors and preserves the previous review copy.
    if opt.output.exists():
        previous = opt.artifacts / "Previous"
        previous.mkdir(exist_ok=True)
        shutil.copy2(opt.output, previous / "guoba_blockout.previous.blend")
    staging = opt.output.with_name(opt.output.stem + ".build-" + uuid.uuid4().hex[:8] + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=str(staging))
    os.replace(staging, opt.output)
    report = {"asset": "Guoba-v2", "stage": "01-02", "blender": bpy.app.version_string,
              "config_sha256": config_hash,
              "blend": str(opt.output), "scenes": reports,
              "scope_checks": {"final_textures": False, "toon_shader": False, "sculpt_detail": False, "armatures": len(bpy.data.armatures), "actions": len(bpy.data.actions), "unity_assets_changed": False},
              "comparison": "Clay blockout review; likeness is provisional and is not a claim of final accuracy"}
    (opt.artifacts / "blockout_validation.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print("BLOCKOUT_COMPLETE", json.dumps({"blend": str(opt.output), "triangle_counts": {r["pose"]: r["evaluated_triangles"] for r in reports}}), flush=True)


if __name__ == "__main__":
    main()
