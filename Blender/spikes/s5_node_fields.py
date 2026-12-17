"""Spike S5: do node groups built from Python survive bake and export?

Phase 2 plan (Docs/ModelImporter/Done/Phase2-AttributesThatMoveAndShade.md) §2.6.
Questions, each answered in the report:

1. A node group built by ``sonosthesia_rgeo.nodes`` stores a float and a
   vector attribute. Do both reach the file after ``export_model`` bakes the
   modifier and stamps point ids, with the values Blender evaluated?
2. Does *Shortest Edge Paths* (total cost, edge length as the cost) give the
   same distances as ``measures.edge_distance``, the package's own Dijkstra,
   on the tentacle? How long does each take on the coral?
3. Can a simulation zone be advanced headless by setting frames, and does its
   state survive the bake?

Run headless:

    blender --background --factory-startup --python-exit-code 1 --python Blender/spikes/s5_node_fields.py -- --out Blender/build/s5

The report is printed and written to <out>/s5_report.json.
"""

import argparse
import json
import sys
import time
import traceback
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

import bpy  # noqa: E402
import numpy as np  # noqa: E402

from recipes import coral, tentacle  # noqa: E402
from sonosthesia_rgeo import EXTRAS_KEY, attributes, export, glb, measures, nodes, schema  # noqa: E402

report = {"steps": {}, "facts": {}}


def step(name):
    def wrap(function):
        def run(*args, **kwargs):
            try:
                value = function(*args, **kwargs)
                report["steps"][name] = "ok"
                return value
            except Exception as error:  # a spike reports, it does not stop
                report["steps"][name] = f"FAILED: {error!r}"
                traceback.print_exc()
                return None
        return run
    return wrap


def model(name):
    return bpy.data.objects[name]


@step("node_attributes_round_trip")
def node_attributes(out):
    tentacle.build(out / "plain.rglb", name="SpikeTentacle", rings=13, around=8, bones=6)
    obj = model("SpikeTentacle")
    points = attributes.positions(obj.data)
    base = [int(np.argmin(points[:, 2]))]
    nodes.surface_distance(obj, sources=base, attribute_id="SurfaceDistance")
    nodes.flow_direction(obj, distance="SurfaceDistance", attribute_id="FlowDirection")
    distance = nodes.evaluated(obj, "SurfaceDistance")
    flow = nodes.evaluated(obj, "FlowDirection")
    reference = measures.edge_distance(obj.data, base)
    report["facts"]["tentacle_points"] = len(points)
    report["facts"]["gn_vs_dijkstra_max_difference"] = float(np.max(np.abs(distance - reference)))
    report["facts"]["flow_length_min_max"] = [float(np.linalg.norm(flow, axis=1).min()),
                                             float(np.linalg.norm(flow, axis=1).max())]
    specs = [
        nodes.measured_spec(obj, "SurfaceDistance", format="Float", unit="metres"),
        schema.spec("FlowDirection"),
        schema.spec("DistanceFromRoot", range=[0.0, 10.0]),
        schema.spec("LocalBranchPosition"),
        schema.spec("TipWeight"),
        schema.spec("BranchRadius", range=[0.0, 1.0]),
        schema.spec("Mass", range=[0.0, 2.0]),
        schema.spec("DeformationWeight"),
        schema.spec("RegionId"),
    ]
    path = out / "s5_tentacle.rglb"
    manifest = export.export_model(obj, path, specs, name="SpikeTentacle")
    report["facts"]["modifiers_after_export"] = [m.type for m in obj.modifiers]

    document = glb.Glb(path)
    primitive = document.model_mesh(EXTRAS_KEY)["primitives"][0]
    written = primitive["attributes"]
    report["facts"]["file_attributes"] = sorted(written)
    ids = document.accessor(written["_POINT_ID"]).ravel().astype(np.int64)
    file_distance = document.accessor(written["_SURFACE_DISTANCE"]).ravel()
    file_flow = document.accessor(written["_FLOW_DIRECTION"])
    report["facts"]["file_distance_vs_evaluated"] = float(np.max(np.abs(file_distance - distance[ids])))
    report["facts"]["file_flow_vs_evaluated"] = float(np.max(np.abs(file_flow - flow[ids])))
    report["facts"]["file_flow_axes"] = "unconverted (Blender axes)" if np.allclose(
        file_flow, flow[ids], atol=1e-5) else "converted or changed"
    report["facts"]["declared_range"] = specs[0]["range"]
    report["facts"]["manifest"] = manifest


@step("shortest_paths_on_the_coral")
def coral_timing(out):
    coral.build(out / "coral.rglb", name="SpikeCoral")
    obj = model("SpikeCoral")
    points = attributes.positions(obj.data)
    base = [int(np.argmin(points[:, 2]))]
    started = time.perf_counter()
    reference = measures.edge_distance(obj.data, base)
    report["facts"]["coral_numpy_dijkstra_seconds"] = time.perf_counter() - started
    nodes.surface_distance(obj, sources=base, attribute_id="SurfaceDistance")
    started = time.perf_counter()
    distance = nodes.evaluated(obj, "SurfaceDistance")
    report["facts"]["coral_geometry_nodes_seconds"] = time.perf_counter() - started
    report["facts"]["coral_points"] = len(points)
    report["facts"]["coral_gn_vs_dijkstra_max_difference"] = float(np.max(np.abs(distance - reference)))


@step("simulation_zone")
def simulation_zone(out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=2)
    obj = bpy.context.active_object
    tree = nodes.Tree("SpikeSimulation")
    begin = tree.node("GeometryNodeSimulationInput")
    end = tree.node("GeometryNodeSimulationOutput")
    begin.pair_with_output(end)
    end.state_items.new("FLOAT", "Age")
    tree.set(begin.inputs["Geometry"], tree.geometry)
    age = tree.math("ADD", begin.outputs["Age"], begin.outputs["Delta Time"])
    tree.set(end.inputs["Geometry"], begin.outputs["Geometry"])
    tree.set(end.inputs["Age"], age)
    tree.geometry = end.outputs["Geometry"]
    tree.store("_age", end.outputs["Age"])
    tree.attach(obj)
    scene = bpy.context.scene
    scene.render.fps = 30
    ages = {}
    for frame in range(1, 31):
        scene.frame_set(frame)
        if frame in (1, 2, 10, 30):
            ages[frame] = float(nodes.evaluated(obj, "Age").mean())
    report["facts"]["simulation_age_by_frame"] = ages
    export.bake_modifiers(obj)
    report["facts"]["simulation_age_after_bake"] = float(attributes.read(obj.data, "_age").mean())


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default=str(HERE.parent / "build" / "s5"))
    out = Path(parser.parse_args(arguments).out)
    out.mkdir(parents=True, exist_ok=True)
    report["blender"] = bpy.app.version_string
    node_attributes(out)
    coral_timing(out)
    simulation_zone(out)
    text = json.dumps(report, indent=2, default=str)
    (out / "s5_report.json").write_text(text)
    print("==== S5 REPORT ====")
    print(text)


main()
