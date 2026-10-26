"""Guoba steps 7-8: seated skin rig, four actions, counted runtime LODs and FBX.

Run in an isolated Blender 5.1 process. Earlier source checkpoints are read only.
"""
from __future__ import annotations
import argparse, hashlib, importlib.util, json, math, os, shutil, sys, uuid
from pathlib import Path
import bpy
import numpy as np
from mathutils import Vector

SOURCE=Path(__file__).resolve().parents[1]
PROJECT=SOURCE.parents[2]
ARTIFACTS=PROJECT/'Artifacts/Summons/Guoba-v2/Stage07-08'
EXPORT=SOURCE/'Export'
PART_NAMES={'torso':'Body','head':'Head','eye':'Eye','nose':'Nose','chili':'Pepper','stem':'Stem'}

def module(name,filename):
    spec=importlib.util.spec_from_file_location(name,SOURCE/'scripts'/filename)
    result=importlib.util.module_from_spec(spec);sys.modules[name]=result;spec.loader.exec_module(result);return result

def digest(path):return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def active(scene):
    bpy.context.window.scene=scene;bpy.context.view_layer.update()

def world_anchors(anchors,root):
    matrix=root.matrix_world.copy();s=root.scale.x
    result=json.loads(json.dumps(anchors))
    for name in ('torso_center','head_center','chili_center','muzzle_center','fire_emission','nose_center'):
        if name in result:result[name]=list(matrix@Vector(result[name]))
    for name in ('torso_radii','head_radii'):
        if name in result:result[name]=[v*s for v in result[name]]
    for name in ('shoulders','wrists','palms','hips','ankles','eyes'):
        if name in result:
            for side,point in result[name].items():result[name][side]=list(matrix@Vector(point))
    for name in ('feet','ears'):
        for side,row in result.get(name,{}).items():
            if isinstance(row,dict):
                row['center']=list(matrix@Vector(row['center']))
                if 'radii' in row:row['radii']=[v*s for v in row['radii']]
    return result

def clone_scene(source_scene):
    active(source_scene)
    root=next(o for o in source_scene.objects if 'anchors_root_space' in o)
    anchors=world_anchors(json.loads(root['anchors_root_space']),root)
    scale=float(root.scale.x)
    scene=bpy.data.scenes.new('GuobaV2_Animated')
    scene.render.engine='BLENDER_EEVEE';scene.world=source_scene.world.copy()
    scene.view_settings.view_transform='Standard';scene.view_settings.look='None'
    scene.view_settings.exposure=0;scene.view_settings.gamma=1
    scene.render.film_transparent=True;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA'
    scene.render.resolution_x=scene.render.resolution_y=640;scene.render.resolution_percentage=100
    scene.eevee.taa_render_samples=32;scene.eevee.shadow_ray_count=4
    scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
    scene['face_policy']='Closed cream muzzle with no visible mouth, cavity or mouth animation'
    scene['scope']='Seated presentation rig; reference-guided timing, not extracted game animation data'
    parts=[]
    for original in source_scene.objects:
        if original.type=='MESH' and original.get('generator')=='GuobaV2_Stage04' and not original.hide_render:
            obj=original.copy();obj.data=original.data.copy();obj.parent=None
            obj.matrix_world.identity();obj.data.transform(original.matrix_world)
            role=original.get('guoba_region');label=PART_NAMES.get(role,role.title())
            if role=='eye':label+='_'+('L' if '.L' in original.name else 'R')
            obj.name='Guoba_Source_'+label
            obj['guoba_source_object']=original.name
            obj['guoba_export_part']=label
            obj['face_policy']=scene['face_policy'];scene.collection.objects.link(obj);parts.append(obj)
        elif original.type in ('LIGHT','CAMERA'):
            obj=original.copy();obj.data=original.data.copy();obj.parent=None;obj.matrix_world=original.matrix_world.copy()
            obj.name='AnimationReview_'+original.name;scene.collection.objects.link(obj)
            if original==source_scene.camera:scene.camera=obj
    active(scene)
    return {'scene':scene,'pose':'seated','parts':sorted(parts,key=lambda o:o.name),'anchors':anchors,'scale':scale,'guides':[]}

def bone_marker(scene,rig,name,bone,world):
    marker=bpy.data.objects.new(name,None);scene.collection.objects.link(marker)
    marker.empty_display_type='SPHERE';marker.empty_display_size=.025
    marker.parent=rig;marker.parent_type='BONE';marker.parent_bone=bone
    marker.matrix_world.translation=world
    marker.hide_render=True
    return marker

def evaluated_bounds(parts):
    graph=bpy.context.evaluated_depsgraph_get();low=np.array([np.inf]*3);high=-low
    triangles=0
    for obj in parts:
        ev=obj.evaluated_get(graph);mesh=ev.to_mesh();mesh.calc_loop_triangles()
        points=np.array([ev.matrix_world@v.co for v in mesh.vertices])
        low=np.minimum(low,points.min(0));high=np.maximum(high,points.max(0));triangles+=len(mesh.loop_triangles)
        ev.to_mesh_clear()
    return {'min':low.tolist(),'max':high.tolist(),'triangles':triangles}

def set_action(rig,action,frame=1):
    rig.animation_data.action=action
    if action.slots:rig.animation_data.action_slot=action.slots[0]
    for track in rig.animation_data.nla_tracks:track.mute=True
    bpy.context.scene.frame_set(frame);bpy.context.view_layer.update()

def make_runtime(entry,rigging):
    scene=bpy.data.scenes.new('GuobaV2_RuntimeExport');scene.render.fps=30;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
    rig=entry['root'];scene.collection.objects.link(rig)
    rows=[];all_parts=[]
    for lod,levels in enumerate((2,1,0)):
        col=bpy.data.collections.new('Guoba_Runtime_LOD'+str(lod));scene.collection.children.link(col)
        active(scene);parts=[];weights=[]
        for original in entry['parts']:
            obj=original.copy();obj.data=original.data.copy();obj.parent=rig
            obj.name='Guoba_'+original['guoba_export_part']+'_LOD'+str(lod)
            obj['lod_level']=lod;obj['scope']='Baked subdivision and pruned normalized weights for Unity Generic rig'
            col.objects.link(obj);bpy.ops.object.select_all(action='DESELECT');obj.select_set(True);bpy.context.view_layer.objects.active=obj
            for mod in list(obj.modifiers):
                if mod.type=='SUBSURF':
                    if levels:
                        mod.levels=mod.render_levels=levels;bpy.ops.object.modifier_apply(modifier=mod.name)
                    else:obj.modifiers.remove(mod)
            weights.append({'object':obj.name,**rigging.prune_skin(obj,rig,4)})
            parts.append(obj)
        bounds=evaluated_bounds(parts)
        if bounds['triangles']>1500000:raise ValueError('Runtime LOD exceeds user budget')
        rows.append({'lod':lod,'subdivision':levels,'triangles':bounds['triangles'],'bounds':bounds,'weights':weights,'objects':[o.name for o in parts]})
        all_parts+=parts
    return scene,all_parts,rows

def export_fbx(scene,rig,parts,actions,path):
    active(scene);bpy.ops.object.select_all(action='DESELECT')
    for obj in parts+[rig]:obj.select_set(True)
    bpy.context.view_layer.objects.active=rig
    rig.animation_data.action=None
    for track in list(rig.animation_data.nla_tracks):rig.animation_data.nla_tracks.remove(track)
    for name,action in actions.items():
        track=rig.animation_data.nla_tracks.new();track.name=name
        strip=track.strips.new(name,1,action);strip.name=name
        strip.action_frame_start=float(action['guoba_start_frame']);strip.action_frame_end=float(action['guoba_end_frame'])
        strip.frame_start=1;strip.frame_end=float(action['guoba_end_frame'])
        strip.extrapolation='NOTHING';strip.blend_type='REPLACE';strip.influence=1
        if action.slots:strip.action_slot=action.slots[0]
    bpy.ops.export_scene.fbx(filepath=str(path),check_existing=False,use_selection=True,
        object_types={'MESH','ARMATURE'},global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z',axis_up='Y',use_space_transform=True,bake_space_transform=False,
        use_mesh_modifiers=True,use_mesh_modifiers_render=True,mesh_smooth_type='FACE',use_tspace=False,
        use_triangles=True,add_leaf_bones=False,primary_bone_axis='Y',secondary_bone_axis='X',
        use_armature_deform_only=False,armature_nodetype='NULL',bake_anim=True,
        bake_anim_use_nla_strips=True,bake_anim_use_all_actions=False,bake_anim_use_all_bones=True,
        bake_anim_force_startend_keying=True,bake_anim_step=1,bake_anim_simplify_factor=0,
        path_mode='STRIP',embed_textures=False,use_custom_props=False)
    for track in rig.animation_data.nla_tracks:track.mute=True

def render_stills(entry,rig,actions,motion,artifacts):
    active(entry['scene']);folder=artifacts/'Renders';folder.mkdir(exist_ok=True)
    manifest=[]
    for clip in motion['clips']:
        for frame in clip['review_frames']:
            set_action(rig,actions[clip['name']],frame)
            filename=f"{clip['role']}_{frame:03d}.png";entry['scene'].render.filepath=str(folder/filename)
            bpy.ops.render.render(write_still=True)
            manifest.append({'clip':clip['name'],'role':clip['role'],'frame':frame,'seconds':(frame-1)/30,'file':filename,'sha256':digest(folder/filename)})
            print('ANIMATION_RENDER',filename,flush=True)
    return manifest

def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--render',action='store_true')
    opt=parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    ARTIFACTS.mkdir(parents=True,exist_ok=True);EXPORT.mkdir(exist_ok=True)
    input_path=SOURCE/'guoba_textured.blend';input_sha=digest(input_path)
    bpy.ops.wm.open_mainfile(filepath=str(input_path));bpy.context.preferences.filepaths.save_version=0
    rigging=module('guoba_rig','guoba_rig.py');motion=module('guoba_motion','guoba_motion.py')
    entry=clone_scene(bpy.data.scenes['GuobaV2_Seated_Textured'])
    rig=rigging.create_bones(entry['scene'],entry['parts'],entry['anchors']);entry['root']=rig
    weight_report=rigging.bind_weights(entry['parts'],rig,entry['anchors'])
    result=motion.build_actions(rig);actions=result['actions'];motion_report=result['report']
    set_action(rig,actions['Guoba_Idle']);rest_bounds=evaluated_bounds(entry['parts'])
    scene,parts,lods=make_runtime(entry,rigging)
    fbx=EXPORT/'GuobaV2.fbx';export_fbx(scene,rig,parts,actions,fbx)
    active(entry['scene']);set_action(rig,actions['Guoba_Idle'])
    for side in ('L','R'):
        bone_marker(entry['scene'],rig,'HandContact.'+side,'Hand.'+side,entry['anchors']['palms'][side])
    bone_marker(entry['scene'],rig,'Fire_Emission_Socket','FireSocket',entry['anchors']['fire_emission'])
    manifest=[]
    if opt.render:manifest=render_stills(entry,rig,actions,motion_report,ARTIFACTS)
    active(entry['scene']);set_action(rig,actions['Guoba_Idle']);entry['scene'].frame_start=1;entry['scene'].frame_end=61
    entry['scene']['active_clip']='Guoba_Idle';rig['anchors_world_space']=json.dumps(entry['anchors'])
    entry['scene']['clip_config']='config/guoba_animation.json'
    # All runtime LODs intentionally remain in the separate export scene.
    notes=bpy.data.texts.new('READ_ME_Stage07_08')
    notes.write('Guoba v2 / STAGES 7-8\nSeated bind-pose skin rig with four authored presentation actions.\nSelect Guoba_Rig and its Action editor to play Idle, Summon, Attack, Despawn.\nNo visible mouth. FireSocket is a hidden presentation origin.\nRuntime export scene contains three mutually exclusive LOD sets; Unity installer creates the LODGroup.\nSee README_stage07-08.md and Export/export_manifest.json.\n')
    source_paths=[input_path,SOURCE/'config/guoba_animation.json']+[SOURCE/'scripts'/n for n in ('guoba_rig.py','guoba_motion.py','build_animated.py')]
    hashes={str(p.relative_to(SOURCE)):digest(p) for p in source_paths}
    generation=hashlib.sha256(json.dumps(hashes,sort_keys=True).encode()).hexdigest()
    export={'asset':'GuobaV2','source_blend':'guoba_animated.blend','fbx':str(fbx),'fbx_sha256':digest(fbx),
       'generation_sha256':generation,'source_hashes':hashes,'unit_meters':1,'source_forward':'-Y','source_up':'Z','fbx_forward':'-Z','fbx_up':'Y',
       'armature':'Guoba_Rig','bones':[{'name':b.name,'parent':b.parent.name if b.parent else None,'deform':b.use_deform} for b in rig.data.bones],
       'fire_bone_path':'Root/Pelvis/Spine/Chest/Neck/Head/FireSocket','closed_muzzle_no_visible_mouth':True,
       'clips':motion_report['clips'],'lods':lods,'maximum_triangles':1500000,'outline_geometry':False,
       'root_motion':'in-place horizontal; vertical travel and uniform scale baked on Root bone',
       'skinning':'Linear, normalized at most four influences after subdivision baking; nonuniform root/object scale not used',
       'textures':{name:str(SOURCE/'Textures'/f'Guoba_{name}.png') for name in ('BaseColor','ShadowColor','ControlMap')}}
    (EXPORT/'export_manifest.json').write_text(json.dumps(export,indent=2))
    output=SOURCE/'guoba_animated.blend'
    if output.exists():
        folder=ARTIFACTS/'Previous';folder.mkdir(exist_ok=True);shutil.copy2(output,folder/'guoba_animated.previous.blend')
    staging=output.with_name(output.stem+'.build-'+uuid.uuid4().hex[:8]+'.blend')
    bpy.ops.wm.save_as_mainfile(filepath=str(staging),relative_remap=False);os.replace(staging,output)
    if digest(input_path)!=input_sha:raise RuntimeError('Earlier textured checkpoint changed')
    report={'stage':'07-08','generation_sha256':generation,'blend':str(output),'blend_sha256':digest(output),
        'source_textured_unchanged':True,'weights':weight_report,'rest_bounds':rest_bounds,'motion':motion_report,'export':export}
    (ARTIFACTS/'animated_validation.json').write_text(json.dumps(report,indent=2))
    (ARTIFACTS/'render_manifest.json').write_text(json.dumps({'generation_sha256':generation,'renders':manifest},indent=2))
    print('ANIMATED_COMPLETE',json.dumps({'blend':str(output),'fbx':str(fbx),'lod_triangles':[l['triangles'] for l in lods]}),flush=True)

if __name__=='__main__':main()
