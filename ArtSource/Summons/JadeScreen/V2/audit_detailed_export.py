"""Read-only detailed FBX round-trip audit, no exports or source saves."""
import bpy,json,hashlib
from pathlib import Path
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[3]
OUT=ROOT/'Artifacts/Summons/JadeScreen-v2/DetailedGeometry'
FBX=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_detailed.fbx'
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(FBX))
parts=[];dep=bpy.context.evaluated_depsgraph_get()
for ob in bpy.context.scene.objects:
    if ob.type!='MESH':continue
    ev=ob.evaluated_get(dep);me=ev.to_mesh();me.calc_loop_triangles()
    parts.append(dict(name=ob.name,triangles=len(me.loop_triangles),near_zero_area_triangles=sum(t.area<1e-12 for t in me.loop_triangles),
      material_slots=len(me.materials),positive_scale=all(s>0 for s in ob.scale)))
    ev.to_mesh_clear()
veil=bpy.data.objects['Veil'];uv=veil.data.uv_layers.active
rect=json.loads((HERE/'detailed_shape_config.json').read_text())['veil_uv']
error=0
for loop in veil.data.loops:
    v=veil.data.vertices[loop.vertex_index].co;expected=((v.x-rect['u_min'])/(rect['u_max']-rect['u_min']),(v.z-rect['v_min'])/(rect['v_max']-rect['v_min']))
    actual=uv.data[loop.index].uv;error=max(error,abs(expected[0]-actual[0]),abs(expected[1]-actual[1]))
report=dict(export_sha256=hashlib.sha256(FBX.read_bytes()).hexdigest(),
  round_trip_triangles=sum(p['triangles'] for p in parts),near_zero_area_triangles=sum(p['near_zero_area_triangles'] for p in parts),
  mesh_count=len(parts),all_positive_scales=all(p['positive_scale'] for p in parts),parts=parts,
  veil_uv0_maximum_error=error,veil_sheet_count=sum(o.type=='MESH' and o.name=='Veil' for o in bpy.context.scene.objects),
  animation_actions=len(bpy.data.actions),camera_count=sum(o.type=='CAMERA' for o in bpy.context.scene.objects),
  light_count=sum(o.type=='LIGHT' for o in bpy.context.scene.objects))
source=json.loads((HERE/'detailed.manifest.json').read_text())
assert report['round_trip_triangles']==source['measurements']['evaluated_triangles']
assert report['near_zero_area_triangles']==0 and report['all_positive_scales']
assert report['veil_uv0_maximum_error']<1e-5 and report['veil_sheet_count']==1
assert report['animation_actions']==report['camera_count']==report['light_count']==0
(OUT/'fbx-round-trip-audit.json').write_text(json.dumps(report,indent=2)+'\n')
print('FBX_AUDIT_PASS',json.dumps({k:v for k,v in report.items() if k!='parts'}))
