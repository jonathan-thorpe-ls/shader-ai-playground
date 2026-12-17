"""A thin band drawn as a Bezier curve with hand-set tilt (phase 2, track 2).

The path comes from a curve a person could have drawn: control points and
handles, resampled evenly. The tilt turns the band about the curve and
shapes the mesh in Blender only; Unity reproduces the rest shape from the
binding, so the tilt needs no carrier.
"""

import bpy
import numpy as np

from sonosthesia_rgeo import attributes, curves, export, schema

# (position, tilt in radians) of each control point.
CONTROLS = (
    ((0.0, 0.0, 0.0), 0.0),
    ((0.5, 0.3, 0.6), 0.6),
    ((0.0, 0.7, 1.2), 1.6),
    ((-0.5, 0.3, 1.8), 2.4),
    ((0.0, 0.0, 2.4), 3.14159),
)


def drawn_curve(name="RibbonCurve", controls=CONTROLS):
    data = bpy.data.curves.new(name, "CURVE")
    data.dimensions = "3D"
    data.twist_mode = "MINIMUM"
    spline = data.splines.new("BEZIER")
    spline.bezier_points.add(len(controls) - 1)
    for point, (position, tilt) in zip(spline.bezier_points, controls):
        point.co = position
        point.handle_left_type = point.handle_right_type = "AUTO"
        point.tilt = tilt
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def build(path, name="Ribbon", samples=48, width=0.24, around=12, flatness=0.08):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    drawn = drawn_curve()
    # The base is held, the end free.
    chains = curves.from_object(drawn, samples, name="band",
                                response=lambda index, count: np.linspace(0.0, 1.0, count) ** 0.5)
    for chain in chains:
        chain.radius = np.full(len(chain.points), 0.5 * width)
    obj = curves.sweep(chains, name, profile=around, flatness=flatness)
    ids, parameters = curves.bake(obj)
    mesh = obj.data
    attributes.write(mesh, schema.blender_name("LocalBranchPosition"), parameters)
    distance = curves.along(chains, ids, parameters)
    attributes.write(mesh, schema.blender_name("DistanceFromRoot"), distance)
    specs = [
        schema.spec("LocalBranchPosition"),
        schema.spec("DistanceFromRoot", range=[0.0, float(distance.max())]),
    ]
    return export.export_model(obj, path, specs, name=name, curve_paths=chains)
