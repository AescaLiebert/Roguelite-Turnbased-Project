"""Read baseline, apply correction in memory, inspect both cage/evaluated skin."""
from pathlib import Path
import argparse, importlib.util, json, sys
import bpy

PROJECT=Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
SOURCE=PROJECT/'ArtSource/Summons/Guoba-v2'
def module(name,path):
    spec=importlib.util.spec_from_file_location(name,path)
    mod=importlib.util.module_from_spec(spec);sys.modules[name]=mod;spec.loader.exec_module(mod);return mod
parser=argparse.ArgumentParser()
parser.add_argument('--blend',type=Path,default=SOURCE/'guoba_refined.blend')
parser.add_argument('--output',type=Path,default=Path(__file__).with_name('paint_correspondence_test.json'))
args=parser.parse_args(sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else [])
bpy.ops.wm.open_mainfile(filepath=str(args.blend))
builder=module('qa_build_textured',SOURCE/'scripts/build_textured.py')
correction=module('qa_correspondence',SOURCE/'scripts/guoba_paint_correspondence.py')
qa=module('qa_geometry',PROJECT/'Artifacts/Summons/Guoba-v2/Stage03-04/independent_qa.py')
entries=[builder.entry_for(next(s for s in bpy.data.scenes if s.name in ('GuobaV2_'+p.title()+'_Refined','GuobaV2_'+p.title()+'_Textured')),p) for p in ('neutral','seated')]
obj=next(o for o in entries[1]['parts'] if o.get('guoba_region')=='torso')
before=qa.inspect_mesh(obj.data)
report={'before_cage':before,'correction':correction.correct_correspondence(*entries),'checks':[]}
bpy.context.window.scene=entries[1]['scene']
bpy.context.view_layer.update()
for level in (0,2,3):
    for modifier in obj.modifiers:
        if modifier.type=='SUBSURF': modifier.levels=level
    bpy.context.view_layer.update()
    evaluated=obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh=evaluated.to_mesh()
    quality=qa.inspect_mesh(mesh)
    quality['subdivision_level']=level
    print('INTERSECTION_CHECK_START',level,flush=True)
    quality['self_intersections']=qa.self_intersections(mesh)
    quality['pass']=quality['pass'] and quality['self_intersections']['pass']
    report['checks'].append(quality)
    evaluated.to_mesh_clear()
    print('INTERSECTION_CHECK_END',level,quality['pass'],flush=True)
report['signed_volume_relative_change']=(report['checks'][0]['signed_local_volume']/before['signed_local_volume']-1)
report['pass']=report['correction']['pass'] and all(r['pass'] for r in report['checks'])
output=args.output
output.write_text(json.dumps(report,indent=2))
print(json.dumps({'pass':report['pass'],'volume_change':report['signed_volume_relative_change'],'report':str(output)}),flush=True)
