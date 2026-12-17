"""A closed loop: a torus knot swept from one cyclic curve (phase 2, track 2).

The first model with a closed path, which bones cannot carry: a wave can
travel round it without end, and a twist turns it inside out. ``knot=False``
makes a plain circle, the fixture ``FixtureRing``.
"""

import math

import bpy
import numpy as np

from sonosthesia_rgeo import attributes, curves, export, paths, schema


def centre_line(samples, knot=True, radius=1.0, p=2, q=3):
    """``samples`` points round the loop, not repeating the first."""
    phi = np.arange(samples) * (2.0 * math.pi / samples)
    if not knot:
        return np.stack([radius * np.cos(phi), radius * np.sin(phi), np.zeros(samples)], axis=1)
    # A (p, q) torus knot on a torus of radii 0.8 and 0.4, scaled by radius.
    r = 0.8 + 0.4 * np.cos(q * phi)
    return radius * np.stack([r * np.cos(p * phi), r * np.sin(p * phi), 0.4 * np.sin(q * phi)], axis=1)


def build(path, name="Ring", samples=120, knot=True, radius=1.0, thickness=0.09, around=12):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    chains = [paths.Chain(name="loop", points=centre_line(samples, knot, radius), closed=True)]
    obj = curves.sweep(chains, name, profile=around, radius=thickness)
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
