"""Read-only local anatomical angle correspondence for bind/seated cages."""
from pathlib import Path
import json, math
import bpy
from mathutils import Vector, Euler

ROOT=Path(r'E:/Program Files/Unity/RogueliteTurnbasedProject')
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'ArtSource/Summons/Guoba-v2/guoba_textured.blend'))
data={}
for pose in ('neutral','seated'):
    scene=bpy.data.scenes['GuobaV2_'+pose.title()+'_Textured']
    root=next(o for o in scene.objects if 'anchors_root_space' in o)
    obj=next(o for o in scene.objects if o.type=='MESH' and o.get('guoba_region')=='torso')
    anchors=json.loads(root['anchors_root_space'])
    loops=json.loads(obj['topology_loops'])
    mat=root.matrix_world.inverted()@obj.matrix_world
    row={}
    for side in ('L','R'):
        foot=anchors['feet'][side]
        center=Vector(foot['center']); rot=Euler(foot['rotation_euler'],'XYZ').to_matrix()
        coords=[rot.inverted()@(mat@obj.data.vertices[i].co-center) for i in loops['Foot_Fullness.'+side]]
        angles=[math.atan2(-p.y/foot['radii'][1],p.x/foot['radii'][0]) for p in coords]
        row['foot.'+side]={'indices':loops['Foot_Fullness.'+side], 'angles_degrees':[math.degrees(a) for a in angles]}
        palm=Vector(anchors['palms'][side])
        vectors=[(mat@obj.data.vertices[i].co-palm).normalized() for i in loops['Palm.'+side]]
        row['palm.'+side]={'indices':loops['Palm.'+side], 'directions':[list(v) for v in vectors]}
    data[pose]=row
result={'raw':data, 'comparison':{}}
for side in ('L','R'):
    first=data['neutral']['foot.'+side]['angles_degrees'];second=data['seated']['foot.'+side]['angles_degrees']
    delta=[(b-a+180)%360-180 for a,b in zip(first,second)]
    cosine=sum(math.cos(math.radians(a)) for a in delta);sine=sum(math.sin(math.radians(a)) for a in delta)
    mean=math.degrees(math.atan2(sine,cosine))
    residual=[(a-mean+180)%360-180 for a in delta]
    result['comparison']['foot.'+side]={'neutral_to_seated_angular_offset_degrees':mean,
        'min_delta':min(delta),'max_delta':max(delta),'residual_rms':math.sqrt(sum(a*a for a in residual)/len(residual)),
        'per_index_delta_degrees':delta}
    source=data['neutral']['palm.'+side];dest=data['seated']['palm.'+side]
    sample=min(range(len(source['directions'])),key=lambda i:source['directions'][i][1])
    result['comparison']['palm.'+side]={'neutral_front_vertex_index':source['indices'][sample],
        'neutral_front_direction':source['directions'][sample],
        'same_vertex_seated_direction':dest['directions'][sample]}
output=Path(__file__).with_name('limb_correspondence_probe.json')
output.write_text(json.dumps(result,indent=2))
print(json.dumps(result['comparison'],indent=2))
