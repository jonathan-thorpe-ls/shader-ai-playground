"""Regions: parts of a model that Unity can treat as pieces.

A region is a set of faces with one id (the ``RegionId`` face attribute).
Unity keeps the id per triangle and builds a table with one row per region:
its centre, an axis, and any attribute a recipe declares in the ``Region``
domain. Region deformers move each region as a rigid piece about its centre.

Regions that are to move apart must be separate parts of the mesh. Where
two regions share points, those points can only go with one of them and the
faces across the border stretch.

A ``Region`` attribute is stored in Blender, and in the file, as a face
attribute that is constant over each region, because neither has a region
domain. ``write`` expands one value per region to faces, and the preflight
checks that it stayed constant.
"""

import numpy as np

from . import attributes, measures, schema

REGION_ID = schema.blender_name("RegionId")


def ids(mesh):
    """The region of every face, as an int array."""
    return attributes.read(mesh, REGION_ID).astype(np.int32)


def count(mesh):
    return int(ids(mesh).max()) + 1


def from_islands(mesh):
    """Make every connected part of the mesh one region. Returns the number of regions.

    Regions are numbered by the lowest point index of each part.
    """
    part = measures.islands(mesh)
    faces = part[attributes.triangles(mesh)[:, 0]]
    attributes.write(mesh, REGION_ID, faces, domain="Primitive", integer=True)
    return int(faces.max()) + 1


def write(mesh, attribute_id, values):
    """Write a ``Region`` attribute from one value (or one row) per region."""
    values = np.asarray(values)
    regions = ids(mesh)
    if values.shape[0] != int(regions.max()) + 1:
        raise ValueError(
            f"Attribute '{attribute_id}': {values.shape[0]} values for {int(regions.max()) + 1} regions.")
    return attributes.write(mesh, schema.blender_name(attribute_id), values[regions], domain="Primitive")


def areas(mesh):
    """Surface area of every region."""
    _, face_areas = _faces(mesh)
    return np.bincount(ids(mesh), weights=face_areas).astype(np.float32)


def centres(mesh):
    """The centre of every region's surface: its faces' centres weighted by area."""
    face_centres, face_areas = _faces(mesh)
    regions = ids(mesh)
    total = np.bincount(regions, weights=face_areas)
    if np.any(total <= 0.0):
        raise ValueError("A region id is not used by any face; number regions from 0 without gaps.")
    result = np.stack(
        [np.bincount(regions, weights=face_centres[:, axis] * face_areas) for axis in range(3)], axis=1)
    return (result / total[:, None]).astype(np.float32)


def cells(mesh, cell_count, seed=0):
    """Divide a connected surface into ``cell_count`` patches of whole faces.

    Returns the cell of every face. Seeds are spread by picking, each time,
    the face farthest from those already picked; every face then joins the
    seed it reaches in the fewest steps across edges. The result depends
    only on the mesh and ``seed``.
    """
    face_count = len(mesh.polygons)
    if not 1 <= cell_count <= face_count:
        raise ValueError(f"Cannot make {cell_count} cells from {face_count} faces.")
    neighbours = _face_neighbours(mesh)
    centres_of = attributes.face_centres(mesh).astype(np.float64)
    first = int(np.random.default_rng(seed).integers(face_count))
    seeds = [first]
    nearest = np.linalg.norm(centres_of - centres_of[first], axis=1)
    while len(seeds) < cell_count:
        pick = int(np.argmax(nearest))
        seeds.append(pick)
        nearest = np.minimum(nearest, np.linalg.norm(centres_of - centres_of[pick], axis=1))

    labels = np.full(face_count, -1, dtype=np.int32)
    frontier = []
    for label, face in enumerate(seeds):
        labels[face] = label
        frontier.append(face)
    while frontier:
        following = []
        for face in frontier:
            for other in neighbours[face]:
                if labels[other] < 0:
                    labels[other] = labels[face]
                    following.append(other)
        frontier = following
    if np.any(labels < 0):
        raise ValueError("The surface is not connected: some faces are out of reach of every seed.")
    return labels


def border_edges(mesh, labels):
    """Indices of the edges that separate faces with different labels."""
    loop_edges = np.empty(len(mesh.loops), dtype=np.int32)
    mesh.loops.foreach_get("edge_index", loop_edges)
    face_of_loop = np.repeat(np.arange(len(mesh.polygons)), 3)
    low = np.full(len(mesh.edges), np.iinfo(np.int32).max, dtype=np.int64)
    high = np.full(len(mesh.edges), -1, dtype=np.int64)
    np.minimum.at(low, loop_edges, np.asarray(labels)[face_of_loop])
    np.maximum.at(high, loop_edges, np.asarray(labels)[face_of_loop])
    return np.nonzero(high > low)[0].astype(np.int32)


def _faces(mesh):
    points = attributes.positions(mesh).astype(np.float64)
    corners = attributes.triangles(mesh)
    a, b, c = points[corners[:, 0]], points[corners[:, 1]], points[corners[:, 2]]
    return (a + b + c) / 3.0, 0.5 * np.linalg.norm(np.cross(b - a, c - a), axis=1)


def _face_neighbours(mesh):
    loop_edges = np.empty(len(mesh.loops), dtype=np.int32)
    mesh.loops.foreach_get("edge_index", loop_edges)
    by_edge = {}
    for loop, edge in enumerate(loop_edges.tolist()):
        by_edge.setdefault(edge, []).append(loop // 3)
    neighbours = [[] for _ in range(len(mesh.polygons))]
    for faces in by_edge.values():
        if len(faces) == 2:
            neighbours[faces[0]].append(faces[1])
            neighbours[faces[1]].append(faces[0])
    return neighbours
