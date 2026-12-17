"""Bone chains: how a model carries the framework's paths.

A *chain* is a polyline. ``build_armature`` turns each chain into a run of
connected bones, one bone per segment, so that the importer can turn it back
into one path whose samples are the chain's points. A chain may start on a
point of another chain; the importer then attaches its path there.

What the importer reads from each deform bone (custom properties on the data
bone, which the glTF exporter writes as joint extras):

``rgeo_length``         the bone's length; glTF stores only bone heads
``rgeo_chain``          the chain's name; a child with its parent's chain
                        name continues the parent's path, any other child
                        starts a new path
``rgeo_response``       deformation response at the bone's tail, 0 to 1
``rgeo_head_response``  response at the head; only read on a path's first bone

The bone's roll seeds the path's rest normal (the bone's local Z axis).
"""

from dataclasses import dataclass

import bpy
import numpy as np
from mathutils import Vector

LENGTH = "rgeo_length"
CHAIN = "rgeo_chain"
RESPONSE = "rgeo_response"
HEAD_RESPONSE = "rgeo_head_response"

MINIMUM_BONE_LENGTH = 1e-4
_CONNECT_TOLERANCE = 1e-5


@dataclass
class Chain:
    name: str
    points: object                 # (n, 3) positions, n >= 2
    parent: str = None             # name of the chain this one starts on
    parent_point: int = None       # which of the parent's points; default its last
    response: object = 1.0         # one number, or one per point
    closed: bool = False           # the last point joins the first (curve carrier only)
    radius: object = None          # per point, for a sweep (curves.py); None for bones
    tilt: object = None            # per point, radians, for a sweep; None for bones

    def __post_init__(self):
        self.points = np.asarray(self.points, dtype=np.float64).reshape(-1, 3)
        count = len(self.points)
        self.response = _per_point(self.response, count, self.name, "responses")
        if self.radius is not None:
            self.radius = _per_point(self.radius, count, self.name, "radii")
        if self.tilt is not None:
            self.tilt = _per_point(self.tilt, count, self.name, "tilts")

    @property
    def segments(self):
        """Point pairs that are joined: one more than the bones on a closed chain."""
        ends = self.points if not self.closed else np.vstack([self.points, self.points[:1]])
        return ends[:-1], ends[1:]

    @property
    def bone_count(self):
        return len(self.points) - 1

    @property
    def lengths(self):
        return np.linalg.norm(np.diff(self.points, axis=0), axis=1)


def _per_point(value, count, name, what):
    value = np.asarray(value, dtype=np.float64)
    value = np.full(count, float(value)) if value.ndim == 0 else value.ravel()
    if len(value) != count:
        raise ValueError(f"Chain '{name}': {len(value)} {what} for {count} points.")
    return value


def bone_name(chain_name, index):
    return f"{chain_name}.{index:03d}"


ATTACH_TOLERANCE = 1e-4


def check(chains, curves=False):
    """Raise ``ValueError`` if the chains cannot become paths the importer accepts.

    With ``curves`` the rules are those of the curve carrier (``curves.py``):
    a chain may be closed if it is a root, and a child starts exactly on a
    sample of its parent, any sample. Without it, those of an armature: no
    closed chain, and a child starts on a bone's tail (point 1 or later).
    """
    by_name = {}
    for chain in chains:
        if chain.name in by_name:
            raise ValueError(f"Chain name '{chain.name}' is used twice.")
        if len(chain.points) < (3 if chain.closed else 2):
            raise ValueError(f"Chain '{chain.name}' needs at least {3 if chain.closed else 2} points.")
        if not np.all(np.isfinite(chain.points)):
            raise ValueError(f"Chain '{chain.name}' has a point that is not finite.")
        heads, tails = chain.segments
        short = np.nonzero(np.linalg.norm(tails - heads, axis=1) < MINIMUM_BONE_LENGTH)[0]
        if len(short):
            following = (short[0] + 1) % len(chain.points)
            raise ValueError(f"Chain '{chain.name}': points {short[0]} and {following} coincide.")
        if np.any(chain.response < 0.0) or np.any(chain.response > 1.0):
            raise ValueError(f"Chain '{chain.name}': responses must lie in [0, 1].")
        if chain.closed and not curves:
            raise ValueError(f"Chain '{chain.name}' is closed; bones cannot close a path. Use the curve carrier.")
        if chain.parent is not None:
            # Parents come first, which is also the order the importer needs.
            if chain.parent not in by_name:
                raise ValueError(f"Chain '{chain.name}' must come after its parent '{chain.parent}'.")
            if chain.closed:
                raise ValueError(f"Chain '{chain.name}' is closed, and a closed path cannot be attached.")
            parent = by_name[chain.parent]
            if chain.parent_point is None:
                chain.parent_point = len(parent.points) - 1
            first = 0 if curves else 1
            if not first <= chain.parent_point < len(parent.points):
                # Without curves, point 0 is the head of the parent's first
                # bone, and a bone can only be parented to another bone's tail.
                raise ValueError(
                    f"Chain '{chain.name}': parent_point must be from {first} to {len(parent.points) - 1}.")
            if curves:
                gap = float(np.linalg.norm(chain.points[0] - parent.points[chain.parent_point]))
                if gap > ATTACH_TOLERANCE:
                    raise ValueError(f"Chain '{chain.name}' starts {gap:.2g} from sample {chain.parent_point} "
                                     f"of '{chain.parent}'; an attached path starts on its parent's sample.")
        by_name[chain.name] = chain
    return by_name


def build_armature(name, chains, up=(0.0, 0.0, 1.0)):
    """Create an armature object at the origin with one bone per chain segment.

    Every bone's Z axis is rolled towards ``up``; the importer takes the rest
    normal of each root path from it.
    """
    by_name = check(chains)
    data = bpy.data.armatures.new(name)
    rig = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode="EDIT")
    try:
        for chain in chains:
            previous = None
            if chain.parent is not None:
                previous = data.edit_bones[bone_name(chain.parent, chain.parent_point - 1)]
            for index in range(chain.bone_count):
                bone = data.edit_bones.new(bone_name(chain.name, index))
                bone.head = chain.points[index].tolist()
                bone.tail = chain.points[index + 1].tolist()
                bone.align_roll(Vector(up))
                if previous is not None:
                    bone.parent = previous
                    bone.use_connect = (Vector(bone.head) - previous.tail).length <= _CONNECT_TOLERANCE
                previous = bone
    finally:
        bpy.ops.object.mode_set(mode="OBJECT")

    for chain in chains:
        for index in range(chain.bone_count):
            bone = data.bones[bone_name(chain.name, index)]
            bone[CHAIN] = chain.name
            bone[RESPONSE] = float(chain.response[index + 1])
            if index == 0:
                bone[HEAD_RESPONSE] = float(chain.response[0])
    stamp_lengths(rig)
    assert len(data.bones) == sum(by_name[name].bone_count for name in by_name)
    return rig


def stamp_lengths(rig):
    """Write every deform bone's length where the exporter will carry it."""
    for bone in rig.data.bones:
        if bone.use_deform:
            bone[LENGTH] = float(bone.length)


def bone_names(chains):
    """Bone names in the column order of the weight arrays below."""
    return [bone_name(chain.name, index) for chain in chains for index in range(chain.bone_count)]


def _segments(chains):
    heads = np.concatenate([chain.points[:-1] for chain in chains])
    tails = np.concatenate([chain.points[1:] for chain in chains])
    owner = np.concatenate([np.full(chain.bone_count, index) for index, chain in enumerate(chains)])
    starts = np.concatenate([np.concatenate([[0.0], np.cumsum(chain.lengths)[:-1]]) for chain in chains])
    return heads, tails, owner, starts


def _distances(points, heads, tails):
    """Distance from every point to every segment, and where along it: (P, B) arrays."""
    axis = tails - heads
    squared = np.einsum("ij,ij->i", axis, axis)
    along = np.einsum("pbj,bj->pb", points[:, None, :] - heads[None, :, :], axis) / squared[None, :]
    along = np.clip(along, 0.0, 1.0)
    nearest = heads[None, :, :] + along[:, :, None] * axis[None, :, :]
    return np.linalg.norm(points[:, None, :] - nearest, axis=2), along


def root_distances(chains, curves=False):
    """For each chain, the distance along the chains from the root to its first point."""
    by_name = check(chains, curves)
    result = {}
    for chain in chains:
        if chain.parent is None:
            result[chain.name] = 0.0
            continue
        parent = by_name[chain.parent]
        along_parent = float(np.sum(parent.lengths[:chain.parent_point]))
        gap = float(np.linalg.norm(chain.points[0] - parent.points[chain.parent_point]))
        result[chain.name] = result[parent.name] + along_parent + gap
    return [result[chain.name] for chain in chains]


def depths(chains, curves=False):
    """For each chain, how many chains lie between it and a root."""
    by_name = check(chains, curves)
    result = {}
    for chain in chains:
        result[chain.name] = 0 if chain.parent is None else result[by_name[chain.parent].name] + 1
    return [result[chain.name] for chain in chains]


def locate(points, chains):
    """Where each point sits relative to the chains.

    Returns a dict of (P,) arrays: ``chain`` (index of the nearest chain),
    ``along`` (distance from that chain's first point to the nearest place on
    it), ``length`` (that chain's length) and ``distance`` (how far the point
    is from the chain).
    """
    points = np.asarray(points, dtype=np.float64)
    heads, tails, owner, starts = _segments(chains)
    distance, along = _distances(points, heads, tails)
    nearest = np.argmin(distance, axis=1)
    rows = np.arange(len(points))
    bone_lengths = np.linalg.norm(tails - heads, axis=1)
    totals = np.array([float(np.sum(chain.lengths)) for chain in chains])
    return {
        "chain": owner[nearest],
        "along": starts[nearest] + along[rows, nearest] * bone_lengths[nearest],
        "length": totals[owner[nearest]],
        "distance": distance[rows, nearest],
    }


def proximity_weights(points, chains, blend, limit=4):
    """Bone weights from distance alone: a (P, B) array, rows summing to one.

    A bone gets full weight where it is the nearest and fades to nothing where
    it is ``blend`` further away than the nearest bone. At most ``limit``
    bones influence a point, the number the model format carries.
    """
    if blend <= 0.0:
        raise ValueError("blend must be positive.")
    points = np.asarray(points, dtype=np.float64)
    heads, tails, _, _ = _segments(chains)
    distance, _ = _distances(points, heads, tails)
    excess = distance - distance.min(axis=1, keepdims=True)
    weights = np.clip(1.0 - excess / blend, 0.0, 1.0) ** 2
    if weights.shape[1] > limit:
        # By index, not by threshold: equal weights must not let a fifth bone in.
        dropped = np.argpartition(weights, -limit, axis=1)[:, :-limit]
        np.put_along_axis(weights, dropped, 0.0, axis=1)
    return weights / weights.sum(axis=1, keepdims=True)


def bind(obj, rig, chains, weights):
    """Skin ``obj`` to ``rig`` with a (P, B) weight array in ``bone_names`` order."""
    weights = np.asarray(weights, dtype=np.float64)
    names = bone_names(chains)
    if weights.shape != (len(obj.data.vertices), len(names)):
        raise ValueError(
            f"Weights have shape {weights.shape}; expected ({len(obj.data.vertices)}, {len(names)}).")
    for group in list(obj.vertex_groups):
        obj.vertex_groups.remove(group)
    for column, name in enumerate(names):
        group = obj.vertex_groups.new(name=name)
        for point in np.nonzero(weights[:, column] > 0.0)[0].tolist():
            group.add([point], float(weights[point, column]), "REPLACE")
    for modifier in [m for m in obj.modifiers if m.type == "ARMATURE"]:
        obj.modifiers.remove(modifier)
    obj.parent = rig
    modifier = obj.modifiers.new("Armature", "ARMATURE")
    modifier.object = rig
    return modifier
