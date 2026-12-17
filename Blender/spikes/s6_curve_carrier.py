"""Spike S6: how can curves travel as paths?

Phase 2 plan (Docs/ModelImporter/Done/Phase2-AttributesThatMoveAndShade.md) §3.5.
Questions, each answered in the report:

1. Carrier A: a second object of loose edges with point attributes
   ``_SAMPLE_INDEX``, ``_PATH_ID`` and ``_RESPONSE``, exported beside a
   surface with ``use_mesh_edges``. What primitive mode, vertex order and
   attributes come back?
2. Carrier B: the same samples as JSON in the surface's ``extras``. Do the
   arrays arrive intact, and how large is the JSON for 2,000 samples?
3. The binding: capture the spline index and factor before *Curve to Mesh*.
   Are they on the mesh after the bake, ring by ring?
4. Curves made by a Geometry Nodes modifier: can they be read headless?

Run headless:

    blender --background --factory-startup --python-exit-code 1 --python Blender/spikes/s6_curve_carrier.py -- --out Blender/build/s6
"""

import argparse
import json
import math
import sys
import traceback
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

import bmesh  # noqa: E402
import bpy  # noqa: E402
import numpy as np  # noqa: E402

from sonosthesia_rgeo import attributes, export, glb, nodes  # noqa: E402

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


def surface(name="Surface"):
    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    bmesh.ops.create_icosphere(work, subdivisions=2, radius=1.0)
    work.to_mesh(mesh)
    work.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def samples():
    """Two paths: an open line of 9 samples and a closed ring of 16."""
    line = np.stack([np.zeros(9), np.zeros(9), np.linspace(0.0, 2.0, 9)], axis=1)
    angles = np.arange(16) * (2.0 * math.pi / 16)
    ring = np.stack([1.5 * np.cos(angles), 1.5 * np.sin(angles), np.full(16, 1.0)], axis=1)
    return [line, ring]


def export_selected(objects, path, **overrides):
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    options = dict(export.EXPORT_OPTIONS)
    options.update(overrides)
    result = bpy.ops.export_scene.gltf(filepath=str(path), **options)
    if "FINISHED" not in result:
        raise RuntimeError(result)
    return glb.Glb(path)


@step("carrier_a_loose_edges")
def carrier_a(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = surface()
    paths = samples()
    mesh = bpy.data.meshes.new("Carrier")
    work = bmesh.new()
    sample_index, path_id, response = [], [], []
    count = 0
    for index, points in enumerate(paths):
        verts = [work.verts.new(p.tolist()) for p in points]
        for a, b in zip(verts[:-1], verts[1:]):
            work.edges.new((a, b))
        if index == 1:
            work.edges.new((verts[-1], verts[0]))
        sample_index += list(range(count, count + len(points)))
        path_id += [index] * len(points)
        response += np.linspace(0.0, 1.0, len(points)).tolist()
        count += len(points)
    work.to_mesh(mesh)
    work.free()
    carrier = bpy.data.objects.new("Carrier", mesh)
    bpy.context.scene.collection.objects.link(carrier)
    attributes.write(mesh, "_sample_index", np.array(sample_index, dtype=np.float32))
    attributes.write(mesh, "_path_id", np.array(path_id, dtype=np.float32))
    attributes.write(mesh, "_response", np.array(response, dtype=np.float32))
    attributes.write(body.data, "_point_id", np.arange(len(body.data.vertices), dtype=np.float32))
    document = export_selected([body, carrier], out / "s6_carrier_a.glb",
                               use_mesh_edges=True, use_mesh_vertices=True)
    facts = {}
    for mesh_json in document.json["meshes"]:
        for primitive in mesh_json["primitives"]:
            facts[f"{mesh_json['name']}.mode"] = primitive.get("mode", 4)
            facts[f"{mesh_json['name']}.attributes"] = sorted(primitive["attributes"])
            if "_SAMPLE_INDEX" in primitive["attributes"]:
                written = document.accessor(primitive["attributes"]["_SAMPLE_INDEX"]).ravel()
                facts["sample_order_in_file"] = written.astype(int).tolist()
                facts["sample_count_in_file"] = int(len(written))
                indices = document.accessor(primitive["indices"]).ravel() if "indices" in primitive else None
                facts["line_index_count"] = None if indices is None else int(len(indices))
                positions = document.accessor(primitive["attributes"]["POSITION"])
                expected = np.concatenate(paths)[written.astype(int)]
                converted = np.stack([expected[:, 0], expected[:, 2], -expected[:, 1]], axis=1)
                facts["positions_match_after_axis_conversion"] = bool(np.allclose(positions, converted, atol=1e-5))
    report["facts"]["carrier_a"] = facts


@step("carrier_b_extras")
def carrier_b(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = surface()
    attributes.write(body.data, "_point_id", np.arange(len(body.data.vertices), dtype=np.float32))
    rng = np.random.default_rng(1)
    table = {
        "paths": [{"first": 0, "count": 2000, "closed": False, "parent": -1, "parent_sample": -1}],
        "positions": np.round(rng.normal(size=(2000, 3)), 6).ravel().tolist(),
        "responses": np.round(rng.random(2000), 6).tolist(),
    }
    body.data["sonosthesia_rgeo"] = {"profile": 2, "curves": table}
    document = export_selected([body], out / "s6_carrier_b.glb")
    extras = document.json["meshes"][0]["extras"]["sonosthesia_rgeo"]["curves"]
    report["facts"]["carrier_b"] = {
        "positions_intact": bool(np.allclose(extras["positions"], table["positions"], atol=1e-6)),
        "json_bytes_for_2000_samples": len(json.dumps(extras)),
    }


@step("capture_before_curve_to_mesh")
def capture(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    data = bpy.data.curves.new("Guides", "CURVE")
    data.dimensions = "3D"
    for index, points in enumerate(samples()):
        spline = data.splines.new("POLY")
        spline.points.add(len(points) - 1)
        for point, position in zip(spline.points, points):
            point.co = (*position, 1.0)
            point.radius = 1.0
            point.tilt = 0.0
        spline.use_cyclic_u = index == 1
    guides = bpy.data.objects.new("Guides", data)
    bpy.context.scene.collection.objects.link(guides)

    mesh = bpy.data.meshes.new("Swept")
    obj = bpy.data.objects.new("Swept", mesh)
    bpy.context.scene.collection.objects.link(obj)
    tree = nodes.Tree("Sweep")
    info = tree.node("GeometryNodeObjectInfo", {"Object": guides}, transform_space="RELATIVE")
    parameter = tree.node("GeometryNodeSplineParameter")
    grab = tree.node("GeometryNodeCaptureAttribute", domain="POINT")
    grab.capture_items.new("FLOAT", "Factor")
    grab.capture_items.new("INT", "Spline")
    tree.set(grab.inputs["Geometry"], info.outputs["Geometry"])
    tree.set(grab.inputs["Factor"], parameter.outputs["Factor"])
    # Spline Parameter's Index is the point's index within its spline; the
    # spline's own index comes from Curve of Point.
    owner = tree.node("GeometryNodeCurveOfPoint")
    tree.set(grab.inputs["Spline"], owner.outputs["Curve Index"])
    profile = tree.node("GeometryNodeCurvePrimitiveCircle", {"Resolution": 8, "Radius": 0.1})
    sweep = tree.node("GeometryNodeCurveToMesh", {"Fill Caps": False})
    tree.set(sweep.inputs["Curve"], grab.outputs["Geometry"])
    tree.set(sweep.inputs["Profile Curve"], profile.outputs["Curve"])
    tree.geometry = sweep.outputs["Mesh"]
    tree.store("_path_parameter", grab.outputs["Factor"])
    tree.store("_path_id", grab.outputs["Spline"])
    tree.attach(obj)
    export.bake_modifiers(obj)
    swept = obj.data
    parameter_values = attributes.read(swept, "_path_parameter")
    path_values = attributes.read(swept, "_path_id")
    points = attributes.positions(swept)
    facts = {"points": len(points), "per_path": {}}
    for path, expected in enumerate(samples()):
        mine = path_values == path
        rings = np.unique(np.round(parameter_values[mine], 5))
        facts["per_path"][path] = {
            "points": int(mine.sum()),
            "distinct_parameters": len(rings),
            "first_last": [float(rings.min()), float(rings.max())],
        }
        # Each ring's centre should sit on the curve at its factor.
        lengths = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(
            np.vstack([expected, expected[:1]]) if path == 1 else expected, axis=0), axis=1))])
        worst = 0.0
        for value in rings:
            ring = points[mine & (np.abs(parameter_values - value) < 1e-5)]
            centre = ring.mean(axis=0)
            target = lengths[-1] * value
            on_curve = np.array([np.interp(target, lengths, np.append(
                expected[:, k], expected[0, k]) if path == 1 else expected[:, k]) for k in range(3)])
            worst = max(worst, float(np.linalg.norm(centre - on_curve)))
        facts["per_path"][path]["ring_centre_off_curve"] = worst
    report["facts"]["capture"] = facts


@step("evaluated_curves_from_nodes")
def evaluated_curves(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new("Grower")
    obj = bpy.data.objects.new("Grower", mesh)
    bpy.context.scene.collection.objects.link(obj)
    tree = nodes.Tree("Grow")
    circle = tree.node("GeometryNodeCurvePrimitiveCircle", {"Resolution": 12, "Radius": 1.0})
    resample = tree.node("GeometryNodeResampleCurve", {"Count": 20})
    tree.set(resample.inputs["Curve"], circle.outputs["Curve"])
    tree.geometry = resample.outputs["Curve"]
    tree.attach(obj)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    facts = {}
    try:
        geometry = evaluated.evaluated_geometry()
        curves = geometry.curves
        facts["evaluated_geometry_curves"] = curves is not None
        if curves is not None:
            facts["curve_count"] = len(curves.curves)
            facts["point_count"] = len(curves.points)
            facts["cyclic"] = [bool(v.value) for v in curves.attributes["cyclic"].data] \
                if "cyclic" in curves.attributes else "no cyclic attribute (all open)"
            first = np.empty(len(curves.points) * 3, dtype=np.float32)
            curves.points.foreach_get("position", first)
            facts["first_point"] = first[:3].tolist()
    except Exception as error:
        facts["evaluated_geometry_error"] = repr(error)
    report["facts"]["evaluated_curves"] = facts


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=str(HERE.parent / "build" / "s6"))
    out = Path(parser.parse_args(arguments).out)
    out.mkdir(parents=True, exist_ok=True)
    report["blender"] = bpy.app.version_string
    carrier_a(out)
    carrier_b(out)
    capture(out)
    evaluated_curves(out)
    text = json.dumps(report, indent=2, default=str)
    (out / "s6_report.json").write_text(text)
    print("==== S6 REPORT ====")
    print(text)


main()
