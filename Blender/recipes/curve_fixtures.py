"""Small curve-carried models for the importer's tests (phase 2, track 2).

``tube`` is the straight tube of phase 1's parity test (``FixtureTube``),
built a third way: same length, radius, samples and points around, along
Blender -X (Unity +X), where the procedural line tube lies. ``branch`` is a
parent and two children attached at samples of it, each its own tube.
"""

import bpy
import numpy as np

from sonosthesia_rgeo import attributes, curves, export, paths, schema


def _finish(obj, chains, path, name):
    ids, parameters = curves.bake(obj)
    mesh = obj.data
    distance = curves.distance_from_root(chains, ids, parameters)
    attributes.write(mesh, schema.blender_name("DistanceFromRoot"), distance)
    specs = [schema.spec("DistanceFromRoot", range=[0.0, float(distance.max())])]
    return export.export_model(obj, path, specs, name=name, curve_paths=chains)


def tube(path, name="FixtureCurveTube", length=4.0, samples=17, around=12, radius=0.3):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    t = np.linspace(0.0, 1.0, samples)
    centres = np.stack([(0.5 - t) * length, np.zeros(samples), np.zeros(samples)], axis=1)
    chains = [paths.Chain(name="spine", points=centres)]
    obj = curves.sweep(chains, name, profile=around, radius=radius, fill_caps=False)
    return _finish(obj, chains, path, name)


def branch(path, name="FixtureCurveBranch", around=8):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    trunk = np.stack([np.zeros(9), np.zeros(9), np.linspace(0.0, 2.0, 9)], axis=1)
    chains = [paths.Chain(name="trunk", points=trunk, response=np.linspace(0.0, 1.0, 9), radius=0.12)]
    for name_, sample, direction in (("left", 4, (-1.0, 0.0, 1.0)), ("right", 6, (1.0, 0.3, 0.8))):
        direction = np.asarray(direction) / np.linalg.norm(direction)
        points = trunk[sample] + np.linspace(0.0, 0.8, 5)[:, None] * direction[None, :]
        chains.append(paths.Chain(name=name_, points=points, parent="trunk", parent_point=sample, radius=0.06))
    obj = curves.sweep(chains, name, profile=around)
    return _finish(obj, chains, path, name)
