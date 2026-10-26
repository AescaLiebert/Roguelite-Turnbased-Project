"""Steps 5-6: anatomical UVs, editable atlas paint, final UV-driven toon shader.

Preserves guoba_refined.blend. No rig, animation, FBX or gameplay asset changes.
"""
from __future__ import annotations
import argparse, hashlib, importlib.util, json, math, os, re, shutil, subprocess, sys, uuid
from pathlib import Path
import bpy
import numpy as np
from mathutils import Vector

SOURCE=Path(__file__).resolve().parents[1]
PROJECT=SOURCE.parents[2]
ARTIFACTS=PROJECT/'Artifacts/Summons/Guoba-v2/Stage05-06'
PYTHON=Path('C:/Users/Apricha/AppData/Local/Programs/Python/Python313/python.exe')

def module(name,filename):
    spec=importlib.util.spec_from_file_location(name,SOURCE/'scripts'/filename)
    result=importlib.util.module_from_spec(spec);sys.modules[name]=result;spec.loader.exec_module(result)
    return result

def key(obj):
    return re.sub(r'\.\d{3}$','',obj.name.removeprefix('SculptMaster_'))

def entry_for(scene,pose):
    bpy.context.window.scene=scene;bpy.context.view_layer.update()
    root=next(obj for obj in scene.objects if 'anchors_root_space' in obj)
    parts=sorted([obj for obj in scene.objects if obj.type=='MESH' and obj.get('generator')=='GuobaV2_Stage04'],key=key)
    return {'scene':scene,'pose':pose,'root':root,'parts':parts,'scale':float(root.scale.x),
            'anchors':json.loads(root['anchors_root_space']),'guides':[],
            'key_light':next(obj for obj in scene.objects if obj.type=='LIGHT' and 'Key' in obj.name)}

def save_uv_data(parts,path):
    result=[]
    for obj in parts:
        uv=obj.data.uv_layers['GuobaUV']
        result.append({'object':obj.name,'role':obj.get('guoba_region'),'edges':[[list(uv.data[li].uv),list(uv.data[obj.data.polygons[p.index].loop_start+(j+1)%p.loop_total].uv)] for p in obj.data.polygons for j,li in enumerate(p.loop_indices)],
          'polygons':[[list(uv.data[li].uv) for li in p.loop_indices] for p in obj.data.polygons]})
    path.write_text(json.dumps(result))

def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--render',action='store_true');parser.add_argument('--quick',action='store_true')
    parser.add_argument('--reuse-uv-paint',action='store_true',help='Reuse this generation UV/paint checkpoint; shader/renders only')
    opt=parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
    ARTIFACTS.mkdir(parents=True,exist_ok=True);renders=ARTIFACTS/'Renders';renders.mkdir(exist_ok=True)
    sourceblend=SOURCE/'guoba_refined.blend';checkpoint=ARTIFACTS/'guoba_uv_paint_checkpoint.blend'
    input_hash=hashlib.sha256(sourceblend.read_bytes()).hexdigest()
    if opt.reuse_uv_paint and not checkpoint.is_file(): raise FileNotFoundError(checkpoint)
    bpy.ops.wm.open_mainfile(filepath=str(checkpoint if opt.reuse_uv_paint else sourceblend))
    bpy.context.preferences.filepaths.save_version=0
    uv=module('guoba_uv_layout','guoba_uv_layout.py');final=module('guoba_final_shader','guoba_final_shader.py')
    refined=module('guoba_refined_helpers','build_refined.py');base=module('guoba_blockout_helpers','build_blockout.py')
    paint=json.loads((SOURCE/'config/guoba_texture_paint.json').read_text());shader=final.load_config()
    entries=[]
    for pose in ('neutral','seated'):
        scene=next(s for s in bpy.data.scenes if s.name in ('GuobaV2_'+pose.title()+'_Refined','GuobaV2_'+pose.title()+'_Textured'))
        scene.name='GuobaV2_'+pose.title()+'_Textured'
        entries.append(entry_for(scene,pose))
    correspondence=module('guoba_paint_correspondence','guoba_paint_correspondence.py')
    correspondence_report=correspondence.correct_correspondence(entries[0],entries[1])
    correspondence_report['ground_correction_m']={}
    for entry in entries:
        bpy.context.window.scene=entry['scene'];bpy.context.view_layer.update()
        bottom=refined.exact_bounds([o for o in entry['parts'] if not o.hide_render])['min'][2]
        entry['root'].location.z-=bottom
        correspondence_report['ground_correction_m'][entry['pose']]=-bottom
        for obj in entry['scene'].objects:
            if obj.name.startswith('Ground_Contact_Plan') and obj.parent==entry['root']:
                obj.location.z=-entry['root'].location.z/entry['root'].scale.z
        bpy.context.view_layer.update()
    (ARTIFACTS/'paint_correspondence.json').write_text(json.dumps(correspondence_report,indent=2))
    bpy.context.window.scene=entries[0]['scene'];bpy.context.view_layer.update()
    if not opt.reuse_uv_paint:
        print('UV_START',flush=True)
        visibility=[(o,o.hide_viewport,o.hide_get()) for o in entries[0]['parts']]
        for obj,_,_ in visibility:obj.hide_viewport=False;obj.hide_set(False)
        bpy.context.view_layer.update()
        seams=uv.layout(entries[0]['parts'],paint['uv_island_margin'])
        source_parts={key(obj):obj for obj in entries[0]['parts']}
        for obj in entries[1]['parts']:uv.transfer_uv(source_parts[key(obj)],obj)
        master=bpy.data.scenes.get('GuobaV2_Sculpt_Master')
        for obj in master.objects:
            if obj.type=='MESH' and key(obj) in source_parts:uv.transfer_uv(source_parts[key(obj)],obj)
        save_uv_data(entries[0]['parts'],ARTIFACTS/'uv_layout.json')
        mesh_path=ARTIFACTS/'neutral_paint_mesh.npz'
        names=uv.export_paint_mesh(entries[0],mesh_path)
        manifest={'source':str(SOURCE),'mesh':str(mesh_path),'anchors':entries[0]['anchors'],'region_names':names,'report':str(ARTIFACTS/'texture_paint_report.json')}
        manifest_path=ARTIFACTS/'paint_input.json';manifest_path.write_text(json.dumps(manifest,indent=2))
        (ARTIFACTS/'uv_seams.json').write_text(json.dumps(seams,indent=2))
        print('PAINT_START',flush=True)
        subprocess.run([str(PYTHON),str(SOURCE/'scripts/paint_guoba_atlas.py'),str(manifest_path)],check=True)
        for obj,viewport,hidden in visibility:obj.hide_viewport=viewport;obj.hide_set(hidden)
        bpy.ops.wm.save_as_mainfile(filepath=str(checkpoint))
    subprocess.run([str(PYTHON),str(SOURCE/'scripts/make_texture_diagnostics.py')],check=True)
    maps={}
    for name in ('BaseColor','ShadowColor','ControlMap'):
        image=bpy.data.images.load(str(SOURCE/'Textures'/('Guoba_'+name+'.png')),check_existing=False)
        image.name='GuobaV2_'+name;image.colorspace_settings.name='Non-Color' if name=='ControlMap' else 'sRGB'
        if name=='ControlMap':image.alpha_mode='CHANNEL_PACKED'
        image.use_fake_user=True;image.pack();maps[name]=image
    shader_reports=[]
    for entry in entries:
        bpy.context.window.scene=entry['scene'];bpy.context.view_layer.update()
        # Keep semantic face region tags available for later paint/rig work.
        for obj in entry['parts']:
            obj['guoba_paint_face_regions']=json.dumps([m.get('guoba_region','gold') for m in obj.data.materials])
            obj['face_policy']=paint['face_policy']
        result=final.apply_final(entry,maps,shader);entry['materials']=result['materials'];shader_reports.append(result['report'])
        entry['scene']['stage']='05-06';entry['scene']['face_policy']=paint['face_policy']
        entry['scene'].render.resolution_x=entry['scene'].render.resolution_y=960
        entry['scene'].eevee.taa_render_samples=64
    # The earlier blockout proof stays preserved in its own source checkpoint.
    for scene in list(bpy.data.scenes):
        if 'Blockout_Shader_Proof' in scene.name:bpy.data.scenes.remove(scene)
    bpy.context.window.scene=entries[1]['scene'];bpy.context.view_layer.update()
    paths=[sourceblend]+[SOURCE/'config'/n for n in ('guoba_texture_paint.json','guoba_final_shader.json','guoba_preview_shader.json')]+[SOURCE/'scripts'/n for n in ('guoba_uv_layout.py','paint_guoba_atlas.py','build_textured.py','guoba_final_shader.py','guoba_paint_correspondence.py','make_texture_diagnostics.py')]
    hashes={str(p.relative_to(SOURCE)):hashlib.sha256(p.read_bytes()).hexdigest() for p in paths}
    generation=hashlib.sha256(json.dumps(hashes,sort_keys=True).encode()).hexdigest()
    provenance={'files':hashes,'generation_sha256':generation,'source_refined_sha256':input_hash}
    counts=[refined.triangle_report(entry,1500000) for entry in entries]
    master=bpy.data.scenes.get('GuobaV2_Sculpt_Master')
    master_entry={'scene':master,'parts':[o for o in master.objects if o.type=='MESH' and not o.hide_render],'pose':'sculpt_master'}
    counts.append(refined.triangle_report(master_entry,1500000))
    render_manifest={}
    if opt.render:
        for entry in entries:
            if opt.quick and entry['pose']!='seated':continue
            bpy.context.window.scene=entry['scene'];bpy.context.view_layer.update()
            for view in (('front','three_quarter') if opt.quick else ('front','side','back','three_quarter','face')):
                refined.camera_view(entry,view,base)
                refined.render_one(entry,f"{entry['pose']}_{view}_textured.png",render_manifest,provenance,'final_uv_toon',view,renders)
            refined.camera_view(entry,'three_quarter',base)
            for mode in ('base',) if opt.quick else ('base','shadow','control'):
                final.set_display_mode(entry['materials'],mode)
                refined.render_one(entry,f"{entry['pose']}_{mode}.png",render_manifest,provenance,'uv_'+mode,'three_quarter',renders)
            final.set_display_mode(entry['materials'],'toon')
            if not opt.quick:
                checker=bpy.data.images.load(str(SOURCE/'Textures/Guoba_UVChecker.png'),check_existing=True)
                checker.colorspace_settings.name='sRGB'
                nodes=[node for mat in entry['materials'].values() for node in mat.node_tree.nodes if node.type=='TEX_IMAGE' and node.image==maps['BaseColor']]
                for node in nodes:node.image=checker
                final.set_display_mode(entry['materials'],'base')
                refined.render_one(entry,f"{entry['pose']}_uv_checker.png",render_manifest,provenance,'uv_checker','three_quarter',renders)
                for node in nodes:node.image=maps['BaseColor']
                final.set_display_mode(entry['materials'],'toon')
            if not opt.quick and entry['pose']=='seated':
                light=entry['key_light'];original=light.location.copy()
                for degrees in (-65,0,65):
                    theta=math.radians(degrees);x,y,z=original
                    light.location=(x*math.cos(theta)-y*math.sin(theta),x*math.sin(theta)+y*math.cos(theta),z)
                    base.aim(light,Vector((0,0,1))*entry['scale'])
                    refined.render_one(entry,f'seated_light_{degrees:+d}.png',render_manifest,provenance,'light_rotation','three_quarter',renders)
                light.location=original;base.aim(light,Vector((0,0,1))*entry['scale'])
            refined.camera_view(entry,'three_quarter',base)
    bpy.context.window.scene=entries[1]['scene'];bpy.context.view_layer.update()
    notes=bpy.data.texts.get('READ_ME_Stage05_06') or bpy.data.texts.new('READ_ME_Stage05_06')
    notes.clear();notes.write('Guoba v2 / STAGES 5-6\nUnique anatomical UV atlas, editable script-authored painted sRGB lit and shadow colors, linear control map.\nClosed cream muzzle with no visible mouth. Back/side motifs use the supplied fanart and remain provisional.\nFinal EEVEE UV shader and matching Unity URP source in UnityShader/. No rig, animation or model export yet.\nSee README_stage05-06.md.\n')
    for image in maps.values():image.filepath='//Textures/'+Path(image.filepath).name
    output=SOURCE/'guoba_textured.blend';staging=output.with_name(output.stem+'.build-'+uuid.uuid4().hex[:8]+'.blend')
    if output.exists():
        previous=ARTIFACTS/'Previous';previous.mkdir(exist_ok=True);shutil.copy2(output,previous/'guoba_textured.previous.blend')
    bpy.ops.wm.save_as_mainfile(filepath=str(staging),relative_remap=False);os.replace(staging,output)
    report={'stage':'05-06','blend':str(output),'blender':bpy.app.version_string,'provenance':provenance,
       'face_policy':paint['face_policy'],'uv_policy':'Identical unique neutral bind-pose UVs on both poses and sculpt cage','paint_correspondence':correspondence_report,
       'scenes':counts,'shaders':shader_reports,'paint':json.loads((ARTIFACTS/'texture_paint_report.json').read_text()),
       'maps':{n:{'path':str(SOURCE/'Textures'/('Guoba_'+n+'.png')),'colorspace':im.colorspace_settings.name,'size':list(im.size),'packed':bool(im.packed_file)} for n,im in maps.items()},
       'scope':{'uv':True,'painted_textures':True,'eevee_shader':True,'unity_shader_source':True,'rig':False,'animations':False,'model_export':False,'gameplay_changes':False,'outline_geometry':False}}
    (ARTIFACTS/'textured_validation.json').write_text(json.dumps(report,indent=2))
    (ARTIFACTS/'render_manifest.json').write_text(json.dumps({'provenance':provenance,'renders':render_manifest},indent=2))
    print('TEXTURED_COMPLETE',json.dumps({'blend':str(output),'counts':{r['scene']:r['evaluated_triangles'] for r in counts}}),flush=True)

if __name__=='__main__':main()
