"""Snapshot immutable textured cages without importing implementation helpers."""
import bpy, json, hashlib, re
from pathlib import Path
import numpy as np
ROOT=Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
HERE=Path(__file__).resolve().parent
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'ArtSource/Summons/Guoba-v2/guoba_textured.blend'))
scene=bpy.data.scenes['GuobaV2_Seated_Textured']
bpy.context.window.scene=scene
out={'scene':scene.name,'objects':[],'root':[]}
for o in scene.objects:
    if 'anchors_root_space' in o:
        out['root'].append({'name':o.name,'matrix':list(sum((list(row) for row in o.matrix_world),[])),'anchors':json.loads(o['anchors_root_space'])})
    if o.type!='MESH' or o.get('generator')!='GuobaV2_Stage04':continue
    m=o.data;uv=m.uv_layers.get('GuobaUV');points=np.array([tuple(v.uv) for v in uv.data],dtype=np.float32) if uv else []
    out['objects'].append({'name':o.name,'region':o.get('guoba_region'),'vertices':len(m.vertices),'faces':len(m.polygons),
       'graph_sha256':hashlib.sha256(json.dumps([list(p.vertices) for p in m.polygons]).encode()).hexdigest(),
       'uv_sha256':hashlib.sha256(points.tobytes()).hexdigest() if uv else None,
       'groups':{g.name:[v.index for v in m.vertices if any(x.group==g.index for x in v.groups)] for g in o.vertex_groups},
       'bounds':[[min((o.matrix_world@v.co)[a] for v in m.vertices) for a in range(3)],[max((o.matrix_world@v.co)[a] for v in m.vertices) for a in range(3)]],
       'props':{k:str(o[k]) for k in o.keys()},'modifiers':[{'name':mod.name,'type':mod.type,'levels':getattr(mod,'levels',None),'render_levels':getattr(mod,'render_levels',None)} for mod in o.modifiers]})
(HERE/'baseline_snapshot.json').write_text(json.dumps(out,indent=2))
print(json.dumps({'root':out['root'],'objects':[{k:v for k,v in row.items() if k not in ('groups','props')} for row in out['objects']]}))
