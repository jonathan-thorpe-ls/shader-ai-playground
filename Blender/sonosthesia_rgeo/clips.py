"""Animation clips on a model's armature.

A clip is a Blender action on the armature. The exporter samples every action
it finds (the active one and those stashed on NLA tracks) to one key per frame
and bone, and the importer bakes each to path samples: a position and a twist
per sample and frame. Unity plays the result as a pose that deformers add to.

``add_clip`` keys an action from a function of time and stashes it, so that a
model can carry several clips. Only bone rotations are keyed: the importer
ignores scale, and a chain's shape is its rotations.
"""

import math

import bpy

FPS = 30


def add_clip(rig, name, seconds, pose, fps=FPS):
    """Add an action called ``name`` to ``rig``, ``seconds`` long.

    ``pose(t)`` returns ``{bone name: (w, x, y, z)}`` for ``t`` from 0 to 1:
    each bone's rotation relative to its rest pose, in the bone's own axes
    (Y runs along the bone). Bones it leaves out stay at rest. For a clip
    that loops, ``pose(0)`` must equal ``pose(1)``.

    Returns the number of frames keyed.
    """
    if rig.type != "ARMATURE":
        raise ValueError(f"'{rig.name}' is not an armature.")
    if name in clip_names(rig):
        raise ValueError(f"Armature '{rig.name}' already has a clip called '{name}'.")
    last = int(round(seconds * fps))
    if last < 1:
        raise ValueError("A clip needs at least two frames.")
    # The exporter converts frames to seconds with the scene's rate.
    scene = bpy.context.scene
    scene.render.fps = fps
    scene.render.fps_base = 1.0

    animation = rig.animation_data or rig.animation_data_create()
    action = bpy.data.actions.new(name)
    animation.action = action
    previous = {}
    try:
        for frame in range(last + 1):
            for bone_name, rotation in pose(frame / last).items():
                bone = rig.pose.bones[bone_name]
                bone.rotation_mode = "QUATERNION"
                rotation = _normalised(rotation)
                # q and -q are the same rotation; keep to one side so that keys interpolate the short way.
                before = previous.get(bone_name)
                if before is not None and sum(a * b for a, b in zip(before, rotation)) < 0.0:
                    rotation = tuple(-part for part in rotation)
                previous[bone_name] = rotation
                bone.rotation_quaternion = rotation
                bone.keyframe_insert("rotation_quaternion", frame=frame)
    except Exception:
        # Half a clip would be exported as an animation the manifest does not name.
        animation.action = None
        bpy.data.actions.remove(action)
        for bone in rig.pose.bones:
            bone.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        raise

    # Stashed on a track of its own, the action is exported beside the others.
    animation.action = None
    track = animation.nla_tracks.new()
    track.name = name
    track.strips.new(name, 0, action)
    track.mute = True
    for bone in rig.pose.bones:
        bone.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
    return last + 1


def clip_names(rig):
    """Names of the clips ``add_clip`` put on ``rig``, in order."""
    animation = rig.animation_data
    if animation is None:
        return []
    return [strip.action.name for track in animation.nla_tracks for strip in track.strips
            if strip.action is not None]


def about(axis, angle):
    """Quaternion (w, x, y, z) for a rotation of ``angle`` radians about a unit ``axis``."""
    sine = math.sin(angle * 0.5)
    return (math.cos(angle * 0.5), axis[0] * sine, axis[1] * sine, axis[2] * sine)


def multiply(a, b):
    """Quaternion product: ``b`` applied first, then ``a``."""
    aw, ax, ay, az = a
    bw, bx, by, bz = b
    return (aw * bw - ax * bx - ay * by - az * bz,
            aw * bx + ax * bw + ay * bz - az * by,
            aw * by - ax * bz + ay * bw + az * bx,
            aw * bz + ax * by - ay * bx + az * bw)


def _normalised(rotation):
    length = math.sqrt(sum(part * part for part in rotation))
    if not length > 1e-9:
        raise ValueError("A clip pose holds a zero quaternion.")
    return tuple(part / length for part in rotation)


# Where in a clip its probe is taken: not the start, the middle or the end,
# where a symmetric motion would hide a mirrored axis.
PROBE_AT = 0.37


def probes(rig):
    """Where Blender puts the deforming bones at one frame of every clip.

    Returns ``{clip name: {"time", "bones", "tails", "rolls"}}``: seconds from
    the clip's first frame, the bones' names, and three numbers per bone for
    the tail and for the Z axis, in the armature's space. The importer bakes
    clips with its own arithmetic and checks the result against these, so a
    disagreement about axes or rotation order fails the import instead of
    showing up as a wrong pose.
    """
    animation = rig.animation_data
    if animation is None:
        return {}
    scene = bpy.context.scene
    rate = scene.render.fps / scene.render.fps_base
    frame_before = scene.frame_current
    bones = [bone for bone in rig.pose.bones if bone.bone.use_deform]
    result = {}
    try:
        for track in animation.nla_tracks:
            for strip in track.strips:
                action = strip.action
                if action is None:
                    continue
                first, last = action.frame_range
                frame = int(round(first + (last - first) * PROBE_AT))
                # A bone the clip does not key is at rest in it, not where the last clip left it.
                _reset(rig)
                animation.action = action
                if getattr(animation, "action_slot", None) is None and len(getattr(action, "slots", ())) > 0:
                    animation.action_slot = action.slots[0]
                scene.frame_set(frame)
                bpy.context.view_layer.update()
                result[action.name] = {
                    "time": (frame - first) / rate,
                    "bones": [bone.name for bone in bones],
                    "tails": [round(part, 6) for bone in bones for part in bone.tail],
                    "rolls": [round(part, 6) for bone in bones for part in bone.z_axis],
                }
    finally:
        animation.action = None
        _reset(rig)
        scene.frame_set(frame_before)
        bpy.context.view_layer.update()
    return result


def _reset(rig):
    for bone in rig.pose.bones:
        bone.location = (0.0, 0.0, 0.0)
        bone.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        bone.rotation_euler = (0.0, 0.0, 0.0)
        bone.scale = (1.0, 1.0, 1.0)
