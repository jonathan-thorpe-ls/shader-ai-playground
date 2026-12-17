"""Spike S7: how do shape keys travel?

Phase 2 plan (Docs/ModelImporter/Done/Phase2-AttributesThatMoveAndShade.md) §4.5.
On the fixture tentacle (modifiers baked, armature bound), add a key, then:

A. write ``key - basis`` as a point attribute ``_SK_BULGE`` and export with
   the profile unchanged;
B. export with ``export_morph`` on and the rest of the profile unchanged.

Compare both with Blender's shaped positions after welding by point id, and
record what each route needs from a recipe (the order of operations).

Run headless:

    blender --background --factory-startup --python-exit-code 1 --python Blender/spikes/s7_shape_carrier.py -- --out Blender/build/s7
"""

import argparse
import json
import sys
import traceback
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

import bpy  # noqa: E402
import numpy as np  # noqa: E402

from recipes import tentacle  # noqa: E402
from sonosthesia_rgeo import EXTRAS_KEY, attributes, export, glb, nodes  # noqa: E402

report = {"steps": {}, "facts": {}}


def step(name):
    def wrap(function):
        def run(*args, **kwargs):
            try:
                value = function(*args, **kwargs)
                report["steps"][name] = "ok"
                return value
            except Exception as error:
                report["steps"][name] = f"FAILED: {error!r}"
                traceback.print_exc()
                return None
        return run
    return wrap


def fixture(out):
    tentacle.build(out / "plain.rglb", name="SpikeShapes", rings=13, around=8, bones=6)
    obj = bpy.data.objects["SpikeShapes"]
    points = attributes.positions(obj.data)
    # Radial bulge on the middle third, from the tentacle's own spine.
    height = (points[:, 2] - points[:, 2].min()) / np.ptp(points[:, 2])
    middle = np.clip(1.0 - np.abs(height - 0.5) / (1.0 / 6.0), 0.0, 1.0)
    centre = np.zeros_like(points)
    centre[:, 2] = points[:, 2]
    radial = points - centre
    radial[:, 2] = 0.0
    delta = 0.3 * radial * middle[:, None]
    obj.shape_key_add(name="Basis", from_mix=False)
    key = obj.shape_key_add(name="Bulge", from_mix=False)
    key.data.foreach_set("co", (points + delta).astype(np.float32).ravel())
    return obj, points, delta


def welded(document, primitive, name):
    ids = document.accessor(primitive["attributes"]["_POINT_ID"]).ravel().astype(np.int64)
    values = document.accessor(primitive["attributes"][name]) if name in primitive["attributes"] else None
    return ids, values


@step("carrier_a_attribute")
def carrier_a(out):
    obj, points, delta = fixture(out)
    key_points = np.empty(len(points) * 3, dtype=np.float32)
    obj.data.shape_keys.key_blocks["Bulge"].data.foreach_get("co", key_points)
    basis = np.empty(len(points) * 3, dtype=np.float32)
    obj.data.shape_keys.key_blocks["Basis"].data.foreach_get("co", basis)
    attributes.write(obj.data, "_sk_bulge", (key_points - basis).reshape(-1, 3))
    # Keys out before export: the carrier holds them, and the exporter must
    # write the basis as the rest positions.
    obj.shape_key_clear()
    path = out / "s7_carrier_a.glb"
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    obj.select_set(True)
    obj.find_armature().select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(filepath=str(path), **export.EXPORT_OPTIONS)
    document = glb.Glb(path)
    primitive = document.json["meshes"][0]["primitives"][0]
    ids, values = welded(document, primitive, "_SK_BULGE")
    rest = document.accessor(primitive["attributes"]["POSITION"])
    blender_rest = np.stack([points[ids, 0], points[ids, 2], -points[ids, 1]], axis=1)
    report["facts"]["carrier_a"] = {
        "attribute_written": values is not None,
        "delta_vs_blender": None if values is None else float(np.max(np.abs(values - delta[ids]))),
        "delta_axes": "Blender axes (unconverted)",
        "rest_is_basis": bool(np.allclose(rest, blender_rest, atol=1e-5)),
        "moving_points": int(np.count_nonzero(np.linalg.norm(delta, axis=1) > 1e-6)),
        "largest_delta": float(np.linalg.norm(delta, axis=1).max()),
    }


@step("carrier_b_morph_targets")
def carrier_b(out):
    obj, points, delta = fixture(out)
    path = out / "s7_carrier_b.glb"
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    obj.select_set(True)
    obj.find_armature().select_set(True)
    bpy.context.view_layer.objects.active = obj
    options = dict(export.EXPORT_OPTIONS)
    options["export_morph"] = True
    options["export_morph_normal"] = True
    result = bpy.ops.export_scene.gltf(filepath=str(path), **options)
    document = glb.Glb(path)
    primitive = document.json["meshes"][0]["primitives"][0]
    facts = {"result": list(result), "targets": len(primitive.get("targets", []))}
    if primitive.get("targets"):
        ids, _ = welded(document, primitive, "_POINT_ID")
        target = primitive["targets"][0]
        accessor = document.json["accessors"][target["POSITION"]]
        facts["target_position_sparse"] = "sparse" in accessor
        if "sparse" in accessor:
            # Profile 1 and its readers decode plain accessors only.
            facts["sparse_count"] = accessor["sparse"]["count"]
            report["facts"]["carrier_b"] = facts
            return
        moved = document.accessor(target["POSITION"])
        expected = np.stack([delta[ids, 0], delta[ids, 2], -delta[ids, 1]], axis=1)
        facts["target_attributes"] = sorted(target)
        facts["delta_vs_blender"] = float(np.max(np.abs(moved - expected)))
        facts["target_names"] = document.json["meshes"][0].get("extras", {}).get("targetNames")
    report["facts"]["carrier_b"] = facts


@step("keys_and_modifiers")
def keys_and_modifiers(out):
    """What happens to keys when a node modifier is baked after they were added."""
    obj, points, delta = fixture(out)
    nodes.sharpness(obj, attribute_id="Sharpness")
    export.bake_modifiers(obj)
    report["facts"]["keys_after_bake"] = None if obj.data.shape_keys is None else \
        [block.name for block in obj.data.shape_keys.key_blocks]
    report["facts"]["modifier_apply_with_keys"] = "baked by new_from_object; keys dropped" \
        if obj.data.shape_keys is None else "keys kept"


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=str(HERE.parent / "build" / "s7"))
    out = Path(parser.parse_args(arguments).out)
    out.mkdir(parents=True, exist_ok=True)
    report["blender"] = bpy.app.version_string
    carrier_a(out)
    carrier_b(out)
    keys_and_modifiers(out)
    text = json.dumps(report, indent=2, default=str)
    (out / "s7_report.json").write_text(text)
    print("==== S7 REPORT ====")
    print(text)


main()
