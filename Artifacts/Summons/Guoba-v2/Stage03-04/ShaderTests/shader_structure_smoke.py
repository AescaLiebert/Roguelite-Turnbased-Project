import bpy, json, sys
from pathlib import Path
project=Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
sys.path.insert(0,str(project/'ArtSource/Summons/Guoba-v2/scripts'))
import guoba_preview_shader as shader
block=json.loads((project/'ArtSource/Summons/Guoba-v2/config/guoba_blockout.json').read_text())
config=shader.load_config()
regions=['torso','arm.L','arm.R','hand.L','hand.R','leg.L','leg.R','foot.L','foot.R','head','ear.L','ear.R','muzzle','nose','eye','tail','chili','stem']
entries=[]; results=[]
for i in range(2):
 scene=bpy.data.scenes.new('ShaderIsolation_'+str(i)); root=bpy.data.objects.new('Root'+str(i),None); scene.collection.objects.link(root)
 mesh=bpy.data.meshes.new('Slots'+str(i)); mesh.from_pydata([(0,0,0),(1,0,0),(0,0,1)],[],[(0,1,2)]); obj=bpy.data.objects.new('Head_Connected_Facial_Cage',mesh); scene.collection.objects.link(obj); obj.parent=root
 for region in regions:
  mat=bpy.data.materials.new('Region_'+region); mat['guoba_region']=region; obj.data.materials.append(mat)
 entry={'scene':scene,'root':root,'parts':[obj],'pose':'seated','scale':1}; entries.append(entry); results.append(shader.apply_preview(entry,block,config))
assert set(results[0]['materials'])==set(regions)
assert all(results[0]['materials'][key] != results[1]['materials'][key] for key in regions)
assert shader.make_group(config)==shader.make_group(config)
for entry,result in zip(entries,results):
 for mat in result['materials'].values():
  roots=[node.object for node in mat.node_tree.nodes if node.type=='TEX_COORD']
  assert roots==[entry['root']], (mat.name,roots)
shader.set_display_mode(results[0]['materials'],'base')
for mat in results[1]['materials'].values():
 control=next(node for node in mat.node_tree.nodes if node.type=='GROUP')
 assert control.inputs['Show Base'].default_value==0
bad=bpy.data.materials.new('ForbiddenMouth');bad['guoba_region']='mouth_inner';entries[0]['parts'][0].data.materials.append(bad)
rejected=False
try: shader.apply_preview(entries[0],block,config)
except ValueError as error: rejected='Closed-muzzle' in str(error)
assert rejected
report={'status':'pass','blender_version':bpy.app.version_string,'regions_tested':regions,'closed_muzzle_rejects_old_mouth_slot':rejected,'separate_scene_materials':True,'separate_scene_coordinate_roots':True,'shared_lighting_group_reused':True,'mode_switch_isolation':True,'node_counts':{k:len(v.node_tree.nodes) for k,v in results[1]['materials'].items()}}
(project/'Artifacts/Summons/Guoba-v2/Stage03-04/ShaderTests/shader_structure_test.json').write_text(json.dumps(report,indent=2))
print('SHADER_STRUCTURE_TEST_PASS',json.dumps(report))
