"""The shared attribute schema and the naming rule between ids and files."""

import json
import re
from pathlib import Path

_PATH = Path(__file__).with_name("schema.json")
_DATA = json.loads(_PATH.read_text(encoding="utf-8"))

KNOWN = _DATA["attributes"]
SHAPES = _DATA["shapes"]
SHAPE_PREFIX = SHAPES["id_prefix"]
DOMAINS = ("Vertex", "Primitive", "Region")
FORMATS = {"Float": 1, "Float2": 2, "Float3": 3, "Float4": 4, "UInt": 1}
# How a three-component value crosses the axis change (Blender Z-up to Unity Y-up):
# direction (converted, unit length), position (converted, a point), displacement
# (converted, any length: a shape-key delta, a flow with a magnitude) or data (untouched).
VECTOR_KINDS = ("direction", "position", "displacement", "data")


def blender_name(attribute_id):
    """``DistanceFromRoot`` -> ``_distance_from_root``; ``Shape.Bulge`` -> ``_sk_bulge``.

    The exporter only writes attributes whose name starts with an underscore.
    """
    if attribute_id.startswith(SHAPE_PREFIX):
        return SHAPES["file_prefix"].lower().rstrip("_") + blender_name(attribute_id[len(SHAPE_PREFIX):])
    words = re.findall(r"[A-Z][a-z0-9]*|[a-z0-9]+", attribute_id)
    return "_" + "_".join(word.lower() for word in words)


def file_name(attribute_id):
    """The name the exporter gives the attribute in the file: upper case."""
    return blender_name(attribute_id).upper()


def shape_id(name):
    """The attribute id of the shape key called ``name``."""
    return SHAPE_PREFIX + name


def shape_spec(name):
    """The description of the attribute that carries shape key ``name``."""
    entry = {key: SHAPES[key] for key in ("domain", "format", "kind", "unit", "role")}
    entry["shape"] = name
    return spec(shape_id(name), **entry)


def spec(attribute_id, **overrides):
    """The description of one attribute as it is written into the file.

    Known ids take their defaults from schema.json. An unknown id is allowed
    when ``format`` is given; ``domain`` then defaults to ``Vertex``.
    """
    entry = dict(KNOWN.get(attribute_id, {}))
    entry.pop("framework", None)
    entry.update({key: value for key, value in overrides.items() if value is not None})
    entry["id"] = attribute_id
    entry.setdefault("domain", "Vertex")
    if "format" not in entry:
        raise ValueError(f"Attribute '{attribute_id}' is not in schema.json and no format was given.")
    if entry["domain"] not in DOMAINS:
        raise ValueError(f"Attribute '{attribute_id}': domain must be one of {DOMAINS}.")
    if entry["format"] not in FORMATS:
        raise ValueError(f"Attribute '{attribute_id}': format must be one of {tuple(FORMATS)}.")
    width = FORMATS[entry["format"]]
    if width in (3, 4) and entry.get("kind") not in VECTOR_KINDS:
        # Custom vectors are written in Blender's axes; the importer has to
        # know whether to convert them (Overview section 4.2).
        raise ValueError(f"Attribute '{attribute_id}': vectors need kind in {VECTOR_KINDS}.")
    if width == 4 and entry.get("kind") != "data":
        raise ValueError(f"Attribute '{attribute_id}': four-component values can only be 'data'.")
    if "range" in entry:
        low, high = entry["range"]
        entry["range"] = [float(low), float(high)]
    return entry
