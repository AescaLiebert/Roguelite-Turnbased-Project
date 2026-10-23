"""Reference-derived detailed architecture helpers; no scene or export side effects.

Shapely handles contour validity, clipping and constrained cap tessellation. It does
not replace or procedurally invent the source motifs. Repairs and dimensions are
recorded by the build. Source traces remain unmodified.
"""
import math
from collections import Counter
import bpy, bmesh, numpy as np
from mathutils import Vector
import shapely
from shapely.geometry import Polygon, MultiPoint, Point

def contours(commands,samples=36):
    out=[];i=0;previous=None
    while i<len(commands):
        op=commands[i];i+=1
        if op=='Z':continue
        n={'M':2,'L':2,'C':6,'Q':4}[op]
        vals=commands[i:i+n];i+=n
        pts=[Vector((vals[k]*572,vals[k+1]*248)) for k in range(0,n,2)]
        if op in ('M','L'):previous=pts[0];out.append(tuple(previous))
        else:
            origin=previous.copy()
            for j in range(1,samples+1):
                t=j/samples;u=1-t
                p=origin*u*u+pts[0]*2*u*t+pts[1]*t*t if op=='Q' else origin*u**3+pts[0]*3*u*u*t+pts[1]*3*u*t*t+pts[2]*t**3
                out.append(tuple(p))
            previous=pts[-1]
    return out

def source_position(p,zone,config,mirrored=False):
    x,z=p
    if mirrored:x=572-x
    scale=config['source_units_per_pixel'];extra=config['usable_veil_width']-388*scale;off=0
    sign=-1 if x<286 else 1
    if zone=='side':off=extra/2*sign
    elif zone in ('span','cloud'):off=extra/2*min(1,max(0,(abs(x-286)-36)/122))*sign
    elif zone=='veil':off=extra/2*min(1,abs(x-286)/138)*sign
    return ((x-286)*scale+off,(217-z)*scale+config['lowest_point_height'])

def valid_polygons(points):
    # Remove repeated/near-collinear trace samples before meshing, retain openings.
    pts=[]
    for pt in points:
        if not pts or math.dist(pts[-1],pt)>1e-7:pts.append(pt)
    if math.dist(pts[0],pts[-1])<1e-7:pts.pop()
    source=Polygon(pts);clean=shapely.make_valid(source)
    def extract(g):
        if g.geom_type=='Polygon':return [g] if g.area>1e-8 else []
        if hasattr(g,'geoms'):return [p for a in g.geoms for p in extract(a)]
        return []
    result=extract(clean)
    return result,dict(valid_before=source.is_valid,source_area=source.area,clean_area=sum(p.area for p in result),components=len(result))

def triangulate(poly,pitch=0):
    """Clipped grid + boundary triangulation gives conforming cap vertices and holes."""
    coords=list(poly.exterior.coords)[:-1]
    for ring in poly.interiors:coords.extend(list(ring.coords)[:-1])
    if pitch:
        x0,z0,x1,z1=poly.bounds
        xx,zz=np.meshgrid(np.arange(x0+pitch/2,x1,pitch),np.arange(z0+pitch/2,z1,pitch))
        xs=xx.ravel();zs=zz.ravel();inside=shapely.contains_xy(poly,xs,zs)
        coords.extend(zip(xs[inside].tolist(),zs[inside].tolist()))
    tris=shapely.delaunay_triangles(MultiPoint(coords))
    result=[]
    for tri in tris.geoms:
        if poly.covers(tri):result.append(tri)
        elif poly.intersects(tri):
            pieces=tri.intersection(poly)
            def add(g):
                if g.geom_type=='Polygon' and g.area>1e-12:
                    for t in shapely.constrained_delaunay_triangles(g).geoms:
                        if t.area>1e-12:result.append(t)
                elif hasattr(g,'geoms'):
                    for h in g.geoms:add(h)
            add(pieces)
    vertices=[];faces=[];lookup={}
    for tri in result:
        ids=[]
        for pt in list(tri.exterior.coords)[:3]:
            key=(round(pt[0],8),round(pt[1],8))
            if key not in lookup:lookup[key]=len(vertices);vertices.append(key)
            ids.append(lookup[key])
        if len(set(ids))==3:faces.append(tuple(ids))
    return vertices,faces

def create_mesh(name,vertices,faces,collection,parent,materials,indices=None):
    me=bpy.data.meshes.new(name);me.from_pydata(vertices,[],faces);me.update()
    for material in materials:me.materials.append(material)
    if indices:
        for p,i in zip(me.polygons,indices):p.material_index=i
    bm=bmesh.new();bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-5)
    bmesh.ops.dissolve_degenerate(bm,edges=bm.edges,dist=1e-7)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
    bm.to_mesh(me);bm.free();me.update()
    ob=bpy.data.objects.new(name,me);collection.objects.link(ob);ob.parent=parent
    return ob

def solid_polygon(name,poly,collection,parent,materials,front=-.16,back=.16,pitch=0,sculpt=None):
    xy,tris=triangulate(poly,pitch)
    distances=shapely.distance(shapely.points(xy),poly.boundary)
    verts=[]
    for side,base in ((-1,front),(1,back)):
        for (x,z),d in zip(xy,distances):
            displacement=sculpt(float(d),side) if sculpt else 0
            verts.append((x,base+side*displacement,z))
    count=len(xy);faces=[];indices=[];edges=Counter()
    for a,b,c in tris:
        # Recalculate normals later; front/back each retain the same outline.
        faces.extend([(a,b,c),(c+count,b+count,a+count)])
        d=(distances[a]+distances[b]+distances[c])/3
        material_index=0
        indices.extend([material_index,material_index])
        for u,v in ((a,b),(b,c),(c,a)):edges[tuple(sorted((u,v)))]+=1
    for (a,b),n in edges.items():
        if n==1:faces.append((a,b,b+count,a+count));indices.append(0)
    return create_mesh(name,verts,faces,collection,parent,materials,indices)

def bevel(ob,width,segments=4):
    be=ob.modifiers.new('ProfileEdge_ControlledBevel','BEVEL');be.width=width
    be.segments=segments;be.limit_method='ANGLE';be.angle_limit=.32
    be.use_clamp_overlap=True
    return be

def profile_ring(name,poly,width,collection,parent,material,front,depth=.025):
    inner=poly.buffer(-width,join_style='mitre')
    ring=poly.difference(inner)
    rings=[ring] if ring.geom_type=='Polygon' else [p for p in ring.geoms if p.geom_type=='Polygon']
    objects=[]
    for i,p in enumerate(rings):
        ob=solid_polygon(name+('' if len(rings)==1 else '_'+str(i)),p,collection,parent,[material],front,front+depth)
        bevel(ob,min(width*.2,.0035),3);objects.append(ob)
    return objects

def rounded_ribbon(name,points,width,depth,y,collection,parent,material,segments=5):
    # Square-section architectural line, beveled after conversion. Not a round pipe.
    from shapely.geometry import LineString
    shape=LineString(points).buffer(width/2,cap_style='round',join_style='round',quad_segs=segments)
    polygons=[shape] if shape.geom_type=='Polygon' else list(shape.geoms)
    result=[]
    for i,p in enumerate(polygons):
        ob=solid_polygon(name+('' if len(polygons)==1 else '_'+str(i)),p,collection,parent,[material],y-depth/2,y+depth/2)
        bevel(ob,min(width*.2,.006),segments);result.append(ob)
    return result

def apply_planar_uv(ob,rect):
    layer=ob.data.uv_layers.new(name='UVMap')
    xmin,xmax,zmin,zmax=rect
    for loop in ob.data.loops:
        co=ob.data.vertices[loop.vertex_index].co
        layer.data[loop.index].uv=((co.x-xmin)/(xmax-xmin),(co.z-zmin)/(zmax-zmin))

def single_veil(name,poly,collection,parent,material,uv):
    xy,faces=triangulate(poly,0)
    ob=create_mesh(name,[(x,.08,z) for x,z in xy],faces,collection,parent,[material])
    apply_planar_uv(ob,(uv['u_min'],uv['u_max'],uv['v_min'],uv['v_max']))
    return ob
