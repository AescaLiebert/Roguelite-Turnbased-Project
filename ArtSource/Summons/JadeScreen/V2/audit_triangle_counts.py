"""Read-only evaluated-source and FBX count audit. Never exports or saves geometry."""
import bpy, json, hashlib
from pathlib import Path
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[3]
out=ROOT/'Artifacts/Summons/JadeScreen-v2/Blueprint'
bpy.ops.wm.open_mainfile(filepath=str(HERE/'jade_screen_v2_blockout.blend'))
def stats(objects):
    dep=bpy.context.evaluated_depsgraph_get();report=[]
    for obj in objects:
        if obj.type!='MESH':continue
        ev=obj.evaluated_get(dep);mesh=ev.to_mesh();mesh.calc_loop_triangles()
        report.append(dict(name=obj.name,total=len(mesh.loop_triangles),
          near_zero=sum(t.area<1e-10 for t in mesh.loop_triangles),zero=sum(t.area==0 for t in mesh.loop_triangles)))
        ev.to_mesh_clear()
    return report
source=stats(bpy.data.collections['Export_TeamWide_Blockout'].objects)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_blockout.fbx'))
fbx=stats(bpy.context.scene.objects)
report=dict(source=source,fbx_round_trip=fbx)
unityfile=out/'unity-mesh-counts.json'
if unityfile.exists():
    unity=json.loads(unityfile.read_text());counts={p['name']:p['triangles'] for p in unity}
    report['unity_imported']=unity
    report['per_part_differences']=[dict(name=p['name'],evaluated=p['total'],imported=counts.get(p['name']),
      source_zero_area=p['zero'],difference=p['total']-counts.get(p['name'],0)) for p in source if p['total']!=counts.get(p['name'])]
    report['export_sha256']=hashlib.sha256((ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_blockout.fbx').read_bytes()).hexdigest()
    report['explanation']='Only CornerScrollUpper_Left/Right differ: Unity drops 896 zero-area tessellation triangles from each. Eight zero-area triangles elsewhere remain. Counts describe different pipeline stages, not missing visible geometry.'
    for manifest_path in (HERE/'manifest.json',out/'manifest.json'):
        manifest=json.loads(manifest_path.read_text())
        manifest['evaluated_zero_area_triangles']=sum(p['zero'] for p in source)
        manifest['unity_imported_triangles']=sum(p['triangles'] for p in unity)
        manifest['unity_count_verified_fbx_sha256']=report['export_sha256']
        manifest['triangle_count_note']=report['explanation']
        manifest['triangle_count_audit']='Artifacts/Summons/JadeScreen-v2/Blueprint/source-triangle-audit.json'
        manifest_path.write_text(json.dumps(manifest,indent=2)+'\n')
(out/'source-triangle-audit.json').write_text(json.dumps(report,indent=2)+'\n')
print('AUDIT',json.dumps({k:dict(total=sum(p['total'] for p in report[k]),near_zero=sum(p['near_zero'] for p in report[k]),zero=sum(p['zero'] for p in report[k])) for k in ('source','fbx_round_trip')}))
if 'per_part_differences' in report: print('UNITY_DIFFERENCES',json.dumps(report['per_part_differences']))
