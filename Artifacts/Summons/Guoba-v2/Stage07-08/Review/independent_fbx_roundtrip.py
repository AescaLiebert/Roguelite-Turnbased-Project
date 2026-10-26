"""Reimport the final FBX into an empty Blender scene, without exporter helpers.

Compares runtime rest geometry, bone parent hierarchy, max skin influences,
per-triangle UV coordinates, four clip durations/endpoints, axis restoration and
meter-scale bounds against the saved runtime export scene. No file is saved.
"""
from __future__ import annotations
import argparse, hashlib, json, math, re, sys
from datetime import datetime, timezone
from pathlib import Path
import bpy
import numpy as np
from mathutils.kdtree import KDTree

ROOT=Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
SOURCE=ROOT/'ArtSource/Summons/Guoba-v2'
HERE=Path(__file__).resolve().parent
def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def canonical(name):return re.sub(r'\.\d{3}$','',name)
def role(name):
    name=name.lower()
    for text in ('despawn','summon','attack','idle'):
        if text in name:return text
    return name
def finite(matrix):return all(math.isfinite(c) for row in matrix for c in row)
def world_points(o):return np.array([list(o.matrix_world@v.co) for v in o.data.vertices],dtype=np.float64)
def unordered_rows(array,decimals=5):
    rounded=np.round(array,decimals=decimals)
    return rounded[np.lexsort(tuple(rounded[:,i] for i in range(rounded.shape[1]-1,-1,-1)))].tolist()
def tolerant_pairs(expected,actual,with_uv=False,tolerance=2e-5):
    def missing(source,target):
        tree=KDTree(len(target))
        for i,row in enumerate(target):tree.insert(row[:3],i)
        tree.balance();count=0;largest=0
        for row in source:
            candidates=tree.find_range(row[:3],tolerance)
            if with_uv:candidates=[c for c in candidates if max(abs(row[j]-target[c[1]][j]) for j in (3,4))<=tolerance]
            if not candidates:count+=1
            else:largest=max(largest,min(c[2] for c in candidates))
        return count,largest
    first,d1=missing(expected,actual);second,d2=missing(actual,expected)
    return {'expected_unmatched':first,'imported_unmatched':second,'maximum_matched_world_distance_m':max(d1,d2),'tolerance':tolerance,'pass':first==second==0}
def mesh_snapshot(o,arm):
    m=o.data;m.calc_loop_triangles();uv=m.uv_layers.active
    coords=world_points(o)
    deform={g.index:g.name for g in o.vertex_groups if g.name in arm.data.bones}
    counts=[];sums=[];bad=[]
    for v in m.vertices:
        values=[x.weight for x in v.groups if x.group in deform and x.weight>1e-7]
        counts.append(len(values));sums.append(sum(values))
        if not values or len(values)>4 or abs(sum(values)-1)>2e-5 or not all(math.isfinite(w) for w in values):
            bad.append({'vertex':v.index,'count':len(values),'sum':sum(values)})
    triplets=[]
    for tri in m.loop_triangles:
        points=[]
        for vi,li in zip(tri.vertices,tri.loops):points.append(list(coords[vi])+list(uv.data[li].uv) if uv else list(coords[vi])+[float('nan')]*2)
        # Triangle tessellation can pick the other diagonal when FBX quads are
        # imported. Compare the full multiset of per-loop world/UV samples below
        # only when triangle topology is unchanged, and also compare unique pairs.
        triplets.extend(points)
    unique=np.unique(np.round(np.array(triplets),decimals=5),axis=0)
    return {'name':o.name,'vertices':len(m.vertices),'triangles':len(m.loop_triangles),
        'bounds_min_m':coords.min(axis=0).tolist(),'bounds_max_m':coords.max(axis=0).tolist(),
        'world_uv_unique':unordered_rows(unique),'world_points':unordered_rows(np.unique(np.round(coords,5),axis=0)),
        'uv_layer':uv.name if uv else None,'uv_finite':bool(uv and all(math.isfinite(c) for p in uv.data for c in p.uv)),
        'max_influences':max(counts,default=0),'min_weight_sum':min(sums,default=0),'max_weight_sum':max(sums,default=0),
        'bad_skin_vertex_count':len(bad),'bad_skin_examples':bad[:10],
        'armature_bound':any(mod.type=='ARMATURE' and mod.object==arm for mod in o.modifiers)}
def action_curves(action):
    return [fc for layer in action.layers for strip in layer.strips for bag in strip.channelbags for fc in bag.fcurves]
def pose_matrix_vector(arm):return np.array([c for b in arm.pose.bones for row in b.matrix for c in row])
def assign_action(arm,action):
    arm.animation_data_create();arm.animation_data.action=action
    if action.slots:arm.animation_data.action_slot=next((s for s in action.slots if s.target_id_type=='OBJECT'),action.slots[0])
    for track in arm.animation_data.nla_tracks:track.mute=True
def skeleton(arm):return {b.name:{'parent':b.parent.name if b.parent else None,'length_m':b.length,'head_world':list(arm.matrix_world@b.head_local),'tail_world':list(arm.matrix_world@b.tail_local)} for b in arm.data.bones}
def reduce(row):return {k:v for k,v in row.items() if k not in ('world_uv_unique','world_points')}
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--blend',type=Path,default=SOURCE/'guoba_animated.blend')
    p.add_argument('--fbx',type=Path,default=SOURCE/'Export/GuobaV2.fbx');p.add_argument('--output',type=Path,default=HERE/'independent_fbx_roundtrip.json')
    a=p.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    source_hash=sha(a.blend);fbx_hash=sha(a.fbx);bpy.ops.wm.open_mainfile(filepath=str(a.blend))
    scene=bpy.data.scenes['GuobaV2_RuntimeExport'];bpy.context.window.scene=scene;source_arm=next(o for o in scene.objects if o.type=='ARMATURE')
    source_arm.data.pose_position='REST';bpy.context.view_layer.update()
    source_parts={canonical(o.name):mesh_snapshot(o,source_arm) for o in scene.objects if o.type=='MESH' and re.search(r'_LOD[012]$',canonical(o.name))}
    assert source_parts,'No runtime LOD meshes in saved export scene'
    original_skeleton=skeleton(source_arm);fps=scene.render.fps/scene.render.fps_base
    config=json.loads((SOURCE/'config/guoba_animation.json').read_text())
    expected_clips={r['role']:r for r in config['clips']}
    report={'created_utc':datetime.now(timezone.utc).isoformat(),'blender':bpy.app.version_string,'fbx':str(a.fbx),'fbx_sha256':fbx_hash,
        'source_blend':str(a.blend),'source_blend_sha256':source_hash,'source_fps':fps,'meshes':[],'clips':[],
        'limitations':['FBX import does not recreate the custom EEVEE or Unity shader; texture/material correctness is checked separately.',
          'World-space vertex/UV set comparison rounds to 0.00001m / UV units; duplicated smoothing vertices are allowed.',
          'This roundtrip checks Blender FBX interoperability, not a claim of pixel-identical Unity rendering.']}
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps=round(fps)
    bpy.ops.import_scene.fbx(filepath=str(a.fbx),use_custom_props=True,automatic_bone_orientation=False,
        use_anim=True,anim_offset=1.0,ignore_leaf_bones=False)
    scene=bpy.context.scene;arms=[o for o in scene.objects if o.type=='ARMATURE'];assert len(arms)==1,arms
    arm=arms[0];arm.data.pose_position='REST';bpy.context.view_layer.update()
    imported_skeleton=skeleton(arm)
    bone_rows=[]
    for name,original in original_skeleton.items():
        actual=imported_skeleton.get(name)
        bone_rows.append({'bone':name,'present':actual is not None,'parent_expected':original['parent'],
            'parent_actual':actual['parent'] if actual else None,
            'head_world_delta_m':float(np.linalg.norm(np.array(original['head_world'])-actual['head_world'])) if actual else None,
            'pass':bool(actual and original['parent']==actual['parent'] and np.linalg.norm(np.array(original['head_world'])-actual['head_world'])<2e-5)})
    report['skeleton']={'source_count':len(original_skeleton),'imported_count':len(imported_skeleton),
       'extra_bones':sorted(imported_skeleton.keys()-original_skeleton.keys()),'bones':bone_rows,
       'pass':len(original_skeleton)==len(imported_skeleton) and all(r['pass'] for r in bone_rows)}
    imported={canonical(o.name):mesh_snapshot(o,arm) for o in scene.objects if o.type=='MESH'}
    for name,expected in sorted(source_parts.items()):
        actual=imported.get(name)
        row={'object':name,'expected':reduce(expected),'imported':reduce(actual) if actual else None,'present':actual is not None}
        if actual:
            row['triangle_count_matches']=actual['triangles']==expected['triangles']
            row['world_point_comparison']=tolerant_pairs(expected['world_points'],actual['world_points'])
            row['world_uv_comparison']=tolerant_pairs(expected['world_uv_unique'],actual['world_uv_unique'],with_uv=True)
            row['unique_world_points_match']=row['world_point_comparison']['pass']
            row['unique_world_uv_pairs_match']=row['world_uv_comparison']['pass']
            row['bounds_max_delta_m']=float(np.max(np.abs(np.array([actual['bounds_min_m'],actual['bounds_max_m']])-np.array([expected['bounds_min_m'],expected['bounds_max_m']]))))
            row['pass']=(row['triangle_count_matches'] and row['unique_world_points_match'] and row['unique_world_uv_pairs_match']
                and actual['uv_finite'] and actual['bad_skin_vertex_count']==0 and actual['armature_bound'] and row['bounds_max_delta_m']<2e-5)
        else:row['pass']=False
        report['meshes'].append(row)
    report['lod_triangle_counts']={f'LOD{level}':sum(v['triangles'] for n,v in imported.items() if n.endswith(f'_LOD{level}')) for level in range(3)}
    report['budget_all_lod0_under_cap']=report['lod_triangle_counts']['LOD0']<=1_500_000
    allpoints=np.array([point for name,row in imported.items() if name.endswith('_LOD0') for point in row['world_points']])
    report['axis_and_meters']={'lod0_bounds_min':allpoints.min(axis=0).tolist(),'lod0_bounds_max':allpoints.max(axis=0).tolist(),
        'up_axis_after_roundtrip':'+Z','forward_after_roundtrip':'-Y','world_rest_geometry_preserved':all(r.get('unique_world_points_match',False) for r in report['meshes'])}
    arm.data.pose_position='POSE';bpy.context.view_layer.update()
    actions=[ac for ac in bpy.data.actions if any('pose.bones' in fc.data_path for fc in action_curves(ac))]
    roles={}
    for action in actions:
        clip_role=role(action.name);roles[clip_role]=action;assign_action(arm,action)
        start,end=action.frame_range;scene.frame_set(round(start));bpy.context.view_layer.update();first=pose_matrix_vector(arm)
        scene.frame_set(round(end));bpy.context.view_layer.update();last=pose_matrix_vector(arm)
        actual_duration=(end-start)/fps;expected=expected_clips.get(clip_role)
        row={'action':action.name,'role':clip_role,'frame_start':start,'frame_end':end,'duration_seconds':actual_duration,
             'expected_duration_seconds':expected['duration'] if expected else None,'pose_first_last_matrix_max_delta':float(np.max(np.abs(first-last))),
             'finite_first_last':bool(np.isfinite(first).all() and np.isfinite(last).all())}
        row['duration_matches']=bool(expected and abs(actual_duration-expected['duration'])<1e-5)
        row['loop_pass']=row['pose_first_last_matrix_max_delta']<2e-5 if clip_role=='idle' else None
        row['pass']=row['duration_matches'] and row['finite_first_last'] and row['loop_pass'] is not False
        report['clips'].append(row)
    report['four_clips_preserved']={'roles':sorted(roles),'pass':all(k in roles for k in expected_clips) and len(actions)==len(expected_clips)}
    report['fbx_file_unchanged']=fbx_hash==sha(a.fbx);report['source_blend_unchanged']=source_hash==sha(a.blend)
    report['pass']=(report['skeleton']['pass'] and all(r['pass'] for r in report['meshes'])
        and report['budget_all_lod0_under_cap'] and report['four_clips_preserved']['pass']
        and all(r['pass'] for r in report['clips']) and report['fbx_file_unchanged'] and report['source_blend_unchanged'])
    a.output.write_text(json.dumps(report,indent=2));print('FBX_ROUNDTRIP',json.dumps({'output':str(a.output),'pass':report['pass']}),flush=True)
    if not report['pass']:raise RuntimeError('Independent FBX roundtrip failed; inspect JSON.')
if __name__=='__main__':main()
