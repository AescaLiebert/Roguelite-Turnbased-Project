"""Read-only saved-file rig and animation QA, independent of generation code.

Every integer clip frame is evaluated at the deformation cage. Selected extrema
are also evaluated at the maximum rendered subdivision, including pepper. A BVH
checks nonadjacent triangles within each connected skin; intentional head/neck
and eye/head intersections between different objects are not treated as errors.
The .blend is never saved. Run with Blender 5.1.1 --background --factory-startup
--python-exit-code 1 --python this_file.py [-- --blend ... --output ...].
"""
from __future__ import annotations
import argparse, hashlib, json, math, re, sys
from collections import defaultdict
from contextlib import contextmanager
from datetime import datetime, timezone
from pathlib import Path
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

PROJECT=Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
SOURCE=PROJECT/'ArtSource/Summons/Guoba-v2'
HERE=Path(__file__).resolve().parent

def sha(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def uv_digest(mesh):
    uv=mesh.uv_layers.get('GuobaUV')
    return hashlib.sha256(np.array([tuple(p.uv) for p in uv.data],dtype=np.float32).tobytes()).hexdigest() if uv else None
def graph_digest(mesh):return hashlib.sha256(json.dumps([list(p.vertices) for p in mesh.polygons]).encode()).hexdigest()
def finite_matrix(matrix):return all(math.isfinite(c) for row in matrix for c in row)
def mesh_parts(scene):
    return sorted([o for o in scene.objects if o.type=='MESH' and not o.hide_render and
        (o.get('generator')=='GuobaV2_Stage04' or o.get('guoba_region'))],key=lambda o:o.name)

@contextmanager
def subdivision(parts,level):
    changed=[]
    try:
        for o in parts:
            for m in o.modifiers:
                if m.type in {'SUBSURF','MULTIRES'}:
                    changed.append((m,m.levels,m.show_viewport))
                    m.levels=(max(m.render_levels,m.levels,getattr(m,'sculpt_levels',0)) if level=='max' else level)
                    m.show_viewport=m.show_render
        bpy.context.view_layer.update();yield
    finally:
        for m,n,visible in changed:m.levels=n;m.show_viewport=visible
        bpy.context.view_layer.update()

def evaluate(parts,geometry=False):
    graph=bpy.context.evaluated_depsgraph_get();out={}
    for o in parts:
        ev=o.evaluated_get(graph);mesh=ev.to_mesh()
        coords=np.empty(len(mesh.vertices)*3,dtype=np.float64);mesh.vertices.foreach_get('co',coords);coords=coords.reshape(-1,3)
        matrix=np.array(ev.matrix_world,dtype=np.float64)
        coords=coords@matrix[:3,:3].T+matrix[:3,3]
        record={'coordinates':coords,'finite':bool(np.isfinite(coords).all()),'vertices':len(mesh.vertices),
                'triangles':sum(len(p.vertices)-2 for p in mesh.polygons),
                'min':coords.min(axis=0).tolist(),'max':coords.max(axis=0).tolist()}
        if geometry:
            mesh.calc_loop_triangles();triangles=np.array([tuple(t.vertices) for t in mesh.loop_triangles],dtype=np.int64)
            record['faces']=triangles
            cross=np.cross(coords[triangles[:,1]]-coords[triangles[:,0]],coords[triangles[:,2]]-coords[triangles[:,0]])
            areas=np.linalg.norm(cross,axis=1)*.5
            record['zero_area_triangles']=int(np.count_nonzero(areas<1e-13))
            record['surface_area']=float(areas.sum())
            record['area_p01']=float(np.percentile(areas,1))
            record['signed_volume']=float(np.einsum('ij,ij->i',coords[triangles[:,0]],np.cross(coords[triangles[:,1]],coords[triangles[:,2]])).sum()/6)
        out[o.name]=record;ev.to_mesh_clear()
    return out

def summary(data):
    return {name:{k:v for k,v in row.items() if k not in ('coordinates','faces')} for name,row in data.items()}
def bounds(data):
    return {'min':np.min([v['min'] for v in data.values()],axis=0).tolist(),
            'max':np.max([v['max'] for v in data.values()],axis=0).tolist()}
def max_delta(a,b):
    return max(float(np.linalg.norm(a[k]['coordinates']-b[k]['coordinates'],axis=1).max())
               for k in a.keys()&b.keys())

def set_action(armature,action):
    ad=armature.animation_data_create();ad.action=action
    if hasattr(action,'slots') and action.slots:
        suitable=[s for s in action.slots if s.target_id_type=='OBJECT']
        if suitable:ad.action_slot=suitable[0]
    for track in ad.nla_tracks:track.mute=True

def clip_role(action):
    name=str(action.get('role',action.get('clip_role',action.name))).lower()
    for role,words in {'idle':('idle',),'despawn':('despawn','dismiss','disappear'),'summon':('summon','spawn'),'attack':('attack','breath'),'turn':('turn',)}.items():
        if any(word in name for word in words):return role
    return name

def weights(o,arm):
    bone_groups={g.index:g.name for g in o.vertex_groups if g.name in arm.data.bones and arm.data.bones[g.name].use_deform}
    counts=[];sums=[];bad=[]
    for v in o.data.vertices:
        w=[x.weight for x in v.groups if x.group in bone_groups and x.weight>1e-7]
        counts.append(len(w));sums.append(sum(w))
        if not w or len(w)>4 or abs(sum(w)-1)>1e-5 or any(not math.isfinite(x) or x<0 for x in w):
            bad.append({'vertex':v.index,'influences':len(w),'sum':sum(w)})
    mods=[m for m in o.modifiers if m.type=='ARMATURE' and m.object==arm and m.show_render and m.show_viewport]
    implicit=(o.parent==arm and o.parent_type=='BONE' and o.parent_bone in arm.data.bones)
    return {'object':o.name,'vertices':len(o.data.vertices),'armature_modifiers':len(mods),
       'rigid_bone_parent':implicit,'max_deform_influences':max(counts,default=0),
       'min_weight_sum':min(sums,default=0),'max_weight_sum':max(sums,default=0),
       'bad_vertex_count':len(bad),'bad_examples':bad[:12],
       'pass':bool((mods and not bad) or implicit)}

def self_intersection(row):
    vertices=row['coordinates'];triangles=row['faces'];tree=BVHTree.FromPolygons(vertices.tolist(),triangles.tolist(),all_triangles=True,epsilon=1e-8)
    pairs=tree.overlap(tree);seen=set();hits=[]
    for a,b in pairs:
        if a>=b or (a,b) in seen:continue
        seen.add((a,b))
        if set(triangles[a])&set(triangles[b]):continue
        hits.append((int(a),int(b)))
    # Blender's triangle BVH deliberately omits fully coplanar intersections.
    # Group near-identical planes, then test positive 2D overlap explicitly.
    tv=vertices[triangles];normals=np.cross(tv[:,1]-tv[:,0],tv[:,2]-tv[:,0]);normals/=np.maximum(np.linalg.norm(normals,axis=1,keepdims=True),1e-30)
    major=np.argmax(np.abs(normals),axis=1);sign=np.where(normals[np.arange(len(normals)),major]<0,-1,1);normals*=sign[:,None]
    offsets=np.einsum('ij,ij->i',normals,tv[:,0]);plane_groups=defaultdict(list)
    for i,key in enumerate(np.round(np.c_[normals,offsets]*1e4).astype(np.int64)):plane_groups[tuple(key)].append(i)
    coplanar=[]
    def area(points):return abs(sum(np.cross(q,p) for p,q in zip(points,points[1:]+points[:1])))*.5
    def overlap2d(a,b):
        poly=list(a);clip=list(b)
        def cross(p,q,r):return (q[0]-p[0])*(r[1]-p[1])-(q[1]-p[1])*(r[0]-p[0])
        if sum(cross((0,0),p,q) for p,q in zip(clip,clip[1:]+clip[:1]))<0:clip.reverse()
        for p,q in zip(clip,clip[1:]+clip[:1]):
            out=[]
            if not poly:return 0.
            previous=poly[-1];dp=cross(p,q,previous)
            for current in poly:
                dc=cross(p,q,current)
                if (dp>=0)!=(dc>=0):
                    t=dp/(dp-dc);out.append(previous+(current-previous)*t)
                if dc>=0:out.append(current)
                previous,dp=current,dc
            poly=out
        return area(poly) if len(poly)>=3 else 0.
    for ids in plane_groups.values():
        if len(ids)<2:continue
        omit=major[ids[0]];axes=[a for a in range(3) if a!=omit];low=tv[ids][:,:,axes].min(axis=(0,1));span=np.maximum(tv[ids][:,:,axes].max(axis=(0,1))-low,1e-5)
        bins=defaultdict(list);checked=set()
        for i in ids:
            pts=tv[i][:,axes];lo=np.floor((pts.min(axis=0)-low)/span*32).astype(int);hi=np.floor((pts.max(axis=0)-low)/span*32).astype(int)
            candidates=set()
            for u in range(lo[0],hi[0]+1):
                for v in range(lo[1],hi[1]+1):candidates.update(bins[(u,v)]);bins[(u,v)].append(i)
            for j in candidates:
                key=tuple(sorted((i,j)))
                if key in checked:continue
                checked.add(key)
                if set(triangles[i])&set(triangles[j]):continue
                if max(abs((tv[j]-tv[i][0])@normals[i]))>1e-7:continue
                if overlap2d(pts,tv[j][:,axes])>1e-12:coplanar.append(key)
    all_hits=sorted(set(hits+coplanar))
    return {'nonadjacent_triangle_pairs':len(all_hits),'coplanar_pairs':len(coplanar),'examples':all_hits[:16],'pass':not all_hits,
            'method':'Triangle BVH for crossing faces plus explicit planar grouping/2D polygon overlap for coplanar faces; shared vertices and separate objects excluded.'}

def contact(data,parts,baseline):
    bodies=[o for o in parts if o.get('guoba_region')=='torso'];props=[o for o in parts if o.get('guoba_region')=='chili']
    if not bodies or not props:return {'available':False,'pass':False}
    body,prop=bodies[0],props[0];coords=data[body.name]['coordinates'];pc=data[prop.name]['coordinates']
    # Cage topology remains the source topology, so authored anatomical hands can
    # be sampled without trusting the newly generated bone weights.
    base=next((r for r in baseline['objects'] if r['region']=='torso'),None)
    result={'available':True,'distances_m':{}}
    for side in ('L','R'):
        ids=base['groups'].get('hand.'+side,[])
        if not ids or max(ids)>=len(coords):result['available']=False;continue
        minimum=min(float(np.linalg.norm(pc-p,axis=1).min()) for p in coords[ids])
        result['distances_m'][side]=minimum
    # Vertex-to-vertex separation is an upper bound on actual surface distance.
    # It remains conservative and does not hide a gap by using a bone pivot.
    result['pass']=result['available'] and len(result['distances_m'])==2 and max(result['distances_m'].values())<=.075
    return result

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--blend',type=Path,default=SOURCE/'guoba_animated.blend')
    p.add_argument('--output',type=Path,default=HERE/'independent_animation_qa.json')
    p.add_argument('--scene',default='GuobaV2_Animated');p.add_argument('--skip-intersection',action='store_true')
    a=p.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    before=sha(a.blend);baseline=json.loads((HERE/'baseline_snapshot.json').read_text())
    bpy.ops.wm.open_mainfile(filepath=str(a.blend));scene=bpy.data.scenes[a.scene];bpy.context.window.scene=scene
    parts=mesh_parts(scene);arms=[o for o in scene.objects if o.type=='ARMATURE'];assert len(arms)==1,arms
    arm=arms[0];actions=[ac for ac in bpy.data.actions if ac.slots and any('pose.bones' in fc.data_path for layer in ac.layers for strip in layer.strips for bag in strip.channelbags for fc in bag.fcurves)]
    report={'created_utc':datetime.now(timezone.utc).isoformat(),'blend':str(a.blend),'blend_sha256_before':before,
      'blender':bpy.app.version_string,'scene':scene.name,'fps':scene.render.fps/scene.render.fps_base,
      'units':{'system':scene.unit_settings.system,'scale_length':scene.unit_settings.scale_length},
      'armature':{'name':arm.name,'world_matrix_finite':finite_matrix(arm.matrix_world),'scale':list(arm.scale),
                  'bones':[{'name':b.name,'parent':b.parent.name if b.parent else None,'deform':b.use_deform,'length':b.length} for b in arm.data.bones]},
      'weights':[weights(o,arm) for o in parts],'uv_preservation':[],'clips':[],
      'limitations':['Closed muzzle metadata and forbidden mouth object checks require accompanying visual face review.',
        'All integer clip frames are checked at cage resolution; selected extremes use full rendered subdivision.',
        'Pepper contact uses conservative closest authored hand vertex to pepper vertex distances; 0.075m maximum permitted.',
        'BVH intersection checks exclude shared vertices and intentional overlaps between separate objects.',
        'No exact original-game animation timing or vertex equivalence is claimed.']}
    for o in parts:
        graph=graph_digest(o.data);uv=uv_digest(o.data)
        matches=[b for b in baseline['objects'] if b['region']==o.get('guoba_region') and b['graph_sha256']==graph and b['uv_sha256']==uv]
        report['uv_preservation'].append({'object':o.name,'region':o.get('guoba_region'),'vertices':len(o.data.vertices),
            'source_matches':[r['name'] for r in matches],'graph_sha256':graph,'uv_sha256':uv,'pass':bool(matches)})
    forbidden=[o.name for o in parts if any(w in o.name.lower() for w in ('mouth_cavity','mouth_dark','mouth_line','mouth_interior'))]
    texts=[str(block[k]).lower() for block in [scene]+parts for k in block.keys() if any(s in k.lower() for s in ('face','policy','mouth'))]
    report['closed_muzzle_policy']={'forbidden_visible_meshes':forbidden,'metadata':texts,
       'pass':not forbidden and any('no visible mouth' in t and 'closed' in t for t in texts)}
    fire=arm.data.bones.get('FireSocket');head=arm.data.bones.get('Head')
    report['fire_socket']={'exists':bool(fire),'head_parent':bool(fire and head and fire.parent==head),
       'deform':fire.use_deform if fire else None,'visible_fire_geometry':[o.name for o in parts if 'fire' in o.name.lower()]}
    report['fire_socket']['pass']=bool(fire and head and fire.parent==head and not fire.use_deform and not report['fire_socket']['visible_fire_geometry'])
    snapshot={};roles={};bind_data=None
    with subdivision(parts,0):
        for action in sorted(actions,key=lambda x:x.name):
            role=clip_role(action);roles[role]=action;set_action(arm,action)
            start,end=map(round,action.frame_range);frames=list(range(start,end+1));rows=[];data_start=data_end=None
            for frame in frames:
                scene.frame_set(frame);bpy.context.view_layer.update();data=evaluate(parts)
                if frame==start:data_start=data
                if frame==end:data_end=data
                matrices=[arm.matrix_world@b.matrix for b in arm.pose.bones]
                row={'frame':frame,'finite_geometry':all(v['finite'] for v in data.values()),
                     'finite_bone_matrices':all(finite_matrix(m) for m in matrices),'bounds_m':bounds(data),
                     'pepper_contact':contact(data,parts,baseline)}
                if fire and head:
                    matrix=arm.pose.bones['Head'].matrix.inverted_safe()@arm.pose.bones['FireSocket'].matrix
                    row['fire_socket_head_relative']=[c for r in matrix for c in r]
                rows.append(row)
            socket_mats=[r['fire_socket_head_relative'] for r in rows if 'fire_socket_head_relative' in r]
            socket_delta=float(np.max(np.abs(np.array(socket_mats)-socket_mats[0]))) if socket_mats else None
            delta=max_delta(data_start,data_end)
            row={'action':action.name,'role':role,'start':start,'end':end,'duration_seconds':(end-start)/(scene.render.fps/scene.render.fps_base),
                'frame_count':len(frames),'frames':rows,'first_last_vertex_max_delta_m':delta,'fire_socket_relative_matrix_max_delta':socket_delta,
                'finite_pass':all(r['finite_geometry'] and r['finite_bone_matrices'] for r in rows),
                'pepper_contact_pass':all(r['pepper_contact']['pass'] for r in rows),
                'fire_socket_follow_pass':socket_delta is not None and socket_delta<2e-5,
                'loop_pass':delta<2e-5 if role=='idle' else None}
            report['clips'].append(row);snapshot[role]=(data_start,data_end)
            print('QA_CLIP',action.name,len(frames),'finite',row['finite_pass'],'contacts',row['pepper_contact_pass'],flush=True)
        # root yaw should not change the measured hand/prop separation.
        if 'idle' in roles:
            set_action(arm,roles['idle']);scene.frame_set(round(roles['idle'].frame_range[0]));bpy.context.view_layer.update()
            parent=arm.parent or arm;old_matrix=parent.matrix_world.copy()
            from mathutils import Matrix
            pre=contact(evaluate(parts),parts,baseline)
            parent.matrix_world=Matrix.Rotation(math.radians(137),4,'Z')@parent.matrix_world
            bpy.context.view_layer.update();post=contact(evaluate(parts),parts,baseline)
            parent.matrix_world=old_matrix;bpy.context.view_layer.update()
            report['root_yaw_contact_invariance']={'before':pre,'after':post,'pass':pre['pass'] and post['pass'] and max(abs(pre['distances_m'][s]-post['distances_m'][s]) for s in ('L','R'))<1e-5}
    report['endpoint_pose_comparisons']={}
    if 'idle' in snapshot:
        for role in ('summon','attack','turn'):
            if role in snapshot:
                delta=max_delta(snapshot['idle'][0],snapshot[role][1])
                report['endpoint_pose_comparisons'][role+'_end_to_idle_start']={'maximum_vertex_delta_m':delta,'pass':delta<2e-5}
    report['full_resolution_extremes']=[]
    clip_config=json.loads((SOURCE/'config/guoba_animation.json').read_text())
    configured={r['name']:r for r in clip_config['clips']}
    with subdivision(parts,'max'):
        for action in sorted(actions,key=lambda x:x.name):
            set_action(arm,action);start,end=map(round,action.frame_range)
            samples=sorted(set([start,end]+[round(start+(end-start)*t) for t in (.25,.5,.75)]
                +[round(start+t*report['fps']) for t in configured.get(action.name,{}).get('review_times',[])]))
            for frame in samples:
                scene.frame_set(frame);bpy.context.view_layer.update();data=evaluate(parts,True)
                tri=sum(v['triangles'] for v in data.values());detail={'action':action.name,'role':clip_role(action),'frame':frame,
                    'triangles_including_pepper':tri,'bounds_m':bounds(data),'objects':summary(data),'intersection':{}}
                if not a.skip_intersection:
                    for o in parts:
                        if o.get('guoba_region') in ('torso','head'):detail['intersection'][o.name]=self_intersection(data[o.name])
                detail['pass']=tri<=1_500_000 and all(v['finite'] and v['zero_area_triangles']==0 and v['signed_volume']>0 for v in data.values()) and all(v['pass'] for v in detail['intersection'].values())
                if clip_role(action)=='idle' or (clip_role(action) in ('summon','attack','turn') and frame==end):
                    detail['ground_rest_or_landing_pass']=abs(detail['bounds_m']['min'][2])<.004
                    detail['pass'] &= detail['ground_rest_or_landing_pass']
                report['full_resolution_extremes'].append(detail)
                print('QA_EXTREME',action.name,frame,tri,'pass',detail['pass'],flush=True)
    checkpoints=json.loads((HERE/'checkpoint_hashes_before.json').read_text(encoding='utf-8-sig'))
    report['preserved_source_checkpoints']=[{'path':r['File'],'before':r['SHA256'].lower(),'after':sha(r['File']),
      'pass':r['SHA256'].lower()==sha(r['File'])} for r in checkpoints]
    report['required_action_roles']={'actual':list(roles),'idle_summon_attack_present':all(s in roles for s in ('idle','summon','attack')),'at_least_four_actions':len(actions)>=4}
    report['blend_sha256_after']=sha(a.blend);report['blend_file_unchanged']=before==report['blend_sha256_after']
    report['pass']=(all(r['pass'] for r in report['weights']) and all(r['pass'] for r in report['uv_preservation'])
      and report['closed_muzzle_policy']['pass'] and report['fire_socket']['pass']
      and all(r['finite_pass'] and r['pepper_contact_pass'] and r['fire_socket_follow_pass'] and r['loop_pass'] is not False for r in report['clips'])
      and all(r['pass'] for r in report['endpoint_pose_comparisons'].values())
      and all(r['pass'] for r in report['full_resolution_extremes']) and report.get('root_yaw_contact_invariance',{}).get('pass',False)
      and all(r['pass'] for r in report['preserved_source_checkpoints']) and report['required_action_roles']['idle_summon_attack_present']
      and report['required_action_roles']['at_least_four_actions'] and report['blend_file_unchanged'])
    a.output.parent.mkdir(exist_ok=True,parents=True);a.output.write_text(json.dumps(report,indent=2))
    print('INDEPENDENT_ANIMATION_QA',json.dumps({'path':str(a.output),'pass':report['pass']}),flush=True)
    if not report['pass']:raise RuntimeError('Independent animation QA failed; see JSON for specific checks.')
if __name__=='__main__':main()
