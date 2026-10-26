"""Guoba v2 stages 05-06: UV atlas driven, EEVEE-only soft cel material.

Public API::
    result = apply_final(entry, maps, config=None)
    # entry has scene, root, parts (iterable of objects), pose.
    # maps has BaseColor, ShadowColor, ControlMap: bpy.types.Image.
    # result == {"materials": {"atlas": material}, "report": {...}}
    set_display_mode(result["materials"], "toon")  # base/shadow/control also valid

All colour features come from GuobaUV textures. There are no generated/object
coordinates, anatomy masks, noise, normal maps, surface gloss or outline meshes.
BaseColor and ShadowColor are sRGB and Blender decodes each exactly once. The
ControlMap is Non-Color: R occlusion (1=open), G rim, B specular, A outline. The
alpha channel is passed through for another outline implementation, but this
module does not generate outline geometry. All image paths remain caller owned.

A white diffuse BSDF measures EEVEE illumination. Shader to RGB, luminance and a
narrow smoothstep choose between independently painted shadow and lit palettes.
Emission outputs that palette without a second PBR lighting multiplication.
The optional broad rim blends gently toward each texel's own lit colour. The
optional view highlight defaults to zero; it is an artistic mask, not a physical
specular lobe. No Cycles or Blender-to-Unity automatic translation is claimed.
"""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

import bpy

OWNER = "GuobaV2_Stage06_UV_Toon"
GROUP_NAME = "GuobaV2_Final_UV_WhiteDiffuse_Toon"
DEFAULT_CONFIG = Path(__file__).resolve().parents[1] / "config/guoba_final_shader.json"
DISPLAY_MODES = ("toon", "base", "shadow", "control")


def load_config(path=DEFAULT_CONFIG):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def _hash(value):
    encoded = json.dumps(value, sort_keys=True, separators=(",", ":")).encode()
    return hashlib.sha256(encoded).hexdigest()


class _Nodes:
    def __init__(self, tree):
        self.tree, self.nodes, self.links, self.index = tree, tree.nodes, tree.links, 0

    def node(self, kind, label):
        node = self.nodes.new(kind)
        node.name = node.label = label
        node.location = ((self.index % 8) * 210, -(self.index // 8) * 160)
        self.index += 1
        return node

    def assign(self, target, value):
        if isinstance(value, bpy.types.NodeSocket):
            self.links.new(value, target)
        else:
            target.default_value = value

    def math(self, operation, a, b=None, label=""):
        node = self.node("ShaderNodeMath", label or operation)
        node.operation = operation
        self.assign(node.inputs[0], a)
        if b is not None:
            self.assign(node.inputs[1], b)
        return node.outputs[0]

    def mix(self, a, b, weight, label):
        node = self.node("ShaderNodeMixRGB", label)
        node.blend_type = "MIX"
        self.assign(node.inputs[0], weight)
        self.assign(node.inputs[1], a)
        self.assign(node.inputs[2], b)
        return node.outputs["Color"]

    def smooth(self, value, start, end, label):
        node = self.node("ShaderNodeMapRange", label)
        node.clamp = True
        node.interpolation_type = "SMOOTHSTEP"
        self.assign(node.inputs["Value"], value)
        self.assign(node.inputs["From Min"], start)
        self.assign(node.inputs["From Max"], end)
        node.inputs["To Min"].default_value = 0
        node.inputs["To Max"].default_value = 1
        return node.outputs["Result"]


def make_group(config=None, name=GROUP_NAME):
    """Create or reuse one editable soft cel lighting group per configuration."""
    config = config or load_config()
    lighting = config["lighting"]
    fingerprint = _hash(lighting)
    group_name = name + "_" + fingerprint[:8]
    existing = bpy.data.node_groups.get(group_name)
    if existing and existing.get("generator") == OWNER:
        return existing
    tree = bpy.data.node_groups.new(group_name, "ShaderNodeTree")
    tree["generator"] = OWNER
    tree["lighting_config_sha256"] = fingerprint
    tree["renderer_contract"] = "EEVEE only; Shader to RGB. Standard, exposure=0, gamma=1."
    tree["control_contract"] = "RGBA = occlusion (1=open), rim, specular, outline"
    sockets = [
        ("Lit Color", "NodeSocketColor", (0.8, 0.5, 0.1, 1), "Decoded lit colour from BaseColor (sRGB image)."),
        ("Shadow Color", "NodeSocketColor", (0.4, 0.12, 0.02, 1), "Decoded independently authored ShadowColor (sRGB image)."),
        ("Control RGB", "NodeSocketColor", (1, .3, 0, 1), "Non-Color R occlusion, G rim weight, B specular weight."),
        ("Outline Weight", "NodeSocketFloat", 1, "ControlMap alpha, passed through; this group creates no outline."),
        ("Lighting Scale", "NodeSocketFloat", lighting["intensity_scale"], "Scale white diffuse luminance before thresholding."),
        ("Threshold", "NodeSocketFloat", lighting["threshold"], "Centre of the diffuse light/shadow transition."),
        ("Transition Width", "NodeSocketFloat", lighting["transition_width"], "Full smoothstep width; a narrow soft cel terminator."),
        ("AO Strength", "NodeSocketFloat", lighting["ao_strength"], "How strongly painted occlusion reduces illumination; 0 disables it."),
        ("Rim Strength", "NodeSocketFloat", lighting["rim_strength"], "Gentle lit-palette lift near grazing views; gated by ControlMap G and light."),
        ("Rim Start", "NodeSocketFloat", lighting["rim_start"], "Start of broad grazing-angle rim mask (1 - absolute N dot V)."),
        ("Rim End", "NodeSocketFloat", lighting["rim_end"], "End of broad grazing-angle rim mask."),
        ("Spec Strength", "NodeSocketFloat", lighting["spec_strength"], "Optional soft view highlight; zero by default, not physical specular."),
        ("Spec Threshold", "NodeSocketFloat", lighting["spec_threshold"], "Diffuse brightness required by the optional view highlight."),
        ("Spec Width", "NodeSocketFloat", lighting["spec_width"], "Optional highlight's soft luminance transition width."),
        ("Show Base", "NodeSocketFloat", 0, "Unlit BaseColor diagnostic, with no AO/rim/highlight."),
        ("Show Shadow", "NodeSocketFloat", 0, "Unlit authored ShadowColor diagnostic."),
        ("Show Control", "NodeSocketFloat", 0, "Unlit Non-Color RGB control diagnostic; alpha is passed separately."),
    ]
    for socket_name, socket_type, default, description in sockets:
        socket = tree.interface.new_socket(name=socket_name, in_out="INPUT", socket_type=socket_type)
        socket.default_value = default
        socket.description = description
        if socket_type == "NodeSocketFloat":
            socket.min_value, socket.max_value = 0, (4 if socket_name == "Lighting Scale" else 1)
    for label, kind in (("Shader", "NodeSocketShader"), ("Lighting Mask", "NodeSocketFloat"), ("Outline Weight", "NodeSocketFloat")):
        tree.interface.new_socket(name=label, in_out="OUTPUT", socket_type=kind)
    n = _Nodes(tree)
    inputs = n.node("NodeGroupInput", "UV Palette And Editable Lighting Controls")
    output = n.node("NodeGroupOutput", "Final EEVEE Outputs")
    diffuse = n.node("ShaderNodeBsdfDiffuse", "White Diffuse Lighting Only")
    diffuse.inputs["Color"].default_value = (1, 1, 1, 1)
    diffuse.inputs["Roughness"].default_value = lighting.get("diffuse_roughness", 0)
    convert = n.node("ShaderNodeShaderToRGB", "EEVEE Illumination To RGB")
    n.links.new(diffuse.outputs["BSDF"], convert.inputs["Shader"])
    luma = n.node("ShaderNodeRGBToBW", "White Diffuse Luminance")
    n.links.new(convert.outputs["Color"], luma.inputs["Color"])
    channels = n.node("ShaderNodeSeparateColor", "Linear Control Channels")
    channels.mode = "RGB"
    n.links.new(inputs.outputs["Control RGB"], channels.inputs["Color"])
    # R=1 is open. AO shifts only the lighting decision, never muddies either
    # independently painted palette or a diagnostic output.
    occluded = n.math("SUBTRACT", 1, channels.outputs["Red"], "Painted Occlusion Amount")
    attenuation = n.math("SUBTRACT", 1, n.math("MULTIPLY", occluded, inputs.outputs["AO Strength"]), "Occlusion Lighting Attenuation")
    scaled = n.math("MULTIPLY", luma.outputs["Val"], inputs.outputs["Lighting Scale"], "Lighting Scale")
    illumination = n.math("MULTIPLY", scaled, attenuation, "Apply Painted Occlusion To Light")
    half = n.math("MULTIPLY", n.math("MAXIMUM", inputs.outputs["Transition Width"], .0001), .5, "Half Terminator Width")
    mask = n.smooth(illumination, n.math("SUBTRACT", inputs.outputs["Threshold"], half), n.math("ADD", inputs.outputs["Threshold"], half), "Soft Cel Terminator")
    shaded = n.mix(inputs.outputs["Shadow Color"], inputs.outputs["Lit Color"], mask, "Independent Painted Lit And Shadow Palettes")
    geometry = n.node("ShaderNodeNewGeometry", "View And Shading Normal")
    dot = n.node("ShaderNodeVectorMath", "Absolute View Normal Cosine")
    dot.operation = "DOT_PRODUCT"
    n.links.new(geometry.outputs["Normal"], dot.inputs[0])
    n.links.new(geometry.outputs["Incoming"], dot.inputs[1])
    facing = n.math("ABSOLUTE", dot.outputs["Value"], label="Absolute N Dot View")
    grazing = n.math("SUBTRACT", 1, facing, "Grazing View Weight")
    rim_end = n.math("MAXIMUM", inputs.outputs["Rim End"], n.math("ADD", inputs.outputs["Rim Start"], .0001), "Safe Rim End")
    rim = n.smooth(grazing, inputs.outputs["Rim Start"], rim_end, "Broad Gentle View Rim")
    rim = n.math("MULTIPLY", rim, channels.outputs["Green"], "Painted Rim Weight")
    rim = n.math("MULTIPLY", rim, inputs.outputs["Rim Strength"], "Restrained Rim Strength")
    rim = n.math("MULTIPLY", rim, mask, "Rim Only On Illuminated Side")
    shaded = n.mix(shaded, inputs.outputs["Lit Color"], rim, "Rim Uses Own Lit Palette No White Bleaching")
    spec_half = n.math("MULTIPLY", n.math("MAXIMUM", inputs.outputs["Spec Width"], .0001), .5)
    spec = n.smooth(illumination, n.math("SUBTRACT", inputs.outputs["Spec Threshold"], spec_half), n.math("ADD", inputs.outputs["Spec Threshold"], spec_half), "Optional Soft Highlight Brightness Gate")
    spec = n.math("MULTIPLY", spec, n.math("POWER", facing, 8), "Optional Broad View Highlight")
    spec = n.math("MULTIPLY", spec, channels.outputs["Blue"], "Painted Highlight Weight")
    spec = n.math("MULTIPLY", spec, inputs.outputs["Spec Strength"], "Highlight Disabled By Default")
    shaded = n.mix(shaded, (1, 1, 1, 1), spec, "Optional Highlight Lift")
    shaded = n.mix(shaded, inputs.outputs["Lit Color"], inputs.outputs["Show Base"], "Unlit BaseColor Diagnostic")
    shaded = n.mix(shaded, inputs.outputs["Shadow Color"], inputs.outputs["Show Shadow"], "Unlit ShadowColor Diagnostic")
    shaded = n.mix(shaded, inputs.outputs["Control RGB"], inputs.outputs["Show Control"], "Unlit ControlMap RGB Diagnostic")
    emission = n.node("ShaderNodeEmission", "Palette Output Without Second Lighting")
    n.assign(emission.inputs["Color"], shaded)
    emission.inputs["Strength"].default_value = 1
    n.links.new(emission.outputs["Emission"], output.inputs["Shader"])
    n.links.new(mask, output.inputs["Lighting Mask"])
    n.links.new(inputs.outputs["Outline Weight"], output.inputs["Outline Weight"])
    inputs.location, output.location = (-500, 150), (1900, -500)
    return tree


def set_display_mode(materials, mode="toon"):
    """Switch the final material between toon/base/shadow/control diagnostics."""
    if mode not in DISPLAY_MODES:
        raise ValueError("Final display mode must be one of " + ", ".join(DISPLAY_MODES))
    values = materials.values() if isinstance(materials, dict) else materials
    for mat in values:
        if not mat or not mat.use_nodes:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "GROUP" and node.node_tree and node.node_tree.get("generator") == OWNER:
                for label, selected in (("Show Base", "base"), ("Show Shadow", "shadow"), ("Show Control", "control")):
                    node.inputs[label].default_value = float(mode == selected)


def apply_final(entry, maps, config=None):
    """Assign one UV atlas material to an entry; geometry and UVs are unchanged."""
    config = config or load_config()
    mode = config.get("display_mode", "toon")
    if mode not in DISPLAY_MODES:
        raise ValueError("Unsupported final display_mode: " + str(mode))
    for key in ("scene", "root", "parts", "pose"):
        if key not in entry:
            raise ValueError("entry requires " + key)
    for key in ("BaseColor", "ShadowColor", "ControlMap"):
        if key not in maps or not isinstance(maps[key], bpy.types.Image):
            raise TypeError(key + " must be a bpy.types.Image")
        if min(maps[key].size) < 1:
            raise ValueError(key + " image has no readable pixels")
    if len({maps[key].as_pointer() for key in ("BaseColor", "ShadowColor", "ControlMap")}) != 3:
        raise ValueError("Lit, shadow and linear control maps must be three distinct image datablocks")
    dimensions = {tuple(maps[key].size) for key in ("BaseColor", "ShadowColor", "ControlMap")}
    if len(dimensions) != 1:
        raise ValueError("All Guoba UV atlas maps must have matching dimensions")
    parts = [obj for obj in entry["parts"] if obj.type == "MESH"]
    if not parts:
        raise ValueError("entry.parts contains no meshes")
    uv_name = config.get("uv_map", "GuobaUV")
    for obj in parts:
        if uv_name not in obj.data.uv_layers:
            raise ValueError(obj.name + " has no " + uv_name + " UV layer")
        for material in obj.data.materials:
            if material and str(material.get("guoba_region", "")).startswith("mouth"):
                raise ValueError("The corrected Guoba face must not have a visible mouth material")
    for key in ("BaseColor", "ShadowColor"):
        maps[key].colorspace_settings.name = "sRGB"
    maps["ControlMap"].colorspace_settings.name = "Non-Color"
    scene = entry["scene"]
    scene.render.engine = "BLENDER_EEVEE"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure, scene.view_settings.gamma = 0, 1
    scene["final_shader_scope"] = config["scope"]
    group = make_group(config)
    name = "GuobaV2_" + str(entry["pose"]) + "_" + scene.name + "_Final_UV_Atlas"
    material = bpy.data.materials.get(name)
    if not material or material.get("generator") != OWNER:
        material = bpy.data.materials.new(name)
    material.use_nodes = True
    material.node_tree.nodes.clear()
    material["generator"] = OWNER
    material["guoba_region"] = "uv_atlas"
    material["shader_config_sha256"] = _hash(config)
    material["uv_map"] = uv_name
    material["face_policy"] = config["face_policy"]
    material["control_map_contract"] = group["control_contract"]
    material.diffuse_color = (.965, .738, .365, 1)
    n = _Nodes(material.node_tree)
    uv = n.node("ShaderNodeUVMap", "GuobaUV Atlas Coordinates")
    uv.uv_map = uv_name
    textures = {}
    for index, key in enumerate(("BaseColor", "ShadowColor", "ControlMap")):
        node = n.node("ShaderNodeTexImage", key)
        node.image = maps[key]
        node.interpolation, node.extension, node.projection = "Linear", "EXTEND", "FLAT"
        node.location = (-500, 250 - index * 300)
        n.links.new(uv.outputs["UV"], node.inputs["Vector"])
        textures[key] = node
    controls = n.node("ShaderNodeGroup", "Guoba Final UV Toon Controls")
    controls.node_tree = group
    n.links.new(textures["BaseColor"].outputs["Color"], controls.inputs["Lit Color"])
    n.links.new(textures["ShadowColor"].outputs["Color"], controls.inputs["Shadow Color"])
    n.links.new(textures["ControlMap"].outputs["Color"], controls.inputs["Control RGB"])
    n.links.new(textures["ControlMap"].outputs["Alpha"], controls.inputs["Outline Weight"])
    output = n.node("ShaderNodeOutputMaterial", "Final EEVEE UV Toon Output")
    n.links.new(controls.outputs["Shader"], output.inputs["Surface"])
    uv.location, controls.location, output.location = (-750, 100), (-100, 100), (300, 100)
    materials = {"atlas": material}
    set_display_mode(materials, mode)
    assignments = []
    for obj in parts:
        original = [slot.name if slot else "" for slot in obj.data.materials]
        if "guoba_source_region_materials" not in obj:
            obj["guoba_source_region_materials"] = json.dumps(original)
        obj.data.materials.clear()
        obj.data.materials.append(material)
        for polygon in obj.data.polygons:
            polygon.material_index = 0
        obj.data.uv_layers.active = obj.data.uv_layers[uv_name]
        assignments.append({"object": obj.name, "uv_map": uv_name, "material": material.name})
    return {"materials": materials, "report": {
        "generator": OWNER, "blender_version": bpy.app.version_string,
        "pose": entry["pose"], "scene": scene.name, "engine": scene.render.engine,
        "scope": config["scope"], "approximation": config["approximation"],
        "face_policy": config["face_policy"], "display_mode": mode,
        "shader_config_sha256": _hash(config), "shared_group": group.name,
        "maps": {key: {"image": maps[key].name, "size": list(maps[key].size), "color_space": maps[key].colorspace_settings.name} for key in textures},
        "control_channels": {"R": "occlusion; 1=open", "G": "rim weight", "B": "specular weight", "A": "outline weight, passed through only"},
        "lighting_defaults": config["lighting"], "material_count": 1,
        "assignments": assignments, "image_textures_per_material": 3,
        "geometry_modified": False, "outline_shells_created": 0,
        "cycles_supported": False, "procedural_anatomy_masks": False,
        "node_count": {"material": len(material.node_tree.nodes), "shared_group": len(group.nodes)},
        "color_management": {"view_transform": "Standard", "look": "None", "exposure": 0, "gamma": 1},
    }}
