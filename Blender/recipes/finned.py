"""A rounded body with thin fins: the thickness model (phase 2, M8).

The body is a squashed sphere; three fins (one on the back, one on each
side) are thin boxes, finely divided so that they can bend, that reach into
the body. Each part is a closed shell of its own; they touch nothing but
the space they share, so the mesh stays manifold. ``Thickness`` (a
Geometry Nodes raycast through the model) is small on the fins and large on
the body, which is what use case 3 of the phase 2 plan scales its noise
and its translucency by. ``Sharpness`` lights the fins' rims.
"""

import math

import bmesh
import bpy
import numpy as np
from mathutils import Matrix

from sonosthesia_rgeo import attributes, export, measures, nodes

# (centre, size, turn about Z in degrees): a dorsal fin and two side fins.
FINS = (
    ((0.0, 0.0, 0.42), (0.8, 0.035, 0.45), 0.0),
    ((0.0, 0.42, -0.05), (0.55, 0.035, 0.3), 90.0),
    ((0.0, -0.42, -0.05), (0.55, 0.035, 0.3), 90.0),
)


def make(name="Finned", body=(0.75, 0.42, 0.38), segments=32, rings=16, fin_cuts=10, fins=FINS):
    """Build the body and its fins, without fields.

    Returns the object and a boolean mask of the body's points (the connected
    part holding the lowest point: the fins are parts of their own).
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    bmesh.ops.create_uvsphere(work, u_segments=segments, v_segments=rings, radius=1.0,
                              matrix=Matrix.Diagonal((*body, 1.0)))
    for centre, size, turn in fins:
        # Each fin in a bmesh of its own, appended through a mesh: selecting a
        # new part's vertices inside the shared bmesh is not reliable.
        part = bmesh.new()
        bmesh.ops.create_cube(part, size=1.0)
        bmesh.ops.subdivide_edges(part, edges=part.edges[:], cuts=fin_cuts, use_grid_fill=True)
        transform = (Matrix.Translation(centre) @ Matrix.Rotation(math.radians(turn), 4, "Z") @
                     Matrix.Diagonal((*size, 1.0)))
        bmesh.ops.transform(part, matrix=transform, verts=part.verts[:])
        piece = bpy.data.meshes.new(f"{name}Fin")
        part.to_mesh(piece)
        part.free()
        work.from_mesh(piece)
        bpy.data.meshes.remove(piece)
    bmesh.ops.triangulate(work, faces=work.faces[:])
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    work.to_mesh(mesh)
    work.free()
    mesh.shade_smooth()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    # UVs: a projection from the side, enough to place a pattern.
    points = attributes.positions(mesh)
    lower, upper = points.min(axis=0), points.max(axis=0)
    span = np.maximum(upper - lower, 1e-6)
    attributes.write_uv(mesh, (points[:, 0] - lower[0]) / span[0], (points[:, 2] - lower[2]) / span[2])
    parts = measures.islands(mesh)
    return obj, parts == parts[int(np.argmin(points[:, 2]))]


def build(path, name="Finned", **shape):
    obj, _ = make(name=name, **shape)
    nodes.thickness(obj)
    nodes.sharpness(obj)
    specs = [nodes.measured_spec(obj, "Thickness"), nodes.measured_spec(obj, "Sharpness")]
    return export.export_model(obj, path, specs, name=name)
