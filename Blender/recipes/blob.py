"""A welded organic blob: the first fixture of the model importer (M1).

Carries one attribute of each kind the importer handles: scalars the
framework consumes (mass, deformation weight), scalars it only displays
(stiffness, distance from root), a direction that needs axis conversion, a
four-component value, and face regions. Region borders and a UV seam split
render vertices, so the file exercises welding.
"""

import math

import bmesh
import bpy
import numpy as np
from mathutils import Vector, noise

from sonosthesia_rgeo import attributes, export, measures, nodes, schema, shapekeys


def build(path, subdivisions=5, seed=3, name="Blob", fields=False, shapes=False):
    bpy.ops.wm.read_factory_settings(use_empty=True)

    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    bmesh.ops.create_icosphere(work, subdivisions=subdivisions, radius=1.0)
    offset = Vector((seed * 7.31, seed * 1.93, seed * 4.57))
    for vertex in work.verts:
        direction = vertex.co.normalized()
        bump = noise.noise(direction * 1.6 + offset) * 0.35 + noise.noise(direction * 3.7 - offset) * 0.1
        # Wider at the base, like something resting on a surface.
        squash = Vector((direction.x, direction.y, direction.z * 0.8))
        vertex.co = squash * (1.0 + bump) + Vector((0.0, 0.0, 0.8))
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    work.to_mesh(mesh)
    work.free()
    mesh.shade_smooth()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    points = attributes.positions(mesh)
    low, high = points[:, 2].min(), points[:, 2].max()
    height = (points[:, 2] - low) / (high - low)

    _add_uv(mesh, points, height)

    # Heavier and stiffer near the base, free to move near the top.
    attributes.write(mesh, schema.blender_name("Mass"), 1.0 + 2.0 * (1.0 - height) ** 2)
    smooth = height * height * (3.0 - 2.0 * height)
    attributes.write(mesh, schema.blender_name("DeformationWeight"), smooth)
    stiffness = np.array([0.5 + 0.5 * noise.noise(Vector(p) * 1.3 + offset) for p in points.tolist()])
    attributes.write(mesh, schema.blender_name("Stiffness"), np.clip(stiffness * (1.0 - 0.5 * height), 0.0, 1.0))

    root = int(np.argmin(points[:, 2]))
    distance = measures.edge_distance(mesh, [root])
    attributes.write(mesh, schema.blender_name("DistanceFromRoot"), distance)

    # A swirl around the vertical axis, in Blender's axes (Z up).
    flow = np.cross(np.array([0.0, 0.0, 1.0]), points - np.array([0.0, 0.0, 0.8]))
    lengths = np.linalg.norm(flow, axis=1, keepdims=True)
    flow = np.where(lengths > 1e-5, flow / np.maximum(lengths, 1e-5), np.array([1.0, 0.0, 0.0]))
    attributes.write(mesh, schema.blender_name("FlowDirection"), flow)

    tint = np.stack([height, 0.3 + 0.4 * (1.0 - height), 1.0 - height, np.ones_like(height)], axis=1)
    attributes.write(mesh, schema.blender_name("Tint"), tint)

    # Four regions: quadrants around the vertical axis.
    centres = attributes.face_centres(mesh)
    quadrant = (np.floor((np.arctan2(centres[:, 1], centres[:, 0]) + math.pi) / (math.pi / 2.0))).astype(np.int32)
    attributes.write(mesh, schema.blender_name("RegionId"), np.clip(quadrant, 0, 3),
                     domain="Primitive", integer=True)

    specs = [
        schema.spec("Mass", range=[1.0, 3.0]),
        schema.spec("DeformationWeight"),
        schema.spec("Stiffness"),
        schema.spec("DistanceFromRoot", range=[0.0, float(distance.max())]),
        schema.spec("FlowDirection"),
        schema.spec("Tint"),
        schema.spec("RegionId"),
    ]
    if fields:
        # Phase 2 (M9b): a frost that starts on top and, a little later, on one side.
        top, side = int(np.argmax(points[:, 2])), int(np.argmax(points[:, 0]))
        nodes.arrival_time(obj, sources={(top,): 0.0, (side,): 0.6}, speed=1.0)
        specs.append(schema.spec("ArrivalTime"))
    if shapes:
        # Phase 2 (M13): four sculpted shapes for four bands of the music. Keys go on
        # last, after every modifier (spike S7).
        add_shapes(obj)
    return export.export_model(obj, path, specs, name=name)


CENTRE = np.array([0.0, 0.0, 0.8])


def add_shapes(obj):
    """Four keys, each a different kind of change, for scene 09.

    ``Spikes``: twelve spikes along the directions of an icosahedron's corners.
    ``Swell``: the whole surface outwards along its normal. ``Pinch``: a waist
    drawn in round the middle. ``Lobes``: four lobes round the vertical axis.
    """
    mesh = obj.data
    points = attributes.positions(mesh).astype(np.float64)
    normals = attributes.normals(mesh).astype(np.float64)
    radial = points - CENTRE
    direction = radial / np.maximum(np.linalg.norm(radial, axis=1, keepdims=True), 1e-6)

    golden = (1.0 + math.sqrt(5.0)) / 2.0
    corners = np.array([(x, y, z) for a, b in ((1.0, golden), (-1.0, golden), (1.0, -golden), (-1.0, -golden))
                        for x, y, z in ((0.0, a, b), (a, b, 0.0), (b, 0.0, a))])
    corners /= np.linalg.norm(corners, axis=1, keepdims=True)
    spike = np.max(np.clip(direction @ corners.T, 0.0, 1.0), axis=1) ** 40
    shapekeys.add(obj, "Spikes", normals * (0.45 * spike)[:, None])

    shapekeys.add(obj, "Swell", normals * 0.18)

    waist = np.exp(-((points[:, 2] - CENTRE[2]) / 0.35) ** 2)
    across = radial * np.array([1.0, 1.0, 0.0])
    shapekeys.add(obj, "Pinch", -0.35 * across * waist[:, None])

    angle = np.arctan2(radial[:, 1], radial[:, 0])
    height = np.clip((points[:, 2] - points[:, 2].min()) / np.ptp(points[:, 2]), 0.0, 1.0)
    lobes = np.cos(4.0 * angle) * np.sin(math.pi * height)
    shapekeys.add(obj, "Lobes", normals * (0.22 * lobes)[:, None])

def _add_uv(mesh, points, height):
    """Cylindrical UVs with a real seam where the angle wraps."""
    angle = (np.arctan2(points[:, 1], points[:, 0]) / (2.0 * math.pi)) % 1.0
    attributes.write_uv(mesh, angle, height)
