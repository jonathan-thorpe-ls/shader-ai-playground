"""A branching coral: one closed surface on a tree of bone chains (M2).

The skeleton is a trunk with side branches, and branches on those. A tube
around each is merged into one closed surface by a voxel remesh; the same
skeleton becomes the armature, one chain per branch. Each side branch leaves its parent part way
along, so the importer attaches its path inside the parent's path and the
parent carries on past the junction.
"""

import math

import bmesh
import bpy
import numpy as np

from sonosthesia_rgeo import attributes, export, nodes, paths, schema, shapekeys, shapes


def skeleton(seed=5, branches=4, twigs=True):
    """Chains and a radius per chain point, built from ``seed`` alone."""
    random = np.random.RandomState(seed)
    chains = []
    radii = {}

    def grow(name, start, direction, segments, segment_length, wander, lift):
        points = [np.asarray(start, dtype=np.float64)]
        direction = np.asarray(direction, dtype=np.float64)
        for _ in range(segments):
            direction = direction + random.uniform(-wander, wander, 3) + np.array([0.0, 0.0, lift])
            direction /= np.linalg.norm(direction)
            points.append(points[-1] + direction * segment_length)
        return np.array(points)

    trunk = grow("trunk", (0.0, 0.0, 0.0), (0.0, 0.0, 1.0), 6, 0.36, 0.12, 0.3)
    chains.append(paths.Chain("trunk", trunk))
    radii["trunk"] = np.linspace(0.17, 0.10, len(trunk))

    for index in range(branches):
        # Around the trunk, each a little higher than the last.
        azimuth = index * (2.0 * math.pi / branches) + random.uniform(-0.3, 0.3)
        # One branch per trunk point: where several bones meet, a point of the
        # surface is shared between more path samples than the binding keeps.
        parent_point = 2 + index % 4
        outward = np.array([math.cos(azimuth), math.sin(azimuth), 0.35])
        name = f"branch{index}"
        points = grow(name, trunk[parent_point], outward, 4, 0.34, 0.18, 0.22)
        chains.append(paths.Chain(name, points, parent="trunk", parent_point=parent_point))
        radii[name] = np.linspace(0.085, 0.05, len(points))
        if not twigs:
            continue
        side = np.cross(outward, [0.0, 0.0, 1.0])
        side /= np.linalg.norm(side)
        twig = f"twig{index}"
        sign = 1.0 if index % 2 == 0 else -1.0
        # Away from the trunk as well as sideways, so a twig cannot grow back into it.
        heading = outward * 0.7 + side * sign * 0.8 + np.array([0.0, 0.0, 0.4])
        twig_points = grow(twig, points[2], heading, 3, 0.24, 0.12, 0.15)
        chains.append(paths.Chain(twig, twig_points, parent=name, parent_point=2))
        radii[twig] = np.linspace(0.05, 0.036, len(twig_points))

    # Every chain is held where it starts and frees up towards its own tip. A
    # branch already follows the trunk it grows from, so its response is the
    # motion it adds to that: starting at zero keeps the junction from kinking.
    for chain in chains:
        along = np.concatenate([[0.0], np.cumsum(chain.lengths)])
        t = along / along[-1]
        chain.response = t * t * (3.0 - 2.0 * t)
    return chains, radii


def _surface(name, chains, radii, voxel):
    """One closed surface around the skeleton.

    Each chain becomes a closed tube; the tubes overlap where a branch leaves
    its parent, and a voxel remesh turns the lot into a single skin with
    rounded junctions. (The Skin modifier does this in one step but pinches
    where several branches meet.)
    """
    work = bmesh.new()
    for chain in chains:
        centres, tube_radii = shapes.resample(chain.points, radii[chain.name], 4)
        # The root stands on the ground; every other end is rounded.
        shapes.add_tube(work, centres, tube_radii, around=12, flat_start=chain.parent is None)
    bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
    mesh = bpy.data.meshes.new(name)
    work.to_mesh(mesh)
    work.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    remesh = obj.modifiers.new("Remesh", "REMESH")
    remesh.mode = "VOXEL"
    remesh.voxel_size = voxel
    remesh.adaptivity = 0.0
    smooth = obj.modifiers.new("Smooth", "SMOOTH")
    smooth.factor = 0.5
    smooth.iterations = 3
    obj.modifiers.new("Triangulate", "TRIANGULATE")
    return obj


def build(path, name="Coral", seed=5, branches=4, twigs=True, voxel=0.022, fields=False, bloom=False):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    chains, radii = skeleton(seed, branches, twigs)

    obj = _surface(name, chains, radii, voxel)
    # Everything below is measured on the final surface.
    export.bake_modifiers(obj)
    mesh = obj.data
    mesh.shade_smooth()
    points = attributes.positions(mesh)
    # A tree has no loops. If the surface has a handle, two branches touched
    # and the remesh fused them; they would then be skinned to both.
    euler = len(mesh.vertices) - len(mesh.edges) + len(mesh.polygons)
    if euler != 2:
        raise ValueError(
            f"The surface is not a simple closed skin (Euler characteristic {euler}, expected 2): "
            "branches touch, or a twig is thinner than the voxel size. Change the seed or the voxel size.")

    rig = paths.build_armature(f"{name}Rig", chains)
    bone_length = float(np.mean(np.concatenate([chain.lengths for chain in chains])))
    paths.bind(obj, rig, chains, paths.proximity_weights(points, chains, 0.5 * bone_length))

    where = paths.locate(points, chains)
    starts = np.array(paths.root_distances(chains))
    depth = np.array(paths.depths(chains))
    has_child = np.array([any(other.parent == chain.name for other in chains) for chain in chains])
    from_root = starts[where["chain"]] + where["along"]
    local = where["along"] / where["length"]
    reach = float(from_root.max())

    attributes.write(mesh, schema.blender_name("BranchId"), where["chain"], integer=True)
    attributes.write(mesh, schema.blender_name("GenerationDepth"), depth[where["chain"]], integer=True)
    attributes.write(mesh, schema.blender_name("DistanceFromRoot"), from_root)
    attributes.write(mesh, schema.blender_name("LocalBranchPosition"), local)
    attributes.write(mesh, schema.blender_name("TipWeight"),
                     np.where(has_child[where["chain"]], 0.0, local * local))
    attributes.write(mesh, schema.blender_name("BranchRadius"), where["distance"])
    thickest = float(where["distance"].max())
    attributes.write(mesh, schema.blender_name("Mass"), 0.2 + where["distance"] / thickest)
    t = np.clip(from_root / reach, 0.0, 1.0)
    attributes.write(mesh, schema.blender_name("DeformationWeight"), t * t * (3.0 - 2.0 * t))

    # One region per level of branching, decided per face so borders are clean.
    face_chain = paths.locate(attributes.face_centres(mesh), chains)["chain"]
    attributes.write(mesh, schema.blender_name("RegionId"), depth[face_chain],
                     domain="Primitive", integer=True)

    angle = (np.arctan2(points[:, 1], points[:, 0]) / (2.0 * math.pi)) % 1.0
    attributes.write_uv(mesh, angle, from_root / reach)

    specs = [
        schema.spec("BranchId"),
        schema.spec("GenerationDepth"),
        schema.spec("DistanceFromRoot", range=[0.0, reach]),
        schema.spec("LocalBranchPosition"),
        schema.spec("TipWeight"),
        schema.spec("BranchRadius", range=[0.0, thickest]),
        schema.spec("Mass", range=[0.2, 1.2]),
        schema.spec("DeformationWeight"),
        schema.spec("RegionId"),
    ]
    if fields:
        # Phase 2 (M9b): distance along the surface from the root, and a process that
        # starts at the root and, later, at the top and at the far side.
        nodes.surface_distance(obj, sources="lowest")
        top, side = int(np.argmax(points[:, 2])), int(np.argmax(points[:, 0]))
        nodes.arrival_time(obj, sources={"lowest": 0.0, (top,): 0.5, (side,): 0.8}, speed=1.0)
        specs += [nodes.measured_spec(obj, "SurfaceDistance"), schema.spec("ArrivalTime")]
    if bloom:
        # Phase 2 (M13): the tips open. Keys go on last (spike S7).
        leaf = ~has_child[where["chain"]]
        add_bloom(obj, local, leaf)
    return export.export_model(obj, path, specs, name=name)


BLOOM = 0.09      # metres, along the normal, at a tip


def add_bloom(obj, local, leaf):
    """``Open`` for scene 09 (phase 2, M13): the outer part of every branch
    with no child swells along its normal, most at its tip; the rest of the
    coral does not move."""
    s = np.clip((local - 0.55) / 0.45, 0.0, 1.0)
    s = s * s * (3.0 - 2.0 * s) * leaf
    normals = attributes.normals(obj.data).astype(np.float64)
    shapekeys.add(obj, "Open", normals * (BLOOM * s)[:, None])
