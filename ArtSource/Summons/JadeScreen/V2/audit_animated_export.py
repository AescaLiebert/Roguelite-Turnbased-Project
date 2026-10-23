"""Read-only Step 6 assembled FBX UV/corner geometry audit. No exports or saves."""
import hashlib
import json
from pathlib import Path

import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
FBX = ROOT / 'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_animated.fbx'
REPORT = ROOT / 'Artifacts/Summons/JadeScreen-v2/Animation/fbx-rest-audit.json'


def records(objects):
    output = {}
    for obj in objects:
        if obj.type != 'MESH':
            continue
        mesh = obj.data
        mesh.calc_loop_triangles()
        world = np.array([tuple(obj.matrix_world @ vertex.co) for vertex in mesh.vertices])
        corners = np.array([loop.vertex_index for loop in mesh.loops])
        output[obj.name] = dict(world_corners=world[corners],
            uv=np.array([tuple(loop.uv) for loop in mesh.uv_layers.active.data]),
            triangles=len(mesh.loop_triangles), positive_scale=min(obj.scale) > 0)
    return output


bpy.ops.wm.open_mainfile(filepath=str(HERE / 'jade_screen_animated.blend'))
paint = json.loads((HERE / 'paint.manifest.json').read_text())
packed_images = []
for suffix in ('BaseColor', 'ShadowColor', 'Surface', 'Normal', 'VeilMask'):
    image = bpy.data.images['ANIME_PACKED_' + suffix]
    expected = next(item for item in paint['files'] if item['path'].endswith('JadeScreen_' + suffix + '.png'))
    assert image.packed_file
    assert hashlib.sha256(image.packed_file.data).hexdigest() == expected['sha256']
    packed_images.append(dict(name=image.name, sha256=expected['sha256'], size=list(image.size)))
assert not bpy.data.objects['JadeScreenRig'].animation_data
assert sorted(a.name for a in bpy.data.actions) == ['AbsorbHit', 'Break', 'Despawn', 'Idle', 'Spawn']
for obj in bpy.data.collections['Export_Animated_JadeScreen'].objects:
    assert min(obj.scale) > 0
    if obj.type == 'MESH':
        assert not obj.modifiers and not obj.data.shape_keys
clock = bpy.data.objects['MotionClock']
clock.animation_data.action = None
for track in clock.animation_data.nla_tracks:
    track.mute = track.name != 'Idle'
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()
source = records(bpy.data.collections['Export_Animated_JadeScreen'].objects)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(FBX), use_anim=True)
for obj in bpy.context.scene.objects:
    if obj.animation_data:
        action = bpy.data.actions[obj.name + '|Idle']
        obj.animation_data.action = action
        obj.animation_data.action_slot = action.slots[0]
bpy.context.scene.frame_set(1)
bpy.context.view_layer.update()
imported = records(bpy.context.scene.objects)
assert set(source) == set(imported)
results = {}
for name, expected in source.items():
    actual = imported[name]
    assert expected['triangles'] == actual['triangles']
    assert actual['positive_scale']
    assert expected['uv'].shape == actual['uv'].shape, 'Loop shape changed: ' + name
    uv_error = float(np.max(np.abs(expected['uv'] - actual['uv'])))
    world_error = float(np.max(np.abs(expected['world_corners'] - actual['world_corners'])))
    assert uv_error < 1e-7, 'Ordered UV corner mismatch: ' + name
    assert world_error < 1e-5, 'Ordered world corner mismatch: ' + name
    results[name] = dict(triangles=actual['triangles'], ordered_uv_error=uv_error,
                         ordered_world_corner_error=world_error)
report = dict(export_sha256=hashlib.sha256(FBX.read_bytes()).hexdigest(),
    mesh_parts=len(results), triangles=sum(r['triangles'] for r in results.values()),
    maximum_ordered_uv_error=max(r['ordered_uv_error'] for r in results.values()),
    maximum_ordered_world_corner_error=max(r['ordered_world_corner_error'] for r in results.values()),
    exact_per_mesh_ordered_triangle_corner_correspondence=True,
    positive_scales=True, root_transform_unkeyed=True,
    exactly_five_source_actions=True, packed_step5_images=packed_images,
    parts=results)
assert report['mesh_parts'] == 111 and report['triangles'] == 314350
REPORT.write_text(json.dumps(report, indent=2) + '\n')
print('ANIMATED_REST_FBX_AUDIT_PASS', json.dumps({k: v for k, v in report.items() if k != 'parts'}))
