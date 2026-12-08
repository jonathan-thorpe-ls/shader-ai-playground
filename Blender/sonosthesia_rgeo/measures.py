"""Structural measures computed from the mesh: distances and regions."""

import heapq

import numpy as np

from . import attributes


def _adjacency(mesh):
    count = len(mesh.vertices)
    edges = np.empty(len(mesh.edges) * 2, dtype=np.int32)
    mesh.edges.foreach_get("vertices", edges)
    edges = edges.reshape(-1, 2)
    points = attributes.positions(mesh)
    lengths = np.linalg.norm(points[edges[:, 0]] - points[edges[:, 1]], axis=1)
    neighbours = [[] for _ in range(count)]
    for (a, b), length in zip(edges.tolist(), lengths.tolist()):
        neighbours[a].append((b, length))
        neighbours[b].append((a, length))
    return neighbours


def edge_distance(mesh, sources):
    """Shortest distance along edges from any of ``sources`` to every point.

    Points that cannot be reached get ``inf``.
    """
    neighbours = _adjacency(mesh)
    distance = np.full(len(neighbours), np.inf, dtype=np.float64)
    queue = []
    for source in sources:
        distance[source] = 0.0
        queue.append((0.0, int(source)))
    heapq.heapify(queue)
    while queue:
        current, vertex = heapq.heappop(queue)
        if current > distance[vertex]:
            continue
        for other, length in neighbours[vertex]:
            candidate = current + length
            if candidate < distance[other]:
                distance[other] = candidate
                heapq.heappush(queue, (candidate, other))
    return distance.astype(np.float32)


def islands(mesh):
    """Connected-part index of every point, numbered by lowest point index."""
    count = len(mesh.vertices)
    parent = np.arange(count)

    def find(index):
        while parent[index] != index:
            parent[index] = parent[parent[index]]
            index = parent[index]
        return index

    edges = np.empty(len(mesh.edges) * 2, dtype=np.int32)
    mesh.edges.foreach_get("vertices", edges)
    for a, b in edges.reshape(-1, 2).tolist():
        root_a, root_b = find(a), find(b)
        if root_a != root_b:
            parent[max(root_a, root_b)] = min(root_a, root_b)
    roots = np.array([find(index) for index in range(count)])
    _, labels = np.unique(roots, return_inverse=True)
    return labels.astype(np.int32)


def face_values_from_points(mesh, point_values):
    """One value per triangle: the value of its first corner's point."""
    return np.asarray(point_values)[attributes.triangles(mesh)[:, 0]]
