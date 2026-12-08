"""A fractured shell: the fixture for regions (M5).

A sphere is divided into plates, cut along their borders and given
thickness, so every plate is a closed part of its own and a region of its
own. Unity moves each as a rigid piece. Two values are written per region:
the axis a plate lifts along (outwards), and an order from 0 at a chosen
impact point to 1 opposite it, for effects that travel across the shell.
"""

import math

import bmesh
import bpy
import numpy as np

from sonosthesia_rgeo import attributes, export, regions, schema


def build(path, subdivisions=5, plates=40, thickness=0.07, gap=0.03, seed=5,
          impact=(0.35, -0.55, 0.75), name="Shell"):
    """``gap`` is how far each plate is pulled in from its neighbours, as a fraction of its size."""
    bpy.ops.wm.read_factory_settings(use_empty=True)

    # The sphere, and which plate each of its faces belongs to.
    surface = bpy.data.meshes.new(name + "Surface")
    work = bmesh.new()
    bmesh.ops.create_icosphere(work, subdivisions=subdivisions, radius=1.0)
    work.to_mesh(surface)
    work.free()
    labels = regions.cells(surface, plates, seed)
    points = attributes.positions(surface).astype(np.float64)
    corners = attributes.triangles(surface)

    # Each plate gets points of its own, pulled towards its centre and put back
    # on the sphere, which opens a crack between it and its neighbours.
    outer = []
    faces = []
    for plate in range(plates):
        mine = corners[labels == plate]
        used, local = np.unique(mine, return_inverse=True)
        centre = points[used].mean(axis=0)
        moved = centre + (points[used] - centre) * (1.0 - gap)
        moved /= np.linalg.norm(moved, axis=1, keepdims=True)
        faces.append(local.reshape(-1, 3) + sum(len(part) for part in outer))
        outer.append(moved)
    outer = np.concatenate(outer)
    faces = np.concatenate(faces)

    # Thickness: an inner copy facing the other way, joined along every open edge.
    count = len(outer)
    inner = outer * (1.0 - thickness)
    directed = np.concatenate([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    walked = set(map(tuple, directed.tolist()))
    rim = np.array([edge for edge in directed.tolist() if (edge[1], edge[0]) not in walked], dtype=np.int64)
    a, b = rim[:, 0], rim[:, 1]
    solid = np.concatenate([
        faces,
        faces[:, [0, 2, 1]] + count,
        np.stack([b, a, a + count], axis=1),
        np.stack([b, a + count, b + count], axis=1),
    ])

    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(np.concatenate([outer, inner]).tolist(), [], solid.tolist())
    mesh.update()
    mesh.shade_smooth()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    made = regions.from_islands(mesh)
    if made != plates:
        raise ValueError(f"The shell came apart into {made} parts, not {plates} plates.")

    centres = regions.centres(mesh).astype(np.float64)
    axes = centres / np.linalg.norm(centres, axis=1, keepdims=True)
    regions.write(mesh, "RegionAxis", axes)
    towards = np.asarray(impact, dtype=np.float64)
    towards /= np.linalg.norm(towards)
    order = np.arccos(np.clip(axes @ towards, -1.0, 1.0)) / math.pi
    regions.write(mesh, "RegionOrder", order)

    final = attributes.positions(mesh)
    direction = final / np.linalg.norm(final, axis=1, keepdims=True)
    attributes.write_uv(mesh, (np.arctan2(direction[:, 1], direction[:, 0]) / (2.0 * math.pi)) % 1.0,
                        np.arccos(np.clip(direction[:, 2], -1.0, 1.0)) / math.pi)
    # 1 on the outside of a plate, 0 on the inside: a shader can tell the faces apart.
    attributes.write(mesh, schema.blender_name("Outside"),
                     (np.arange(len(final)) < count).astype(np.float32))

    specs = [
        schema.spec("RegionId"),
        schema.spec("RegionAxis"),
        schema.spec("RegionOrder"),
        schema.spec("Outside", format="Float", range=[0.0, 1.0], unit="normalised"),
    ]
    return export.export_model(obj, path, specs, name=name)
