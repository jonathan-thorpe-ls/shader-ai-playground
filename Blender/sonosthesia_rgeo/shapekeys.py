"""Shape keys as point attributes (model importer phase 2, M12; spike S7, carrier A).

A shape key is a second position for every point. The file carries each key
as one point attribute, ``_SK_<NAME>``: the key minus its reference key, a
``Float3`` of kind ``displacement`` in Blender's axes. The manifest lists the
keys with the largest delta and the number of points each moves, which the
importer checks.

The order of operations in a recipe: build the mesh, add node modifiers and
the armature, **then** add shape keys (``add``). ``export.export_model``
reads the keys (``capture``) before it bakes the modifiers, since baking
drops them, then writes them as attributes (``attach``) on the baked points
and removes the keys, so that the exporter writes the basis as the rest
positions.
"""

import numpy as np

from . import attributes, schema

# A point whose delta is longer than this is counted as moved, on both sides.
MOVING = 1e-6


class ShapeError(Exception):
    pass


def add(obj, name, delta):
    """Add shape key ``name`` to ``obj``: the basis plus ``delta``.

    ``delta`` is an (n, 3) array or a function of the (n, 3) basis positions
    that returns one. Adds a basis key first if the mesh has none.
    """
    mesh = obj.data
    if mesh.shape_keys is None:
        obj.shape_key_add(name="Basis", from_mix=False)
    basis = _coordinates(mesh.shape_keys.reference_key)
    values = np.asarray(delta(basis) if callable(delta) else delta, dtype=np.float64)
    if values.shape != basis.shape:
        raise ShapeError(f"Shape '{name}': {values.shape} deltas for {len(basis)} points.")
    if not np.all(np.isfinite(values)):
        raise ShapeError(f"Shape '{name}': deltas that are not finite.")
    key = obj.shape_key_add(name=name, from_mix=False)
    key.data.foreach_set("co", (basis + values).astype(np.float32).ravel())
    return key


def names(obj):
    """The shape keys of ``obj``, without its reference key."""
    keys = obj.data.shape_keys if obj.type == "MESH" else None
    if keys is None:
        return []
    return [block.name for block in keys.key_blocks if block != keys.reference_key]


def capture(obj):
    """Read every key as ``(basis, {name: delta})`` and remove the keys.

    Each delta is the key minus its own reference (``relative_key``), which
    is what the key adds at weight 1. The mesh keeps the basis positions.
    Returns ``(None, {})`` for a mesh without keys.
    """
    mesh = obj.data
    keys = mesh.shape_keys
    if keys is None:
        return None, {}
    reference = keys.reference_key
    basis = _coordinates(reference)
    deltas = {}
    for block in keys.key_blocks:
        if block == reference:
            continue
        deltas[block.name] = _coordinates(block) - _coordinates(block.relative_key)
    obj.shape_key_clear()
    mesh.vertices.foreach_set("co", basis.astype(np.float32).ravel())
    mesh.update()
    return basis, deltas


def attach(obj, basis, deltas):
    """Write captured keys as point attributes of the baked mesh.

    The bake must have kept every point where it was: the deltas belong to
    the points as they were when the keys were made. Returns the attribute
    specs and the manifest's ``shapes`` list.
    """
    if not deltas:
        return [], []
    mesh = obj.data
    points = attributes.positions(mesh)
    if len(points) != len(basis):
        raise ShapeError(
            f"The modifiers turned {len(basis)} points into {len(points)}; shape keys need the points "
            "to stay as they are. Add the keys after the modifiers that change the mesh, or bake them first.")
    moved = np.linalg.norm(points - basis, axis=1)
    if moved.max(initial=0.0) > 1e-5:
        raise ShapeError(
            f"The modifiers moved point {int(np.argmax(moved))} by {moved.max():.3g}; shape keys need the "
            "points to stay where they are. Add the keys after baking such modifiers.")
    specs, manifest, files = [], [], {}
    for name, delta in deltas.items():
        spec = schema.shape_spec(name)
        file_name = schema.file_name(spec["id"])
        if file_name in files:
            raise ShapeError(f"Shapes '{files[file_name]}' and '{name}' both become {file_name}; rename one.")
        if file_name == schema.SHAPES["file_prefix"]:
            raise ShapeError(f"Shape '{name}' has no letters or digits to name its attribute.")
        files[file_name] = name
        if not np.all(np.isfinite(delta)):
            raise ShapeError(f"Shape '{name}' has deltas that are not finite.")
        attributes.write(mesh, schema.blender_name(spec["id"]), delta.astype(np.float32))
        specs.append(spec)
        manifest.append(summary(name, delta))
    return specs, manifest


def summary(name, delta):
    """What the manifest says about one shape."""
    lengths = np.linalg.norm(np.asarray(delta, dtype=np.float32), axis=1)
    return {"name": name, "largest": float(lengths.max(initial=0.0)), "moving": int(np.count_nonzero(lengths > MOVING))}


def _coordinates(block):
    out = np.empty(len(block.data) * 3, dtype=np.float32)
    block.data.foreach_get("co", out)
    return out.reshape(-1, 3).astype(np.float64)
