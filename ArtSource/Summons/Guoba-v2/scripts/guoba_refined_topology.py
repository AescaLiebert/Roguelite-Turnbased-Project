"""Guoba stages 3-4: connected, editable, quad-dominant broad-form cages.

The body is a ring loft with real socket holes.  Arms, mitten hands, legs,
feet, and tail continue its boundary edges; they are not intersecting joined
primitives.  The head uses the same construction for the ears and for a
closed shallow muzzle without a mouth line or cavity. Poles occur
only at volume tips, away from shoulders, elbows, wrists, hips, and ankles.

This module only constructs objects in the supplied scene.  It never clears,
saves, renders, modifies external files, creates UVs, or adds an armature.
Neutral and seated builds have the same ordered face/vertex topology.
"""
from __future__ import annotations

import json
import math
from collections import defaultdict, deque

import bpy
from mathutils import Euler, Vector


OWNER = "GuobaV2_Stage04"
TAU = math.tau


def _v(value):
    return value.copy() if isinstance(value, Vector) else Vector(value)


def _lerp(a, b, t):
    return _v(a).lerp(_v(b), t)


def _sp(value, exponent):
    return math.copysign(abs(value) ** exponent, value)


def _interp(rows, coordinate):
    if coordinate <= rows[0][0]:
        return rows[0][1:]
    for i, (a, b) in enumerate(zip(rows[:-1], rows[1:])):
        if coordinate <= b[0]:
            t = (coordinate - a[0]) / (b[0] - a[0])
            # Shape-preserving cubic Hermite interpolation.  Per-segment
            # smoothstep would force a zero slope at every landmark and make
            # rounded cheeks scallop under a toon terminator.
            spans = [right[0] - left[0] for left, right in zip(rows[:-1], rows[1:])]
            values = []
            for column in range(1, len(a)):
                slopes = [(right[column] - left[column]) / span for left, right, span in zip(rows[:-1], rows[1:], spans)]
                def derivative(k):
                    if k == 0 or k == len(rows) - 1:
                        if k == 0:
                            h0, h1, d0, d1 = spans[0], spans[1], slopes[0], slopes[1]
                        else:
                            h0, h1, d0, d1 = spans[-1], spans[-2], slopes[-1], slopes[-2]
                        result = ((2 * h0 + h1) * d0 - h0 * d1) / (h0 + h1)
                        if result * d0 <= 0:
                            return 0.0
                        return math.copysign(min(abs(result), 3 * abs(d0)), result)
                    before, after = slopes[k - 1], slopes[k]
                    if before * after <= 0:
                        return 0.0
                    w1, w2 = 2 * spans[k] + spans[k - 1], spans[k] + 2 * spans[k - 1]
                    return (w1 + w2) / (w1 / before + w2 / after)
                start, end, span = a[column], b[column], b[0] - a[0]
                value = ((2 * t ** 3 - 3 * t ** 2 + 1) * start + (t ** 3 - 2 * t ** 2 + t) * span * derivative(i)
                         + (-2 * t ** 3 + 3 * t ** 2) * end + (t ** 3 - t ** 2) * span * derivative(i + 1))
                values.append(value)
            return tuple(values)
    return rows[-1][1:]


def _collection(scene, name):
    col = bpy.data.collections.new(name)
    scene.collection.children.link(col)
    col["generator"] = OWNER
    return col


def _empty(col, name, position, parent=None):
    obj = bpy.data.objects.new(name, None)
    col.objects.link(obj)
    obj.location = position
    obj.empty_display_type = "PLAIN_AXES"
    obj.empty_display_size = .065
    obj.parent = parent
    obj["generator"] = OWNER
    return obj


class Cage:
    """Indexed mesh accumulator retaining ordered edge cycles for artist QA."""
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.regions = []
        self.loops = {}
        self.groups = defaultdict(set)
        self.region_names = []

    def vert(self, co, group=None):
        index = len(self.vertices)
        self.vertices.append(tuple(co))
        if group:
            self.groups[group].add(index)
        return index

    def face(self, indices, region):
        self.faces.append(tuple(indices))
        if region not in self.region_names:
            self.region_names.append(region)
        self.regions.append(region)

    def loop(self, name, indices):
        indices = list(indices)
        self.loops[name] = indices
        self.groups[name].update(indices)
        return indices

    def bridge(self, first, second, region):
        assert len(first) == len(second)
        for i in range(len(first)):
            j = (i + 1) % len(first)
            self.face((first[i], first[j], second[j], second[i]), region)

    def cap(self, ring, center, region, group=None):
        pole = self.vert(center, group)
        for i in range(len(ring)):
            self.face((ring[i], ring[(i + 1) % len(ring)], pole), region)
        return pole

    def oriented_faces(self):
        """Orient from graph connectivity, then choose outward positive volume.

        This preserves face ordering/index correspondence between pose builds.
        No bmesh remesh, merge-by-distance, decimation, or evaluated conversion
        is involved in the production cage.
        """
        edges = defaultdict(list)
        for i, face in enumerate(self.faces):
            for a, b in zip(face, face[1:] + face[:1]):
                edges[tuple(sorted((a, b)))].append((i, a < b))
        if any(len(uses) != 2 for uses in edges.values()):
            bad = sum(len(uses) != 2 for uses in edges.values())
            raise ValueError(f"Cage has {bad} non-manifold edges before finalization")
        flips = {}
        for start in range(len(self.faces)):
            if start in flips:
                continue
            flips[start] = False
            todo = deque([start])
            component = []
            while todo:
                fi = todo.popleft()
                component.append(fi)
                face = self.faces[fi]
                for a, b in zip(face, face[1:] + face[:1]):
                    for other, direction in edges[tuple(sorted((a, b)))]:
                        if other == fi:
                            continue
                        target = flips[fi] ^ ((a < b) == direction)
                        if other in flips:
                            if flips[other] != target:
                                raise ValueError("Non-orientable cage")
                        else:
                            flips[other] = target
                            todo.append(other)
            volume = 0.0
            for fi in component:
                face = self.faces[fi][::-1] if flips[fi] else self.faces[fi]
                a = _v(self.vertices[face[0]])
                for j in range(1, len(face) - 1):
                    b, c = (_v(self.vertices[face[k]]) for k in (j, j + 1))
                    volume += a.dot(b.cross(c)) / 6.0
            if volume < 0:
                for fi in component:
                    flips[fi] = not flips[fi]
        return [face[::-1] if flips[i] else face for i, face in enumerate(self.faces)]

    def object(self, col, name, clay, levels, region):
        mesh = bpy.data.meshes.new(name + "_EditableQuadCage")
        mesh.from_pydata(self.vertices, [], self.oriented_faces())
        mesh.update()
        obj = bpy.data.objects.new(name, mesh)
        col.objects.link(obj)
        # Separate placeholder slots let the look-development module replace
        # regions without changing topology or polygon material indices.
        for tag in self.region_names:
            slot_mat = clay.copy()
            slot_mat.name = "GuobaV2_Clay_" + tag
            slot_mat["guoba_region"] = tag
            mesh.materials.append(slot_mat)
        for polygon, tag in zip(mesh.polygons, self.regions):
            polygon.material_index = self.region_names.index(tag)
            polygon.use_smooth = True
        for name_, ids in self.groups.items():
            if ids:
                obj.vertex_groups.new(name=name_).add(sorted(ids), 1.0, "REPLACE")
        if levels:
            modifier = obj.modifiers.new("Broad_Form_Subdivision", "SUBSURF")
            modifier.subdivision_type = "CATMULL_CLARK"
            modifier.levels = levels
            modifier.render_levels = levels
        obj["generator"] = OWNER
        obj["guoba_region"] = region
        obj["guoba_material_regions"] = json.dumps(self.region_names)
        obj["topology_loops"] = json.dumps(self.loops)
        obj["topology_method"] = "Explicit quad lofts and edge-loop socket bridges; no remesh or decimation"
        obj["deformation_status"] = "Editable deformation cage; weights and animation-stage stress validation remain pending"
        obj["pose_topology"] = "Identical vertex/face ordering in neutral and seated construction layouts"
        return obj


def _grid_loft(cage, center, profile, rows, segments, exponent, region, holes=(), flatten_front=1.0):
    """A closed profile loft with rectangular parametric patches omitted.

    Each hole is (name, first_row, last_row, first_column, last_column).
    Both row and column bounds identify boundary vertices, not removed rows.
    """
    center = _v(center)
    grid = []
    for z in rows:
        rx, ry, cy = profile(z)
        ring = []
        for j in range(segments):
            angle = j * TAU / segments
            y = ry * _sp(math.sin(angle), exponent)
            if y < 0:
                y *= flatten_front
            ring.append(cage.vert(center + Vector((rx * _sp(math.cos(angle), exponent), y + cy, z))))
        grid.append(ring)
    def inside_hole(row, col):
        for _, ra, rb, ca, cb in holes:
            if ra <= row < rb and (col - ca) % segments < cb - ca:
                return True
        return False
    for row in range(len(rows) - 1):
        for col in range(segments):
            if not inside_hole(row, col):
                cage.face((grid[row][col], grid[row][(col + 1) % segments],
                           grid[row + 1][(col + 1) % segments], grid[row + 1][col]), region)
    cage.cap(grid[0], center + Vector((0, profile(rows[0])[2], rows[0] - .002)), region)
    cage.cap(grid[-1], center + Vector((0, profile(rows[-1])[2], rows[-1] + .002)), region)
    boundaries = {}
    for name, ra, rb, ca, cb in holes:
        ordered = [grid[ra][j % segments] for j in range(ca, cb + 1)]
        ordered += [grid[i][cb % segments] for i in range(ra + 1, rb + 1)]
        ordered += [grid[rb][j % segments] for j in range(cb - 1, ca - 1, -1)]
        ordered += [grid[i][ca % segments] for i in range(rb - 1, ra, -1)]
        boundaries[name] = cage.loop(name, ordered)
    # Remove orphan vertices inside omitted patches, preserving deterministic
    # ordering and remapping the explicit loops/groups together.
    used = set(i for face in cage.faces for i in face)
    for boundary in boundaries.values():
        used.update(boundary)
    if len(used) != len(cage.vertices):
        remap = {old: new for new, old in enumerate(sorted(used))}
        cage.vertices = [co for old, co in enumerate(cage.vertices) if old in used]
        cage.faces = [tuple(remap[i] for i in face) for face in cage.faces]
        cage.loops = {name: [remap[i] for i in ids] for name, ids in cage.loops.items()}
        cage.groups = defaultdict(set, {name: {remap[i] for i in ids if i in remap} for name, ids in cage.groups.items()})
        boundaries = {name: [remap[i] for i in ids] for name, ids in boundaries.items()}
    return boundaries


def _boundary_frame(cage, ring, normal):
    center = sum((_v(cage.vertices[i]) for i in ring), Vector()) / len(ring)
    n = _v(normal).normalized()
    u = Vector((0, 1, 0))
    if abs(n.dot(u)) > .95:
        u = Vector((1, 0, 0))
    u = (u - n * n.dot(u)).normalized()
    v = n.cross(u).normalized()
    ext_u = max(abs((_v(cage.vertices[i]) - center).dot(u)) for i in ring)
    ext_v = max(abs((_v(cage.vertices[i]) - center).dot(v)) for i in ring)
    angles = [math.atan2((_v(cage.vertices[i]) - center).dot(v) / max(ext_v, 1e-6),
                         (_v(cage.vertices[i]) - center).dot(u) / max(ext_u, 1e-6)) for i in ring]
    return center, n, u, v, angles


def _tube(cage, boundary, normal, sections, region, prefix, end_cap=True, collar_depth=0):
    """Continue an existing boundary through explicit transported quad rings.

    A section is (center, normal, radius_u, radius_v, optional_loop_name).
    Transported frames avoid accidental twists where seated limbs bend.
    """
    _, n, u, v, angles = _boundary_frame(cage, boundary, normal)
    previous = boundary
    if collar_depth:
        # Preserve the native socket contour before changing its section or
        # direction.  Immediately substituting a larger tilted ellipse can
        # fold back through the parent skin while remaining graph-manifold.
        collar = [cage.vert(_v(cage.vertices[i]) + n * collar_depth, region) for i in boundary]
        cage.bridge(previous, collar, region)
        cage.loop(prefix + "_Socket_Collar", collar)
        previous = collar
    for section_index, (center, tangent, ru, rv, label) in enumerate(sections):
        center, tangent = _v(center), _v(tangent).normalized()
        rotation = n.rotation_difference(tangent)
        u = (rotation @ u).normalized()
        v = tangent.cross(u).normalized()
        n = tangent
        ring = [cage.vert(center + u * (ru * math.cos(a)) + v * (rv * math.sin(a)), region) for a in angles]
        cage.bridge(previous, ring, region)
        cage.loop(prefix + "_Routing_%02d" % section_index, ring)
        if label:
            cage.loop(label, ring)
        previous = ring
    if end_cap:
        last = sections[-1]
        cage.cap(previous, _v(last[0]) + n * min(last[2], last[3]) * .35, region, prefix + "_Tip")
    return previous, (n, u, v, angles)


def _bezier_sections(points, radius_u, radius_v, labels, count=18):
    """Sample a C1 smooth routing arc with its true derivative as ring normal."""
    p0, p1, p2, p3 = map(_v, points)
    sections = []
    for i in range(count + 1):
        t = i / count
        center = (1-t)**3*p0 + 3*(1-t)**2*t*p1 + 3*(1-t)*t*t*p2 + t**3*p3
        tangent = 3*(1-t)**2*(p1-p0) + 6*(1-t)*t*(p2-p1) + 3*t*t*(p3-p2)
        ru = radius_u(t) if callable(radius_u) else radius_u
        rv = radius_v(t) if callable(radius_v) else radius_v
        sections.append((center, tangent.normalized(), ru, rv, labels.get(i)))
    return sections


BODY_PROFILE = [
    (-1, .13, .16, 0), (-.94, .48, .52, 0), (-.76, .78, .79, -.005),
    (-.47, .98, .95, -.018), (-.12, 1.02, 1, -.024), (.23, .95, .96, -.014),
    (.54, .77, .80, 0), (.80, .53, .60, .012), (.96, .30, .36, .012), (1, .10, .13, 0),
]
HEAD_PROFILE = [
    (-1, .14, .18, -.015), (-.93, .48, .54, -.018), (-.76, .78, .79, -.020),
    (-.49, .96, .96, -.012), (-.16, 1.02, 1, 0), (.18, .98, .97, .008),
    (.49, .88, .88, .012), (.74, .68, .70, .012), (.92, .41, .43, .008), (1, .12, .14, 0),
]


def _body(c, pose_name, col, clay, refined):
    pose, body, limbs = c["poses"][pose_name], c["body"], c["limbs"]
    center = _v(pose["body_center"])
    bx, by, bz = body["width"] / 2, body["depth"] / 2, body["height"] * pose["belly_compression"] / 2
    segments = int(refined.get("topology", {}).get("body_segments", 48))
    if segments < 32 or segments % 8:
        raise ValueError("topology.body_segments must be a multiple of 8, at least 32")
    levels = int(refined.get("subdivision_levels", 2))
    zs = [-1, -.97, -.92, -.84, -.76, -.67, -.58, -.49, -.40, -.31, -.22, -.13,
          -.04, .05, .14, .23, .32, .41, .50, .59, .68, .77, .85, .92, .97, 1]
    if pose_name == "seated":
        # Sitting raises the hip sockets onto the haunches.  Resampling the
        # same profile retains identical graph indices while avoiding the
        # impossible upward reversal from a bottom socket into a raised foot.
        zs = [-1, -.83, -.60, -.51, -.42, -.33, -.24, -.20, -.16, -.12, -.08, -.04,
              0, .08, .16, .23, .32, .41, .50, .59, .68, .77, .85, .92, .97, 1]
    rows = [z * bz for z in zs]
    def profile(z):
        x, y, cy = _interp(BODY_PROFILE, z / bz)
        return x * bx * (body["belly_fullness"] if z / bz < .3 else 1), y * by, cy
    patches = [
        ("Shoulder_Socket.R", 13, 19, -2, 2),
        ("Shoulder_Socket.L", 13, 19, segments // 2 - 2, segments // 2 + 2),
        ("Hip_Socket.R", 2, 6, -2, 2),
        ("Hip_Socket.L", 2, 6, segments // 2 - 2, segments // 2 + 2),
        ("Tail_Socket", 5, 9, segments // 4 - 2, segments // 4 + 2),
    ]
    cage = Cage()
    boundaries = _grid_loft(cage, center, profile, rows, segments, .9, "torso", patches)
    cage.groups["Torso_Broad_Form"].update(range(len(cage.vertices)))
    anchors = {"torso_center": list(center), "torso_radii": [bx, by, bz], "shoulders": {}, "wrists": {},
               "palms": {}, "hips": {}, "ankles": {}, "feet": {}}
    for sign, label in [(-1, "L"), (1, "R")]:
        socket = boundaries["Shoulder_Socket." + label]
        socket_center = sum((_v(cage.vertices[i]) for i in socket), Vector()) / len(socket)
        normal = Vector((sign, 0, .12)).normalized()
        if pose_name == "neutral":
            planned_shoulder = Vector((sign * bx * .755, -.005, center.z + bz * .53))
            direction = Vector((sign * .38, -.025, -.925)).normalized()
            wrist = planned_shoulder + direction * limbs["arm_length"]
            wrist.x += sign * .065
            palm = wrist + Vector((sign * .015, -.02, -.035))
            palm_direction = Vector((sign * .07, -.06, -1)).normalized()
        else:
            planned_shoulder = Vector((sign * bx * .764, -.015, center.z + bz * .53))
            wrist = Vector((sign * .430, -.485 - pose["arm_reach_forward"] * .30, center.z + .120))
            palm = Vector((sign * .380, -.660, center.z + .100))
            seated_arm_scale = limbs["arm_length"] / .66
            wrist = planned_shoulder + (wrist - planned_shoulder) * seated_arm_scale
            palm = planned_shoulder + (palm - planned_shoulder) * seated_arm_scale
            palm_direction = (palm - wrist).normalized()
        arm_radius = limbs["arm_width"] / 2
        start = socket_center + normal * .050
        if pose_name == "neutral":
            handle_a = start + normal * .22
            handle_b = wrist - palm_direction * .27 + Vector((sign * .05, 0, 0))
        else:
            handle_a = start + normal * .22 + Vector((0, -.020, 0))
            handle_b = wrist - palm_direction * .28 + Vector((sign * .08, 0, 0))
        labels = {0: "Shoulder_Support." + label, 2: "Shoulder_Transition." + label, 5: "Upper_Arm." + label,
                  8: "Elbow_Upper_Support." + label, 9: "Elbow." + label, 10: "Elbow_Lower_Support." + label,
                  13: "Forearm." + label, 16: "Wrist_Upper_Support." + label, 18: "Wrist." + label}
        def arm_size(t):
            return arm_radius * (.63 + .15 * math.sin(math.pi * t) + .19 * t)
        sections = _bezier_sections((start, handle_a, handle_b, wrist), arm_size, arm_size, labels)
        previous, _ = _tube(cage, socket, normal, sections, "arm." + label, "Arm." + label, False, collar_depth=.020)
        hand_radius = limbs["hand_width"] / 2
        hand_sections = [
            (_lerp(wrist, palm, .42), palm_direction, hand_radius * .96, .124, "Palm_Heel." + label),
            (palm, palm_direction, hand_radius, .134, "Palm." + label),
            (palm + palm_direction * .065, palm_direction, hand_radius * .83, .113, "Palm_Round_Tip." + label),
            (palm + palm_direction * .110, palm_direction, hand_radius * .45, .062, "Palm_Tip_Support." + label),
            (palm + palm_direction * .127, palm_direction, hand_radius * .15, .021, "Palm_End." + label),
        ]
        _tube(cage, previous, sections[-1][1], hand_sections, "hand." + label, "Hand." + label)
        anchors["shoulders"][label], anchors["wrists"][label], anchors["palms"][label] = list(planned_shoulder), list(wrist), list(palm)

        socket = boundaries["Hip_Socket." + label]
        hip_root = sum((_v(cage.vertices[i]) for i in socket), Vector()) / len(socket)
        if pose_name == "neutral":
            # Lengthening the connected leg moves its distal endpoint.  The
            # caller's ground normalization then raises the standing torso;
            # the control changes skin geometry rather than just an anchor.
            foot_center = Vector((sign * (pose["feet_spread"] + .21), -.075, .145 - (limbs["leg_length"] - .35)))
            hip = Vector((sign * pose["feet_spread"], .015, .16 + limbs["leg_length"]))
            foot_roll = sign * -4
        else:
            foot_center = Vector((sign * (pose["feet_spread"] + .10), -.550, .215))
            hip = Vector((sign * .300, .025, .38))
            foot_center += (foot_center - hip).normalized() * (limbs["leg_length"] - .35)
            foot_roll = sign * -8
        rotation = Euler((math.radians(pose["foot_pitch_degrees"]), 0, math.radians(foot_roll)), "XYZ").to_matrix()
        foot_up = rotation @ Vector((0, 0, 1))
        ankle = foot_center + rotation @ Vector((0, .075, .130))
        # The upper support turns from the lateral torso socket into the
        # descending thigh before the knee rings, avoiding poles at the bend.
        normal = Vector((sign * .80, 0, -.60)).normalized() if pose_name == "neutral" else Vector((sign * .90, -.40, -.15)).normalized()
        ankle_normal = -foot_up
        start = hip_root + normal * .080
        if pose_name == "neutral":
            handle_a = start + normal * .120
            handle_b = ankle - ankle_normal * .080
        else:
            handle_a = start + normal * .220
            handle_b = ankle - ankle_normal * .130
        labels = {0: "Hip_Upper_Support." + label, 2: "Hip_Transition." + label, 5: "Thigh." + label,
                  8: "Knee_Upper_Support." + label, 9: "Knee." + label, 10: "Knee_Lower_Support." + label,
                  13: "Shin." + label, 16: "Ankle_Upper_Support." + label, 18: "Ankle." + label}
        def leg_size(t):
            return (.092 + .002 * math.sin(math.pi * t) + .030 * t) if pose_name == "neutral" else (.060 + .062 * t)
        sections = _bezier_sections((start, handle_a, handle_b, ankle), leg_size, lambda t: leg_size(t) * 1.03, labels)
        previous, _ = _tube(cage, socket, normal, sections, "leg." + label, "Leg." + label, False, collar_depth=.020)
        foot_u, foot_v = rotation @ Vector((1, 0, 0)), rotation @ Vector((0, -1, 0))
        angles = [math.atan2((_v(cage.vertices[i]) - ankle).dot(foot_v), (_v(cage.vertices[i]) - ankle).dot(foot_u)) for i in previous]
        rx, ry, rz = limbs["foot_width"] / 2, limbs["foot_length"] / 2, limbs["foot_height"] / 2
        foot_rows = [(.118, .075, .64, .49, "Foot_Ankle_Support."),
                     (.080, .035, .87, .82, "Foot_Upper."),
                     (.025, -.005, 1.00, .98, "Foot_Fullness."),
                     (-.055, -.010, 1.00, 1.00, "Foot_Sole_Round."),
                     (-.098, -.005, .94, .94, "Foot_Sole_Edge."),
                     (-.107, 0, .77, .78, "Foot_Sole_Inner."),
                     (-.107, 0, .42, .43, "Foot_Sole_Center.")]
        for z, cy, sx, sy, name in foot_rows:
            z *= rz / .15
            cy *= ry / .29
            ring_center = foot_center + rotation @ Vector((0, cy, z))
            ring = [cage.vert(ring_center + foot_u * (rx * sx * math.cos(a)) + foot_v * (ry * sy * math.sin(a)), "foot." + label) for a in angles]
            cage.bridge(previous, ring, "foot." + label)
            cage.loop(name + label, ring)
            previous = ring
        cage.cap(previous, foot_center + rotation @ Vector((0, 0, -.107 * rz / .15)), "foot." + label, "Sole_Pole." + label)
        anchors["hips"][label], anchors["ankles"][label] = list(hip), list(ankle)
        anchors["feet"][label] = {"center": list(foot_center), "radii": [rx, ry, rz],
                                    "rotation_euler": list(rotation.to_euler("XYZ"))}
    socket = boundaries["Tail_Socket"]
    tail_root = sum((_v(cage.vertices[i]) for i in socket), Vector()) / len(socket)
    tail = c["tail"]
    tr, td, tz = tail["width"] / 2, tail["depth"] / 2, tail["height"] / 2
    normal = Vector((0, 1, -.10)).normalized()
    sections = [
        (tail_root + normal * .015, normal, tr * .85, tz * .82, "Tail_Base_Support"),
        (tail_root + normal * (td * .42), normal, tr, tz, "Tail_Fullness"),
        (tail_root + normal * (td * 1.0), normal, tr * .83, tz * .84, "Tail_Round"),
        (tail_root + normal * (td * 1.55), normal, tr * .42, tz * .43, "Tail_Tip_Support"),
        (tail_root + normal * (td * 1.72), normal, tr * .14, tz * .14, "Tail_End"),
    ]
    _tube(cage, socket, normal, sections, "tail", "Tail")
    obj = cage.object(col, "Torso_Connected_Deformation_Cage", clay, levels, "torso")
    obj["connected_regions"] = "Torso, 2 shoulders, 2 arms, 2 hands, 2 hips, 2 legs, 2 feet, tail"
    return obj, anchors


def _head(c, pose_name, col, clay, refined):
    pose, h = c["poses"][pose_name], c["head"]
    center = _v(pose["head_center"])
    rx, ry, rz = h["width"] / 2, h["depth"] / 2, h["height"] / 2
    segments = int(refined.get("topology", {}).get("head_segments", 64))
    if segments < 48 or segments % 8:
        raise ValueError("topology.head_segments must be a multiple of 8, at least 48")
    levels = int(refined.get("subdivision_levels", 2))
    zs = [-1, -.97, -.93, -.87, -.80, -.72, -.64, -.56, -.48, -.40, -.32, -.24,
          -.16, -.08, 0, .08, .16, .24, .32, .40, .48, .56, .64, .72, .80, .87, .93, .97, 1]
    rows = [z * rz for z in zs]
    def profile(z):
        x, y, cy = _interp(HEAD_PROFILE, z / rz)
        return x * rx * (h["cheek_fullness"] if z < 0 else 1), y * ry, cy
    def head_front(x, z):
        xr, yr, cy = profile(z - center.z)
        # The superellipse's front intersection in the chosen horizontal row.
        q = min(.999999, abs(x) / max(xr, .001))
        power = 2.0 / .88
        y = -yr * max(0, 1 - q ** power) ** (1 / power)
        return center.y + cy + y * h["front_flattening"]
    front_col = 3 * segments // 4
    patches = [
        ("Muzzle_Socket", 5, 11, front_col - 4, front_col + 4),
        ("Ear_Socket.R", 22, 26, -2, 2),
        ("Ear_Socket.L", 22, 26, segments // 2 - 2, segments // 2 + 2),
    ]
    cage = Cage()
    boundaries = _grid_loft(cage, center, profile, rows, segments, .88, "head", patches, h["front_flattening"])
    cage.groups["Head_Broad_Form"].update(range(len(cage.vertices)))
    for sign, label in [(-1, "L"), (1, "R")]:
        socket = boundaries["Ear_Socket." + label]
        root = sum((_v(cage.vertices[i]) for i in socket), Vector()) / len(socket)
        normal = Vector((sign * .70, 0, .72)).normalized()
        ear_center = Vector((sign * h["ear_spread"], center.y + .012, center.z + rz * .86))
        up = Vector((sign * .07, 0, 1)).normalized()
        r, d = h["ear_diameter"] / 2, h["ear_thickness"] / 2
        # A straight outward/upward axis keeps every section clear of the
        # parent head and avoids reversing down through the crown socket.
        sections = [
            (root + normal * .040, normal, d * .87, r * .52, "Ear_Base_Support." + label),
            (root + normal * .080, normal, d, r * .84, "Ear_Lower_Round." + label),
            (root + normal * .145, normal, d * .98, r * .91, "Ear_Fullness." + label),
            (root + normal * .205, normal, d * .73, r * .67, "Ear_Upper_Round." + label),
            (root + normal * .244, normal, d * .38, r * .37, "Ear_Tip_Support." + label),
            (root + normal * .259, normal, d * .13, r * .13, "Ear_End." + label),
        ]
        _tube(cage, socket, normal, sections, "ear." + label, "Ear." + label, collar_depth=.014)
    boundary = boundaries["Muzzle_Socket"]
    mc = Vector((0, 0, center.z - rz * .49))
    front_y = head_front(0, mc.z)
    projection = h["muzzle_projection"] * refined.get("topology", {}).get("muzzle_projection_scale", 1.0)
    muzzle_center = Vector((0, front_y - projection, mc.z))
    _, _, _, _, angles = _boundary_frame(cage, boundary, (0, -1, 0))
    # Parameterize directly in x/z so the lower muzzle is broad and shallow.
    # Retain each boundary vertex's angle in a consistent ordered loop.
    angles = [math.atan2((_v(cage.vertices[i]).z - mc.z) / (h["muzzle_height"] / 2),
                         _v(cage.vertices[i]).x / (h["muzzle_width"] / 2)) for i in boundary]
    previous = boundary
    muzzle_rows = [(0, "Muzzle_Outer"), (.16, "Muzzle_Edge_Support"), (.36, "Muzzle_Pad"),
                   (.58, "Muzzle_Pad_Inner"), (.80, "Muzzle_Front"), (1, "Muzzle_Center_Support")]
    for t, name in muzzle_rows:
        width = (h["muzzle_width"] / 2) * (1 - t) + h["muzzle_width"] * .035 * t
        height = (h["muzzle_height"] / 2) * (1 - t) + h["muzzle_height"] * .035 * t
        zc = mc.z
        ring = []
        for a in angles:
            x = width * math.cos(a)
            z = zc + height * math.sin(a)
            if math.sin(a) < 0 and t < .5:
                z += .012 * math.exp(-((x / .065) ** 2)) * (1 - 2 * t)
            y_base = head_front(x, z)
            y_target = front_y - projection
            blend = .16 + .84 * math.sin(t * math.pi / 2)
            y = y_base * (1 - blend) + y_target * blend
            ring.append(cage.vert((x, y, z), "Muzzle_Broad_Form"))
        cage.bridge(previous, ring, "head" if t == 0 else "muzzle")
        cage.loop(name, ring)
        previous = ring
    cage.cap(previous, muzzle_center, "muzzle", "Muzzle_Closed_Center")
    obj = cage.object(col, "Head_Connected_Facial_Cage", clay, levels, "head")
    obj["closed_muzzle"] = True
    obj["muzzle_topology"] = "Closed shallow cream muzzle pad; no mouth opening, rim or internal cavity (user correction)"
    obj["connected_regions"] = "Head, two socketed ears and closed shallow muzzle"
    anchors = {"head_center": list(center), "head_radii": [rx, ry, rz], "muzzle_center": [0, front_y - projection * .56, mc.z],
               "fire_emission": list(muzzle_center + Vector((0, -.02, -.035))), "eyes": {}, "ears": {}}
    extras = []
    for sign, label in [(-1, "L"), (1, "R")]:
        ec = Vector((sign * h["eye_spacing"] / 2, 0, center.z - .035))
        ec.y = head_front(ec.x, ec.z) - .007
        eye = _eye_surface(col, "Eye_Cream_Surface." + label, ec, .075, .09, head_front, clay, 1)
        extras.append(eye)
        anchors["eyes"][label] = list(ec)
        ear_ids = cage.loops["Ear_Fullness." + label]
        actual_ear_center = sum((_v(cage.vertices[i]) for i in ear_ids), Vector()) / len(ear_ids)
        anchors["ears"][label] = {"center": list(actual_ear_center),
                                    "radii": [h["ear_diameter"] / 2, h["ear_thickness"] / 2, h["ear_diameter"] * .54]}
    nose_center = Vector((0, front_y - projection - .010, mc.z + .032))
    nose = _ellipsoid(col, "Nose_Small_Rounded_Triangle", nose_center, (.052, .022, .035), clay, 1, "nose", triangle=True)
    extras.append(nose)
    anchors["nose_center"] = list(nose_center)
    return obj, extras, anchors


def _eye_surface(col, name, center, rx, rz, head_front, clay, levels):
    cage = Cage()
    count = 32
    previous = None
    # Closed thin domed inset.  The back skin lies below the visible front.
    for index, radius in enumerate([1, .92, .70, .35, .10]):
        ring = []
        for j in range(count):
            a = j * TAU / count
            x, z = center.x + rx * radius * math.cos(a), center.z + rz * radius * math.sin(a)
            y = head_front(x, z) - .006 - .010 * (1 - radius * radius)
            ring.append(cage.vert((x, y, z)))
        if previous is not None:
            cage.bridge(previous, ring, "eye")
        else:
            outer = ring
        previous = ring
    cage.cap(previous, (center.x, head_front(center.x, center.z) - .016, center.z), "eye")
    back = [cage.vert(_v(cage.vertices[i]) + Vector((0, .006, 0))) for i in outer]
    cage.bridge(outer, back, "eye")
    cage.cap(back, (center.x, head_front(center.x, center.z) + .008, center.z), "eye")
    return cage.object(col, name, clay, levels, "eye")


def _ellipsoid(col, name, center, radii, clay, levels, region, triangle=False):
    cage, rings = Cage(), []
    rx, ry, rz = radii
    center = _v(center)
    for i in range(1, 16):
        lat = -math.pi / 2 + i * math.pi / 16
        ring = []
        for j in range(32):
            angle = j * TAU / 32
            z = math.sin(lat)
            x = rx * math.cos(lat) * math.cos(angle)
            if triangle:
                x *= .75 + .35 * z
            ring.append(cage.vert(center + Vector((x, ry * math.cos(lat) * math.sin(angle), rz * z))))
        rings.append(ring)
    for a, b in zip(rings[:-1], rings[1:]):
        cage.bridge(a, b, region)
    cage.cap(rings[0], center + Vector((0, 0, -rz)), region)
    cage.cap(rings[-1], center + Vector((0, 0, rz)), region)
    return cage.object(col, name, clay, levels, region)


def _chili(col, cfg, center, clay, levels):
    pivot = _empty(col, "Chili_Independent_Pivot", center)
    pivot["note"] = "Separate chest-held pepper; later hand attachments, not a scarf"
    cage = Cage()
    count = 32
    length, girth, curve = cfg["length"], cfg["girth"], cfg["curve"]
    sections = [(0, .16), (.025, .58), (.08, .86), (.18, 1), (.32, .98), (.48, .86),
                (.64, .66), (.78, .43), (.90, .22), (.98, .055), (1, .008)]
    rings = []
    for t, radius in sections:
        point = Vector(((t - .5) * length, -.025 * math.sin(t * math.pi), -curve * math.sin(t * math.pi) + .065 * t))
        rings.append([cage.vert(point + Vector((0, girth * .42 * radius * math.cos(j * TAU / count),
                                                               girth * .50 * radius * math.sin(j * TAU / count)))) for j in range(count)])
    for a, b in zip(rings[:-1], rings[1:]):
        cage.bridge(a, b, "chili")
    cage.cap(rings[0], (-length * .501, 0, 0), "chili")
    cage.cap(rings[-1], (length * .501, 0, .065), "chili")
    pepper = cage.object(col, "Chili_Pepper_Refined", clay, levels, "chili")
    pepper.parent = pivot
    stem_cage = Cage()
    rows = [(-length * .5, 0, 0), (-length * .515, .001, .035), (-length * .54, .003, .10), (-length * .55, .005, .17)]
    normal = (_v(rows[-1]) - _v(rows[0])).normalized()
    u = normal.cross(Vector((0, 1, 0))).normalized()
    v = normal.cross(u)
    stem_rings = []
    for i, point in enumerate(rows):
        r = [.032, .034, .030, .018][i]
        stem_rings.append([stem_cage.vert(_v(point) + u * (r * math.cos(j * TAU / 16)) + v * (r * math.sin(j * TAU / 16))) for j in range(16)])
    for a, b in zip(stem_rings[:-1], stem_rings[1:]):
        stem_cage.bridge(a, b, "stem")
    stem_cage.cap(stem_rings[0], _v(rows[0]) - normal * .008, "stem")
    stem_cage.cap(stem_rings[-1], _v(rows[-1]) + normal * .008, "stem")
    stem = stem_cage.object(col, "Chili_Stem_Refined", clay, 1, "stem")
    stem.parent = pivot
    return pivot, [pepper, stem]


def build_refined_character(scene, blockout_config, refined_config, pose_name, clay_material):
    """Build one pose; return the entry consumed by review/shader orchestration.

    Anchor coordinates are unscaled character/root space, front -Y and up +Z.
    The caller normalizes/grounds the root using evaluated mesh bounds.  All
    meshes are closed.  The only independent visible skins are head, eyes,
    nose, and chili; the head overlaps the torso at the hidden short neck.
    """
    if pose_name not in ("neutral", "seated"):
        raise ValueError("pose_name must be neutral or seated")
    levels = int(refined_config.get("subdivision_levels", 2))
    if not 0 <= levels <= 3:
        raise ValueError("Use subdivision levels 0-3 and verify the evaluated triangle ceiling")
    col = _collection(scene, "GuobaV2_" + pose_name + "_Connected_Stage04")
    helpers = _collection(scene, "GuobaV2_" + pose_name + "_Refined_Helpers")
    root = _empty(helpers, "GuobaV2_" + pose_name + "_Refined_Root", (0, 0, 0))
    body, anchors = _body(blockout_config, pose_name, col, clay_material, refined_config)
    head, extra, head_anchors = _head(blockout_config, pose_name, col, clay_material, refined_config)
    anchors.update(head_anchors)
    parts = [body, head] + extra
    pose = blockout_config["poses"][pose_name]
    if pose_name == "seated":
        prop_center = (0, -.555, pose["body_center"][2] + .28)
    else:
        prop_center = (1.42, 0, .82)
    prop, prop_parts = _chili(col, blockout_config["chili"], prop_center, clay_material, levels)
    if pose_name == "seated":
        parts.extend(prop_parts)
    else:
        for obj in prop_parts:
            obj.hide_render = True
            obj.hide_viewport = True
        prop.hide_viewport = True
    anchors["chili_center"] = list(prop_center)
    anchors["front_axis"] = [0, -1, 0]
    anchors["up_axis"] = [0, 0, 1]
    for obj in col.objects:
        if obj.parent is None:
            obj.parent = root
    for label in ("L", "R"):
        _empty(helpers, "Hand_Attachment_Plan." + label, anchors["palms"][label], root)
    _empty(helpers, "Ground_Contact_Plan", (0, 0, 0), root)
    _empty(helpers, "Fire_Emission_Plan", anchors["fire_emission"], root)
    scale = blockout_config["nominal_standing_height_m"] / 2.36
    root.scale = (scale,) * 3
    root["anchors_root_space"] = json.dumps(anchors)
    root["scope"] = "Stages 3-4 broad-form refinement; no rig, animation, final UVs or painted textures"
    scene["pose"] = pose_name
    scene["scope"] = "Stages 3-4 / connected deformation cage with provisional broad-form look development"
    metadata = {"body": body.name, "head": head.name, "pose_compatible_ordering": True,
                "sockets": ["Shoulder_Socket.L", "Shoulder_Socket.R", "Hip_Socket.L", "Hip_Socket.R", "Tail_Socket", "Ear_Socket.L", "Ear_Socket.R", "Muzzle_Socket"],
                "method": "Explicit quad loft and socket bridges; no remeshing or decimation",
                "production_readiness": "Topology prepared for further sculpt/deformation; final rig weights and full expression validation remain later-stage work"}
    return {"scene": scene, "pose": pose_name, "parts": parts, "root": root, "scale": scale,
            "guides": [], "anchors": anchors, "topology": metadata, "prop_parts": prop_parts}
