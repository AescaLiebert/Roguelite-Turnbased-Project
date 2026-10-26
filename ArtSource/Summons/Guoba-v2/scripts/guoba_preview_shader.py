"""Stages 03-04 Guoba procedural EEVEE look proof, not final texture/shading.

Public interface::
    result = apply_preview(entry, blockout_config, shader_config)
    # result == {"materials": {region: bpy.types.Material}, "report": {...}}

Entry requires scene, root, parts and pose. Coordinates are root-local (-Y front,
Z up); optional entry['anchors'] overrides the corresponding construction
centres/radii. Existing polygon material indices are retained. Region tags are
read from material['guoba_region'], obj['guoba_material_regions'] or slot names.

The shared make_group() exposes Show Base and Clay Override diagnostic inputs.
No mesh, image, UV, light, camera or Unity asset is created by apply_preview().
"""
from __future__ import annotations

import hashlib
import json
import math
import re
from pathlib import Path

import bpy
from mathutils import Euler, Vector

OWNER = "GuobaV2_Stage04_ProceduralPreview"
GROUP_NAME = "GuobaV2_Preview_WhiteDiffuse_Toon"
DEFAULT_CONFIG = Path(__file__).resolve().parents[1] / "config/guoba_preview_shader.json"


def load_config(path=DEFAULT_CONFIG):
    with Path(path).open(encoding="utf-8-sig") as stream:
        return json.load(stream)


def _hash(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(",", ":")).encode()).hexdigest()


def _linear(value):
    return value / 12.92 if value <= 0.04045 else ((value + 0.055) / 1.055) ** 2.4


def rgba(srgb):
    return (*(_linear(float(c)) for c in srgb[:3]), 1.0)


class _Nodes:
    """Small node construction helper; constants remain visible and editable."""
    def __init__(self, tree):
        self.tree = tree
        self.nodes = tree.nodes
        self.links = tree.links
        self.index = 0

    def node(self, kind, label=""):
        node = self.nodes.new(kind)
        node.label = label
        if label:
            node.name = label
        node.location = ((self.index % 7) * 205, -(self.index // 7) * 150)
        self.index += 1
        return node

    def assign(self, socket, value):
        if isinstance(value, bpy.types.NodeSocket):
            self.links.new(value, socket)
        else:
            socket.default_value = value

    def math(self, op, a, b=None, label=""):
        node = self.node("ShaderNodeMath", label or op.title())
        node.operation = op
        self.assign(node.inputs[0], a)
        if b is not None:
            self.assign(node.inputs[1], b)
        return node.outputs[0]

    def vector(self, op, a, b=None, label=""):
        node = self.node("ShaderNodeVectorMath", label or op.title())
        node.operation = op
        self.assign(node.inputs[0], a)
        if b is not None:
            self.assign(node.inputs[1], b)
        return node.outputs["Value"] if op == "DOT_PRODUCT" else node.outputs["Vector"]

    def mix(self, a, b, fac, label=""):
        node = self.node("ShaderNodeMixRGB", label or "Palette Mix")
        node.blend_type = "MIX"
        self.assign(node.inputs[0], fac)
        self.assign(node.inputs[1], a)
        self.assign(node.inputs[2], b)
        return node.outputs["Color"]

    def ramp(self, value, low, high, label="Smooth Boundary"):
        node = self.node("ShaderNodeMapRange", label)
        node.clamp = True
        node.interpolation_type = "SMOOTHSTEP"
        self.assign(node.inputs["Value"], value)
        node.inputs["From Min"].default_value = low
        node.inputs["From Max"].default_value = high
        node.inputs["To Min"].default_value = 0
        node.inputs["To Max"].default_value = 1
        return node.outputs["Result"]

    def ellipse(self, x, z, cx, cz, rx, rz, softness=.025, label="Ellipse", rotation=0):
        dx = self.math("SUBTRACT", x, cx)
        dz = self.math("SUBTRACT", z, cz)
        if rotation:
            angle = math.radians(rotation)
            cosine, sine = math.cos(angle), math.sin(angle)
            # Inverse rotation of the sampling coordinates rotates the drawn
            # ellipse without changing root/anatomy anchoring.
            rotated_x = self.math("ADD", self.math("MULTIPLY", dx, cosine), self.math("MULTIPLY", dz, sine))
            rotated_z = self.math("SUBTRACT", self.math("MULTIPLY", dz, cosine), self.math("MULTIPLY", dx, sine))
            dx, dz = rotated_x, rotated_z
        dx = self.math("DIVIDE", dx, max(rx, .00001))
        dz = self.math("DIVIDE", dz, max(rz, .00001))
        d = self.math("ADD", self.math("MULTIPLY", dx, dx), self.math("MULTIPLY", dz, dz))
        return self.math("SUBTRACT", 1, self.ramp(d, 1 - softness, 1 + softness, label))

    def split(self, vector, label="Local Coordinates"):
        node = self.node("ShaderNodeSeparateXYZ", label)
        self.assign(node.inputs["Vector"], vector)
        return tuple(node.outputs[axis] for axis in "XYZ")


def make_group(shader_config=None, name=GROUP_NAME):
    """Return the shared EEVEE toon group, reusing a matching configuration."""
    config = shader_config or load_config()
    fingerprint = _hash(config.get("lighting", {}))
    group_name = name + "_" + fingerprint[:8]
    existing = bpy.data.node_groups.get(group_name)
    if existing and existing.get("generator") == OWNER:
        return existing
    tree = bpy.data.node_groups.new(group_name, "ShaderNodeTree")
    tree["generator"] = OWNER
    tree["lighting_config_sha256"] = fingerprint
    tree["scope"] = "EEVEE-only early toon proof. Rebuild lighting separately in Unity."
    for socket_name, socket_type, default in [
        ("Lit Color", "NodeSocketColor", rgba(config["palette_srgb"]["gold"]["lit"])),
        ("Shadow Color", "NodeSocketColor", rgba(config["palette_srgb"]["gold"]["shadow"])),
        ("Show Base", "NodeSocketFloat", 0.0),
        ("Clay Override", "NodeSocketFloat", 0.0),
        ("Clay Color", "NodeSocketColor", rgba(config["palette_srgb"]["clay"]["lit"])),
        ("Clay Shadow Color", "NodeSocketColor", rgba(config["palette_srgb"]["clay"]["shadow"])),
    ]:
        sock = tree.interface.new_socket(name=socket_name, in_out="INPUT", socket_type=socket_type)
        sock.default_value = default
        if socket_type == "NodeSocketFloat":
            sock.min_value = 0.0
            sock.max_value = 1.0
    for socket_name, socket_type in [("Shader", "NodeSocketShader"), ("Lighting Mask", "NodeSocketFloat"), ("Base Color", "NodeSocketColor")]:
        tree.interface.new_socket(name=socket_name, in_out="OUTPUT", socket_type=socket_type)
    n = _Nodes(tree)
    inputs = n.node("NodeGroupInput", "Authored Colour Controls")
    output = n.node("NodeGroupOutput", "Preview Outputs")
    diffuse = n.node("ShaderNodeBsdfDiffuse", "White Diffuse Lighting Only")
    diffuse.inputs["Color"].default_value = (1, 1, 1, 1)
    diffuse.inputs["Roughness"].default_value = config["lighting"].get("diffuse_roughness", 0)
    converter = n.node("ShaderNodeShaderToRGB", "EEVEE Lighting Response")
    n.links.new(diffuse.outputs["BSDF"], converter.inputs["Shader"])
    luminance = n.node("ShaderNodeRGBToBW", "Neutral Lighting Luminance")
    n.links.new(converter.outputs["Color"], luminance.inputs["Color"])
    value = n.math("MULTIPLY", luminance.outputs["Val"], config["lighting"].get("intensity_scale", 1), "Lighting Scale")
    threshold = config["lighting"]["threshold"]
    half_width = max(.0001, config["lighting"]["transition_width"] / 2)
    mask = n.ramp(value, threshold - half_width, threshold + half_width, "Narrow Soft Toon Terminator")
    lit = n.mix(inputs.outputs["Lit Color"], inputs.outputs["Clay Color"], inputs.outputs["Clay Override"], "Clay Diagnostic Lit")
    shadow = n.mix(inputs.outputs["Shadow Color"], inputs.outputs["Clay Shadow Color"], inputs.outputs["Clay Override"], "Clay Diagnostic Shadow")
    shaded = n.mix(shadow, lit, mask, "Authored Saturated Shadow Palette")
    colour = n.mix(shaded, lit, inputs.outputs["Show Base"], "Base Colour Diagnostic")
    emission = n.node("ShaderNodeEmission", "Palette Output Without PBR Relighting")
    n.assign(emission.inputs["Color"], colour)
    emission.inputs["Strength"].default_value = config["lighting"].get("emission_strength", 1)
    n.links.new(emission.outputs["Emission"], output.inputs["Shader"])
    n.links.new(mask, output.inputs["Lighting Mask"])
    n.links.new(lit, output.inputs["Base Color"])
    inputs.location = (-950, 100)
    output.location = (1450, 100)
    return tree


def _anchor(entry, key, default):
    anchors = entry.get("anchors", {})
    return anchors.get(key, default)


def _frame(n, coords, center, radii=(1, 1, 1), rotation=(0, 0, 0), degrees=False):
    """Root-local position expressed in an anatomically aligned frame."""
    relative = n.vector("SUBTRACT", coords, tuple(center), "Anatomy Anchor Offset")
    angles = tuple(math.radians(v) for v in rotation) if degrees else tuple(rotation)
    basis = Euler(angles, "XYZ").to_matrix()
    values = []
    for index in range(3):
        axis = tuple(basis.col[index])
        value = n.vector("DOT_PRODUCT", relative, axis, "Anatomy Axis " + "XYZ"[index])
        values.append(n.math("DIVIDE", value, max(float(radii[index]), .00001)))
    return tuple(values)


def _part_anchor(entry, family, side, default):
    value = _anchor(entry, family, {})
    if isinstance(value, dict):
        return value.get(side, value.get(side.lower(), default))
    return default


def _fallback_anchors(entry, block):
    """Original stage-02 anatomy, for the approved-blockout shader proof."""
    pose_name = entry["pose"]
    pose = block["poses"][pose_name]
    h, b, limb = block["head"], block["body"], block["limbs"]
    hc, bc = pose["head_center"], pose["body_center"]
    bx, by, bz = b["width"] / 2, b["depth"] / 2, b["height"] * pose["belly_compression"] / 2
    result = {
        "head_center": hc,
        "head_radii": (h["width"] / 2, h["depth"] / 2, h["height"] / 2),
        "torso_center": bc,
        "torso_radii": (bx, by, bz),
        "chili_center": (0, -.555, bc[2] + .28) if pose_name == "seated" else (1.42, 0, .82),
    }
    for family in ("shoulders", "wrists", "palms", "hips", "ankles", "feet", "ears"):
        result[family] = {}
    for sign, side in ((-1, "L"), (1, "R")):
        if pose_name == "neutral":
            shoulder = (sign * bx * .755, -.005, bc[2] + bz * .53)
            wrist = Vector(shoulder) + Vector((sign * .38, -.025, -.925)).normalized() * limb["arm_length"]
            palm = wrist + Vector((sign * .015, -.02, -.035))
            hip = (sign * pose["feet_spread"], .015, .16 + limb["leg_length"])
            ankle = (sign * pose["feet_spread"], -.005, .16)
            foot = (sign * pose["feet_spread"], -.075, .145)
        else:
            shoulder = (sign * bx * .764, -.015, bc[2] + bz * .53)
            wrist = (sign * .380, -.370 - pose["arm_reach_forward"] * .30, bc[2] + .035)
            palm = (sign * .345, -.540, bc[2] + .065)
            hip = (sign * .300, .025, .38)
            ankle = Vector(hip) + Vector((sign * .130, -.260, -.100)).normalized() * limb["leg_length"]
            foot = (sign * pose["feet_spread"], -.365, .275)
        for family, position in (("shoulders", shoulder), ("wrists", wrist), ("palms", palm), ("hips", hip), ("ankles", ankle)):
            result[family][side] = tuple(position)
        result["feet"][side] = {
            "center": foot,
            "radii": (limb["foot_width"] / 2, limb["foot_length"] / 2, limb["foot_height"] / 2),
            "rotation_euler": (math.radians(pose["foot_pitch_degrees"]), 0, math.radians(sign * (-8 if pose_name == "seated" else -4))),
        }
        result["ears"][side] = (sign * h["ear_spread"], hc[1] + .012, hc[2] + h["height"] * .43)
    # Explicit stage-03 anchors win over these compatibility values.
    for key, value in entry.get("anchors", {}).items():
        result[key] = value
    return result


def _front_gate(n, y, config):
    return n.math("SUBTRACT", 1, n.ramp(y, config["front_gate_full_y_normalized"], config["front_gate_start_y_normalized"], "Front Surface Only"))


def _layer(n, colours, palette, mask, label):
    return tuple(n.mix(colours[i], palette[i], mask, label + (" Lit" if i == 0 else " Shadow")) for i in range(2))


def _head_colours(n, coords, entry, block, config, colours, palette):
    h = block["head"]
    pose = block["poses"][entry["pose"]]
    center = _anchor(entry, "head_center", pose["head_center"])
    radii = _anchor(entry, "head_radii", (h["width"] / 2, h["depth"] / 2, h["height"] / 2))
    # Masks are expressed in physical construction units so existing proportion
    # controls can move each landmark independently rather than distort paint.
    relative = n.vector("SUBTRACT", coords, tuple(center), "Head Anchor")
    x, y, z = n.split(relative, "Head Root-Local Position")
    c = config["head"]
    yn = n.math("DIVIDE", y, radii[1])
    gate = _front_gate(n, yn, c)
    softness = c["edge_softness"]
    eye_spacing = h["eye_spacing"]
    # Eyes are also geometry in the connected cage; cream masks remain useful
    # where a reviewer temporarily hides those removable eye surfaces.
    lobes = []
    for sign in (-1, 1):
        lobes.append(n.ellipse(x, z, sign * eye_spacing / 2, c["mask_lobe_z_offset"], *c["mask_lobe_radius"], softness, "Tilted Cocoa Eye Lobe", rotation=sign * c["mask_lobe_rotation_degrees"]))
    # The reference has a connected animal mask with a dipped curved top edge,
    # not a straight spectacle/moustache bar. Its lower centre disappears behind
    # the closed cream muzzle. This is a procedural shape proof, not final paint.
    span = n.math("DIVIDE", x, c["mask_bridge_half_width"])
    squared = n.math("MINIMUM", n.math("MULTIPLY", span, span), 1)
    top = n.math("ADD", c["mask_bridge_top_center_z"], n.math("MULTIPLY", squared, c["mask_bridge_top_edge_rise"]))
    bottom = n.math("ADD", c["mask_bridge_bottom_center_z"], n.math("MULTIPLY", squared, c["mask_bridge_bottom_edge_rise"]))
    edge = c["mask_bridge_edge_softness"]
    below_top = n.math("SUBTRACT", 1, n.ramp(n.math("SUBTRACT", z, top), -edge, edge, "Curved Mask Upper Edge"))
    above_bottom = n.ramp(n.math("SUBTRACT", z, bottom), -edge, edge, "Curved Mask Lower Edge")
    in_span = n.math("SUBTRACT", 1, n.ramp(n.math("ABSOLUTE", x), c["mask_bridge_half_width"] - edge, c["mask_bridge_half_width"] + edge, "Mask Bridge Width"))
    bridge = n.math("MULTIPLY", n.math("MULTIPLY", below_top, above_bottom), in_span)
    mask = n.math("MULTIPLY", n.math("MAXIMUM", n.math("MAXIMUM", *lobes), bridge), gate)
    # Cheek wash lies beneath crisp mask/eye layers.
    cheeks = []
    for sign in (-1, 1):
        ellipse = n.ellipse(x, z, sign * eye_spacing / 2 * c["cheek_x_multiplier"], c["cheek_z_offset"], *c["cheek_radius"], .70, "Soft Orange Cheek Wash")
        cheeks.append(ellipse)
    cheek = n.math("MULTIPLY", n.math("MAXIMUM", *cheeks), n.math("MULTIPLY", gate, c["cheek_opacity"]))
    colours = _layer(n, colours, palette["orange"], cheek, "Orange Cheeks")
    colours = _layer(n, colours, palette["cocoa"], mask, "Connected Cocoa Eye Mask")
    for sign in (-1, 1):
        eye = n.ellipse(x, z, sign * eye_spacing / 2, c["eye_z_offset"], *c["eye_radius"], softness, "Cream Eye Oval")
        colours = _layer(n, colours, palette["cream"], n.math("MULTIPLY", eye, gate), "Cream Eye")
        brow = n.ellipse(x, z, sign * eye_spacing / 2 * c["brow_x_multiplier"], c["brow_z_offset"], *c["brow_radius"], softness, "Detached Tilted Cocoa Brow", rotation=-sign * c["brow_rotation_degrees"])
        colours = _layer(n, colours, palette["cocoa"], n.math("MULTIPLY", brow, gate), "Cocoa Brow")
    outer = n.ellipse(x, z, 0, c["forehead_z_offset"], *c["forehead_outer_radius"], softness, "Broad Forehead Cream Outer")
    inner = n.ellipse(x, z, 0, c["forehead_inner_z_offset"], *c["forehead_inner_radius"], softness, "Lower-Opening Forehead Gold Centre")
    arch = n.math("MULTIPLY", n.math("MAXIMUM", n.math("SUBTRACT", outer, inner), 0), gate)
    colours = _layer(n, colours, palette["cream"], arch, "Broad Cream Forehead Arch")
    return colours


def _belly_colours(n, coords, entry, block, config, colours, palette):
    b = block["body"]
    pose = block["poses"][entry["pose"]]
    center = _anchor(entry, "torso_center", pose["body_center"])
    radii = _anchor(entry, "torso_radii", (b["width"] / 2, b["depth"] / 2, b["height"] * pose["belly_compression"] / 2))
    x, y, z = _frame(n, coords, center, radii)
    c = config["belly"]
    belly = n.ellipse(x, z, 0, c["center_z_fraction"], c["radius_x_fraction"], c["radius_z_fraction"], c["edge_softness"], "Cream Pear Belly")
    mask = n.math("MULTIPLY", belly, _front_gate(n, y, c))
    return _layer(n, colours, palette["cream"], mask, "Cream Belly")


def _ear_colours(n, coords, entry, block, config, colours, palette, side):
    h = block["head"]
    hc = _anchor(entry, "head_center", block["poses"][entry["pose"]]["head_center"])
    sign = -1 if side == "L" else 1
    center = _part_anchor(entry, "ears", side, (sign * h["ear_spread"], hc[1] + .012, hc[2] + h["height"] * .43))
    if isinstance(center, dict):
        center = center.get("center", center.get("position"))
    x, y, z = _frame(n, coords, center)
    inner = n.ellipse(x, z, 0, 0, *config["head"]["ear_inner_radius"], .06, "Warm Inner Ear Disc")
    gate = n.math("SUBTRACT", 1, n.ramp(y, -.025, .012, "Ear Front Only"))
    return _layer(n, colours, palette["orange"], n.math("MULTIPLY", inner, gate), "Inner Ear")


def _limb_colours(n, coords, entry, block, config, colours, palette, region):
    family, _, side = region.partition(".")
    side = side or "L"
    c = config["limbs"]
    if family in ("arm", "leg"):
        start_family, end_family = ("wrists", "shoulders") if family == "arm" else ("ankles", "hips")
        start = _part_anchor(entry, start_family, side, None)
        end = _part_anchor(entry, end_family, side, None)
        if isinstance(start, dict):
            start = start.get("center", start.get("position"))
        if isinstance(end, dict):
            end = end.get("center", end.get("position"))
        if start is None or end is None:
            return colours
        direction = Vector(end) - Vector(start)
        length = direction.length
        if length < .00001:
            return colours
        axis = tuple(direction.normalized())
        t = n.math("DIVIDE", n.vector("DOT_PRODUCT", n.vector("SUBTRACT", coords, tuple(start)), axis), length)
        boundary = c[family + "_dark_end_fraction"]
        width = c[family + "_cream_band_fraction"]
        dark = n.math("SUBTRACT", 1, n.ramp(t, boundary - .015, boundary + .015, "Dark Distal Limb"))
        colours = _layer(n, colours, palette["cocoa"], dark, "Cocoa Distal Band")
        distance = n.math("ABSOLUTE", n.math("SUBTRACT", t, boundary))
        band = n.math("SUBTRACT", 1, n.ramp(distance, width * .35, width * .65, "Cream Cuff Band"))
        return _layer(n, colours, palette["cream"], band, "Cream Cuff")
    if family == "hand":
        # A restrained cream palm guide; no sculpted paw/toe anatomy claim.
        center = _part_anchor(entry, "palms", side, None)
        if isinstance(center, dict):
            center = center.get("center", center.get("position"))
        if center is None:
            return palette["cocoa"]
        x, y, z = _frame(n, coords, center, (block["limbs"]["hand_width"] / 2, .115, .145))
        palm = n.ellipse(x, z, 0, -.05, .74, .82, .04, "Simple Cream Palm Guide")
        gate = n.math("SUBTRACT", 1, n.ramp(y, -.62, -.30, "Palm Front Only"))
        return _layer(n, palette["cocoa"], palette["cream"], n.math("MULTIPLY", palm, gate), "Cream Palm")
    if family != "foot":
        return colours
    foot = _part_anchor(entry, "feet", side, {})
    if not isinstance(foot, dict):
        foot = {"center": foot}
    pose = block["poses"][entry["pose"]]
    sign = -1 if side == "L" else 1
    center_default = (sign * pose["feet_spread"], -.365 if entry["pose"] == "seated" else -.075, .275 if entry["pose"] == "seated" else .145)
    center = foot.get("center", foot.get("position", center_default))
    radii = foot.get("radii", (block["limbs"]["foot_width"] / 2, block["limbs"]["foot_length"] / 2, block["limbs"]["foot_height"] / 2))
    rotation = foot.get("rotation_euler", foot.get("rotation", (math.radians(pose["foot_pitch_degrees"]), 0, math.radians(sign * (-8 if entry["pose"] == "seated" else -4)))))
    degrees = "rotation_degrees" in foot
    if degrees:
        rotation = foot["rotation_degrees"]
    x, y, z = _frame(n, coords, center, radii, rotation, degrees)
    boundary = c["foot_dark_height_normalized"]
    dark = n.math("SUBTRACT", 1, n.ramp(z, boundary - .03, boundary + .03, "Rounded Cocoa Foot"))
    colours = _layer(n, colours, palette["cocoa"], dark, "Cocoa Foot")
    distance = n.math("ABSOLUTE", n.math("SUBTRACT", z, boundary))
    band = n.math("SUBTRACT", 1, n.ramp(distance, c["foot_cream_band_width_normalized"] * .3, c["foot_cream_band_width_normalized"] * .6, "Cream Ankle Boundary"))
    colours = _layer(n, colours, palette["cream"], band, "Cream Ankle")
    sole_gate = n.math("SUBTRACT", 1, n.ramp(z, c["sole_full_z_normalized"], c["sole_start_z_normalized"], "Sole Surface Only"))
    sole_shape = n.ellipse(x, y, 0, 0, *c["sole_cream_radius"], .03, "Cream Sole Guide")
    sole = n.math("MULTIPLY", sole_shape, sole_gate)
    colours = _layer(n, colours, palette["cream"], sole, "Cream Sole")
    pads = [n.ellipse(x, y, *c["sole_main_pad"], c["edge_softness"], "Main Cocoa Paw Pad Guide")]
    pads.extend(n.ellipse(x, y, *pad, c["edge_softness"], "Cocoa Toe Pad Guide") for pad in c["sole_toe_pads"])
    pad_mask = pads[0]
    for pad in pads[1:]:
        pad_mask = n.math("MAXIMUM", pad_mask, pad)
    return _layer(n, colours, palette["cocoa"], n.math("MULTIPLY", pad_mask, sole), "Cocoa Pads")


def _region_tag(material, obj, index):
    if material and material.get("guoba_region"):
        return str(material["guoba_region"])
    tags = obj.get("guoba_material_regions")
    if isinstance(tags, str):
        try:
            tags = json.loads(tags)
        except ValueError:
            tags = None
    if tags and index < len(tags):
        return str(tags[index])
    name = material.name.lower() if material else ""
    known = ("muzzle", "nose", "eye", "stem", "chili", "tail", "head", "torso", "ear", "hand", "arm", "foot", "leg")
    # Stage 03's explicit slot tags take priority over object fallbacks.
    for tag in known:
        if name == tag or name.startswith(tag + ".") or name.endswith("_" + tag) or ("_" + tag + ".") in name:
            match = re.search(r"\.([lr])(?:\.\d+)?$", name)
            side = "." + match.group(1).upper() if match else ""
            return tag + side
    if obj.get("guoba_region"):
        return str(obj["guoba_region"])
    obj_name = obj.name.lower()
    for tag in known:
        if tag in obj_name or (tag == "torso" and "body" in obj_name):
            match = re.search(r"\.([lr])(?:\.\d+)?$", obj_name)
            side = "." + match.group(1).upper() if match else ""
            return tag + side
    return "gold"


def _make_material(region, entry, block, config, group):
    # Each scene owns its anatomy-coordinate material graphs. The lighting group
    # is shared, but a preserved blockout proof must never redirect a refined
    # scene's coordinates to another root object or another set of anchors.
    identity = str(entry.get("preview_id", entry["scene"].name))
    scene_key = hashlib.sha256(identity.encode()).hexdigest()[:8]
    name = "GuobaV2_" + entry["pose"] + "_" + scene_key + "_Preview_" + region
    existing = bpy.data.materials.get(name)
    if existing and existing.get("generator") == OWNER:
        mat = existing
        mat.node_tree.nodes.clear()
    else:
        mat = bpy.data.materials.new(name)
        mat.use_nodes = True
        mat.node_tree.nodes.clear()
    mat["generator"] = OWNER
    mat["guoba_region"] = region
    mat["scope"] = "Early procedural preview; no final UV or painted texture"
    mat["shader_config_sha256"] = _hash(config)
    n = _Nodes(mat.node_tree)
    palette = {key: tuple(rgba(row[lighting]) for lighting in ("lit", "shadow")) for key, row in config["palette_srgb"].items()}
    texture = n.node("ShaderNodeTexCoord", "Shared Guoba Root Coordinates")
    texture.object = entry["root"]
    coords = texture.outputs["Object"]
    family, _, side = region.partition(".")
    base_name = {"muzzle": "cream", "eye": "cream", "nose": "nose", "tail": "cocoa", "chili": "chili", "stem": "stem"}.get(family, "gold")
    colours = palette[base_name]
    if family == "head":
        colours = _head_colours(n, coords, entry, block, config, colours, palette)
    elif family == "torso":
        colours = _belly_colours(n, coords, entry, block, config, colours, palette)
    elif family == "ear":
        colours = _ear_colours(n, coords, entry, block, config, colours, palette, side or "L")
    elif family in ("arm", "hand", "leg", "foot"):
        colours = _limb_colours(n, coords, entry, block, config, colours, palette, region)
    elif family == "chili":
        center = _anchor(entry, "chili_center", (0, -.555, block["poses"][entry["pose"]]["body_center"][2] + .28))
        x, _, _ = _frame(n, coords, center)
        t = n.math("ADD", n.math("DIVIDE", x, block["chili"]["length"]), .5)
        threshold = config["chili"]["orange_stem_end_fraction"]
        width = config["chili"]["transition_width"]
        orange = n.math("SUBTRACT", 1, n.ramp(t, threshold - width / 2, threshold + width / 2, "Orange Pepper Stem-End Wash"))
        colours = _layer(n, colours, palette["chili_orange"], orange, "Chili Orange To Coral")
    node = n.node("ShaderNodeGroup", "Guoba Toon Preview Controls")
    node.node_tree = group
    n.assign(node.inputs["Lit Color"], colours[0])
    n.assign(node.inputs["Shadow Color"], colours[1])
    mode = config.get("display_mode", "toon")
    node.inputs["Show Base"].default_value = float(mode == "base")
    node.inputs["Clay Override"].default_value = float(mode == "clay")
    out = n.node("ShaderNodeOutputMaterial", "Early EEVEE Proof Output")
    n.links.new(node.outputs["Shader"], out.inputs["Surface"])
    mat.diffuse_color = palette[base_name][0]
    return mat


def set_display_mode(materials, mode="toon"):
    """Switch existing preview materials to toon/base/clay diagnostics."""
    if mode not in ("toon", "base", "clay"):
        raise ValueError("Preview mode must be toon, base or clay")
    values = materials.values() if isinstance(materials, dict) else materials
    for mat in values:
        for node in mat.node_tree.nodes:
            if node.type == "GROUP" and node.node_tree and node.node_tree.get("generator") == OWNER:
                node.inputs["Show Base"].default_value = float(mode == "base")
                node.inputs["Clay Override"].default_value = float(mode == "clay")


def apply_preview(entry, blockout_config, shader_config=None):
    """Apply only stage-04 procedural materials and fixed EEVEE colour settings."""
    config = shader_config or load_config()
    entry = {**entry, "anchors": _fallback_anchors(entry, blockout_config)}
    if config.get("display_mode", "toon") not in ("toon", "base", "clay"):
        raise ValueError("display_mode must be toon, base or clay")
    scene = entry["scene"]
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    scene["preview_shader_scope"] = config["scope"]
    scene["preview_shader_approximation"] = config["approximation"]
    group = make_group(config)
    materials = {}
    assignments = []
    for obj in entry["parts"]:
        if obj.type != "MESH":
            continue
        tags = [_region_tag(mat, obj, index) for index, mat in enumerate(obj.data.materials)]
        if not tags:
            tags = [_region_tag(None, obj, 0)]
        for index, tag in enumerate(tags):
            if tag.startswith("mouth"):
                raise ValueError("Closed-muzzle Guoba preview does not support a mouth material; rebuild the corrected closed-head topology before applying this shader")
            if tag not in materials:
                materials[tag] = _make_material(tag, entry, blockout_config, config, group)
            if index < len(obj.data.materials):
                obj.data.materials[index] = materials[tag]
            else:
                obj.data.materials.append(materials[tag])
        assignments.append({"object": obj.name, "slot_regions": tags, "polygon_indices_preserved": True})
    report = {
        "generator": OWNER,
        "blender_version": bpy.app.version_string,
        "pose": entry["pose"],
        "preview_id": str(entry.get("preview_id", scene.name)),
        "engine": scene.render.engine,
        "shader_config_sha256": _hash(config),
        "shared_group": group.name,
        "materials": sorted(materials),
        "assignments": assignments,
        "coordinates": "root-local: -Y front, +Z up; anatomy anchors remain attached under root normalization",
        "palette_storage": "sRGB config decoded once to scene-linear node colours; scalar masks contain non-colour data",
        "scope": config["scope"],
        "approximation": config["approximation"],
        "face_policy": config["face_policy"],
        "display_mode": config.get("display_mode", "toon"),
        "image_textures_created": 0,
        "outline_shells_created": 0,
    }
    return {"materials": materials, "report": report}
