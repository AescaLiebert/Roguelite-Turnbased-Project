"""Blender source for the shared Crystallize shell, facet and shard assets."""
import bpy
import math
import os
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / 'Assets/Project/Art/VFX/Crystallize/Meshes'
SOURCE = ROOT / 'ArtSource/VFX/Crystallize'
DEST.mkdir(parents=True, exist_ok=True)
SOURCE.mkdir(parents=True, exist_ok=True)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)


def mesh_object(name, vertices, faces):
    # Independent triangle UVs encode barycentrics for the glowing geometric edge shader.
    triangles = []
    for face in faces:
        for i in range(1, len(face)-1):
            triangles.append((face[0], face[i], face[i+1]))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], triangles)
    mesh.update()
    uv = mesh.uv_layers.new(name='FacetEdges')
    for poly in mesh.polygons:
        for corner, loop_index in enumerate(poly.loop_indices):
            uv.data[loop_index].uv = [(0, 0), (1, 0), (0, 1)][corner]
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


# A round enclosing volume. Blender Z becomes Unity Y on export. Every ring
# lies on the same sphere; the runtime also uses a uniform XYZ scale.
vertices = []
rings = [(math.sin(-math.pi/2 + i*math.pi/10),
          max(.005, math.cos(-math.pi/2 + i*math.pi/10))) for i in range(11)]
segments = 16
for ring, (z, radius) in enumerate(rings):
    for i in range(segments):
        angle = i * math.tau / segments
        vertices.append((math.sin(angle)*radius, math.cos(angle)*radius, z))
faces = []
for ring in range(len(rings)-1):
    for i in range(segments):
        a = ring*segments+i
        b = ring*segments+(i+1) % segments
        c = (ring+1)*segments+i
        d = (ring+1)*segments+(i+1) % segments
        faces.extend([(a, b, c), (b, d, c)])
faces.extend([tuple(range(segments-1, -1, -1)), tuple((len(rings)-1)*segments+i for i in range(segments))])
mesh_object('CrystallizeShell', vertices, faces)
mesh_object('CrystallizeFacet', [(0, 0, 1), (-.22, 0, .02), (0, 0, -1), (.22, 0, .02), (0, -.075, .12), (0, .03, .12)],
    [(0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4), (1, 0, 5), (2, 1, 5), (3, 2, 5), (0, 3, 5)])
mesh_object('CrystallizeShard', [(0, 0, 1), (-.34, 0, 0), (0, -.28, 0), (.34, 0, 0), (0, .28, 0), (0, 0, -.72)],
    [(0, 1, 2), (0, 2, 3), (0, 3, 4), (0, 4, 1), (5, 2, 1), (5, 3, 2), (5, 4, 3), (5, 1, 4)])
for obj in bpy.context.scene.objects:
    obj.select_set(True)
bpy.context.view_layer.objects.active = bpy.data.objects['CrystallizeShell']
bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / 'CrystallizeShield.blend'))
bpy.ops.export_scene.fbx(filepath=str(DEST / 'CrystallizeShield.fbx'), use_selection=True,
    object_types={'MESH'}, axis_forward='-Z', axis_up='Y', bake_anim=False, add_leaf_bones=False,
    use_mesh_modifiers=True, mesh_smooth_type='FACE')
print('CRYSTALLIZE_ASSETS_EXPORTED', str(DEST / 'CrystallizeShield.fbx'))
