import bpy, json, sys, math
from pathlib import Path
from mathutils import Vector
project = Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
sys.path.insert(0, str(project/'ArtSource/Summons/Guoba-v2/scripts'))
import guoba_preview_shader as shader
block = json.loads((project/'ArtSource/Summons/Guoba-v2/config/guoba_blockout.json').read_text())
config = shader.load_config()
scene=bpy.context.scene
for obj in list(scene.objects): bpy.data.objects.remove(obj, do_unlink=True)
root=bpy.data.objects.new('ShaderTestRoot',None); scene.collection.objects.link(root)
parts=[]
# Anatomy mask and material-slot path, plus unpatterned palette spheres.
for name, region, loc, scale in [
 ('Head_Test','head',(0,0,1.70),(.57,.43,.49)),
 ('Torso_Test','torso',(0,.025,.91),(.55,.405,.55)),
 ('Gold_Test','gold',(-1.1,0,1.70),(.36,.36,.36)),
 ('Cream_Test','muzzle',(-1.1,0,.85),(.36,.36,.36)),
 ('Cocoa_Test','tail',(1.1,0,1.70),(.36,.36,.36)),
 ('Chili_Test','chili',(1.1,0,.85),(.36,.36,.36))]:
 bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=32, location=loc)
 obj=bpy.context.object; obj.name=name; obj.scale=scale; obj.parent=root
 for poly in obj.data.polygons: poly.use_smooth=True
 obj['guoba_region']=region; parts.append(obj)
entry={'scene':scene,'root':root,'parts':parts,'pose':'neutral','scale':1.0,'anchors':{}}
result=shader.apply_preview(entry,block,config)
world=bpy.data.worlds.new('ShaderTestWorld'); world.use_nodes=True
world.node_tree.nodes['Background'].inputs['Color'].default_value=(.7,.75,.85,1)
world.node_tree.nodes['Background'].inputs['Strength'].default_value=.08
scene.world=world
for name,pos,power,size in [('Key',(-3.5,-4.5,6),450,4),('Fill',(3.4,-2,3.5),220*.22,3.5),('Rim',(1,3.5,4.2),420*.16,3)]:
 data=bpy.data.lights.new(name,'AREA'); data.energy=power; data.shape='DISK'; data.size=size
 obj=bpy.data.objects.new(name,data); scene.collection.objects.link(obj); obj.location=pos
 obj.rotation_euler=(Vector((0,0,1))-obj.location).to_track_quat('-Z','Y').to_euler()
camdata=bpy.data.cameras.new('ShaderTestCamera'); cam=bpy.data.objects.new('ShaderTestCamera',camdata); scene.collection.objects.link(cam)
cam.location=(0,-8,1.4); cam.rotation_euler=(Vector((0,0,1.4))-cam.location).to_track_quat('-Z','Y').to_euler(); camdata.type='ORTHO'; camdata.ortho_scale=3.6; scene.camera=cam
scene.render.resolution_x=576; scene.render.resolution_y=432; scene.render.resolution_percentage=100; scene.render.film_transparent=True
scene.eevee.taa_render_samples=32
out=project/'Artifacts/Summons/Guoba-v2/Stage03-04/ShaderTests'
scene.render.filepath=str(out/'shader_spheres_toon.png'); bpy.ops.render.render(write_still=True)
shader.set_display_mode(result['materials'],'base'); scene.render.filepath=str(out/'shader_spheres_base.png'); bpy.ops.render.render(write_still=True)
shader.set_display_mode(result['materials'],'clay'); scene.render.filepath=str(out/'shader_spheres_clay.png'); bpy.ops.render.render(write_still=True)
result['report']['group_inputs']=[item.name for item in shader.make_group(config).interface.items_tree if item.item_type=='SOCKET' and item.in_out=='INPUT']
result['report']['node_counts']={k:len(v.node_tree.nodes) for k,v in result['materials'].items()}
result['report']['renders']=['shader_spheres_toon.png','shader_spheres_base.png','shader_spheres_clay.png']
(out/'shader_test.json').write_text(json.dumps(result['report'],indent=2))
print('SHADER_TEST_OK',json.dumps(result['report']['node_counts']))
