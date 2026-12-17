"""A tube bent into an arch: the fields fixture and the ripple model (phase 2, M8).

Two straight legs stand on the ground and a half circle joins them at the
top. Its fields come from Geometry Nodes groups built by ``nodes.py``:

- ``SurfaceDistance`` from the ring at the foot of the first leg;
- ``ArrivalTime`` from both feet, the second starting later;
- ``FlowDirection``, the way the distance grows;
- ``Thickness``, through the tube.

On a tube of constant radius each has a value known in closed form (the
tests use them): the distance grows with the arc length of the centre line,
the flow follows its tangent, and the thickness is the tube's diameter. The
arms are close together, so an effect driven by straight-line distance from
the first foot reaches the second leg long before one that follows the
surface (use case 2 of the phase 2 plan).
"""

import math

import bmesh
import bpy
import numpy as np

from sonosthesia_rgeo import attributes, export, nodes, schema
from sonosthesia_rgeo.shapes import add_tube, ring_frames


def centre_line(leg, bend, leg_rings, arc_rings):
    """Ring centres of the arch, and the arc length of each along the line.

    The first leg rises from ``(-bend, 0, 0)``, the arc of radius ``bend``
    turns over the top, and the second leg comes down to ``(bend, 0, 0)``.
    """
    rise = np.linspace(0.0, leg, leg_rings)
    first = np.stack([np.full(leg_rings, -bend), np.zeros(leg_rings), rise], axis=1)
    angles = np.linspace(math.pi, 0.0, arc_rings + 2)[1:-1]
    arc = np.stack([bend * np.cos(angles), np.zeros(arc_rings), leg + bend * np.sin(angles)], axis=1)
    second = np.stack([np.full(leg_rings, bend), np.zeros(leg_rings), rise[::-1]], axis=1)
    centres = np.concatenate([first, arc, second])
    lengths = np.linalg.norm(np.diff(centres, axis=0), axis=1)
    return centres, np.concatenate([[0.0], np.cumsum(lengths)])


def make(name="Horseshoe", leg=1.2, bend=0.45, radius=0.12, leg_rings=9, arc_rings=15, around=12):
    """Build the arch, without fields. Returns the object and what the tests compare with.

    Point indices: ring ``r`` step ``s`` is ``r * around + s``; then the
    centre of the first foot, then that of the second.
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    centres, arc_length = centre_line(leg, bend, leg_rings, arc_rings)
    rings = len(centres)
    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    add_tube(work, centres, radius, around=around, capped=True, flat_start=True, flat_end=True)
    bmesh.ops.triangulate(work, faces=work.faces[:])
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    work.to_mesh(mesh)
    work.free()
    mesh.shade_smooth()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    # UVs: around the tube and along it.
    point_u = np.concatenate([np.tile(np.arange(around) / around, rings), [0.5, 0.5]])
    point_v = np.concatenate([np.repeat(arc_length / arc_length[-1], around), [0.0, 1.0]])
    attributes.write_uv(mesh, point_u, point_v)

    tangents, _, _ = ring_frames(centres)
    first_foot = list(range(around)) + [rings * around]
    second_foot = list(range((rings - 1) * around, rings * around)) + [rings * around + 1]
    ring_of_point = np.concatenate([np.repeat(np.arange(rings), around), [0, rings - 1]])
    info = dict(
        rings=rings, around=around, radius=radius, leg_rings=leg_rings,
        centres=centres, arc_length=arc_length, tangents=tangents,
        ring_of_point=ring_of_point, first_foot=first_foot, second_foot=second_foot,
    )
    return obj, info


def add_fields(obj, info, delay=0.4, speed=1.0):
    """The four fields of the fixture, as Geometry Nodes modifiers."""
    first, second = tuple(info["first_foot"]), tuple(info["second_foot"])
    nodes.surface_distance(obj, sources=first)
    nodes.arrival_time(obj, sources={first: 0.0, second: delay}, speed=speed)
    nodes.flow_direction(obj, distance="SurfaceDistance")
    nodes.thickness(obj)


def add_straight_distance(obj, info, radius=1e-3):
    """GuideDistance from a tiny sphere at the centre of the first foot: the
    straight-line distance from that point, less the sphere's radius."""
    mesh = bpy.data.meshes.new("FootGuide")
    work = bmesh.new()
    bmesh.ops.create_icosphere(work, subdivisions=2, radius=radius)
    bmesh.ops.translate(work, vec=tuple(info["centres"][0]), verts=work.verts[:])
    work.to_mesh(mesh)
    work.free()
    guide = bpy.data.objects.new("FootGuide", mesh)
    bpy.context.scene.collection.objects.link(guide)
    nodes.guide_distance(obj, guide)
    return guide


def build(path, name="Horseshoe", delay=0.4, straight=False, **shape):
    obj, info = make(name=name, **shape)
    add_fields(obj, info, delay=delay)
    specs = [
        nodes.measured_spec(obj, "SurfaceDistance"),
        schema.spec("ArrivalTime"),
        schema.spec("FlowDirection"),
        nodes.measured_spec(obj, "Thickness"),
    ]
    if straight:
        # Straight-line distance from the first foot, for the demo's comparison (phase 2,
        # M9b): GuideDistance to a guide that is a speck at the foot's centre.
        add_straight_distance(obj, info)
        specs.append(nodes.measured_spec(obj, "GuideDistance"))
    return export.export_model(obj, path, specs, name=name)
