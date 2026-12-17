"""Bulk attribute read and write, by array."""

import numpy as np

# Blender attribute type -> (foreach field, components)
_FIELDS = {
    "FLOAT": ("value", 1),
    "INT": ("value", 1),
    "BOOLEAN": ("value", 1),
    "FLOAT2": ("vector", 2),
    "FLOAT_VECTOR": ("vector", 3),
    "FLOAT_COLOR": ("color", 4),
    "QUATERNION": ("value", 4),
}
_DOMAINS = {"Vertex": "POINT", "Primitive": "FACE"}


def positions(mesh):
    """Point positions as an (n, 3) float32 array."""
    out = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
    mesh.vertices.foreach_get("co", out)
    return out.reshape(-1, 3)


def normals(mesh):
    """Smooth point normals as an (n, 3) float32 array."""
    out = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
    mesh.vertex_normals.foreach_get("vector", out)
    return out.reshape(-1, 3)


def triangles(mesh):
    """Vertex indices of a triangulated mesh as an (n, 3) int32 array."""
    out = np.empty(len(mesh.loops), dtype=np.int32)
    mesh.loops.foreach_get("vertex_index", out)
    return out.reshape(-1, 3)


def face_centres(mesh):
    out = np.empty(len(mesh.polygons) * 3, dtype=np.float32)
    mesh.polygons.foreach_get("center", out)
    return out.reshape(-1, 3)


def write(mesh, name, values, domain="Vertex", integer=False):
    """Create or replace an attribute from an array.

    The Blender type follows the array's shape: (n,) scalar, (n, 2), (n, 3)
    or (n, 4). ``integer`` stores a scalar as INT (it is still exported as a
    float, which is exact below 2**24).
    """
    values = np.asarray(values)
    if values.ndim == 1:
        kind = "INT" if integer else "FLOAT"
    elif values.ndim == 2 and values.shape[1] in (2, 3, 4):
        kind = {2: "FLOAT2", 3: "FLOAT_VECTOR", 4: "FLOAT_COLOR"}[values.shape[1]]
    else:
        raise ValueError(f"Attribute '{name}': unsupported array shape {values.shape}.")
    blender_domain = _DOMAINS[domain]
    existing = mesh.attributes.get(name)
    if existing is not None:
        mesh.attributes.remove(existing)
    attribute = mesh.attributes.new(name, kind, blender_domain)
    if len(attribute.data) != values.shape[0]:
        count = len(attribute.data)
        mesh.attributes.remove(attribute)
        raise ValueError(f"Attribute '{name}': {values.shape[0]} values for {count} {domain} elements.")
    field, _ = _FIELDS[kind]
    dtype = np.int32 if kind == "INT" else np.float32
    attribute.data.foreach_set(field, np.ascontiguousarray(values, dtype=dtype).ravel())
    return attribute


def read(mesh, name):
    """An attribute as a float array: (n,) for scalars, (n, k) for vectors."""
    attribute = mesh.attributes.get(name)
    if attribute is None:
        raise KeyError(f"Mesh '{mesh.name}' has no attribute '{name}'.")
    if attribute.data_type not in _FIELDS:
        raise ValueError(f"Attribute '{name}' has unsupported type {attribute.data_type}.")
    field, width = _FIELDS[attribute.data_type]
    dtype = {"INT": np.int32, "BOOLEAN": bool}.get(attribute.data_type, np.float32)
    out = np.empty(len(attribute.data) * width, dtype=dtype)
    attribute.data.foreach_get(field, out)
    out = out.astype(np.float32)
    return out if width == 1 else out.reshape(-1, width)


def from_vertex_group(obj, group_name, attribute_name):
    """Copy a painted vertex group into a named point attribute (0 where unassigned)."""
    group = obj.vertex_groups[group_name]
    values = np.zeros(len(obj.data.vertices), dtype=np.float32)
    for vertex in obj.data.vertices:
        for element in vertex.groups:
            if element.group == group.index:
                values[vertex.index] = element.weight
                break
    return write(obj.data, attribute_name, values)


def write_uv(mesh, point_u, point_v, name="UVMap"):
    """A UV map from per-point coordinates, with a real seam where ``u`` wraps.

    ``point_u`` is periodic in [0, 1): a triangle that spans the wrap gets its
    low corners moved up by one, so the texture does not run backwards across
    it. The points on the seam then have two UVs, as a painted seam would.
    """
    corners = triangles(mesh)
    u = np.asarray(point_u, dtype=np.float64)[corners]
    v = np.asarray(point_v, dtype=np.float64)[corners]
    wraps = (u.max(axis=1) - u.min(axis=1)) > 0.5
    u = np.where(wraps[:, None] & (u < 0.5), u + 1.0, u)
    layer = mesh.uv_layers.get(name) or mesh.uv_layers.new(name=name)
    layer.data.foreach_set("uv", np.stack([u.ravel(), v.ravel()], axis=1).astype(np.float32).ravel())
    return layer
