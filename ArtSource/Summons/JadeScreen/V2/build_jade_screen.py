"""Steps 1-2 reference blueprint and editable clay architecture. Blender 5.1.

Run: blender --background --python build_jade_screen.py
No final shading, sculpting, UV bakes, textures or entry clips are produced.
"""
import bpy, json, math, hashlib, base64, sys
from pathlib import Path
from mathutils import Vector
from mathutils.geometry import tessellate_polygon

HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[3]
OUT=ROOT/'Artifacts/Summons/JadeScreen-v2/Blueprint'
ASSET=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models'
OUT.mkdir(parents=True,exist_ok=True);ASSET.mkdir(parents=True,exist_ok=True)
CONFIG=json.loads((HERE/'shape_config.json').read_text())
TRACE=json.loads((HERE/'reference_landmarks.json').read_text())
W,H=572,248
S=CONFIG['source_units_per_pixel']
BASE=388*S
EXTRA=CONFIG['usable_veil_width']-BASE
Z0=CONFIG['lowest_point_height']

def sample(commands):
    """Sample normalized cubic/quadratic Bezier commands; retain authoring commands in JSON."""
    out=[];i=0;prev=None;start=None
    while i<len(commands):
        cmd=commands[i];i+=1
        if cmd=='Z':continue
        n={'M':2,'L':2,'C':6,'Q':4}[cmd]
        vals=commands[i:i+n];i+=n
        pts=[Vector((vals[k]*W,vals[k+1]*H)) for k in range(0,n,2)]
        if cmd in ('M','L'):
            prev=pts[0];out.append(prev.copy());start=start or prev
        else:
            p=prev.copy()
            for step in range(1,CONFIG['curve_samples_per_cubic']+1):
                t=step/CONFIG['curve_samples_per_cubic'];u=1-t
                q=p*u*u+pts[0]*2*u*t+pts[1]*t*t if cmd=='Q' else p*u**3+pts[0]*3*u*u*t+pts[1]*3*u*t*t+pts[2]*t**3
                out.append(q)
            prev=pts[-1]
    return out

def pos(p,zone,wide=True,mirror=False):
    x,y=p
    if mirror:x=W-x
    off=0
    if wide:
        if zone=='side':off=EXTRA/2*(-1 if x<286 else 1)
        elif zone in ('span','cloud'):
            factor=min(1, max(0,(abs(x-286)-36)/122))
            off=EXTRA/2*factor*(-1 if x<286 else 1)
        elif zone=='veil':
            off=EXTRA/2*min(1,abs(x-286)/138)*(-1 if x<286 else 1)
    return ((x-286)*S+off,(217-y)*S+Z0)

def svg(overlay=False,wide=False):
    # SVG coordinates use a simple world-to-canvas projection shared with geometry.
    bw=572*S+(EXTRA if wide else 0);bh=248*S
    scale=70;vw=bw*scale;vh=bh*scale+75
    parts=[f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 {vw:.2f} {vh:.2f}">',
      '<rect width="100%" height="100%" fill="#17212d"/>']
    if overlay:
        ref=ROOT/'Artifacts/Summons/JadeScreen-v2/ReferenceAnalysis/reference-front-dark.png'
        data=base64.b64encode(ref.read_bytes()).decode()
        parts.append(f'<image x="0" y="0" width="{vw}" height="{bh*scale}" opacity=".65" xlink:href="data:image/png;base64,{data}"/>')
    palette={'structure':'#d3b264','recess':'#5a5551','trim':'#ffe8a4','relief':'#dfc47e','facet':'#c6a564','veil':'#78aac4','graphic':'#eceddb','divider':'#46455e'}
    for entry in TRACE['paths']:
        for mir in ([False,True] if entry['mirror'] else [False]):
            pts=sample(entry['commands']);coords=[]
            for p in pts:
                x,z=pos(p,entry['zone'],wide,mir)
                coords.append(f'{(x+bw/2)*scale:.2f},{((217*S+Z0)-z)*scale:.2f}')
            color=palette[entry['role']]
            is_line=not entry['closed']
            opacity='.12' if entry['role']=='veil' else ('.2' if overlay and not is_line else '.85')
            parts.append(f'<{"polyline" if is_line else "polygon"} id="{entry["name"]}{"_R" if mir else ""}" points="{" ".join(coords)}" fill="{"none" if is_line else color}" fill-opacity="{opacity}" stroke="{color}" stroke-width="{max(.5,entry["stroke_width_normalized"]*W*S*scale):.2f}"/>')
    # Match source top coordinates by source projection offset (217*scale vs actual248 canvas).
    title='Team-wide blockout trace: 14 m usable opening; ornament proportions preserved' if wide else 'Jade Screen: reference trace / source overlay; editable manual landmarks'
    parts.extend([f'<text x="12" y="{bh*scale+20:.2f}" fill="#f0e4bc" font-family="sans-serif" font-size="15">{title}</text>',
      f'<text x="12" y="{bh*scale+44:.2f}" fill="#a9bfd2" font-family="sans-serif" font-size="12">True openings: canopy gaps / crest lobes / suspended sides. No posts, feet or lower beam.</text>', '</svg>'])
    return '\n'.join(parts)

def clay(name,color):
    m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);m.use_nodes=True
    n=m.node_tree.nodes.get('Principled BSDF');n.inputs['Base Color'].default_value=(*color,1)
    n.inputs['Roughness'].default_value=.75
    return m

def clean():
    bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
    for c in list(bpy.data.collections):
        if c.name!='Collection':bpy.data.collections.remove(c)

clean()
export=bpy.data.collections.new('Export_TeamWide_Blockout');bpy.context.scene.collection.children.link(export)
curves=bpy.data.collections.new('Editable_Source_Curves');bpy.context.scene.collection.children.link(curves)
curves.hide_render=True;curves.hide_viewport=True
root=bpy.data.objects.new('JadeScreen_Blockout_Root',None);export.objects.link(root)
mat={r:clay('CLAY_'+r,c) for r,c in {'structure':(.57,.52,.44),'recess':(.24,.24,.24),'trim':(.78,.73,.64),'relief':(.67,.62,.53),'facet':(.61,.57,.49),'veil':(.27,.39,.46),'graphic':(.79,.82,.8),'divider':(.19,.22,.25)}.items()}

def mesh_from_outline(name,xy,depth,ycenter,material):
    """Front/back triangulated planar polygon, plus perimeter walls. No filled fake holes."""
    if len(xy)<3:return None
    coords=[Vector((p[0],p[1],0)) for p in xy]
    faces2=tessellate_polygon([coords]);lookup={tuple(v):i for i,v in enumerate(coords)}
    n=len(xy);verts=[(p[0],ycenter-depth/2,p[1]) for p in xy]+[(p[0],ycenter+depth/2,p[1]) for p in xy]
    faces=[]
    for tri in faces2:
        inds=tuple(v if isinstance(v,int) else lookup[tuple(v)] for v in tri)
        faces.extend([inds,tuple(i+n for i in reversed(inds))])
    faces.extend((i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n))
    mesh=bpy.data.meshes.new(name);mesh.from_pydata(verts,[],faces);mesh.materials.append(material);mesh.update()
    obj=bpy.data.objects.new(name,mesh);export.objects.link(obj);obj.parent=root
    return obj

def line_object(name,xy,width,depth,ycenter,material,closed=False):
    # Extruded square-section ribbons with controlled rounded joins. Open curves retain gaps.
    verts=[];faces=[]
    for i,p in enumerate(xy):
        a=Vector(xy[max(0,i-1)]);b=Vector(xy[min(len(xy)-1,i+1)])
        tangent=(b-a).normalized();normal=Vector((-tangent.y,tangent.x))*width/2
        verts.extend([(p[0]+normal.x,ycenter-depth/2,p[1]+normal.y),(p[0]-normal.x,ycenter-depth/2,p[1]-normal.y),
                      (p[0]+normal.x,ycenter+depth/2,p[1]+normal.y),(p[0]-normal.x,ycenter+depth/2,p[1]-normal.y)])
    for i in range(len(xy)-1):
        a=i*4;b=a+4
        faces.extend([(a,b,b+1,a+1),(a+2,a+3,b+3,b+2),(a,a+2,b+2,b),(a+1,b+1,b+3,a+3)])
    faces.extend([(0,1,3,2),(len(verts)-4,len(verts)-2,len(verts)-1,len(verts)-3)])
    me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.materials.append(material);me.update()
    ob=bpy.data.objects.new(name,me);export.objects.link(ob);ob.parent=root;return ob

for ent in TRACE['paths']:
    sourcepts=sample(ent['commands'])
    for mirrored in ([False,True] if ent['mirror'] else [False]):
        name=ent['name']+('_Right' if mirrored else '_Left' if ent['mirror'] else '')
        xy=[pos(p,ent['zone'],True,mirrored) for p in sourcepts]
        role=ent['role'];width=ent['stroke_width_normalized']*W*S
        # Source curves remain editable and separate from the evaluated export.
        cu=bpy.data.curves.new('SRC_'+name,'CURVE');cu.dimensions='3D';sp=cu.splines.new('POLY');sp.points.add(len(xy)-1)
        for pp,(x,z) in zip(sp.points,xy):pp.co=(x,0,z,1)
        sp.use_cyclic_u=ent['closed'];ob=bpy.data.objects.new('SRC_'+name,cu);curves.objects.link(ob)
        if role=='veil':
            obj=mesh_from_outline(name,xy,.006,.08,mat[role]);obj['diagnostic_only']='Opaque clay veil; transparency proof is Step 3.'
        elif role in ('graphic','divider'):
            if ent['closed']:obj=mesh_from_outline(name,xy,.003,-.105,mat[role])
            else:obj=line_object(name,xy,width,.004,-.105,mat[role])
        else:
            dep=CONFIG['architectural_depth'] if role in ('structure','recess','facet') else CONFIG['trim_depth']
            center=.04 if role=='recess' else -.14 if role in ('trim','relief') else 0
            if ent['closed']:obj=mesh_from_outline(name,xy,dep,center,mat[role])
            else:obj=line_object(name,xy,width,dep,center,mat[role])
            if role=='facet':
                # Sculpt-free first-stage faceting: front/back convex center points, a real volume.
                # A shallow pyramidal front gives the hanging diamonds their basic architectural depth.
                old=obj.data;points=xy;count=len(points)
                front=(sum(p[0] for p in points)/count,-.30,sum(p[1] for p in points)/count)
                verts=[(x,0,z) for x,z in points]+[front,(front[0],.22,front[2])]
                faces=[(i,(i+1)%count,count) for i in range(count)]+[((i+1)%count,i,count+1) for i in range(count)]
                new=bpy.data.meshes.new(name+'_Facets');new.from_pydata(verts,[],faces);new.materials.append(mat[role]);new.update();obj.data=new
            elif role not in ('recess',):
                be=obj.modifiers.new('Blockout_Edge_Readability','BEVEL');be.width=CONFIG['geometry_bevel'];be.segments=2
                be.limit_method='ANGLE';be.angle_limit=.5
        obj['source_path']=ent['name'];obj['span_policy']=ent['zone'];obj['blockout_stage']=2

# Correct planar polygon winding regardless of trace direction before export.
for ob in export.objects:
    if ob.type=='MESH':
        bpy.context.view_layer.objects.active=ob;ob.select_set(True)
        bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.object.mode_set(mode='OBJECT');ob.select_set(False)

# Source root is +Z up / front -Y. Explicit FBX axes supply Unity +Y up / front +Z.
bpy.ops.object.select_all(action='DESELECT')
for ob in export.objects:ob.select_set(True)
fbx=ASSET/'jade_screen_v2_blockout.fbx'
bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'EMPTY','MESH'},
  axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',
  bake_space_transform=False,mesh_smooth_type='FACE',use_mesh_modifiers=True,
  bake_anim=False,add_leaf_bones=False,path_mode='AUTO')

def evaluated_stats():
    dg=bpy.context.evaluated_depsgraph_get();tris=0;zeros=0;vs=[];parts=[]
    for ob in export.objects:
        if ob.type!='MESH':continue
        ev=ob.evaluated_get(dg);me=ev.to_mesh();me.calc_loop_triangles();n=len(me.loop_triangles);tris+=n
        z=sum(t.area==0 for t in me.loop_triangles);zeros+=z
        vs.extend(ob.matrix_world@v.co for v in me.vertices);parts.append({'name':ob.name,'triangles':n,'zero_area_triangles':z});ev.to_mesh_clear()
    lo=[min(v[k] for v in vs) for k in range(3)];hi=[max(v[k] for v in vs) for k in range(3)]
    return dict(triangles=tris,zero_area_triangles=zeros,parts=parts,bounds_min=lo,bounds_max=hi,size=[hi[k]-lo[k] for k in range(3)])

stats=evaluated_stats()
veil_entry=next(p for p in TRACE['paths'] if p['name']=='Veil')
veil_outline=[pos(p,'veil') for p in sample(veil_entry['commands'])]
coverage=[]
for height in (.4,.6,.8,1.0,1.5,2.2,3.0):
    crossings=[]
    for a,b in zip(veil_outline,veil_outline[1:]+veil_outline[:1]):
        if min(a[1],b[1])<=height<max(a[1],b[1]):
            crossings.append(a[0]+(b[0]-a[0])*(height-a[1])/(b[1]-a[1]))
    if crossings:coverage.append({'height':height,'usable_width':max(crossings)-min(crossings),'meets_13_44m':max(crossings)-min(crossings)>=13.44})
manifest=dict(stage='Reference blueprint + clay blockout ONLY',schema_version=1,
  source_coordinates='Blender +Z up, -Y front; FBX explicit -Z forward / +Y up',
  unity_expected_coordinates='X width, Y height, +Z normal; root scale one; verify import orientation before live use',
  usable_veil_width=CONFIG['usable_veil_width'],source_reference_veil_width=BASE,central_extension=EXTRA,
  veil_bottom_height=pos((286,211),'veil')[1],veil_top_height=pos((286,64),'veil')[1],
  dimensions_blender=stats['size'],evaluated_triangles=stats['triangles'],parts=stats['parts'],
  evaluated_zero_area_triangles=stats['zero_area_triangles'],
  unity_imported_triangles=None,
  triangle_count_note='Evaluated Blender loop triangles include zero-area tessellation faces. Unity imported count must be measured after this exact FBX is imported; do not equate these counts.',
  veil_coverage_cross_sections=coverage,
  bounds_blender={'min':stats['bounds_min'],'max':stats['bounds_max']},
  source_curves=len([o for o in curves.objects]),reference_trace_groups=len(TRACE['paths']),
  export_file=str(fbx.relative_to(ROOT)).replace('\\','/'),
  export_sha256=hashlib.sha256(fbx.read_bytes()).hexdigest(),
  no_animations=True,no_production_materials=True,no_runtime_profile_change=True,
  coverage_warning='Rounded corners narrow the bottom .9 m of the veil. Check actor slot volumes at relevant heights.',
  uncertainty=TRACE['uncertainties'])
(HERE/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
(OUT/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
(OUT/'reference-trace.svg').write_text(svg())
(OUT/'reference-overlay.svg').write_text(svg(overlay=True))
(OUT/'team-wide-blueprint.svg').write_text(svg(wide=True))

# Neutral diagnostic studio; no intended final gold or energy-shader work.
scene=bpy.context.scene;scene.render.engine='BLENDER_EEVEE'
scene.render.resolution_x=1800;scene.render.resolution_y=650;scene.render.resolution_percentage=100
scene.world.color=(.16,.16,.16);scene.render.image_settings.file_format='PNG'
scene.view_settings.view_transform='AgX'
def area(name,location,energy,size):
    d=bpy.data.lights.new(name,'AREA');d.energy=energy;d.shape='DISK';d.size=size
    o=bpy.data.objects.new(name,d);scene.collection.objects.link(o);o.location=location;o.rotation_euler=(Vector((0,0,2))-o.location).to_track_quat('-Z','Y').to_euler()
area('Key',(-5,-8,9),1700,8);area('Fill',(6,-3,5),900,7);area('Rim',(0,4,8),1500,9)
camdat=bpy.data.cameras.new('BlueprintCamera');cam=bpy.data.objects.new('BlueprintCamera',camdat);scene.collection.objects.link(cam);scene.camera=cam
camdat.type='ORTHO';camdat.ortho_scale=stats['size'][0]*1.06
def render(name,loc,target):
    cam.location=loc;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath=str(OUT/name);bpy.ops.render.render(write_still=True)
render('clay-front.png',(0,-24,2.2),(0,0,2.2))
render('clay-three-quarter.png',(10,-24,8),(0,0,2.1))
render('clay-rear.png',(0,24,2.2),(0,0,2.2))
camdat.ortho_scale=5;scene.render.resolution_x=650;scene.render.resolution_y=650
render('clay-side.png',(24,-.6,2.2),(0,0,2.2))
# Save with front camera and selectable export model; editable source collection persists.
camdat.ortho_scale=stats['size'][0]*1.06;cam.location=(0,-24,2.2);cam.rotation_euler=(math.pi/2,0,0)
scene.render.resolution_x=1800;scene.render.resolution_y=650
bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'jade_screen_v2_blockout.blend'))
print('JADE_BLOCKOUT_COMPLETE',json.dumps({k:manifest[k] for k in ('dimensions_blender','evaluated_triangles','usable_veil_width','veil_bottom_height','veil_top_height','export_file')}))
