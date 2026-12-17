"""A tapered tube on one bone chain: the first path-skinned model (M2).

The spine is a single chain, so the importer makes one path of it and every
path deformer written for procedural tubes works on the result. ``straight``
builds the plain open tube the Unity parity test compares with a procedural
line tube: same rings, same spine samples, same cross-section.
"""

import math

import bmesh
import bpy
import numpy as np

from sonosthesia_rgeo import attributes, clips, export, nodes, paths, schema, shapekeys
from sonosthesia_rgeo.shapes import ring_frames


def spine(t, length, curl):
    """Spine positions for parameters ``t`` in [0, 1], rising from the origin."""
    t = np.asarray(t, dtype=np.float64)
    lean = curl * 0.45 * length * t * t
    return np.stack([
        lean * np.sin(1.3 * math.pi * t),
        lean * (1.0 - np.cos(0.9 * math.pi * t)) * 0.6,
        length * t * (1.0 - 0.12 * curl * t),
    ], axis=1)


def straight_spine(t, length):
    """Along Blender -X, which is Unity +X: where a procedural line tube lies."""
    t = np.asarray(t, dtype=np.float64)
    return np.stack([(0.5 - t) * length, np.zeros_like(t), np.zeros_like(t)], axis=1)


def build(path, name="Tentacle", length=3.0, rings=49, around=16, bones=14,
          base_radius=0.28, tip_radius=0.05, curl=1.0, straight=False, blend=1.0, animated=False,
          shapes=False, fields=False, swallow=False):
    """Build and export the model.

    ``blend`` is how far, in bone lengths, a bone's influence reaches past
    the nearest bone. A very small value gives each ring to the bones it
    touches and nothing else. ``animated`` adds two looping clips, ``Curl``
    and ``Swirl``. ``shapes`` adds two shape keys with closed-form deltas
    (``add_shapes``). ``swallow`` adds one key, ``Bulge``, that swells the whole
    length, for a mask to confine to a travelling band (``add_swallow``).
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    capped = not straight

    ring_t = np.linspace(0.0, 1.0, rings)
    bone_t = np.linspace(0.0, 1.0, bones + 1)
    centres = straight_spine(ring_t, length) if straight else spine(ring_t, length, curl)
    joints = straight_spine(bone_t, length) if straight else spine(bone_t, length, curl)
    radii = np.full(rings, base_radius) if straight else \
        base_radius + (tip_radius - base_radius) * ring_t ** 0.8
    tangents, normals, binormals = ring_frames(centres)

    angles = np.arange(around) * (2.0 * math.pi / around)
    offsets = (np.cos(angles)[None, :, None] * normals[:, None, :] +
               np.sin(angles)[None, :, None] * binormals[:, None, :])
    ring_points = centres[:, None, :] + offsets * radii[:, None, None]

    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    grid = [[work.verts.new(ring_points[ring, step].tolist()) for step in range(around)]
            for ring in range(rings)]
    point_t = np.repeat(ring_t, around)
    point_u = np.tile(np.arange(around) / around, rings)
    point_radius = np.repeat(radii, around)
    point_ring = np.repeat(np.arange(rings), around)
    point_offset = offsets.reshape(-1, 3)
    for ring in range(rings - 1):
        for step in range(around):
            following = (step + 1) % around
            work.faces.new((grid[ring][step], grid[ring][following],
                            grid[ring + 1][following], grid[ring + 1][step]))
    if capped:
        base = work.verts.new(centres[0].tolist())
        tip = work.verts.new((centres[-1] + tangents[-1] * radii[-1]).tolist())
        for step in range(around):
            following = (step + 1) % around
            work.faces.new((base, grid[0][following], grid[0][step]))
            work.faces.new((tip, grid[-1][step], grid[-1][following]))
        point_t = np.concatenate([point_t, [0.0, 1.0]])
        point_u = np.concatenate([point_u, [0.5, 0.5]])
        point_radius = np.concatenate([point_radius, [0.0, 0.0]])
        point_ring = np.concatenate([point_ring, [-1, rings]])
        point_offset = np.concatenate([point_offset, np.zeros((2, 3))])
    bmesh.ops.triangulate(work, faces=work.faces[:])
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    work.to_mesh(mesh)
    work.free()
    mesh.shade_smooth()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    points = attributes.positions(mesh)
    corners = attributes.triangles(mesh)

    # UVs: around the tube and along it, with a seam where the angle wraps.
    attributes.write_uv(mesh, point_u, point_t)

    # The base is held and the tip is free, unless this is the parity tube,
    # which must respond like a procedural one: fully, everywhere.
    smooth = bone_t * bone_t * (3.0 - 2.0 * bone_t)
    chain = paths.Chain(name="spine", points=joints, response=1.0 if straight else smooth)
    chains = [chain]
    rig = paths.build_armature(f"{name}Rig", chains)
    bone_length = float(chain.lengths.mean())
    paths.bind(obj, rig, chains, paths.proximity_weights(points, chains, blend * bone_length))
    if animated:
        add_clips(rig, chain)

    where = paths.locate(points, chains)
    spine_length = float(chain.lengths.sum())
    attributes.write(mesh, schema.blender_name("DistanceFromRoot"), where["along"])
    attributes.write(mesh, schema.blender_name("LocalBranchPosition"), where["along"] / spine_length)
    attributes.write(mesh, schema.blender_name("TipWeight"), (where["along"] / spine_length) ** 3)
    attributes.write(mesh, schema.blender_name("BranchRadius"), point_radius)
    attributes.write(mesh, schema.blender_name("Mass"), 0.25 + point_radius / base_radius)
    attributes.write(mesh, schema.blender_name("DeformationWeight"),
                     np.ones(len(points)) if straight else point_t * point_t * (3.0 - 2.0 * point_t))

    # Three bands along the length.
    band = np.clip(np.floor(point_t[corners].mean(axis=1) * 3.0), 0, 2).astype(np.int32)
    attributes.write(mesh, schema.blender_name("RegionId"), band, domain="Primitive", integer=True)

    if fields:
        # Phase 2 (M9b): the way along the tentacle, for a bulge that slides to the tip.
        nodes.flow_direction(obj, distance="DistanceFromRoot")

    if shapes:
        # Keys go on last, after the armature (spike S7).
        add_shapes(obj, point_ring, point_offset, point_radius, rings)
    if swallow:
        add_swallow(obj, point_ring, point_offset, point_radius, rings)

    specs = [
        schema.spec("DistanceFromRoot", range=[0.0, spine_length]),
        schema.spec("LocalBranchPosition"),
        schema.spec("TipWeight"),
        schema.spec("BranchRadius", range=[0.0, float(base_radius)]),
        schema.spec("Mass", range=[0.25, 1.25]),
        schema.spec("DeformationWeight"),
        schema.spec("RegionId"),
    ]
    if fields:
        specs.append(schema.spec("FlowDirection"))
    return export.export_model(obj, path, specs, name=name)


BULGE = 0.1        # of the radius, outwards
LEAN = (0.15, 0.0, 0.0)  # metres, Blender axes


def add_shapes(obj, ring, offset, radius, rings):
    """Two keys whose deltas are known in closed form.

    ``Bulge``: every point of the middle rings (``rings // 3`` to
    ``rings - rings // 3``, exclusive) moves outwards by ``BULGE`` of its
    radius. ``Lean``: every point from ring ``rings // 2`` to the tip, the
    tip's cap point included, moves by ``LEAN``.
    """
    middle = (ring >= rings // 3) & (ring < rings - rings // 3)
    shapekeys.add(obj, "Bulge", offset * (BULGE * radius * middle)[:, None])
    tip_half = ring >= rings // 2
    shapekeys.add(obj, "Lean", np.outer(tip_half, LEAN))


SWALLOW = 0.6     # of the radius, outwards


def add_swallow(obj, ring, offset, radius, rings):
    """``Bulge`` for scene 09 (phase 2, M13): every ring but the first and the last
    two outwards by ``SWALLOW`` of its radius. A mask over ``DistanceFromRoot``
    shows it round a band, so the swelling travels.
    """
    inside = (ring >= 1) & (ring < rings - 2)
    shapekeys.add(obj, "Bulge", offset * (SWALLOW * radius * inside)[:, None])


def add_clips(rig, chain):
    """Two looping clips. Angles are per bone, scaled so the shape does not depend on the bone count."""
    names = [paths.bone_name(chain.name, index) for index in range(chain.bone_count)]
    count = len(names)
    scale = 14.0 / count

    def curl(t):
        # A bend that travels from the base to the tip; the base hardly moves.
        pose = {}
        for index, bone in enumerate(names):
            u = (index + 0.5) / count
            angle = 0.30 * scale * u * math.sin(2.0 * math.pi * (t - 0.9 * u))
            pose[bone] = clips.about((1.0, 0.0, 0.0), angle)
        return pose

    def swirl(t):
        # Each bone turns about its own axis, which swings everything beyond
        # it round, and leans a little the other way.
        pose = {}
        for index, bone in enumerate(names):
            u = (index + 0.5) / count
            turn = clips.about((0.0, 1.0, 0.0), 0.20 * scale * math.sin(2.0 * math.pi * (t - 0.5 * u)))
            lean = clips.about((0.0, 0.0, 1.0), 0.08 * scale * u * math.sin(2.0 * math.pi * t))
            pose[bone] = clips.multiply(turn, lean)
        return pose

    clips.add_clip(rig, "Curl", 3.0, curl)
    clips.add_clip(rig, "Swirl", 4.0, swirl)
