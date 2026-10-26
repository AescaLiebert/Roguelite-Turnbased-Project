"""Independent action construction/API smoke test using a minimal dummy rig."""
import hashlib
import importlib.util
import json
import math
import sys
from pathlib import Path
import bpy

PROJECT = Path(__file__).resolve().parents[5]
SOURCE = PROJECT / 'ArtSource/Summons/Guoba-v2'
OUT = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('guoba_motion_tested', SOURCE/'scripts/guoba_motion.py')
motion = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = motion
spec.loader.exec_module(motion)
config = motion.load_config()
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
data = bpy.data.armatures.new('MotionSmokeBones')
rig = bpy.data.objects.new('MotionSmokeRig', data)
bpy.context.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for i, name in enumerate(config['required_bones']):
    bone = data.edit_bones.new(name)
    bone.head = (0, 0, 0 if name == 'Root' else 0.1+i*0.01)
    bone.tail = bone.head + __import__('mathutils').Vector((0, 0, 0.1))
    if name != 'Root':
        bone.parent = data.edit_bones['Root']
bpy.ops.object.mode_set(mode='OBJECT')
object_before = [list(row) for row in rig.matrix_world]
edit_before = {bone.name: [list(bone.head_local), list(bone.tail_local)] for bone in data.bones}
result = motion.build_actions(rig)
assert len(result['actions']) == 4
first_names = {a.name for a in bpy.data.actions}
result = motion.build_actions(rig)
assert {a.name for a in bpy.data.actions} == first_names
assert len(bpy.data.actions) == 4
assert [list(row) for row in rig.matrix_world] == object_before
assert {bone.name: [list(bone.head_local), list(bone.tail_local)] for bone in data.bones} == edit_before
samples = 0
max_loop_slope_error = 0.0
for item in result['report']['clips']:
    action = result['actions'][item['name']]
    rig.animation_data.action = action
    curves = list(motion.iter_fcurves(action))
    for frame in range(item['start_frame'], item['end_frame']+1):
        bpy.context.scene.frame_set(frame)
        for pb in rig.pose.bones:
            assert all(math.isfinite(value) for row in pb.matrix for value in row)
            assert min(pb.scale) >= 0.08-1e-6
            if pb.name != 'Root':
                assert max(abs(value-1) for value in pb.scale) < 1e-6
            if pb.name in ('Hand.L', 'Hand.R', 'Pepper', 'FireSocket'):
                assert max(abs(value) for value in pb.rotation_euler) < 1e-6
                assert max(abs(value) for value in pb.location) < 1e-6
        samples += 1
    if item['loop']:
        for curve in curves:
            first = curve.evaluate(item['start_frame']+1)-curve.evaluate(item['start_frame'])
            last = curve.evaluate(item['end_frame'])-curve.evaluate(item['end_frame']-1)
            max_loop_slope_error = max(max_loop_slope_error, abs(first-last))
        assert max_loop_slope_error < 1e-6
    if item['role'] in ('summon', 'attack'):
        bpy.context.scene.frame_set(item['end_frame'])
        for pb in rig.pose.bones:
            assert max(abs(value) for value in pb.location) < 1e-6
            assert max(abs(value) for value in pb.rotation_euler) < 1e-6
            assert max(abs(value-1) for value in pb.scale) < 1e-6
    if item['role'] == 'summon':
        bpy.context.scene.frame_set(item['start_frame'])
        assert abs(rig.pose.bones['Root'].head.z-0.42) < 1e-6
attack = next(c for c in result['report']['clips'] if c['role'] == 'attack')
assert [(e['name'], e['time']) for e in attack['events']] == [('FireStart', 0.48), ('FireEnd', 0.95)]
result['report']['dummy_rig_test'] = {'status': 'PASS', 'frame_samples': samples,
    'loop_slope_error': max_loop_slope_error, 'idempotent_rebuild': True,
    'geometry_and_object_transform_unchanged': True, 'layered_action_curves_checked': True,
    'source_script_sha256': hashlib.sha256((SOURCE/'scripts/guoba_motion.py').read_bytes()).hexdigest(),
    'config_file_sha256': hashlib.sha256((SOURCE/'config/guoba_animation.json').read_bytes()).hexdigest(),
    'limits': 'Dummy rig verifies action construction/API only; final skin deformation is checked by the full asset QA.'}
(OUT/'motion_api_smoke.json').write_text(json.dumps(result['report'], indent=2), encoding='utf-8')
print('MOTION_API_SMOKE_PASS', samples, flush=True)
