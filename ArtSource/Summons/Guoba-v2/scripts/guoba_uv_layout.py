"""Anatomical UV cuts and a unique shared atlas; preserves cage indices."""
from __future__ import annotations
import json, heapq, math
from collections import defaultdict
import bpy
import numpy as np

UV_NAME = 'GuobaUV'

def select_only(parts):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in parts: obj.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]

def _path(mesh, vertices, start, end, direction):
    """Dijkstra along the hidden back, restricted to the anatomical region."""
    coords = {v:mesh.vertices[v].co for v in vertices}
    scores = {v:sum(coords[v][i]*direction[i] for i in range(3)) for v in vertices}
    low, high = min(scores.values()), max(scores.values())
    span = max(high-low, 1e-6)
    graph = defaultdict(list)
    edge_ids = {}
    for edge in mesh.edges:
        a,b = edge.vertices
        if a not in vertices or b not in vertices: continue
        rear = ((scores[a]+scores[b])*.5-low)/span
        cost = (coords[a]-coords[b]).length*(1+20*(1-rear)**3)
        graph[a].append((b,cost)); graph[b].append((a,cost))
        edge_ids[tuple(sorted((a,b)))] = edge.index
    queue=[(0,start)]; distance={start:0}; parent={}
    while queue:
        cost,v=heapq.heappop(queue)
        if cost != distance[v]: continue
        if v==end: break
        for other,weight in graph[v]:
            total=cost+weight
            if total<distance.get(other,float('inf')):
                distance[other]=total; parent[other]=v
                heapq.heappush(queue,(total,other))
    if end not in distance: raise ValueError('Disconnected UV route')
    while end!=start:
        other=parent[end]
        mesh.edges[edge_ids[tuple(sorted((other,end)))]].use_seam=True
        end=other

def mark_seams(obj):
    mesh=obj.data
    edge_faces=defaultdict(list)
    regions=defaultdict(set)
    tags=[str(mat.get('guoba_region','gold')) for mat in mesh.materials]
    for poly in mesh.polygons:
        tag=tags[poly.material_index]
        regions[tag].update(poly.vertices)
        for a,b in poly.edge_keys: edge_faces[tuple(sorted((a,b)))].append(poly.material_index)
    for edge in mesh.edges:
        edge.use_seam=len(set(edge_faces[tuple(sorted(edge.vertices))]))>1
    loops=json.loads(obj.get('topology_loops','{}'))
    # A separate continuous sole island keeps the four painted toe pads intact.
    for name,ids in loops.items():
        if not name.startswith('Foot_Sole_Edge.'): continue
        pairs={tuple(sorted((a,b))) for a,b in zip(ids,ids[1:]+ids[:1])}
        for edge in mesh.edges:
            if tuple(sorted(edge.vertices)) in pairs: edge.use_seam=True
    for tag,ids in regions.items():
        family=tag.partition('.')[0]
        if family in ('muzzle','foot','hand','ear'): continue # already open disks
        axis=0 if family in ('chili','stem') else 2
        start=min(ids,key=lambda i:mesh.vertices[i].co[axis])
        end=max(ids,key=lambda i:mesh.vertices[i].co[axis])
        _path(mesh,ids,start,end,(-.35,1,0) if family=='torso' else (0,1,0))
    # Closed small eyes/nose get a second back route to avoid a collapsed pole.
    if obj.get('guoba_region') in ('eye','nose'):
        ids=set(range(len(mesh.vertices)))
        start=min(ids,key=lambda i:mesh.vertices[i].co.z)
        end=max(ids,key=lambda i:mesh.vertices[i].co.z)
        _path(mesh,ids,start,end,(0,-1,0))
    return sum(e.use_seam for e in mesh.edges)

def layout(parts, margin=.008):
    reports=[]
    for obj in parts:
        if not obj.data.uv_layers: obj.data.uv_layers.new(name=UV_NAME)
        obj.data.uv_layers.active.name=UV_NAME
        reports.append({'object':obj.name,'seam_edges':mark_seams(obj)})
    select_only(parts)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.unwrap(method='ANGLE_BASED',fill_holes=True,margin_method='FRACTION',margin=margin)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode='OBJECT')
    # Prioritize face paint, while leaving the closed muzzle and eyes independent.
    for obj in parts:
        if obj.get('guoba_region')=='head':
            for datum in obj.data.uv_layers.active.data: datum.uv *= 1.35
    select_only(parts)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True,rotate_method='ANY',scale=True,merge_overlap=False,
                          margin_method='FRACTION',margin=margin,shape_method='CONCAVE')
    bpy.ops.object.mode_set(mode='OBJECT')
    for obj in parts:
        obj['uv_policy']='Unique atlas, anatomical region and hidden-back cuts; no mirrored overlap'
        for mod in obj.modifiers:
            if mod.type in ('SUBSURF','MULTIRES'): mod.uv_smooth='PRESERVE_BOUNDARIES'
    return reports

def transfer_uv(original, target):
    if len(original.data.loops)!=len(target.data.loops): raise ValueError('Topology mismatch')
    if any(tuple(a.vertices)!=tuple(b.vertices) for a,b in zip(original.data.polygons,target.data.polygons)):
        raise ValueError('Face index mismatch')
    layer=target.data.uv_layers.get(UV_NAME) or target.data.uv_layers.new(name=UV_NAME)
    data=np.empty(len(original.data.loops)*2,dtype=np.float32)
    original.data.uv_layers[UV_NAME].data.foreach_get('uv',data)
    layer.data.foreach_set('uv',data)
    for a,b in zip(original.data.edges,target.data.edges): b.use_seam=a.use_seam
    for mod in target.modifiers:
        if mod.type in ('SUBSURF','MULTIRES'): mod.uv_smooth='PRESERVE_BOUNDARIES'

def export_paint_mesh(entry,path):
    """Rasterize the exact render-level UVs and neutral bind-space positions."""
    graph=bpy.context.evaluated_depsgraph_get()
    verts=[]; uvs=[]; tags=[]; region_names=[]
    root_inv=entry['root'].matrix_world.inverted()
    for obj in entry['parts']:
        ev=obj.evaluated_get(graph); mesh=ev.to_mesh(); mesh.calc_loop_triangles()
        transform=root_inv@ev.matrix_world
        points=np.array([transform@v.co for v in mesh.vertices],dtype=np.float32)
        uv=np.array([d.uv for d in mesh.uv_layers[UV_NAME].data],dtype=np.float32)
        region=[str(mat.get('guoba_region',obj.get('guoba_region','gold'))) for mat in obj.data.materials]
        for tri in mesh.loop_triangles:
            verts.append(points[list(tri.vertices)])
            uvs.append(uv[list(tri.loops)])
            tag=region[tri.material_index]
            if tag not in region_names: region_names.append(tag)
            tags.append(region_names.index(tag))
        ev.to_mesh_clear()
    np.savez_compressed(str(path),positions=np.asarray(verts),uvs=np.asarray(uvs),regions=np.array(tags,dtype=np.int16))
    return region_names
