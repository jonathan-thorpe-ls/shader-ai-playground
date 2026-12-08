"""A minimal GLB reader, used to check what the exporter actually wrote.

Supports exactly what profile 1 allows: one binary chunk, plain (not sparse,
not compressed) accessors.
"""

import json
import struct
from pathlib import Path

import numpy as np

_COMPONENT = {5120: "b", 5121: "B", 5122: "h", 5123: "H", 5125: "I", 5126: "f"}
_WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class Glb:
    def __init__(self, path):
        data = Path(path).read_bytes()
        magic, version, length = struct.unpack_from("<4sII", data, 0)
        if magic != b"glTF" or version != 2 or length != len(data):
            raise ValueError(f"{path} is not a GLB version 2 file.")
        self.json = None
        self.bin = b""
        offset = 12
        while offset < length:
            chunk_length, chunk_type = struct.unpack_from("<I4s", data, offset)
            body = data[offset + 8: offset + 8 + chunk_length]
            if chunk_type == b"JSON":
                self.json = json.loads(body)
            elif chunk_type == b"BIN\x00":
                self.bin = body
            offset += 8 + chunk_length
        if self.json is None:
            raise ValueError(f"{path} has no JSON chunk.")

    def accessor(self, index):
        """Accessor contents as an (count, width) array."""
        accessor = self.json["accessors"][index]
        if "sparse" in accessor or "bufferView" not in accessor:
            raise ValueError("Sparse accessors are outside the profile.")
        view = self.json["bufferViews"][accessor["bufferView"]]
        dtype = np.dtype("<" + _COMPONENT[accessor["componentType"]])
        width = _WIDTH[accessor["type"]]
        count = accessor["count"]
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        stride = view.get("byteStride", dtype.itemsize * width)
        if stride == dtype.itemsize * width:
            return np.frombuffer(self.bin, dtype=dtype, count=count * width, offset=start).reshape(count, width)
        out = np.empty((count, width), dtype=dtype)
        for row in range(count):
            out[row] = np.frombuffer(self.bin, dtype=dtype, count=width, offset=start + row * stride)
        return out

    def model_mesh(self, extras_key):
        """The single mesh that carries the profile extras."""
        meshes = [mesh for mesh in self.json.get("meshes", []) if extras_key in mesh.get("extras", {})]
        if len(meshes) != 1:
            raise ValueError(f"Expected one mesh with '{extras_key}' extras, found {len(meshes)}.")
        return meshes[0]


def welded_counts(glb, primitive):
    """Point, triangle and unique edge counts after welding by ``_POINT_ID``."""
    attributes = primitive["attributes"]
    ids = glb.accessor(attributes["_POINT_ID"]).ravel()
    point_ids = ids.astype(np.int64)
    if not np.all(ids == point_ids):
        raise ValueError("_POINT_ID holds non-integral values.")
    welded = point_ids[glb.accessor(primitive["indices"]).ravel()].reshape(-1, 3)
    low = np.minimum(welded, np.roll(welded, -1, axis=1)).ravel()
    high = np.maximum(welded, np.roll(welded, -1, axis=1)).ravel()
    edges = np.unique(low * (1 << 32) + high)
    return {
        "points": int(len(np.unique(point_ids))),
        "triangles": int(len(welded)),
        "edges": int(len(edges)),
        "render_vertices": int(len(point_ids)),
    }
