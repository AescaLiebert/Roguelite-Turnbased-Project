"""Run with Blender --background --factory-startup --python-exit-code 1 --python this.py."""
import importlib.util
import json
from pathlib import Path

import bpy

WORKSPACE = Path(__file__).resolve().parents[5]
MODULE = WORKSPACE / "ArtSource/Summons/Guoba-v2/scripts/guoba_final_shader.py"
spec = importlib.util.spec_from_file_location("guoba_final_shader_smoke", MODULE)
shader = importlib.util.module_from_spec(spec)
spec.loader.exec_module(shader)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
root = bpy.data.objects.new("Shader_Smoke_Root", None)
scene.collection.objects.link(root)
bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8)
obj = bpy.context.object
obj.data.uv_layers.active.name = "GuobaUV"
obj.parent = root
entry = {"scene": scene, "root": root, "parts": [obj], "pose": "smoke"}
maps = {}
for key, color in (("BaseColor", (.965, .738, .365, 1)), ("ShadowColor", (.690, .371, .125, 1)), ("ControlMap", (1, .3, 0, 1))):
    image = bpy.data.images.new(key, width=16, height=16, alpha=True)
    image.generated_color = color
    maps[key] = image
result = shader.apply_final(entry, maps)
material = result["materials"]["atlas"]
group = bpy.data.node_groups[result["report"]["shared_group"]]
assert result["report"]["geometry_modified"] is False
assert result["report"]["outline_shells_created"] == 0
assert len(obj.data.materials) == 1 and obj.data.materials[0] == material
assert [maps[key].colorspace_settings.name for key in maps] == ["sRGB", "sRGB", "Non-Color"]
assert {node.name for node in material.node_tree.nodes if node.type == "TEX_IMAGE"} == {"BaseColor", "ShadowColor", "ControlMap"}
assert sum(node.type == "UVMAP" and node.uv_map == "GuobaUV" for node in material.node_tree.nodes) == 1
assert not any(node.type in {"TEX_COORD", "TEX_NOISE", "BUMP", "NORMAL_MAP", "BSDF_PRINCIPLED"} for node in list(group.nodes) + list(material.node_tree.nodes))
assert sum(node.bl_idname == "ShaderNodeShaderToRGB" for node in group.nodes) == 1
white = group.nodes["White Diffuse Lighting Only"]
assert tuple(white.inputs["Color"].default_value) == (1, 1, 1, 1)
control = material.node_tree.nodes["Guoba Final UV Toon Controls"]
checks = []
for mode in shader.DISPLAY_MODES:
    shader.set_display_mode(result["materials"], mode)
    actual = [control.inputs[key].default_value for key in ("Show Base", "Show Shadow", "Show Control")]
    expected = [float(mode == key) for key in ("base", "shadow", "control")]
    assert actual == expected, (mode, actual, expected)
    checks.append({"mode": mode, "diagnostic_switches": actual})
shader.set_display_mode(result["materials"], "toon")
assert control.inputs["Spec Strength"].default_value == 0
assert control.inputs["Rim Strength"].default_value <= .061
before = (len(obj.data.vertices), len(obj.data.polygons), len(obj.data.uv_layers.active.data))
again = shader.apply_final(entry, maps)
assert again["materials"]["atlas"] == material
assert again["report"]["shared_group"] == group.name
assert before == (len(obj.data.vertices), len(obj.data.polygons), len(obj.data.uv_layers.active.data))
negative_checks = []
obj.data.uv_layers.active.name = "WrongUV"
try:
    shader.apply_final(entry, maps)
except ValueError as exc:
    assert "GuobaUV" in str(exc)
    negative_checks.append("missing UV rejected")
else:
    raise AssertionError("Missing GuobaUV was accepted")
obj.data.uv_layers.active.name = "GuobaUV"
try:
    shader.apply_final(entry, {**maps, "ControlMap": maps["BaseColor"]})
except ValueError as exc:
    assert "distinct" in str(exc)
    negative_checks.append("shared colour/control image rejected")
else:
    raise AssertionError("Colour/control image alias was accepted")
material["guoba_region"] = "mouth"
try:
    shader.apply_final(entry, maps)
except ValueError as exc:
    assert "mouth" in str(exc)
    negative_checks.append("old mouth material rejected")
else:
    raise AssertionError("Old mouth material was accepted")
material["guoba_region"] = "uv_atlas"
report = {"status": "PASS", "result": result["report"], "modes": checks, "negative_checks": negative_checks,
          "node_types": sorted({node.bl_idname for node in group.nodes}),
          "bounds": {item.name: {"default": item.default_value, "min": item.min_value, "max": item.max_value} for item in group.interface.items_tree if item.item_type == "SOCKET" and item.in_out == "INPUT" and item.socket_type == "NodeSocketFloat"},
          "validation_scope": "Isolated Blender node graph and binding smoke test. Full authored-atlas visual validation is performed by the stage 05-06 builder."}
Path(__file__).with_name("blender_uv_shader_smoke.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
print("FINAL_UV_SHADER_SMOKE_PASS", json.dumps(result["report"]["node_count"]), flush=True)
