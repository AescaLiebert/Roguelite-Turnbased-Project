"""Read-only Step 5 export/geometry/veil audit; no exports, no scene/source saves."""
import bpy,json,hashlib,numpy as np
from pathlib import Path
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[3]
OUT=ROOT/'Artifacts/Summons/JadeScreen-v2/Texturing'
FBX=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_textured.fbx'
def records(objects):
    dep=bpy.context.evaluated_depsgraph_get();result={}
    for ob in objects:
        if ob.type!='MESH':continue
        ev=ob.evaluated_get(dep);mesh=ev.to_mesh();mesh.calc_loop_triangles()
        points=np.array([tuple(ob.matrix_world@v.co) for v in mesh.vertices],np.float64)
        result[ob.name]=dict(triangles=len(mesh.loop_triangles),minimum=points.min(axis=0).tolist(),maximum=points.max(axis=0).tolist(),positive_scale=all(s>0 for s in ob.scale))
        ev.to_mesh_clear()
    return result
bpy.ops.wm.open_mainfile(filepath=str(HERE/'jade_screen_textured.blend'))
prepared=records(bpy.data.collections['Export_Textured_JadeScreen'].objects)
veil=bpy.data.objects['Veil'];rect=json.loads((HERE/'detailed_shape_config.json').read_text())['veil_uv'];error=0
for loop in veil.data.loops:
    co=veil.data.vertices[loop.vertex_index].co;uv=veil.data.uv_layers.active.data[loop.index].uv
    error=max(error,abs(uv.x-(co.x-rect['u_min'])/(rect['u_max']-rect['u_min'])),abs(uv.y-(co.z-rect['v_min'])/(rect['v_max']-rect['v_min'])))
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(FBX))
imported=records(bpy.context.scene.objects)
assert set(prepared)==set(imported),'Part names changed in FBX'
assert sum(p['triangles'] for p in imported.values())==314350
maximum_bounds_error=max(abs(a-b) for name,p in prepared.items() for field in ('minimum','maximum') for a,b in zip(p[field],imported[name][field]))
assert maximum_bounds_error<1e-5
assert all(prepared[n]['triangles']==imported[n]['triangles'] for n in prepared)
assert all(p['positive_scale'] for p in imported.values())
assert error<1e-5
report=dict(export_sha256=hashlib.sha256(FBX.read_bytes()).hexdigest(),mesh_count=len(imported),triangles=314350,
  matching_part_names=True,matching_per_part_triangle_counts=True,maximum_bounds_round_trip_error=maximum_bounds_error,
  veil_uv0_maximum_error=error,positive_scales=True,parts=imported)
(OUT/'fbx-audit.json').write_text(json.dumps(report,indent=2)+'\n')
print('TEXTURED_FBX_AUDIT_PASS',json.dumps({k:v for k,v in report.items() if k!='parts'}))
