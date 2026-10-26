"""Keep canonical foot paint attached to the same anatomical foot directions.

The stage-04 pose builder derives ankle ring angles independently per pose.
Identical mesh indices alone therefore do not establish identical anatomical
azimuths. This stage-05 extension preserves all graph/UV data and the neutral
mesh; it repositions only seated distal-leg/foot cage vertices. Feet retain
their authored elliptical row centers and radii. Distal-leg rotation eases in
over six existing routing rings so the ankle bridge does not absorb a 64-degree
index twist in one strip. Hands deliberately retain their geometry; canonical
distal cream paint handles their forward-facing end surfaces.
"""
from __future__ import annotations

import hashlib
import json
import math

import bpy
from mathutils import Euler, Quaternion, Vector

OWNER = "GuobaV2_Canonical_Foot_Paint_Correspondence"
FOOT_ROWS = (
    ("Foot_Ankle_Support.", .118, .075, .64, .49),
    ("Foot_Upper.", .080, .035, .87, .82),
    ("Foot_Fullness.", .025, -.005, 1., .98),
    ("Foot_Sole_Round.", -.055, -.010, 1., 1.),
    ("Foot_Sole_Edge.", -.098, -.005, .94, .94),
    ("Foot_Sole_Inner.", -.107, 0., .77, .78),
    ("Foot_Sole_Center.", -.107, 0., .42, .43),
)


def _body(entry):
    return next(o for o in entry["parts"] if o.get("guoba_region") == "torso")


def _graph_hash(obj):
    data = [len(obj.data.vertices), [list(p.vertices) for p in obj.data.polygons],
            [list(e.vertices) for e in obj.data.edges]]
    return hashlib.sha256(json.dumps(data, separators=(",", ":")).encode()).hexdigest()


def _uv_hash(obj):
    data = [[layer.name, [[float(c) for c in p.uv] for p in layer.data]] for layer in obj.data.uv_layers]
    return hashlib.sha256(json.dumps(data, separators=(",", ":")).encode()).hexdigest()


def _vertex_hash(obj):
    return hashlib.sha256(json.dumps([list(v.co) for v in obj.data.vertices], separators=(",", ":")).encode()).hexdigest()


def _wrap(value):
    return (value + math.pi) % (2*math.pi) - math.pi


def _mean(values):
    return sum(values, Vector()) / len(values)


def _normal(points, tangent):
    center = _mean(points)
    normal = sum(((a-center).cross(b-center) for a, b in zip(points, points[1:]+points[:1])), Vector()).normalized()
    return normal if normal.dot(tangent) > 0 else -normal


def correct_correspondence(neutral_entry, seated_entry):
    """Return a report after canonicalizing seated foot azimuths in place.

    Input entries use the existing {root, parts, anchors, scene} builder schema.
    No object is created/deleted and no file is saved. Repeated calls are safe.
    """
    neutral, seated = _body(neutral_entry), _body(seated_entry)
    neutral_hash = _vertex_hash(neutral)
    graph_before, uv_before = _graph_hash(seated), _uv_hash(seated)
    if graph_before != _graph_hash(neutral):
        raise ValueError("Canonical paint correspondence requires identical neutral/seated mesh graphs")
    na, sa = neutral_entry["anchors"], seated_entry["anchors"]
    nl, sl = json.loads(neutral["topology_loops"]), json.loads(seated["topology_loops"])
    nmat = neutral_entry["root"].matrix_world.inverted() @ neutral.matrix_world
    smat = seated_entry["root"].matrix_world.inverted() @ seated.matrix_world
    smat_inverse = smat.inverted()
    original = [smat @ v.co for v in seated.data.vertices]
    report = {"generator": OWNER, "method": "Canonical neutral azimuth per foot-loop index; seated elliptical rows retained; six-ring eased distal-leg rotation", "feet": {}}
    moved = set()
    for side in ("L", "R"):
        nf, sf = na["feet"][side], sa["feet"][side]
        nr = Euler(nf["rotation_euler"], "XYZ").to_matrix()
        sr = Euler(sf["rotation_euler"], "XYZ").to_matrix()
        nc, sc = Vector(nf["center"]), Vector(sf["center"])
        nrx, nry, nrz = nf["radii"]
        srx, sry, srz = sf["radii"]
        canonical_center = nc + nr @ Vector((0., -.005*nry/.29, .025*nrz/.15))
        seated_center = sc + sr @ Vector((0., -.005*sry/.29, .025*srz/.15))
        bind_angles, seated_angles = [], []
        for ni, si in zip(nl["Foot_Fullness."+side], sl["Foot_Fullness."+side]):
            qn = nr.inverted() @ (nmat @ neutral.data.vertices[ni].co-canonical_center)
            qs = sr.inverted() @ (original[si]-seated_center)
            bind_angles.append(math.atan2(-qn.y/(nry*.98), qn.x/nrx))
            seated_angles.append(math.atan2(-qs.y/(sry*.98), qs.x/srx))
        deltas = [_wrap(a-b) for a, b in zip(bind_angles, seated_angles)]
        routing = [sl["Leg."+side+"_Routing_%02d" % i] for i in range(19)]
        centers = [_mean([original[i] for i in ring]) for ring in routing]
        # The first unchanged ring is 12; 13..18 supply a smooth transition.
        for section in range(13, 19):
            ring = routing[section]
            center = centers[section]
            tangent = (centers[section+1]-centers[section-1] if section < 18 else -(sr @ Vector((0, 0, 1)))).normalized()
            normal = _normal([original[i] for i in ring], tangent)
            t = (section-12)/6
            weight = t*t*(3-2*t)
            for j, index in enumerate(ring):
                point = center + Quaternion(normal, deltas[j]*weight) @ (original[index]-center)
                seated.data.vertices[index].co = smat_inverse @ point
                moved.add(index)
        for prefix, z, cy, sx, sy in FOOT_ROWS:
            ring = sl[prefix+side]
            center = sc + sr @ Vector((0., cy*sry/.29, z*srz/.15))
            for index, angle in zip(ring, bind_angles):
                point = center + sr @ Vector((srx*sx*math.cos(angle), -sry*sy*math.sin(angle), 0.))
                seated.data.vertices[index].co = smat_inverse @ point
                moved.add(index)
        residual = []
        for index, desired in zip(sl["Foot_Fullness."+side], bind_angles):
            q = sr.inverted() @ (smat @ seated.data.vertices[index].co-seated_center)
            actual = math.atan2(-q.y/(sry*.98), q.x/srx)
            residual.append(abs(math.degrees(_wrap(actual-desired))))
        report["feet"][side] = {"old_circular_offset_degrees": math.degrees(math.atan2(sum(math.sin(-d) for d in deltas), sum(math.cos(d) for d in deltas))),
                                  "new_max_abs_angular_residual_degrees": max(residual),
                                  "ring_vertices": len(bind_angles), "foot_rows": len(FOOT_ROWS), "leg_transition_rows": 6}
    seated.data.update()
    report["moved_vertices"] = len(moved)
    report["neutral_vertices_unchanged"] = neutral_hash == _vertex_hash(neutral)
    report["faces_edges_indices_unchanged"] = graph_before == _graph_hash(seated)
    report["uv_bytes_unchanged"] = uv_before == _uv_hash(seated)
    report["hands"] = "Geometry unchanged: use canonical distal cream cap paint; circumferential roll cannot map side paint to a longitudinal cap."
    report["pass"] = (report["neutral_vertices_unchanged"] and report["faces_edges_indices_unchanged"]
                       and report["uv_bytes_unchanged"] and all(v["new_max_abs_angular_residual_degrees"] < .001 for v in report["feet"].values()))
    seated["paint_correspondence"] = json.dumps(report, sort_keys=True)
    return report
