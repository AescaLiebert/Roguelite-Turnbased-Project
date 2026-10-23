"""Step 4 detailed geometry/sculpt export from retained Step 2 editable source.

Default --evaluate-only prepares and renders evidence without final FBX/export.
Pass --finalize only after the parent confirms the Step 3 material proof gate.
"""
import bpy, json, sys, math, hashlib, time
from pathlib import Path
from mathutils import Vector

HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[3]
sys.path.insert(0,str(HERE));sys.path.append(str(ROOT/'Temp/JadeGeometryDependencies'))
import geometry as geo
from relief import sculpt_profile
from shapely.geometry import Polygon
import shapely

DETAIL=json.loads((HERE/'detailed_shape_config.json').read_text())
BASE=json.loads((HERE/'shape_config.json').read_text())
TRACE=json.loads((HERE/'reference_landmarks.json').read_text())
OUT=ROOT/'Artifacts/Summons/JadeScreen-v2/DetailedGeometry'
ASSET=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models'
OUT.mkdir(parents=True,exist_ok=True)
FINAL='--finalize' in sys.argv
started=time.time()
bpy.ops.wm.open_mainfile(filepath=str(HERE/DETAIL['source_blockout']))
scene=bpy.context.scene
old=bpy.data.collections['Export_TeamWide_Blockout'];old.hide_render=True;old.hide_viewport=True
for ob in old.objects:ob.name='BLOCKOUT_REFERENCE_'+ob.name
export=bpy.data.collections.new('Export_Detailed_JadeScreen');scene.collection.children.link(export)
root=bpy.data.objects.new('JadeScreen_Detailed_Root',None);export.objects.link(root)
root['placement_contract']='TeamFrontFixed; fixed positive-scale root; import correction remains below runtime placement wrapper'
source=bpy.data.collections.new('Detailed_Source_Curves');scene.collection.children.link(source);source.hide_render=True;source.hide_viewport=True

def material(name,color):
    m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);m.use_nodes=True
    n=m.node_tree.nodes.get('Principled BSDF');n.inputs['Base Color'].default_value=(*color,1);n.inputs['Roughness'].default_value=.6
    return m
mat={
    'gold':material('DETAIL_PROOF_Gold',(.57,.52,.44)),
    'edge':material('DETAIL_PROOF_GoldEdge',(.78,.73,.64)),
    'dark':material('DETAIL_PROOF_DarkRecess',(.20,.19,.175)),
    'veil':material('DETAIL_PROOF_Veil',(.27,.39,.46)),
}
mask=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Textures/Proof/JadeScreenVeilMask.png'
if mask.exists():
    # Diagnostic neutral-clay use of the approved proof mask. Unity owns the
    # actual transparent material; this merely keeps motifs visible in clay shots.
    tree=mat['veil'].node_tree;n=tree.nodes
    image=bpy.data.images.load(str(mask),check_existing=True);image.colorspace_settings.name='Non-Color';image.pack()
    tex=n.new('ShaderNodeTexImage');tex.image=image;tex.extension='CLIP'
    channels=n.new('ShaderNodeSeparateColor');channels.mode='RGB';tree.links.new(tex.outputs['Color'],channels.inputs['Color'])
    combine=n.new('ShaderNodeMath');combine.operation='MAXIMUM';tree.links.new(channels.outputs['Red'],combine.inputs[0]);tree.links.new(channels.outputs['Green'],combine.inputs[1])
    artwork=n.new('ShaderNodeMixRGB');artwork.inputs[1].default_value=(.27,.39,.46,1);artwork.inputs[2].default_value=(.79,.82,.8,1)
    tree.links.new(combine.outputs[0],artwork.inputs[0])
    divisions=n.new('ShaderNodeMixRGB');divisions.inputs[2].default_value=(.16,.19,.23,1)
    tree.links.new(artwork.outputs[0],divisions.inputs[1]);tree.links.new(channels.outputs['Blue'],divisions.inputs[0])
    tree.links.new(divisions.outputs[0],n.get('Principled BSDF').inputs['Base Color'])
repairs=[];excluded=[]

def tag(obj,entry,role=None):
    obj['source_path']=entry['name'];obj['source_role']=role or entry['role'];obj['span_policy']=entry['zone'];obj['detail_stage']=4

def tag_all(obs,entry,role=None):
    for o in obs:tag(o,entry,role)

def source_curve(name,points,closed):
    cu=bpy.data.curves.new('DETAIL_SRC_'+name,'CURVE');cu.dimensions='3D';sp=cu.splines.new('POLY');sp.points.add(len(points)-1)
    for pp,(x,z) in zip(sp.points,points):pp.co=(x,0,z,1)
    sp.use_cyclic_u=closed;ob=bpy.data.objects.new(cu.name,cu);source.objects.link(ob)

sculpt=sculpt_profile(DETAIL)
for entry in TRACE['paths']:
    role=entry['role']
    if role in ('graphic','divider'):
        excluded.append(entry['name']);continue
    pts=geo.contours(entry['commands'],DETAIL['trace_curve_samples'])
    for mirrored in ([False,True] if entry['mirror'] else [False]):
        name=entry['name']+('_Right' if mirrored else '_Left' if entry['mirror'] else '')
        points=[geo.source_position(p,entry['zone'],BASE,mirrored) for p in pts]
        source_curve(name,points,entry['closed'])
        width=entry['stroke_width_normalized']*572*BASE['source_units_per_pixel']
        if not entry['closed']:
            obs=geo.rounded_ribbon(name,points,width,DETAIL['trim_depth'],-.17,export,root,mat['edge'],6)
            tag_all(obs,entry)
            # The same traced lip appears on the rear; no invented backside motif.
            rear=geo.rounded_ribbon(name+'_Rear',points,width,DETAIL['trim_depth'],.17,export,root,mat['edge'],6)
            tag_all(rear,entry)
            continue
        polygons,repair=geo.valid_polygons(points);repair['name']=name;repairs.append(repair)
        for component,poly in enumerate(polygons):
            part=name+('' if len(polygons)==1 else '_Lobe'+str(component))
            if role=='veil':
                obj=geo.single_veil(part,poly,export,root,mat['veil'],DETAIL['veil_uv']);tag(obj,entry)
            elif role=='facet':
                coords=list(poly.exterior.coords)[:-1];cx,cz=poly.centroid.coords[0]
                # Reference diamond profile becomes front/back chamfered facets.
                # Outer silhouette is unchanged; paired inset loops create highlights.
                rings=[(1.0,0),(.78,-.11),(.58,-.19)]
                vertices=[]
                for scale,y in rings:
                    vertices.extend((cx+(x-cx)*scale,y,cz+(z-cz)*scale) for x,z in coords)
                n=len(coords);vertices.append((cx,-.30,cz));tip=len(vertices)-1
                vertices.append((cx,.22,cz));rear=len(vertices)-1
                faces=[];inds=[]
                for ring in range(len(rings)-1):
                    for i in range(n):faces.append((ring*n+i,ring*n+(i+1)%n,(ring+1)*n+(i+1)%n,(ring+1)*n+i));inds.append(0 if ring else 1)
                for i in range(n):
                    faces.extend([((len(rings)-1)*n+i,(len(rings)-1)*n+(i+1)%n,tip),((i+1)%n,i,rear)]);inds.extend([0,0])
                obj=geo.create_mesh(part,vertices,faces,export,root,[mat['gold'],mat['edge']],inds)
                geo.bevel(obj,.004,3);tag(obj,entry)
            elif role=='recess':
                obj=geo.solid_polygon(part,poly,export,root,[mat['dark']],-.14,.17,pitch=0);geo.bevel(obj,.009,4);tag(obj,entry)
                for y in (-.18,.18):
                    obs=geo.profile_ring(part+('_FrontRim' if y<0 else '_RearRim'),poly,DETAIL['body_rim_width'],export,root,mat['edge'],y,.024)
                    tag_all(obs,entry,'trim')
            else:
                carved=role=='relief' or entry['name'].startswith(('CrestOuter','CrestInner','CornerScroll'))
                if carved:
                    obj=geo.solid_polygon(part,poly,export,root,[mat['gold'],mat['dark']],-.13,.13,
                      DETAIL['relief_grid_pitch'],sculpt)
                    for face in obj.data.polygons:face.use_smooth=True
                    obj['controlled_sculpt']='Outline-distance dome, rounded edge ridge, shallow carved inner channel; source parameters in relief.py/detailed_shape_config.json'
                else:
                    depth=DETAIL['structural_depth']
                    if entry['name'].startswith('EndcapEave'):depth=.40
                    obj=geo.solid_polygon(part,poly,export,root,[mat['gold']],-depth/2,depth/2)
                    geo.bevel(obj,DETAIL['profile_bevel_width'],DETAIL['profile_bevel_segments'])
                    # Architectural lips retain the exact original outer silhouette.
                    for y in (-depth/2-.012,depth/2+.001):
                        obs=geo.profile_ring(part+('_FrontLip' if y<0 else '_RearLip'),poly,DETAIL['lip_width'],export,root,mat['edge'],y,.011)
                        tag_all(obs,entry,'trim')
                tag(obj,entry)

# Additional stepped caps use the retained lower ornament and neck outlines.
# These are depth tiers within their traced envelopes, never new posts or feet.
for side in ('Left','Right'):
    for base_name in ('LowerLip','HangingDiamondNeck'):
        name=base_name+'_'+side
        for ob in list(export.objects):
            if ob.name!=name:continue
            duplicate=ob.copy();duplicate.data=ob.data.copy();duplicate.name=name+'_SteppedRearTier'
            export.objects.link(duplicate);duplicate.location.y=.11
            duplicate['source_role']='structure';duplicate['detail_note']='Secondary architectural cap depth tier inside retained source outline'

# Root stays static, positive scale. No animation data or generated clips.
assert tuple(root.location)==(0,0,0) and tuple(root.rotation_euler)==(0,0,0) and tuple(root.scale)==(1,1,1)
for ob in export.objects:
    assert all(s>0 for s in ob.scale),'Negative scale '+ob.name

def stats():
    dep=bpy.context.evaluated_depsgraph_get();points=[];parts=[];total=0;zero=0;boundary=0
    for ob in export.objects:
        if ob.type!='MESH':continue
        ev=ob.evaluated_get(dep);me=ev.to_mesh();me.calc_loop_triangles();n=len(me.loop_triangles)
        z=sum(t.area<1e-12 for t in me.loop_triangles);total+=n;zero+=z
        points.extend(ob.matrix_world@v.co for v in me.vertices)
        # Count nonmanifold edges on evaluated mesh to catch a cracked cap.
        import bmesh
        bm=bmesh.new();bm.from_mesh(me);bad=sum(not e.is_manifold for e in bm.edges);bm.free()
        boundary+=bad
        role_names={'Gold':'gold','GoldEdge':'edge','DarkRecess':'dark','Veil':'veil'}
        roles=[role_names[m.name.replace('DETAIL_PROOF_','')] for m in me.materials]
        slot_counts=[0]*len(roles)
        for triangle in me.loop_triangles:slot_counts[me.polygons[triangle.polygon_index].material_index]+=1
        used_roles=[role for role,count in zip(roles,slot_counts) if count>0]
        parts.append(dict(name=ob.name,role=ob.get('source_role'),source_path=ob.get('source_path'),triangles=n,near_zero_area_triangles=z,nonmanifold_edges=bad,material_slot_roles=roles,material_slot_triangle_counts=slot_counts,used_material_slot_roles=used_roles));ev.to_mesh_clear()
    lo=[min(v[k] for v in points) for k in range(3)];hi=[max(v[k] for v in points) for k in range(3)]
    return dict(evaluated_triangles=total,near_zero_area_triangles=zero,nonmanifold_edges=boundary,bounds_min=lo,bounds_max=hi,dimensions=[hi[k]-lo[k] for k in range(3)],parts=parts)

measured=stats()
assert measured['evaluated_triangles']<=DETAIL['maximum_triangles']
assert measured['near_zero_area_triangles']==0,'Degenerate evaluated geometry; inspect report before export'
assert all(p['nonmanifold_edges']==0 for p in measured['parts'] if p['role']!='veil'),'Nonmanifold solid geometry'
manifest=dict(stage='Step 4 architecture and controlled relief',finalized=FINAL,
  source_blockout=DETAIL['source_blockout'],source_trace_sha256=hashlib.sha256((HERE/'reference_landmarks.json').read_bytes()).hexdigest(),
  shapely_version=shapely.__version__,config=DETAIL,measurements=measured,contour_repairs=repairs,
  source_axes='Blender+Zup/-Yfront; FBX -Zforward/+Yup. Import correction stays on child below gameplay placement root.',
  usable_veil_width=14,veil_uv0_contract=DETAIL['veil_uv'],veil_sheet_count=1,
  graphics_omitted_from_geometry=excluded,graphics_delivery='Step 3 proof mask owns veil cloud/emblem/divisions; retained source curves are not exported geometry.',
  unity_imported_triangles=None,no_new_animation=True,
  uncertainty=['Rear uses the same traced motifs in reduced relief depth; hidden original rear details are unavailable.'],
  remaining_steps=['Final UVs and texture bakes/paint','Entry animation and root-lock validation','Final performance and target-device proof'])

if FINAL:
    bpy.ops.object.select_all(action='DESELECT')
    for ob in export.objects:ob.select_set(True)
    fbx=ASSET/'jade_screen_v2_detailed.fbx'
    bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'EMPTY','MESH'},
      axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',
      bake_space_transform=False,mesh_smooth_type='FACE',use_mesh_modifiers=True,
      bake_anim=False,add_leaf_bones=False,path_mode='AUTO')
    manifest['export_file']=str(fbx.relative_to(ROOT)).replace('\\','/')
    manifest['export_sha256']=hashlib.sha256(fbx.read_bytes()).hexdigest()
    (HERE/'detailed.manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
(OUT/('manifest.json' if FINAL else 'evaluation.json')).write_text(json.dumps(manifest,indent=2)+'\n')

# Neutral clay compares the new surface against the unchanged source blockout.
scene.render.engine='BLENDER_EEVEE';scene.render.image_settings.file_format='PNG'
scene.view_settings.view_transform='AgX';scene.world.color=(.16,.16,.16)
camera=scene.camera;camera.data.type='ORTHO';camera.data.ortho_scale=18.7
scene.render.resolution_x=1800;scene.render.resolution_y=650;scene.render.resolution_percentage=100
def render(name,position,target,scale=None,resolution=None):
    camera.location=position;camera.rotation_euler=(Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler()
    if scale:camera.data.ortho_scale=scale
    if resolution:scene.render.resolution_x,scene.render.resolution_y=resolution
    scene.render.filepath=str(OUT/name);bpy.ops.render.render(write_still=True)
render('clay-front.png',(0,-24,2.2),(0,0,2.2))
render('clay-rear.png',(0,24,2.2),(0,0,2.2))
render('clay-three-quarter.png',(10,-24,8),(0,0,2.1))
render('clay-side.png',(24,-.6,2.2),(0,0,2.2),5,(650,650))
render('clay-crest-grazing.png',(1.5,-4,4.8),(0,0,3.8),3.1,(1200,900))
render('clay-corner-grazing.png',(-8.7,-4,4.5),(-7.8,0,3.3),3.1,(1200,900))
export.hide_render=True;old.hide_render=False
render('blockout-crest-matched.png',(1.5,-4,4.8),(0,0,3.8),3.1,(1200,900))
render('blockout-corner-matched.png',(-8.7,-4,4.5),(-7.8,0,3.3),3.1,(1200,900))
old.hide_render=True;export.hide_render=False
render('clay-pendant-close.png',(-8,-4,1.9),(-7.65,0,.8),2.1,(900,900))
camera.data.ortho_scale=18.7;camera.location=(0,-24,2.2);camera.rotation_euler=(math.pi/2,0,0)
scene.render.resolution_x=1800;scene.render.resolution_y=650
if FINAL:bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'jade_screen_master.blend'))
else:bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'jade_screen_detail_evaluation.blend'))
print('DETAILED_GEOMETRY_EVALUATED',json.dumps(dict(finalized=FINAL,triangles=measured['evaluated_triangles'],zero=measured['near_zero_area_triangles'],size=measured['dimensions'],seconds=time.time()-started)))
