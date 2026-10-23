"""Pack the final Step 5 maps into the editable Blender source.

Run after uv_bake.py --bake and paint_jade_screen.py.  This script never exports
FBX or changes mesh data.  Its Eevee Shader-to-RGB graph is an authoring preview;
FightingAllstar/JadeScreenAnime in Unity is the authoritative runtime shader.
"""
import array
import hashlib
import json
from pathlib import Path

import bpy

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
SOURCE = HERE / 'jade_screen_textured.blend'
FBX = ROOT / 'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_textured.fbx'
REPORT = ROOT / 'Artifacts/Summons/JadeScreen-v2/Texturing/BlenderPreview.json'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def geometry_signature(objects):
    """Hash positions, topology, UVs, transforms and names, excluding materials."""
    digest = hashlib.sha256()
    meshes = triangles = vertices = 0
    for obj in sorted(objects, key=lambda item: item.name):
        digest.update(json.dumps(dict(name=obj.name, type=obj.type,
            parent=obj.parent.name if obj.parent else None,
            matrix_local=[list(row) for row in obj.matrix_local],
            matrix_world=[list(row) for row in obj.matrix_world]),
            sort_keys=True).encode())
        if obj.type != 'MESH':
            continue
        mesh = obj.data
        mesh.calc_loop_triangles()
        meshes += 1
        triangles += len(mesh.loop_triangles)
        vertices += len(mesh.vertices)
        for values, prop, width, code in (
            (mesh.vertices, 'co', 3, 'f'),
            (mesh.edges, 'vertices', 2, 'i'),
            (mesh.loops, 'vertex_index', 1, 'i'),
            (mesh.polygons, 'loop_start', 1, 'i'),
            (mesh.polygons, 'loop_total', 1, 'i'),
            (mesh.polygons, 'material_index', 1, 'i'),
        ):
            data = array.array(code, [0]) * (len(values) * width)
            values.foreach_get(prop, data)
            digest.update(data.tobytes())
        for layer in mesh.uv_layers:
            digest.update(layer.name.encode())
            data = array.array('f', [0]) * (len(layer.data) * 2)
            layer.data.foreach_get('uv', data)
            digest.update(data.tobytes())
    return dict(sha256=digest.hexdigest(), mesh_parts=meshes,
                triangles=triangles, vertices=vertices)


def graph(material_name):
    material = bpy.data.materials.get(material_name) or bpy.data.materials.new(material_name)
    material.use_nodes = True
    nodes = material.node_tree.nodes
    nodes.clear()
    material['preview_contract'] = 'Eevee authoring approximation. Unity FightingAllstar/JadeScreenAnime is authoritative.'
    return material, nodes, material.node_tree.links


def node(nodes, kind, name, x, y):
    result = nodes.new(kind)
    result.name = name
    result.label = name
    result.location = (x, y)
    return result


def texture(nodes, image, x, y):
    result = node(nodes, 'ShaderNodeTexImage', image.name, x, y)
    result.image = image
    result.interpolation = 'Linear'
    result.extension = 'EXTEND'
    return result


def opaque_preview(images):
    mat, nodes, links = graph('ANIME_PREVIEW_PaintedArchitecture')
    mat.diffuse_color = (.94, .77, .47, 1)
    mat['metallic'] = 0.0
    mat['normal_strength'] = .18
    mat['ao_strength'] = .16
    mat['preview_limitations'] = 'Eevee only: no Unity visibility dither, shadow cascade rules, pulse or restrained direct specular. Surface B/A remain available as editable source data.'
    light = texture(nodes, images['BaseColor'], -900, 470)
    shadow = texture(nodes, images['ShadowColor'], -900, 170)
    normal = texture(nodes, images['Normal'], -900, -150)
    surface = texture(nodes, images['Surface'], -900, -460)
    normal_map = node(nodes, 'ShaderNodeNormalMap', 'Tangent normal / subtle 0.18', -600, -140)
    normal_map.inputs['Strength'].default_value = .18
    links.new(normal.outputs['Color'], normal_map.inputs['Color'])
    diffuse = node(nodes, 'ShaderNodeBsdfDiffuse', 'Lighting signal / no metal or reflection path', -350, -80)
    diffuse.inputs['Color'].default_value = (1, 1, 1, 1)
    diffuse.inputs['Roughness'].default_value = 1
    links.new(normal_map.outputs['Normal'], diffuse.inputs['Normal'])
    lighting = node(nodes, 'ShaderNodeShaderToRGB', 'Eevee lighting signal', -120, -80)
    links.new(diffuse.outputs['BSDF'], lighting.inputs['Shader'])
    luminance = node(nodes, 'ShaderNodeRGBToBW', 'Light value', 100, -80)
    links.new(lighting.outputs['Color'], luminance.inputs['Color'])
    band = node(nodes, 'ShaderNodeMapRange', 'Soft anime light band / preview approximation', 300, -80)
    band.interpolation_type = 'SMOOTHERSTEP'
    band.clamp = True
    band.inputs['From Min'].default_value = .12
    band.inputs['From Max'].default_value = .7
    links.new(luminance.outputs[0], band.inputs['Value'])
    palette = node(nodes, 'ShaderNodeMixRGB', 'Full shadow palette to ivory gold palette', 550, 330)
    links.new(band.outputs[0], palette.inputs[0])
    links.new(shadow.outputs['Color'], palette.inputs[1])
    links.new(light.outputs['Color'], palette.inputs[2])
    separate = node(nodes, 'ShaderNodeSeparateColor', 'Surface: G AO / B relief / A roughness', -580, -460)
    links.new(surface.outputs['Color'], separate.inputs[0])
    ao = node(nodes, 'ShaderNodeMapRange', 'Gentle real AO 0.16 / no black paint', -300, -450)
    ao.inputs['To Min'].default_value = .84
    ao.inputs['To Max'].default_value = 1
    links.new(separate.outputs['Green'], ao.inputs['Value'])
    depth = node(nodes, 'ShaderNodeMixRGB', 'Local soft depth', 800, 330)
    depth.blend_type = 'MULTIPLY'
    depth.inputs[0].default_value = 1
    links.new(palette.outputs[0], depth.inputs[1])
    links.new(ao.outputs[0], depth.inputs[2])
    emission = node(nodes, 'ShaderNodeEmission', 'Painted color / matte output', 1040, 330)
    links.new(depth.outputs[0], emission.inputs['Color'])
    output = node(nodes, 'ShaderNodeOutputMaterial', 'Authoring preview output', 1260, 330)
    links.new(emission.outputs[0], output.inputs['Surface'])
    return mat


def veil_preview(image):
    mat, nodes, links = graph('ANIME_PREVIEW_PaintedVeil')
    mat.diffuse_color = (.77, .75, .87, .045)
    mat.surface_render_method = 'DITHERED'
    mat.use_transparency_overlap = False
    mat['preview_limitations'] = 'Static layered transparency approximation. Unity JadeScreenVeil owns reveal, hit, pulse and breakup.'
    mask = texture(nodes, image, -1000, 200)
    separate = node(nodes, 'ShaderNodeSeparateColor', 'R artwork / G border / B divider / A coverage', -740, 200)
    links.new(mask.outputs['Color'], separate.inputs[0])
    # Accumulate straight-alpha layers in the same order as the Unity veil.
    color = node(nodes, 'ShaderNodeRGB', 'Pale lavender body', -740, -100)
    color.outputs[0].default_value = (.77, .75, .87, 1)
    alpha = node(nodes, 'ShaderNodeMath', 'Body coverage 0.045', -740, -280)
    alpha.operation = 'MULTIPLY'
    alpha.inputs[1].default_value = .045
    links.new(mask.outputs['Alpha'], alpha.inputs[0])
    # Color interpolation is a source preview; alpha uses proper over layering.
    for index, (channel, opacity, rgb, label) in enumerate((
        ('Blue', .26, (.27, .19, .26, 1), 'Divider'),
        ('Red', .43, (1, .956, .867, 1), 'Artwork'),
        ('Green', .55, (1, .945, .82, 1), 'Border'),
    )):
        x = -430 + index * 520
        layer_alpha = node(nodes, 'ShaderNodeMath', label + ' opacity', x, -260)
        layer_alpha.operation = 'MULTIPLY'
        layer_alpha.inputs[1].default_value = opacity
        links.new(separate.outputs[channel], layer_alpha.inputs[0])
        color_mix = node(nodes, 'ShaderNodeMixRGB', label + ' color', x, 200)
        links.new(separate.outputs[channel], color_mix.inputs[0])
        links.new(color.outputs[0], color_mix.inputs[1])
        color_mix.inputs[2].default_value = rgb
        inverse = node(nodes, 'ShaderNodeMath', label + ' inverse alpha', x, -430)
        inverse.operation = 'SUBTRACT'
        inverse.inputs[0].default_value = 1
        links.new(layer_alpha.outputs[0], inverse.inputs[1])
        remainder = node(nodes, 'ShaderNodeMath', label + ' remaining lower alpha', x + 210, -350)
        remainder.operation = 'MULTIPLY'
        links.new(alpha.outputs[0], remainder.inputs[0])
        links.new(inverse.outputs[0], remainder.inputs[1])
        over = node(nodes, 'ShaderNodeMath', label + ' over alpha', x + 210, -180)
        over.operation = 'ADD'
        links.new(layer_alpha.outputs[0], over.inputs[0])
        links.new(remainder.outputs[0], over.inputs[1])
        color, alpha = color_mix, over
    emission = node(nodes, 'ShaderNodeEmission', 'Ivory graphics', 1350, 200)
    links.new(color.outputs[0], emission.inputs['Color'])
    transparent = node(nodes, 'ShaderNodeBsdfTransparent', 'Transparent veil', 1350, 0)
    mix = node(nodes, 'ShaderNodeMixShader', 'Static veil alpha', 1600, 180)
    links.new(alpha.outputs[0], mix.inputs[0])
    links.new(transparent.outputs[0], mix.inputs[1])
    links.new(emission.outputs[0], mix.inputs[2])
    output = node(nodes, 'ShaderNodeOutputMaterial', 'Authoring preview output', 1850, 180)
    links.new(mix.outputs[0], output.inputs['Surface'])
    return mat


manifest = json.loads((HERE / 'textured.manifest.json').read_text())
assert manifest['ao_normal_bake_status'].lower() == 'complete', 'Finish ray bakes first'
assert sha(FBX) == manifest['export_sha256'], 'FBX provenance changed'
paint = json.loads((HERE / 'paint.manifest.json').read_text())
for item in paint['files']:
    assert sha(ROOT / item['path']) == item['sha256'], 'Final paint file does not match manifest'
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
collection = bpy.data.collections['Export_Textured_JadeScreen']
before = geometry_signature(list(bpy.data.objects))
target_before = geometry_signature(list(collection.objects))
assert target_before['mesh_parts'] == 111 and target_before['triangles'] == 314350
object_names = sorted(bpy.data.objects.keys())
action_names = sorted(bpy.data.actions.keys())
images = {}
for key in ('BaseColor', 'ShadowColor', 'Surface', 'Normal', 'VeilMask'):
    path = ROOT / 'Assets/Project/Art/Summons/JadeScreen/V2/Textures/Anime' / ('JadeScreen_' + key + '.png')
    image = bpy.data.images.load(str(path), check_existing=True)
    image.name = 'ANIME_PACKED_' + key
    image.colorspace_settings.name = 'sRGB' if key in ('BaseColor', 'ShadowColor') else 'Non-Color'
    image.pack()
    # Relative path remains useful when deliberately unpacking the editable map.
    image.filepath = bpy.path.relpath(str(path), start=str(HERE))
    images[key] = image
architecture = opaque_preview(images)
veil = veil_preview(images['VeilMask'])
preview_material_names = [architecture.name, veil.name]
for obj in collection.objects:
    if obj.type != 'MESH':
        continue
    material = veil if obj.get('source_role') == 'veil' else architecture
    assert len(obj.data.materials), 'Do not change material slot count: ' + obj.name
    for slot in range(len(obj.data.materials)):
        obj.data.materials[slot] = material
scene = bpy.context.scene
scene.render.engine = 'BLENDER_EEVEE'
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'
scene.view_settings.exposure = 0
scene.view_settings.gamma = 1
scene['anime_preview_contract'] = 'Static editable Eevee preview with packed final Step 5 maps. Unity shaders remain authoritative; this operation never exports FBX.'
after = geometry_signature(list(bpy.data.objects))
assert before == after, 'Mesh/topology/UV/transform changed'
assert object_names == sorted(bpy.data.objects.keys()), 'Object added or removed'
assert action_names == sorted(bpy.data.actions.keys()), 'Animation action changed'
assert sha(FBX) == manifest['export_sha256'], 'FBX changed'
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE), compress=True)
# Verify packed data survives a fresh read of the delivered source.
bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
assert after == geometry_signature(list(bpy.data.objects)), 'Saved geometry mismatch'
packed = []
for key in ('BaseColor', 'ShadowColor', 'Surface', 'Normal', 'VeilMask'):
    image = bpy.data.images['ANIME_PACKED_' + key]
    expected = next(item for item in paint['files'] if item['path'].endswith('JadeScreen_' + key + '.png'))
    assert image.packed_file, 'Image not packed: ' + key
    assert hashlib.sha256(image.packed_file.data).hexdigest() == expected['sha256'], 'Packed bytes changed: ' + key
    packed.append(dict(name=image.name, size=list(image.size),
        color_space=image.colorspace_settings.name, packed=True,
        sha256=expected['sha256'], unpack_relative_path=image.filepath))
report = dict(stage='Step 5 editable Blender painted preview',
    source=str(SOURCE.relative_to(ROOT)).replace('\\', '/'),
    source_sha256=sha(SOURCE), geometry_before=before,
    geometry_after=geometry_signature(list(bpy.data.objects)), target_geometry=target_before,
    geometry_topology_uv_names_transforms_preserved=True,
    objects_actions_preserved=True, fbx_exported=False,
    fbx_sha256_before=manifest['export_sha256'], fbx_sha256_after=sha(FBX),
    packed_final_images=packed, material_names=preview_material_names,
    engine='Eevee', view_transform='Standard',
    authoritative_runtime_shaders=['FightingAllstar/JadeScreenAnime', 'FightingAllstar/JadeScreenVeil'],
    limitations='Static authoring approximation: Eevee Shader-to-RGB colored light/shadow bands and layered veil alpha. Unity owns exact band response, visibility, shadow passes, pulse, reveal and breakup. Surface B/A remain editable packed source channels.')
REPORT.parent.mkdir(parents=True, exist_ok=True)
REPORT.write_text(json.dumps(report, indent=2) + '\n')
print('ANIME_PREVIEW_COMPLETE', json.dumps(report), flush=True)
