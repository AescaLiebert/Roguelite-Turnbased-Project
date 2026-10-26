"""In-memory source probe; never saves a model."""
import sys, json, importlib.util, argparse
from pathlib import Path
import bpy
ROOT=Path(__file__).resolve().parents[4]
SOURCE=ROOT/'ArtSource/Summons/Guoba-v2'
sys.path.insert(0,str(SOURCE/'scripts'))
import guoba_refined_topology as topo
spec=importlib.util.spec_from_file_location('independent_qa',Path(__file__).with_name('independent_qa.py'))
qa=importlib.util.module_from_spec(spec);spec.loader.exec_module(qa)
p=argparse.ArgumentParser();p.add_argument('--level',type=int,default=1);p.add_argument('--pose',default='all');opt=p.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
bpy.ops.wm.read_factory_settings(use_empty=True)
block=json.loads((SOURCE/'config/guoba_blockout.json').read_text());cfg=json.loads((SOURCE/'config/guoba_refined.json').read_text());cfg['subdivision_levels']=opt.level
clay=bpy.data.materials.new('ProbeClay')
results=[]
for pose in ('neutral','seated'):
 if opt.pose not in ('all',pose):continue
 scene=bpy.data.scenes.new('Probe_'+pose);bpy.context.window.scene=scene
 entry=topo.build_refined_character(scene,block,cfg,pose,clay);bpy.context.view_layer.update();graph=bpy.context.evaluated_depsgraph_get()
 for obj in entry['parts'][:2]:
  ev=obj.evaluated_get(graph);mesh=ev.to_mesh();regions=json.loads(obj['guoba_material_regions'])
  row={'pose':pose,'name':obj.name,'level':opt.level,'quality':qa.inspect_mesh(mesh),'intersections':qa.self_intersections(mesh,sample_limit=3000,region_names=regions)}
  print('PROBE',json.dumps({'pose':pose,'name':obj.name,'intersections':row['intersections']['nonadjacent_intersecting_triangle_pairs'],'regions':row['intersections']['region_pair_counts']}),flush=True);results.append(row);ev.to_mesh_clear()
Path(__file__).with_name(f'geometry_probe_level{opt.level}_{opt.pose}.json').write_text(json.dumps(results,indent=2))
