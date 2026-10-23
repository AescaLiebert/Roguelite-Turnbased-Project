"""Step 6: reproducible rigid Jade Screen clips, with an actual FBX round-trip audit.

Blender 5.1.1: blender --background --python animate_jade_screen.py
Use --proof to exercise the same NLA/driver/export path with a tiny fixture first.
Source Step 5 blend/FBX/maps are read-only. Geometry is never copied or deformed.
One MotionClock action per clip drives rigid group transforms; the FBX bakes those
drivers into ordinary transforms, so Unity needs no Blender drivers/custom code.
"""
import array
import hashlib
import json
import math
import sys
import time
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
CONFIG = json.loads((HERE / 'animation_config.json').read_text())
OUT = ROOT / 'Artifacts/Summons/JadeScreen-v2/Animation'
OUT.mkdir(parents=True, exist_ok=True)
SOURCE = HERE / 'jade_screen_textured.blend'
SOURCE_FBX = ROOT / 'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_textured.fbx'
TARGET = HERE / 'jade_screen_animated.blend'
FBX = ROOT / 'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_animated.fbx'
FPS = CONFIG['fps']


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def content_signature(objects):
    """No transforms/parents: those are intentionally moved to rigid groups."""
    digest = hashlib.sha256()
    triangles = vertices = 0
    for obj in sorted(objects, key=lambda o: o.name):
        assert obj.type == 'MESH'
        mesh = obj.data
        mesh.calc_loop_triangles()
        triangles += len(mesh.loop_triangles)
        vertices += len(mesh.vertices)
        digest.update(obj.name.encode())
        for values, prop, width, code in (
            (mesh.vertices, 'co', 3, 'f'), (mesh.edges, 'vertices', 2, 'i'),
            (mesh.loops, 'vertex_index', 1, 'i'),
            (mesh.polygons, 'loop_start', 1, 'i'),
            (mesh.polygons, 'loop_total', 1, 'i'),
            (mesh.polygons, 'material_index', 1, 'i')):
            values_out = array.array(code, [0]) * (len(values) * width)
            values.foreach_get(prop, values_out)
            digest.update(values_out.tobytes())
        for layer in mesh.uv_layers:
            digest.update(layer.name.encode())
            values_out = array.array('f', [0]) * (len(layer.data) * 2)
            layer.data.foreach_get('uv', values_out)
            digest.update(values_out.tobytes())
        digest.update(json.dumps([m.name if m else None for m in mesh.materials]).encode())
    return dict(sha256=digest.hexdigest(), mesh_parts=len(objects),
                triangles=triangles, vertices=vertices)


def all_curves(action):
    return [fc for layer in action.layers for strip in layer.strips
            for bag in strip.channelbags for fc in bag.fcurves]


def set_frame(seconds):
    frame = 1 + seconds * FPS
    bpy.context.scene.frame_set(int(frame), subframe=frame - int(frame))
    bpy.context.view_layer.update()


def set_clip(clock, name):
    clock.animation_data.action = None
    for track in clock.animation_data.nla_tracks:
        track.mute = track.name != name
    set_frame(0)


def identify_group(obj):
    name = obj.name
    if name == 'Veil':
        return 'VeilFixed'
    side = 'Left' if '_Left' in name else 'Right' if '_Right' in name else None
    assert side is not None, 'Unclassified rigid part: ' + name
    if name.startswith(('Canopy', 'RailLeaf')):
        prefix = 'Canopy'
    elif name.startswith(('Endcap', 'Corner')):
        prefix = 'Endcap'
    elif name.startswith('Crest'):
        prefix = 'Crest'
    elif name.startswith('SmallPendant'):
        prefix = 'SmallPendant'
    elif name.startswith('HangingDiamond'):
        prefix = 'Pendant'
    elif name.startswith(('LowerOrnament', 'LowerInset', 'LowerLip')):
        prefix = 'LowerOrnament'
    else:
        raise AssertionError('Unclassified rigid part: ' + name)
    return prefix + '_' + side


def empty(name, collection, parent=None, position=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    collection.objects.link(obj)
    obj.parent = parent
    obj.location = position
    obj.rotation_mode = 'XYZ'
    obj.empty_display_type = 'PLAIN_AXES'
    obj.empty_display_size = .16
    return obj


def pose_keys(group, clip):
    """Sparse editable poses. Times and distances are starting art-direction values."""
    duration = CONFIG['clips'][clip]['duration']
    zero = (0, 0, 0, 0, 0, 0)
    if group.name == 'VeilFixed' or clip in ('Idle', 'AbsorbHit'):
        return [(0, zero), (duration, zero)]
    logical_name = group.name.removeprefix('Rigid_')
    side = -1 if logical_name.endswith('Left') else 1
    kind = logical_name.rsplit('_', 1)[0]
    if clip == 'Spawn':
        dz, dx, angle, delay = {
            'Canopy': (-.5, .18, 3, .04),
            'Endcap': (-.9, .35, 6, 0),
            'Crest': (-.64, .18, 4, .12),
            'SmallPendant': (-.5, .06, 5, .2),
            'Pendant': (-.78, .14, 8, .13),
            'LowerOrnament': (-1, .22, 7, .07),
        }[kind]
        start = (side * dx, .06, dz, 0, math.radians(side * angle), 0)
        near = tuple(value * .1 for value in start)
        overshoot = (-side * .015, 0, .028, 0, math.radians(-side * .5), 0)
        return [(0, start), (.35 + delay, start), (.73 + delay, near),
                (1.02 + delay * .3, overshoot), (1.22 + delay * .2, zero),
                (duration, zero)]
    if clip == 'Break':
        x = side * (.4 + abs(group.location.x) * .06)
        z = -1.15 - (0.25 if kind in ('Pendant', 'LowerOrnament') else 0)
        angle = side * (19 if kind in ('Pendant', 'SmallPendant') else 11)
        return [(0, zero), (.06, zero),
                (.2, (x * .16, .015, -.035, 0, math.radians(angle * .18), 0)),
                (.46, (x * .53, .07, z * .27, 0, math.radians(angle * .55), 0)),
                (duration, (x, .13, z, 0, math.radians(angle), 0))]
    if clip == 'Despawn':
        return [(0, zero), (.12, zero),
                (duration, (side * .07, .025, -.22, 0, math.radians(side * 2), 0))]
    raise AssertionError(clip)


def build_actions(clock, groups):
    for group in groups:
        base = tuple(group.location)
        for index, suffix in enumerate(('TX', 'TY', 'TZ', 'RX', 'RY', 'RZ')):
            prop = group.name + '__' + suffix
            clock[prop] = 0.0
            ui = clock.id_properties_ui(prop)
            ui.update(description='Rigid local offset for ' + group.name)
            path = 'location' if index < 3 else 'rotation_euler'
            axis = index % 3
            fc = group.driver_add(path, axis)
            variable = fc.driver.variables.new()
            variable.name = 'offset'
            variable.type = 'SINGLE_PROP'
            variable.targets[0].id = clock
            variable.targets[0].data_path = '["' + prop + '"]'
            fc.driver.expression = repr(base[axis] if index < 3 else 0) + ' + offset'
    clock.animation_data_create()
    for clip in CONFIG['clips']:
        action = bpy.data.actions.new(clip)
        action.use_fake_user = True
        action['clip_name'] = clip
        action['duration_seconds'] = CONFIG['clips'][clip]['duration']
        action['loop'] = CONFIG['clips'][clip]['loop']
        clock.animation_data.action = action
        for group in groups:
            for second, pose in pose_keys(group, clip):
                for value, suffix in zip(pose, ('TX', 'TY', 'TZ', 'RX', 'RY', 'RZ')):
                    prop = group.name + '__' + suffix
                    clock[prop] = value
                    clock.keyframe_insert(data_path='["' + prop + '"]',
                        frame=1 + second * FPS, group=group.name)
        for fc in all_curves(action):
            for key in fc.keyframe_points:
                key.interpolation = 'BEZIER'
                key.handle_left_type = 'AUTO_CLAMPED'
                key.handle_right_type = 'AUTO_CLAMPED'
        # Each action only controls MotionClock. NLA export evaluates all driven
        # groups and emits a single full-model take for the strip, not per-object clips.
        clock.animation_data.action = None
        track = clock.animation_data.nla_tracks.new()
        track.name = clip
        strip = track.strips.new(clip, 1, action)
        strip.name = clip
        strip.blend_type = 'REPLACE'
        strip.extrapolation = 'NOTHING'
    set_clip(clock, 'Idle')


def path(obj, rig):
    names = [obj.name]
    while obj != rig:
        obj = obj.parent
        assert obj is not None, 'Object outside fixed rig'
        names.append(obj.name)
    return '/'.join(reversed(names))


def sample_source(rig, clock, groups):
    result = {}
    for clip, settings in CONFIG['clips'].items():
        set_clip(clock, clip)
        duration = settings['duration']
        times = sorted(set([0, duration * .25, duration * .5, duration * .75, duration] +
            ([.35, .55, .8, 1.22] if clip == 'Spawn' else [])))
        samples = []
        for second in times:
            set_frame(second)
            assert max(abs(rig.matrix_local[i][j] - Matrix.Identity(4)[i][j])
                       for i in range(4) for j in range(4)) < 1e-8
            assert all(abs(value - 1) < 1e-8 for obj in [rig, clock] + groups for value in obj.scale)
            samples.append(dict(seconds=second, groups={g.name: dict(
                world_matrix=[list(row) for row in g.matrix_world],
                location=list(g.location), rotation_euler=list(g.rotation_euler),
                scale=list(g.scale)) for g in groups}))
        result[clip] = dict(duration_seconds=duration, loop=settings['loop'], samples=samples)
    set_clip(clock, 'Idle')
    return result


def export_fbx(objects, destination, clock):
    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    for obj in objects:
        obj.hide_set(False)
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    clock.animation_data.action = None
    for track in clock.animation_data.nla_tracks:
        track.mute = False
    bpy.ops.export_scene.fbx(filepath=str(destination), use_selection=True,
        object_types={'EMPTY', 'MESH'}, axis_forward='-Z', axis_up='Y',
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        bake_space_transform=False, mesh_smooth_type='FACE', use_mesh_modifiers=False,
        bake_anim=True, bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False, bake_anim_use_all_bones=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1,
        bake_anim_simplify_factor=0, add_leaf_bones=False, path_mode='AUTO',
        use_custom_props=False)
    set_clip(clock, 'Idle')


def roundtrip(destination, expected, source_parts):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    bpy.ops.import_scene.fbx(filepath=str(destination), use_anim=True)
    rig = bpy.data.objects[CONFIG['root']]
    imported_parts = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    assert sorted(o.name for o in imported_parts) == sorted(source_parts), 'FBX changed part names'
    triangles = 0
    for obj in imported_parts:
        obj.data.calc_loop_triangles()
        triangles += len(obj.data.loop_triangles)
    group_names = list(next(iter(expected.values()))['samples'][0]['groups'])
    clips = {}
    for clip, data in expected.items():
        for obj in bpy.context.scene.objects:
            if not obj.animation_data:
                continue
            action = bpy.data.actions.get(obj.name + '|' + clip)
            assert action, 'Missing baked take ' + obj.name + '|' + clip
            obj.animation_data.action = action
            obj.animation_data.action_slot = action.slots[0]
        max_error = 0
        largest_travel = 0
        for sample in data['samples']:
            set_frame(sample['seconds'])
            for name, record in sample['groups'].items():
                group = bpy.data.objects[name]
                matrix = group.matrix_world
                max_error = max(max_error, max(abs(matrix[i][j] - record['world_matrix'][i][j])
                    for i in range(4) for j in range(4)))
                baseline = data['samples'][0]['groups'][name]['world_matrix']
                largest_travel = max(largest_travel, sum((matrix[i][3] - baseline[i][3]) ** 2
                                                       for i in range(3)) ** .5)
                assert min(group.scale) > 0, 'Negative imported scale'
            assert (rig.matrix_world.translation.length < 1e-5), 'Root moved'
        assert max_error < .0006, 'FBX pose trajectory mismatch: ' + clip + ' ' + str(max_error)
        if clip in ('Idle', 'AbsorbHit'):
            assert largest_travel < 1e-5, 'Stationary clip moved the wall'
        elif clip != 'Spawn' or len(group_names) > 1:
            assert largest_travel > .05, 'Expected rigid motion not baked'
        # An imported action has baked transform channels, not Blender custom props/drivers.
        action = bpy.data.actions[group_names[0] + '|' + clip]
        paths = sorted(set(fc.data_path for fc in all_curves(action)))
        assert paths == ['location', 'rotation_euler', 'scale'], paths
        clips[clip] = dict(duration_seconds=(action.frame_range[1] - action.frame_range[0]) / FPS,
            group_count=len(group_names), maximum_world_matrix_error=max_error,
            largest_group_translation_m=largest_travel, ordinary_transform_channels=paths)
        assert abs(clips[clip]['duration_seconds'] - data['duration_seconds']) < 1e-5
    return dict(export_sha256=sha(destination), take_names=list(clips), clips=clips,
                mesh_parts=len(imported_parts), triangles=triangles,
                matching_mesh_names=True, actual_pose_trajectories_verified=True,
                no_runtime_driver_dependency=True)


def proof():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    collection = bpy.context.scene.collection
    rig = empty(CONFIG['root'], collection)
    clock = empty(CONFIG['controller'], collection, rig)
    groups = [empty('Rigid_Endcap_Left', collection, rig, (-2, 0, 2)),
              empty('VeilFixed', collection, rig)]
    bpy.ops.mesh.primitive_cube_add(size=.1)
    part = bpy.context.object
    part.name = 'ProofCube'
    part.parent = groups[0]
    build_actions(clock, groups)
    samples = sample_source(rig, clock, groups)
    destination = OUT / 'pipeline-proof.fbx'
    export_fbx([rig, clock, part] + groups, destination, clock)
    report = roundtrip(destination, samples, [part.name])
    (OUT / 'pipeline-proof.json').write_text(json.dumps(report, indent=2) + '\n')
    print('ANIMATION_PIPELINE_PROOF_PASS', json.dumps(report), flush=True)


def main():
    started = time.time()
    preserved = {str(p): sha(p) for p in [SOURCE, SOURCE_FBX, HERE / 'textured.manifest.json',
                                       HERE / 'paint.manifest.json']}
    base_manifest = json.loads((HERE / 'textured.manifest.json').read_text())
    assert base_manifest['ao_normal_bake_status'].lower() == 'complete'
    assert sha(SOURCE_FBX) == base_manifest['export_sha256']
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE))
    scene = bpy.context.scene
    scene.render.fps = FPS
    scene.render.fps_base = 1
    scene.frame_start = 1
    scene.frame_end = 1 + int(CONFIG['clips']['Idle']['duration'] * FPS)
    collection = bpy.data.collections[CONFIG['source_collection']]
    collection.name = CONFIG['export_collection']
    parts = [o for o in collection.objects if o.type == 'MESH']
    before = content_signature(parts)
    assert before['mesh_parts'] == 111 and before['triangles'] == 314350
    matrices = {o.name: o.matrix_world.copy() for o in parts}
    rig = empty(CONFIG['root'], collection)
    clock = empty(CONFIG['controller'], collection, rig)
    clock.hide_render = True
    grouped = {}
    for obj in parts:
        grouped.setdefault(identify_group(obj), []).append(obj)
    groups = []
    for name, members in sorted(grouped.items()):
        points = [obj.matrix_world @ Vector(corner) for obj in members for corner in obj.bound_box]
        center = tuple((min(p[i] for p in points) + max(p[i] for p in points)) * .5 for i in range(3))
        exported_name = name if name == 'VeilFixed' else 'Rigid_' + name
        assert exported_name not in bpy.data.objects, 'Rigid group name collision'
        group = empty(exported_name, collection, rig, (0, 0, 0) if name == 'VeilFixed' else center)
        groups.append(group)
        bpy.context.view_layer.update()
        for obj in members:
            obj.parent = group
            obj.matrix_world = matrices[obj.name]
    build_actions(clock, groups)
    set_clip(clock, 'Idle')
    assembled_error = max(abs(o.matrix_world[i][j] - matrices[o.name][i][j])
                          for o in parts for i in range(4) for j in range(4))
    assert assembled_error < 1e-6, 'Assembled pose changed'
    assert content_signature(parts) == before, 'Geometry/material/UV content changed'
    assert not rig.animation_data, 'Root has animated curves'
    assert all(not o.animation_data for o in parts), 'Mesh is directly animated'
    samples = sample_source(rig, clock, groups)
    hierarchy = {g.name: dict(path=path(g, rig), pivot_blender_m=list(g.location),
                             mesh_names=sorted(o.name for o in g.children)) for g in groups}
    export_fbx([rig, clock] + groups + parts, FBX, clock)
    set_clip(clock, 'Idle')
    scene['animation_contract'] = 'Fixed root; rigid group transforms; shader-driven veil reveal/hit/fade in Unity. Starting timings, no gameplay resolution or wait ownership.'
    rig['root_lock'] = 'Identity, unkeyed, no yaw/scale/translation animation'
    rig['mesh_triangle_budget'] = 1500000
    rig['simultaneous_entity_triangles'] = 314350
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(TARGET), compress=True)
    assert content_signature(parts) == before
    print('ANIMATION_SOURCE_AND_EXPORT_SAVED', flush=True)
    audit = roundtrip(FBX, samples, [o.name for o in parts])
    assert audit['triangles'] == before['triangles']
    assert audit['mesh_parts'] == before['mesh_parts']
    assert all(sha(Path(p)) == value for p, value in preserved.items()), 'Step 5 source changed'
    report = dict(stage='Step 6 rigid authored animation source and baked FBX',
        source_file=str(TARGET.relative_to(ROOT)).replace('\\', '/'), source_sha256=sha(TARGET),
        export_file=str(FBX.relative_to(ROOT)).replace('\\', '/'), export_sha256=sha(FBX),
        source_textured_blend_sha256=preserved[str(SOURCE)], source_textured_fbx_sha256=sha(SOURCE_FBX),
        config_sha256=sha(HERE / 'animation_config.json'), fps=FPS, clips=CONFIG['clips'],
        markers=CONFIG['markers'], runtime_shader_contract=CONFIG['runtime_shader_contract'],
        root_name=CONFIG['root'], root_transform_unkeyed_identity=True,
        source_controller=CONFIG['controller'], controller_implementation='Five editable MotionClock custom-property actions driving local rigid groups; baked FBX contains ordinary transform channels, with no runtime drivers.',
        constant_export_curves='FBX bakes constant root/import-correction/controller and scale tracks. Unity may remove only proven constant root/identity-scale tracks; varying root/scale is an error.',
        geometry_before=before, geometry_after=before,
        mesh_geometry_topology_uv_materials_preserved=True, assembled_world_matrix_error=assembled_error,
        mesh_parts=before['mesh_parts'], triangles=before['triangles'], maximum_triangles=1500000,
        measurements=base_manifest['measurements'],
        no_skinned_or_shape_key_vertices=True, no_duplicate_breakup_geometry=True,
        positive_unit_scales_all_sampled_frames=True,
        hierarchy=hierarchy, source_samples=samples, fbx_roundtrip=audit,
        step5_files_unchanged=True, seconds=time.time() - started)
    (HERE / 'animation.manifest.json').write_text(json.dumps(report, indent=2) + '\n')
    (OUT / 'source-export.json').write_text(json.dumps(report, indent=2) + '\n')
    print('ANIMATION_SOURCE_PASS', json.dumps({k: v for k, v in report.items()
        if k not in ('source_samples', 'hierarchy', 'runtime_shader_contract', 'measurements')}), flush=True)


if '--proof' in sys.argv:
    proof()
else:
    main()
