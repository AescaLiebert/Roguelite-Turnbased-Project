"""Read evaluated master, annotate actual used slot order. No exports or source saves."""
import bpy,json
from pathlib import Path
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[3]
bpy.ops.wm.open_mainfile(filepath=str(HERE/'jade_screen_master.blend'))
dep=bpy.context.evaluated_depsgraph_get();slots={}
names={'Gold':'gold','GoldEdge':'edge','DarkRecess':'dark','Veil':'veil'}
for ob in bpy.data.collections['Export_Detailed_JadeScreen'].objects:
    if ob.type!='MESH':continue
    ev=ob.evaluated_get(dep);mesh=ev.to_mesh();mesh.calc_loop_triangles()
    roles=[names[m.name.replace('DETAIL_PROOF_','')] for m in mesh.materials]
    counts=[0]*len(roles)
    for triangle in mesh.loop_triangles:counts[mesh.polygons[triangle.polygon_index].material_index]+=1
    slots[ob.name]=dict(material_slot_roles=roles,material_slot_triangle_counts=counts,
      used_material_slot_roles=[role for role,count in zip(roles,counts) if count>0])
    ev.to_mesh_clear()
for path in (HERE/'detailed.manifest.json',ROOT/'Artifacts/Summons/JadeScreen-v2/DetailedGeometry/manifest.json'):
    manifest=json.loads(path.read_text())
    for part in manifest['measurements']['parts']:part.update(slots[part['name']])
    path.write_text(json.dumps(manifest,indent=2)+'\n')
print('ANNOTATED',len(slots),'parts;',sum(len(p['used_material_slot_roles'])<len(p['material_slot_roles']) for p in slots.values()),'have unused slots')
