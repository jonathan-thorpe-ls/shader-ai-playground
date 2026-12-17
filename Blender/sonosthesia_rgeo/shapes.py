"""Building blocks for recipes: frames along a line, and tubes around it."""

import math

import numpy as np


def ring_frames(centres):
    """Tangents, normals and binormals carried along ``centres`` without twisting.

    The binormal is ``normal x tangent``: Unity's frames are left-handed, and
    this order makes rings built from these frames match the framework's own
    tubes after the axis conversion.
    """
    centres = np.asarray(centres, dtype=np.float64)
    count = len(centres)
    tangents = np.empty_like(centres)
    tangents[1:-1] = centres[2:] - centres[:-2]
    tangents[0] = centres[1] - centres[0]
    tangents[-1] = centres[-1] - centres[-2]
    tangents /= np.linalg.norm(tangents, axis=1, keepdims=True)
    normals = np.empty_like(centres)
    up = np.array([0.0, 0.0, 1.0])
    previous = up if abs(tangents[0] @ up) <= 0.95 else np.array([1.0, 0.0, 0.0])
    for index in range(count):
        normal = previous - tangents[index] * (previous @ tangents[index])
        normal /= np.linalg.norm(normal)
        normals[index] = normal
        previous = normal
    return tangents, normals, np.cross(normals, tangents)


def ring_points(centres, radii, around):
    """Ring positions as a (rings, around, 3) array."""
    centres = np.asarray(centres, dtype=np.float64)
    radii = np.broadcast_to(np.asarray(radii, dtype=np.float64), (len(centres),))
    _, normals, binormals = ring_frames(centres)
    angles = np.arange(around) * (2.0 * math.pi / around)
    offsets = (np.cos(angles)[None, :, None] * normals[:, None, :] +
               np.sin(angles)[None, :, None] * binormals[:, None, :])
    return centres[:, None, :] + offsets * radii[:, None, None]


def add_tube(work, centres, radii, around=8, capped=True, flat_start=False, flat_end=False):
    """Add a tube of quads to a bmesh; with ``capped``, close both ends on a point.

    The closing points stand one radius beyond the ends, so the ends are
    rounded; ``flat_start`` and ``flat_end`` put the first or the last in the
    plane of its ring.

    Returns the ring vertices as a list of lists. Face winding is not
    decided here: call ``bmesh.ops.recalc_face_normals`` when the mesh is done.
    """
    centres = np.asarray(centres, dtype=np.float64)
    radii = np.broadcast_to(np.asarray(radii, dtype=np.float64), (len(centres),))
    points = ring_points(centres, radii, around)
    grid = [[work.verts.new(points[ring, step].tolist()) for step in range(around)]
            for ring in range(len(centres))]
    for ring in range(len(centres) - 1):
        for step in range(around):
            following = (step + 1) % around
            work.faces.new((grid[ring][step], grid[ring][following],
                            grid[ring + 1][following], grid[ring + 1][step]))
    if capped:
        tangents, _, _ = ring_frames(centres)
        start = work.verts.new((centres[0] - tangents[0] * (0.0 if flat_start else radii[0])).tolist())
        end = work.verts.new((centres[-1] + tangents[-1] * (0.0 if flat_end else radii[-1])).tolist())
        for step in range(around):
            following = (step + 1) % around
            work.faces.new((start, grid[0][following], grid[0][step]))
            work.faces.new((end, grid[-1][step], grid[-1][following]))
    return grid


def resample(points, values, pieces):
    """Split every segment of a polyline into ``pieces``; values are interpolated."""
    points = np.asarray(points, dtype=np.float64)
    values = np.asarray(values, dtype=np.float64)
    t = np.linspace(0.0, 1.0, pieces, endpoint=False)[None, :, None]
    fine = points[:-1, None, :] + (points[1:, None, :] - points[:-1, None, :]) * t
    fine_values = values[:-1, None] + (values[1:, None] - values[:-1, None]) * t[:, :, 0]
    return (np.concatenate([fine.reshape(-1, 3), points[-1:]]),
            np.concatenate([fine_values.ravel(), values[-1:]]))
