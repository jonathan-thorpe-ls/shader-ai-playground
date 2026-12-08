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

from sonosthesia_rgeo import attributes, export, measures, schema


def build(path, subdivisions=5, seed=3, name="Blob"):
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
    return export.export_model(obj, path, specs, name=name)


def _add_uv(mesh, points, height):
    """Cylindrical UVs with a real seam where the angle wraps."""
    angle = (np.arctan2(points[:, 1], points[:, 0]) / (2.0 * math.pi)) % 1.0
    attributes.write_uv(mesh, angle, height)
