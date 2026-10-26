"""Seated Guoba presentation actions, authored from broad recording observations.

Public entry: build_actions(armature, config=None) -> {actions, report}.
Only pose transforms/actions change. Geometry, weights, object transforms, materials
and NLA storage are owned by the main rig/export builder.
"""
from __future__ import annotations

import copy
import hashlib
import json
import math
from pathlib import Path

import bpy

SOURCE = Path(__file__).resolve().parents[1]
CONFIG_PATH = SOURCE / "config" / "guoba_animation.json"


def load_config(config=None):
    if config is None:
        return json.loads(CONFIG_PATH.read_text(encoding="utf-8"))
    if isinstance(config, (str, Path)):
        return json.loads(Path(config).read_text(encoding="utf-8"))
    return copy.deepcopy(config)


def _smooth(value):
    value = max(0.0, min(1.0, value))
    return value * value * (3.0 - 2.0 * value)


def _pose_at_key(key):
    return {"root_height": float(key.get("root_height", 0.0)),
            "root_scale": float(key.get("root_scale", 1.0)),
            "rotations": key.get("rotations", {})}


def sample_clip(clip, time):
    """Pure, deterministic pose sampler. Values remain meters/degrees here."""
    duration = float(clip["duration"])
    time = min(duration, max(0.0, float(time)))
    keys = clip.get("keyposes")
    if keys:
        if time <= float(keys[0]["time"]):
            result = copy.deepcopy(_pose_at_key(keys[0]))
        elif time >= float(keys[-1]["time"]):
            result = copy.deepcopy(_pose_at_key(keys[-1]))
        else:
            left, right = next((a, b) for a, b in zip(keys, keys[1:])
                               if float(a["time"]) <= time <= float(b["time"]))
            a, b = _pose_at_key(left), _pose_at_key(right)
            amount = _smooth((time-float(left["time"])) /
                             (float(right["time"])-float(left["time"])))
            result = {"root_height": a["root_height"]*(1-amount)+b["root_height"]*amount,
                      "root_scale": a["root_scale"]*(1-amount)+b["root_scale"]*amount,
                      "rotations": {}}
            for bone in a["rotations"].keys() | b["rotations"].keys():
                av = a["rotations"].get(bone, (0.0, 0.0, 0.0))
                bv = b["rotations"].get(bone, (0.0, 0.0, 0.0))
                result["rotations"][bone] = [av[i]*(1-amount)+bv[i]*amount for i in range(3)]
    else:
        result = {"root_height": 0.0, "root_scale": 1.0, "rotations": {}}
    for harmonic in clip.get("harmonics", ()):
        phase = 2*math.pi*float(harmonic.get("cycles", 1))*time/duration
        wave = math.sin(phase)
        if abs(wave) < 1e-12:
            wave = 0.0
        values = result["rotations"].setdefault(harmonic["bone"], [0.0, 0.0, 0.0])
        for axis, amplitude in enumerate(harmonic["rotation_amplitude"]):
            values[axis] += float(amplitude)*wave
    return result


def iter_fcurves(action):
    """Blender 5 layered actions, with a legacy fallback for inspection tools."""
    found = set()
    for layer in getattr(action, "layers", ()):
        for strip in layer.strips:
            for bag in getattr(strip, "channelbags", ()):
                for curve in bag.fcurves:
                    pointer = curve.as_pointer()
                    if pointer not in found:
                        found.add(pointer)
                        yield curve
    if not found:
        for curve in getattr(action, "fcurves", ()):
            yield curve


def _validate_config(config):
    fps = int(config["fps"])
    if fps <= 0:
        raise ValueError("fps must be positive")
    roles = set()
    names = set()
    for clip in config["clips"]:
        if clip["name"] in names or clip["role"] in roles:
            raise ValueError("Clip names and roles must be unique")
        names.add(clip["name"]); roles.add(clip["role"])
        duration = float(clip["duration"])
        if duration <= 0 or abs(duration*fps-round(duration*fps)) > 1e-6:
            raise ValueError("Clip duration must span a positive whole number of source frames")
        keys = clip.get("keyposes", ())
        if keys:
            times = [float(key["time"]) for key in keys]
            if times != sorted(set(times)) or times[0] != 0.0 or abs(times[-1]-duration) > 1e-8:
                raise ValueError("Keyposes must be sorted, unique, and span the full clip")
        for event in clip.get("events", ()):
            if not 0 <= float(event["time"]) <= duration:
                raise ValueError("Event outside clip duration")
        for frame in range(round(duration*fps)+1):
            pose = sample_clip(clip, frame/fps)
            values = [pose["root_height"], pose["root_scale"]]
            values.extend(value for rotation in pose["rotations"].values() for value in rotation)
            if not all(math.isfinite(value) for value in values):
                raise ValueError("Non-finite pose value")
            if pose["root_scale"] < 0.08 - 1e-8:
                raise ValueError("Root scale below non-singular minimum")
            if any(bone in pose["rotations"] for bone in ("Pepper", "Hand.L", "Hand.R")):
                raise ValueError("Pepper and hand grip must not animate independently")
    if roles != {"idle", "summon", "attack", "despawn"}:
        raise ValueError("Exactly four presentation clip roles are required")


def _pose_bones(armature, pose):
    for bone in armature.pose.bones:
        bone.rotation_mode = "XYZ"
        bone.location = (0.0, 0.0, 0.0)
        bone.rotation_euler = tuple(math.radians(value) for value in
                                    pose["rotations"].get(bone.name, (0.0, 0.0, 0.0)))
        bone.scale = (1.0, 1.0, 1.0)
    root = armature.pose.bones["Root"]
    # Root's local Y follows world +Z; avoid placing vertical travel in local Z.
    root.location.y = pose["root_height"]
    root.scale = (pose["root_scale"],)*3


def build_actions(armature, config=None):
    """Build independently stored, densely sampled 30 fps pose actions.

    Values are baked at every integer frame, then linearly interpolated. The
    smooth temporal shape is authored by sample_clip, so FBX resampling cannot
    introduce Bezier handle overshoot or a negative disappearance scale.
    Returned action objects are not serialized; report is JSON-ready.
    """
    config = load_config(config)
    _validate_config(config)
    if armature.type != "ARMATURE":
        raise TypeError("build_actions expects an armature object")
    missing = sorted(set(config["required_bones"])-set(armature.pose.bones.keys()))
    if missing:
        raise ValueError("Missing rig bones: " + ", ".join(missing))
    # This module supports idempotent replacement only of its own generated data.
    prefix = armature.name + ":"
    for action in list(bpy.data.actions):
        if action.get("guoba_motion_owner") == prefix:
            bpy.data.actions.remove(action, do_unlink=True)
    armature.animation_data_create()
    scene = bpy.context.scene
    scene.render.fps = int(config["fps"])
    scene.render.fps_base = 1.0
    fps = int(config["fps"])
    start = int(config.get("start_frame", 1))
    actions = {}
    canonical = json.dumps(config, sort_keys=True, separators=(",", ":"))
    report = {"schema_version": 1, "status": "PASS", "fps": fps,
              "config_sha256": hashlib.sha256(canonical.encode()).hexdigest(),
              "source": "Authored reference-guided presentation motion, not extracted game data",
              "root_vertical_channel": "Root.location.y (bone local Y = world +Z)",
              "visible_mouth": False, "clips": [], "test_plan": config["test_plan"]}
    for clip in config["clips"]:
        action = bpy.data.actions.new(clip["name"])
        action.use_fake_user = True
        action["guoba_motion_owner"] = prefix
        action["guoba_clip_role"] = clip["role"]
        action["guoba_source_fps"] = fps
        action["guoba_start_frame"] = start
        end = start+round(float(clip["duration"])*fps)
        action["guoba_end_frame"] = end
        action["guoba_duration_seconds"] = float(clip["duration"])
        action["guoba_loop"] = bool(clip["loop"])
        action["guoba_timing_policy"] = "Art-direction starting values"
        action["guoba_events_json"] = json.dumps(clip.get("events", []), separators=(",", ":"))
        action.use_frame_range = True
        action.frame_start = start
        action.frame_end = end
        armature.animation_data.action = action
        for frame in range(start, end+1):
            _pose_bones(armature, sample_clip(clip, (frame-start)/fps))
            for bone in armature.pose.bones:
                group = bone.name
                bone.keyframe_insert(data_path="location", frame=frame, group=group)
                bone.keyframe_insert(data_path="rotation_euler", frame=frame, group=group)
                bone.keyframe_insert(data_path="scale", frame=frame, group=group)
        curves = list(iter_fcurves(action))
        if not curves:
            raise RuntimeError("Blender created no action channels")
        for curve in curves:
            curve.extrapolation = "CONSTANT"
            for key in curve.keyframe_points:
                key.interpolation = "LINEAR"
        event_report = []
        for event in clip.get("events", ()):
            marker = action.pose_markers.new(event["name"])
            marker.frame = start+round(float(event["time"])*fps)
            event_report.append({"name": event["name"], "time": float(event["time"]),
                                 "marker_frame": marker.frame,
                                 "marker_time": (marker.frame-start)/fps,
                                 "note": "Use exact seconds for Unity events; Blender pose markers are rounded to integer frames"})
        roots = [sample_clip(clip, index/fps) for index in range(end-start+1)]
        endpoint = max((abs(float(curve.evaluate(start))-float(curve.evaluate(end)))
                        for curve in curves), default=0.0)
        if clip["loop"] and endpoint > 1e-6:
            raise RuntimeError("Idle loop endpoints differ")
        report["clips"].append({"name": action.name, "role": clip["role"],
                                "start_frame": start, "end_frame": end,
                                "duration": float(clip["duration"]), "loop": bool(clip["loop"]),
                                "samples": end-start+1, "fcurves": len(curves),
                                "root_height_range_m": [min(p["root_height"] for p in roots), max(p["root_height"] for p in roots)],
                                "root_uniform_scale_range": [min(p["root_scale"] for p in roots), max(p["root_scale"] for p in roots)],
                                "loop_endpoint_delta": endpoint if clip["loop"] else None,
                                "events": event_report, "intent": clip["intent"],
                                "review_frames": [start+round(float(time)*fps) for time in clip["review_times"]]})
        actions[clip["name"]] = action
    idle = next(clip for clip in config["clips"] if clip["role"] == "idle")
    armature.animation_data.action = actions[idle["name"]]
    _pose_bones(armature, sample_clip(idle, 0.0))
    scene.frame_start = start
    scene.frame_end = start+round(float(idle["duration"])*fps)
    scene.frame_set(start)
    bpy.context.view_layer.update()
    report["hand_pepper_motion"] = "No separate channels deviate from identity; attachment follows Chest"
    return {"actions": actions, "report": report}
