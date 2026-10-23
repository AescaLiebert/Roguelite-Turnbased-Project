"""Step 5 unique opaque atlas and genuine geometry-derived work maps.

--prepare: evaluate/triangulate retained geometry, atlas, audit, FBX, CPU work maps.
--bake: load the prepared source; join a TEMPORARY opaque bake receiver, ray-bake
       distance-limited AO and same-geometry tangent normal, then save source.
No high/low cage pair is invented. The retained sculpt is already in export geometry.
"""
import bpy,bmesh,json,sys,math,hashlib,time
from pathlib import Path
from mathutils import Vector
HERE=Path(__file__).resolve().parent;ROOT=HERE.parents[3]
sys.path.append(str(ROOT/'Temp/JadeGeometryDependencies'))
sys.path.append(str(ROOT/'Temp/JadeAtlasDependencies'))
sys.path.append('C:/Users/Apricha/AppData/Local/Programs/Python/Python313/Lib/site-packages')
import numpy as np
from PIL import Image,ImageDraw
import shapely
import xatlas
from shapely.geometry import Polygon

OUT=ROOT/'Artifacts/Summons/JadeScreen-v2/Texturing'
WORK=HERE/'Textures/Work'
FBX=ROOT/'Assets/Project/Art/Summons/JadeScreen/V2/Models/jade_screen_v2_textured.fbx'
CONFIG=dict(size=4096,padding_px=8,island_gap_target_px=16,native_pack_padding_px=16,initial_padding_starting_value_px=16,
  atlas_method='xatlas 0.0.11 chart parametrization and padded shared packing; mapping verified against original triangle indices',
  ao_distance_m=.35,ao_samples=32,cycles_samples=32,
  roles={'gold':85,'edge':170,'dark':255},
  position_channels={'R':'normalized source X','G':'normalized source Y depth','B':'normalized source Z height'},
  curvature_channels={'R':'convex discrete signed dihedral average','G':'concave discrete signed dihedral average','B':'128 neutral reference'},
  height='absolute source Y depth normalized by maximum absolute export Y; geometric field, not microdisplacement',
  tangent_normal='Cycles same-geometry tangent normal (+X,+Y,+Z); near-neutral expected because retained sculpt is real geometry',
  selected_to_active=False,cage=None)
OUT.mkdir(parents=True,exist_ok=True);WORK.mkdir(parents=True,exist_ok=True)
START=time.time()

def select_only(objects):
    bpy.ops.object.mode_set(mode='OBJECT') if bpy.context.object and bpy.context.object.mode!='OBJECT' else None
    bpy.ops.object.select_all(action='DESELECT')
    for ob in objects:ob.hide_set(False);ob.select_set(True)
    if objects:bpy.context.view_layer.objects.active=objects[0]

def export_stats(objects):
    return sum(len(ob.data.loop_triangles) for ob in objects)

def shared_atlas(objects):
    """Use one temporary UV receiver; transfer by stable corner IDs, never by name."""
    atlas=xatlas.Atlas()
    originals=[]
    for ob in objects:
        mesh=ob.data
        if not mesh.uv_layers:mesh.uv_layers.new(name='UVMap')
        positions=np.array([tuple(ob.matrix_world@v.co) for v in mesh.vertices],np.float32)
        triangles=np.array([tuple(p.vertices) for p in mesh.polygons],np.uint32)
        assert triangles.shape[1]==3
        atlas.add_mesh(positions,triangles);originals.append(triangles)
    charts=xatlas.ChartOptions();charts.max_iterations=2
    pack=xatlas.PackOptions();pack.resolution=CONFIG['size'];pack.padding=CONFIG['native_pack_padding_px'];pack.bilinear=True;pack.blockAlign=True
    atlas.generate(charts,pack,False)
    print('XATLAS_PACKED',atlas.width,atlas.height,atlas.chart_count,atlas.atlas_count,atlas.utilization,flush=True)
    assert atlas.atlas_count==1,'Multiple atlases generated'
    for i,ob in enumerate(objects):
        mapping,indices,uv=atlas[i]
        assert np.array_equal(mapping[indices],originals[i]),'xatlas reordered source triangles'
        for poly,corner_uvs in zip(ob.data.polygons,uv[indices]):
            for loop_index,value in zip(poly.loop_indices,corner_uvs):ob.data.uv_layers.active.data[loop_index].uv=value
    metadata=dict(width=atlas.width,height=atlas.height,charts=atlas.chart_count,atlases=atlas.atlas_count,utilization=atlas.utilization,source_triangle_mapping_verified=True,
      normalized_padding_note='xatlas actual width/height recorded; maps use a 4096 square. UV-space pixel separation is measured after normalization.')
    (OUT/'atlas-pack.json').write_text(json.dumps(metadata,indent=2)+'\n')

def layout_png(objects):
    image=Image.new('RGBA',(CONFIG['size'],CONFIG['size']),(0,0,0,0));draw=ImageDraw.Draw(image)
    for ob in objects:
        for uv in mesh_arrays(ob)[2]:
            pts=[(float(p[0]*CONFIG['size']),float((1-p[1])*CONFIG['size'])) for p in uv]
            draw.line(pts+[pts[0]],fill=(180,205,220,220),width=1)
    image.save(WORK/'JadeScreen_UVLayout.png')

def mesh_arrays(ob):
    mesh=ob.data;mesh.calc_loop_triangles()
    co=np.array([tuple(v.co) for v in mesh.vertices],dtype=np.float64)
    world=np.array([tuple(ob.matrix_world@v.co) for v in mesh.vertices],dtype=np.float64)
    triangles=np.array([tuple(t.vertices) for t in mesh.loop_triangles],dtype=np.int32)
    uv=np.array([[tuple(mesh.uv_layers.active.data[l].uv) for l in t.loops] for t in mesh.loop_triangles],dtype=np.float64)
    slots=np.array([mesh.polygons[t.polygon_index].material_index for t in mesh.loop_triangles],dtype=np.int32)
    return world,triangles,uv,slots

def uv_audit(objects):
    # Exact positive-area triangle intersections, not a screenshot-based assertion.
    all_uv=[];world_areas=[];obj_ranges={};cursor=0
    for ob in objects:
        uv=mesh_arrays(ob)[2];all_uv.extend(uv);world_areas.extend(t.area for t in ob.data.loop_triangles);obj_ranges[ob.name]=[cursor,cursor+len(uv)];cursor+=len(uv)
    all_uv=np.asarray(all_uv);polys=shapely.polygons(all_uv);areas=shapely.area(polys)
    valid=np.flatnonzero(areas>1e-14);nonzero=polys[valid];tree=shapely.STRtree(nonzero)
    overlap_count=0;overlap_area=0;significant=0;maximum_overlap=0;examples=[]
    for begin in range(0,len(nonzero),10000):
        chunk=nonzero[begin:begin+10000]
        pairs=tree.query(chunk,predicate='intersects');left=pairs[0]+begin;right=pairs[1]
        keep=right>left;left=left[keep];right=right[keep]
        if not len(left):continue
        intersection=shapely.area(shapely.intersection(nonzero[left],nonzero[right]))
        bad=intersection>1e-10
        significant+=int(np.count_nonzero(intersection*CONFIG['size']**2>.25))
        if len(intersection):maximum_overlap=max(maximum_overlap,float(intersection.max()))
        overlap_count+=int(np.count_nonzero(bad));overlap_area+=float(np.sum(intersection[bad]))
        for a,b,c in zip(left[bad][:max(0,10-len(examples))],right[bad],intersection[bad]):examples.append([int(valid[a]),int(valid[b]),float(c)])
    # Connected UV islands: vertices sharing rounded coordinates belong to one island.
    # Components use triangle adjacency; evaluate exact boundary separation below.
    parent=list(range(len(all_uv)))
    def find(x):
        while parent[x]!=x:parent[x]=parent[parent[x]];x=parent[x]
        return x
    lookup={}
    for i,uv in enumerate(all_uv):
        for point in uv:
            key=tuple(np.round(point,7))
            if key in lookup:
                a,b=find(i),find(lookup[key])
                if a!=b:parent[b]=a
            else:lookup[key]=i
    groups={}
    for i in valid:groups.setdefault(find(int(i)),[]).append(int(i))
    islands=[shapely.union_all(polys[indices]) for indices in groups.values()]
    island_tree=shapely.STRtree(islands);min_gap=1.;worst=None
    for i,p in enumerate(islands):
        # Only nearby islands can fail the 32 px requested separation.
        for j in island_tree.query(p.buffer(.025)):
            j=int(j)
            if j<=i:continue
            gap=p.distance(islands[j])
            if gap<min_gap:min_gap=gap;worst=[i,j]
    world_areas=np.asarray(world_areas);sliver_world_area=float(world_areas[areas<=1e-14].sum())
    return dict(triangle_count=len(all_uv),zero_area_uv_triangles=int(np.count_nonzero(areas<=1e-14)),
      uv_sliver_world_area=sliver_world_area,uv_sliver_world_area_fraction=sliver_world_area/float(world_areas.sum()),
      significant_overlap_pairs=significant,overlap_tolerance_area_px=.25,maximum_overlap_area_px=maximum_overlap*CONFIG['size']**2,
      positive_area_overlap_pairs=overlap_count,total_positive_overlap_area=overlap_area,overlap_examples=examples,
      uv_min=np.min(all_uv,axis=(0,1)).tolist(),uv_max=np.max(all_uv,axis=(0,1)).tolist(),
      opaque_atlas_coverage=float(shapely.area(shapely.union_all(islands))),island_count=len(islands),
      minimum_island_gap_px=min_gap*CONFIG['size'],minimum_gap_islands=worst,
      requested_per_island_padding_px=CONFIG['padding_px'],requested_island_gap_px=CONFIG['island_gap_target_px'],
      method='Exact GEOS positive-area UV triangle intersections; UV-connected island boundary distance in atlas pixel units')

def curvature_vertices(mesh):
    bm=bmesh.new();bm.from_mesh(mesh);bm.verts.ensure_lookup_table();bm.normal_update()
    convex=np.zeros(len(bm.verts),np.float64);concave=np.zeros(len(bm.verts),np.float64);weights=np.zeros(len(bm.verts),np.float64)
    for edge in bm.edges:
        if not edge.is_manifold:continue
        angle=edge.calc_face_angle_signed(0);weight=edge.calc_length()
        for v in edge.verts:
            # Blender's signed dihedral sign is positive convex for consistently
            # outward oriented closed surfaces; retain both channels explicitly.
            convex[v.index]+=max(0,angle)*weight;concave[v.index]+=max(0,-angle)*weight;weights[v.index]+=weight
    bm.free();weights=np.maximum(weights,1e-12)
    return np.clip(convex/weights/(math.pi/2),0,1),np.clip(concave/weights/(math.pi/2),0,1)

def write_cpu_maps(objects,manifest):
    size=CONFIG['size'];roles=np.zeros((size,size,4),np.uint8)
    position=np.zeros_like(roles);curvature=np.zeros_like(roles);height=np.zeros_like(roles)
    lo=np.array(manifest['measurements']['bounds_min']);hi=np.array(manifest['measurements']['bounds_max']);span=hi-lo
    max_depth=max(abs(lo[1]),abs(hi[1]));count=0
    role_names={'Gold':'gold','GoldEdge':'edge','DarkRecess':'dark','Veil':'veil'}
    for ob in objects:
        world,triangles,uv,slots=mesh_arrays(ob);convex,concave=curvature_vertices(ob.data)
        role_codes=[CONFIG['roles'][role_names[m.name.replace('DETAIL_PROOF_','')]] for m in ob.data.materials]
        for tri,coords,slot in zip(triangles,uv,slots):
            # File row zero is image top; UV V increases upward.
            coords=coords.copy();coords[:,0]*=size;coords[:,1]=(1-coords[:,1])*size
            xmin=max(0,int(math.floor(coords[:,0].min())));xmax=min(size-1,int(math.ceil(coords[:,0].max())))
            ymin=max(0,int(math.floor(coords[:,1].min())));ymax=min(size-1,int(math.ceil(coords[:,1].max())))
            if xmax<xmin or ymax<ymin:continue
            a,b,c=coords;den=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
            if abs(den)<1e-12:continue
            xx,yy=np.meshgrid(np.arange(xmin,xmax+1)+.5,np.arange(ymin,ymax+1)+.5)
            wa=((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/den
            wb=((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/den;wc=1-wa-wb
            keep=(wa>=-1e-7)&(wb>=-1e-7)&(wc>=-1e-7)
            if not np.any(keep):continue
            ys,xs=np.nonzero(keep);weights=np.column_stack((wa[keep],wb[keep],wc[keep]));ys+=ymin;xs+=xmin
            p=weights@world[tri];conv=weights@convex[tri];conc=weights@concave[tri]
            roles[ys,xs,0]=role_codes[int(slot)];roles[ys,xs,3]=255
            position[ys,xs,:3]=np.clip(np.rint((p-lo)/span*255),0,255).astype(np.uint8);position[ys,xs,3]=255
            curvature[ys,xs,0]=np.clip(np.rint(conv*255),0,255).astype(np.uint8)
            curvature[ys,xs,1]=np.clip(np.rint(conc*255),0,255).astype(np.uint8);curvature[ys,xs,2]=128;curvature[ys,xs,3]=255
            h=np.clip(np.rint(np.abs(p[:,1])/max_depth*255),0,255).astype(np.uint8)
            height[ys,xs,:3]=h[:,None];height[ys,xs,3]=255;count+=1
    maps={'MaterialRoles':roles,'WorldPosition':position,'Curvature':curvature,'Height':height}
    # Deterministic 8-neighbor nearest-color extension into the requested texel pad.
    coverage=roles[:,:,3]>0;original=coverage.copy()
    for step in range(CONFIG['padding_px']):
        old=coverage.copy();new=old.copy()
        for dy,dx in ((0,1),(0,-1),(1,0),(-1,0),(1,1),(1,-1),(-1,1),(-1,-1)):
            ysrc=slice(max(0,-dy),min(size,size-dy));ydst=slice(max(0,dy),min(size,size+dy))
            xsrc=slice(max(0,-dx),min(size,size-dx));xdst=slice(max(0,dx),min(size,size+dx))
            take=old[ysrc,xsrc]&~new[ydst,xdst]
            if np.any(take):
                for array in maps.values():array[ydst,xdst][take]=array[ysrc,xsrc][take]
                new[ydst,xdst][take]=True
        coverage=new
    for name,array in maps.items():Image.fromarray(array,'RGBA').save(WORK/('JadeScreen_'+name+'.png'))
    Image.fromarray(np.uint8(original)*255,'L').save(WORK/'JadeScreen_UVCoverage.png')
    Image.fromarray(np.uint8(coverage)*255,'L').save(WORK/'JadeScreen_UVCoveragePadded.png')
    return dict(rasterized_triangles=count,covered_pixels=int(original.sum()),padded_pixels=int(coverage.sum()),
      world_bounds_min=lo.tolist(),world_bounds_max=hi.tolist(),height_maximum_absolute_Y=max_depth,
      file_row0='top; UV V increases upward',background_rgba=[0,0,0,0],padding_method=str(CONFIG['padding_px'])+' iterations 8-neighbor color extension; alpha includes padding')

if '--prepare' in sys.argv or '--resume-atlas' in sys.argv:
    resume='--resume-atlas' in sys.argv
    bpy.ops.wm.open_mainfile(filepath=str(OUT/'uv-debug.blend' if resume else HERE/'jade_screen_master.blend'))
    collection=bpy.data.collections['Export_Textured_JadeScreen' if resume else 'Export_Detailed_JadeScreen'];collection.name='Export_Textured_JadeScreen'
    dep=bpy.context.evaluated_depsgraph_get();objects=[ob for ob in collection.objects if ob.type=='MESH'];opaque=[ob for ob in objects if ob.get('source_role')!='veil']
    for ob in ([] if resume else objects):
        evaluated=bpy.data.meshes.new_from_object(ob.evaluated_get(dep),preserve_all_data_layers=True,depsgraph=dep)
        ob.modifiers.clear();ob.data=evaluated
        bm=bmesh.new();bm.from_mesh(evaluated);bmesh.ops.triangulate(bm,faces=bm.faces,quad_method='FIXED',ngon_method='BEAUTY');bm.to_mesh(evaluated);bm.free();evaluated.update();evaluated.calc_loop_triangles()
    for ob in objects:ob.data.calc_loop_triangles()
    assert export_stats(objects)==314350,'Geometry changed during evaluated triangulation'
    if not resume:
        shared_atlas(opaque)
        bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'uv-debug.blend'))
    print('UV_ATLAS_READY',flush=True)
    manifest=json.loads((HERE/'detailed.manifest.json').read_text());manifest['stage']='Step 5 unique opaque atlas and baked work maps'
    manifest['uv_bake_config']=CONFIG;manifest['unity_imported_triangles']=None;manifest.pop('unity_count_verified_fbx_sha256',None)
    manifest['unity_imported_mesh_renderers']=None
    manifest['fbx_round_trip_audit']='Artifacts/Summons/JadeScreen-v2/Texturing/fbx-audit.json'
    manifest['import_count_note']='Step 5 Unity import must be verified after this export; no prior-stage import result is carried forward.'
    manifest['remaining_steps']=['Complete ray bakes and atlas paint; verify final Unity import','Entry animation and root-lock validation','Final performance and target-device proof']
    audit=uv_audit(opaque);(OUT/'uv-audit.json').write_text(json.dumps(audit,indent=2)+'\n')
    assert audit['significant_overlap_pairs']==0,'UV overlap exceeds quarter-pixel tolerance'
    assert audit['uv_sliver_world_area_fraction']<.00002,'UV slivers cover meaningful geometry'
    assert audit['minimum_island_gap_px']>=CONFIG['island_gap_target_px']-.01,'Atlas padding contract failed'
    assert min(audit['uv_min'])>=0 and max(audit['uv_max'])<=1,'UVs outside atlas'
    assert audit['opaque_atlas_coverage']>.1,'Insufficient real UV area'
    manifest['uv_audit']=audit
    cpu=write_cpu_maps(opaque,manifest);manifest['cpu_work_maps']=cpu
    # Export the actual triangular bake receiver, not a re-evaluated quad variant.
    select_only(list(collection.objects))
    bpy.ops.export_scene.fbx(filepath=str(FBX),use_selection=True,object_types={'EMPTY','MESH'},
      axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_ALL',
      bake_space_transform=False,mesh_smooth_type='FACE',use_mesh_modifiers=False,
      bake_anim=False,add_leaf_bones=False,path_mode='AUTO')
    manifest['export_file']=str(FBX.relative_to(ROOT)).replace('\\','/');manifest['export_sha256']=hashlib.sha256(FBX.read_bytes()).hexdigest()
    uvdigest=hashlib.sha256()
    for ob in sorted(objects,key=lambda o:o.name):
        uvdigest.update(ob.name.encode());uvdigest.update(np.array([tuple(l.uv) for l in ob.data.uv_layers.active.data],np.float32).tobytes())
    manifest['uv0_sha256']=uvdigest.hexdigest();manifest['ao_normal_bake_status']='Pending --bake'
    (HERE/'textured.manifest.json').write_text(json.dumps(manifest,indent=2)+'\n');(OUT/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
    (WORK/'atlas-contract.json').write_text(json.dumps(dict(config=CONFIG,cpu_maps=cpu,uv_audit=audit,export_sha256=manifest['export_sha256']),indent=2)+'\n')
    layout_png(opaque)
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'jade_screen_textured.blend'))
    print('PREPARE_COMPLETE',json.dumps(dict(seconds=time.time()-START,triangles=314350,uv_audit=audit)),flush=True)

elif '--bake' in sys.argv:
    bpy.ops.wm.open_mainfile(filepath=str(HERE/'jade_screen_textured.blend'))
    collection=bpy.data.collections['Export_Textured_JadeScreen'];opaque=[o for o in collection.objects if o.type=='MESH' and o.get('source_role')!='veil']
    temporary=bpy.data.collections.new('Temporary_Joined_Atlas_Bake');bpy.context.scene.collection.children.link(temporary)
    copies=[]
    for ob in opaque:
        clone=ob.copy();clone.data=ob.data.copy();temporary.objects.link(clone);copies.append(clone)
    select_only(copies);bpy.ops.object.join();receiver=bpy.context.object;receiver.name='Temporary_Atlas_Bake_Receiver'
    # All other geometry is hidden during bake. The joined receiver contains the
    # complete opaque assembly so it still occludes itself across parts.
    hidden=[]
    for ob in bpy.context.scene.objects:
        if ob!=receiver and ob.type=='MESH':hidden.append((ob,ob.hide_render));ob.hide_render=True
    mats=[]
    for slot in receiver.material_slots:
        if not slot.material:continue
        slot.material=slot.material.copy();mats.append(slot.material)
    scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=CONFIG['cycles_samples']
    scene.render.bake.use_selected_to_active=False;scene.render.bake.margin=CONFIG['padding_px'];scene.render.bake.use_clear=True
    select_only([receiver]);receiver.hide_render=False
    results={}
    for kind in ('AO','Normal'):
        image=bpy.data.images.new('JadeScreen_'+kind,width=CONFIG['size'],height=CONFIG['size'],alpha=True,float_buffer=True)
        image.colorspace_settings.name='Non-Color';image.generated_color=(1,1,1,0) if kind=='AO' else (.5,.5,1,0)
        for material in mats:
            material.use_nodes=True;nodes=material.node_tree.nodes;nodes.clear()
            output=nodes.new('ShaderNodeOutputMaterial');principled=nodes.new('ShaderNodeBsdfPrincipled')
            material.node_tree.links.new(principled.outputs['BSDF'],output.inputs['Surface'])
            if kind=='AO':
                ao=nodes.new('ShaderNodeAmbientOcclusion');ao.samples=CONFIG['ao_samples'];ao.inputs['Distance'].default_value=CONFIG['ao_distance_m']
                emission=nodes.new('ShaderNodeEmission');material.node_tree.links.new(ao.outputs['Color'],emission.inputs['Color']);material.node_tree.links.new(emission.outputs[0],output.inputs['Surface'])
            target=nodes.new('ShaderNodeTexImage');target.image=image;nodes.active=target;target.select=True
        begin=time.time();print('BAKE_BEGIN',kind,flush=True)
        bpy.ops.object.bake(type='EMIT' if kind=='AO' else 'NORMAL',use_clear=True,margin=CONFIG['padding_px'],normal_space='TANGENT',normal_r='POS_X',normal_g='POS_Y',normal_b='POS_Z')
        image.filepath_raw=str(WORK/('JadeScreen_'+kind+'.png'));image.file_format='PNG';image.save()
        # Unbaked/background texels use neutral data, including UV sliver points.
        # This is a documented fallback outside ray-baked coverage, not invented detail.
        pixels=np.array(Image.open(image.filepath_raw).convert('RGBA'))
        absent=pixels[:,:,3]==0
        pixels[absent,:3]=(255,255,255) if kind=='AO' else (128,128,255)
        coverage=np.array(Image.open(WORK/'JadeScreen_MaterialRoles.png').getchannel('A'))
        pixels[coverage==0,:3]=(255,255,255) if kind=='AO' else (128,128,255)
        pixels[:,:,3]=coverage
        Image.fromarray(pixels,'RGBA').save(image.filepath_raw)
        results[kind]=dict(seconds=time.time()-begin,method='Cycles ray-traced AO node, .35 m distance, 32 samples, emit capture' if kind=='AO' else 'Cycles same-geometry tangent-normal bake; no cage and no high/low transfer',sha256=hashlib.sha256(Path(image.filepath_raw).read_bytes()).hexdigest())
        print('BAKE_SAVED',kind,flush=True)
    for ob,value in hidden:ob.hide_render=value
    bpy.data.objects.remove(receiver,do_unlink=True);bpy.data.collections.remove(temporary)
    for path in (HERE/'textured.manifest.json',OUT/'manifest.json'):
        manifest=json.loads(path.read_text());manifest['ao_normal_bake_status']='Complete';manifest['ray_bakes']=results
        path.write_text(json.dumps(manifest,indent=2)+'\n')
    bpy.ops.wm.save_as_mainfile(filepath=str(HERE/'jade_screen_textured.blend'))
    print('BAKE_COMPLETE',json.dumps(results),flush=True)
else:raise SystemExit('Specify --prepare or --bake')
