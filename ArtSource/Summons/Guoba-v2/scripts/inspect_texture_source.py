"""Read-only inventory for the stage 5 UV layout."""
import bpy, json
from pathlib import Path
root = Path(__file__).resolve().parents[1]
bpy.ops.wm.open_mainfile(filepath=str(root/'guoba_refined.blend'))
rows=[]
for scene in bpy.data.scenes:
    if scene.name != 'GuobaV2_Neutral_Refined': continue
    for obj in scene.objects:
        if obj.type != 'MESH': continue
        rows.append({'name':obj.name,'role':obj.get('guoba_region'), 'verts':len(obj.data.vertices),
          'faces':len(obj.data.polygons), 'materials':[m.get('guoba_region',m.name) for m in obj.data.materials],
          'properties':{k:str(v)[:100] for k,v in obj.items() if k!='topology_loops'},
          'loops':list(json.loads(obj.get('topology_loops','{}'))),
          'matrix':[list(row) for row in obj.matrix_world]})
target=root.parents[2]/'Artifacts/Summons/Guoba-v2/Stage05-06/Review/texture_source_inventory.json'
target.parent.mkdir(parents=True,exist_ok=True)
target.write_text(json.dumps(rows,indent=2))
print(json.dumps(rows,indent=2))
