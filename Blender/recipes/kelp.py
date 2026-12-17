"""A kelp bed: strands grown by a Geometry Nodes group, each its own path
(phase 2, track 2).

The paths are authored by nodes: a grid of roots, jittered, each grows a
line of random height that a noise field bends. ``curves.from_evaluated``
reads the curves the group produces; nothing in the recipe places a strand.
Every strand's root sample has response 0, so it stays where it grew.
"""

import bpy
import numpy as np

from sonosthesia_rgeo import attributes, curves, export, nodes, schema


def _enabled(node, name):
    """The input of that name that the node's current data type shows."""
    return next(socket for socket in node.inputs if socket.name == name and socket.enabled)


def grower(name="KelpGrower", columns=20, rows=10, size=(4.0, 2.0), height=(0.7, 1.4), samples=8,
           sway=0.35, seed=3):
    """A mesh object whose Geometry Nodes modifier evaluates to the strands, as curves."""
    holder = bpy.data.objects.new(name, bpy.data.meshes.new(name))
    bpy.context.scene.collection.objects.link(holder)
    tree = nodes.Tree(f"rgeo_{name}")
    grid = tree.node("GeometryNodeMeshGrid", {"Size X": size[0], "Size Y": size[1],
                                              "Vertices X": columns, "Vertices Y": rows})
    # Jitter each root within its cell.
    jitter = tree.node("FunctionNodeRandomValue", data_type="FLOAT_VECTOR")
    cell = (size[0] / columns, size[1] / rows)
    tree.set(_enabled(jitter, "Min"), (-0.4 * cell[0], -0.4 * cell[1], 0.0))
    tree.set(_enabled(jitter, "Max"), (0.4 * cell[0], 0.4 * cell[1], 0.0))
    tree.set(_enabled(jitter, "Seed"), seed)
    moved = tree.node("GeometryNodeSetPosition")
    tree.set(moved.inputs["Geometry"], grid.outputs["Mesh"])
    tree.set(moved.inputs["Offset"], jitter.outputs["Value"])
    # A line per root, of random height.
    line = tree.node("GeometryNodeCurvePrimitiveLine", {"Start": (0.0, 0.0, 0.0), "End": (0.0, 0.0, 1.0)})
    tall = tree.node("FunctionNodeRandomValue", data_type="FLOAT")
    tree.set(_enabled(tall, "Min"), height[0])
    tree.set(_enabled(tall, "Max"), height[1])
    tree.set(_enabled(tall, "Seed"), seed + 1)
    scale = tree.node("ShaderNodeCombineXYZ", {"X": 1.0, "Y": 1.0})
    tree.set(scale.inputs["Z"], tall.outputs["Value"])
    placed = tree.node("GeometryNodeInstanceOnPoints")
    tree.set(placed.inputs["Points"], moved.outputs["Geometry"])
    tree.set(placed.inputs["Instance"], line.outputs["Curve"])
    tree.set(placed.inputs["Scale"], scale.outputs["Vector"])
    real = tree.node("GeometryNodeRealizeInstances")
    tree.set(real.inputs["Geometry"], placed.outputs["Instances"])
    resample = tree.node("GeometryNodeResampleCurve", {"Count": samples})
    tree.set(resample.inputs["Curve"], real.outputs["Geometry"])
    # Bend: a noise field, growing from nothing at the root.
    noise = tree.node("ShaderNodeTexNoise", {"Scale": 0.8, "Detail": 1.0})
    tree.set(noise.inputs["Vector"], tree.position())
    centred = tree.vector("SUBTRACT", noise.outputs["Color"], (0.5, 0.5, 0.5))
    flat = tree.vector("MULTIPLY", centred, (1.0, 1.0, 0.0))
    factor = tree.node("GeometryNodeSplineParameter").outputs["Factor"]
    offset = tree.vector("SCALE", flat, scale=tree.math("MULTIPLY", tree.math("POWER", factor, 1.5), 2.0 * sway))
    bent = tree.node("GeometryNodeSetPosition")
    tree.set(bent.inputs["Geometry"], resample.outputs["Curve"])
    tree.set(bent.inputs["Offset"], offset)
    tree.geometry = bent.outputs["Geometry"]
    tree.attach(holder)
    return holder


def build(path, name="Kelp", columns=20, rows=10, samples=8, around=6, base_radius=0.035, tip_radius=0.012,
          seed=3):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    holder = grower(columns=columns, rows=rows, samples=samples, seed=seed)
    chains = curves.from_evaluated(holder, name="strand",
                                   response=lambda index, count: np.linspace(0.0, 1.0, count))
    for chain in chains:
        t = np.linspace(0.0, 1.0, len(chain.points))
        chain.radius = base_radius + (tip_radius - base_radius) * t
    obj = curves.sweep(chains, name, profile=around)
    ids, parameters = curves.bake(obj)
    mesh = obj.data
    attributes.write(mesh, schema.blender_name("LocalBranchPosition"), parameters)
    attributes.write(mesh, schema.blender_name("TipWeight"), parameters ** 3)
    distance = curves.along(chains, ids, parameters)
    attributes.write(mesh, schema.blender_name("DistanceFromRoot"), distance)
    specs = [
        schema.spec("LocalBranchPosition"),
        schema.spec("TipWeight"),
        schema.spec("DistanceFromRoot", range=[0.0, float(distance.max())]),
    ]
    return export.export_model(obj, path, specs, name=name, curve_paths=chains)
