"""Curves as paths: the curve carrier (model importer phase 2, track 2).

A Blender curve is a path already: an ordered run of points with a radius
and a tilt, open or cyclic. This module turns curves into the package's
``paths.Chain`` objects, sweeps a surface along them, and writes the paths
into the file without an armature:

    chains = curves.from_object(curve_obj, samples=32)     # or from_evaluated
    obj = curves.sweep(chains, "Ribbon", profile=12, flatness=0.08)
    ...                                                    # attributes, fields
    export.export_model(obj, path, specs, curve_paths=chains)

**The binding.** ``sweep`` stores two point attributes on the surface,
``_path_id`` (the chain a point belongs to) and ``_path_parameter`` (where
along it, 0 to 1 by sample index: sample ``k`` of ``n`` is ``k / (n - 1)``
on an open chain and ``k / n`` on a closed one). Unity binds a point at
``t × (n - 1)``, or ``t × n`` wrapping, between two samples, and needs no
geometry to do it. A recipe that builds its surface some other way writes
the two attributes itself.

**The carrier** (spike S6, carrier A) is a second mesh in the file, of
loose edges only, one vertex per sample, with point attributes
``_sample_index`` (the sample's place in the path set), ``_path_id`` and
``_response``. Its custom property ``sonosthesia_rgeo_paths`` (glTF mesh
extras) holds the table of paths: name, closed, parent and parent sample.
``export.export_model`` writes it when it is given ``curve_paths``, and the
file then has model profile 2. A file has an armature or a carrier, never
both.
"""

import bmesh
import bpy
import numpy as np

from . import attributes, nodes, paths, schema

CARRIER_KEY = "sonosthesia_rgeo_paths"
_AROUND = "rgeo_around"
SAMPLE_INDEX = "_sample_index"
PATH_ID = "_path_id"
RESPONSE = "_response"


# -- reading curves -----------------------------------------------------------

def _read(obj):
    """The curves of ``obj`` as evaluated: a list of (points, cyclic, radius, tilt)."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    # Keep the geometry set: its curves are freed with it.
    geometry = obj.evaluated_get(depsgraph).evaluated_geometry()
    data = geometry.curves
    if data is None or len(data.curves) == 0:
        raise ValueError(f"'{obj.name}' evaluates to no curves.")
    count = len(data.points)
    positions = np.empty(count * 3, dtype=np.float32)
    data.points.foreach_get("position", positions)
    positions = positions.reshape(-1, 3).astype(np.float64)

    def point_values(name, default):
        if name not in data.attributes:
            return np.full(count, default)
        values = np.empty(count, dtype=np.float32)
        data.attributes[name].data.foreach_get("value", values)
        return values.astype(np.float64)

    radius = point_values("radius", 1.0)
    tilt = point_values("tilt", 0.0)
    cyclic = np.zeros(len(data.curves), dtype=bool)
    if "cyclic" in data.attributes:
        flags = [bool(item.value) for item in data.attributes["cyclic"].data]
        cyclic[:] = flags
    result = []
    for index, curve in enumerate(data.curves):
        span = slice(curve.first_point_index, curve.first_point_index + curve.points_length)
        result.append((positions[span], bool(cyclic[index]), radius[span], tilt[span]))
    return result


def _chains(read, name, response):
    chains = []
    for index, (points, cyclic, radius, tilt) in enumerate(read):
        chain_response = response(index, len(points)) if callable(response) else response
        chains.append(paths.Chain(name=f"{name}.{index:03d}", points=points, response=chain_response,
                                  closed=cyclic, radius=radius, tilt=tilt))
    return chains


def from_object(curve_obj, samples, name=None, response=1.0):
    """Chains from a curve object, each spline resampled to ``samples`` points.

    Points are evenly spaced along each spline (Blender's *Resample Curve*,
    which follows Bezier handles); radius and tilt come with them. A cyclic
    spline gives a closed chain. ``response`` is one number, one per point,
    or a function ``(spline index, point count) -> responses``.
    """
    if samples < 2:
        raise ValueError("A path needs at least two samples.")
    holder = bpy.data.objects.new(f"{curve_obj.name}.samples", bpy.data.meshes.new(f"{curve_obj.name}.samples"))
    bpy.context.scene.collection.objects.link(holder)
    try:
        tree = nodes.Tree(f"rgeo_resample_{curve_obj.name}")
        info = tree.node("GeometryNodeObjectInfo", {"Object": curve_obj}, transform_space="RELATIVE")
        resample = tree.node("GeometryNodeResampleCurve", {"Count": int(samples)})
        tree.set(resample.inputs["Curve"], info.outputs["Geometry"])
        tree.geometry = resample.outputs["Curve"]
        tree.attach(holder)
        read = _read(holder)
    finally:
        group = holder.modifiers[0].node_group if holder.modifiers else None
        mesh = holder.data
        bpy.data.objects.remove(holder)
        bpy.data.meshes.remove(mesh)
        if group is not None:
            bpy.data.node_groups.remove(group)
    return _chains(read, name or curve_obj.name, response)


def from_evaluated(obj, name=None, response=1.0):
    """Chains from the curves ``obj`` evaluates to, typically through a Geometry
    Nodes modifier that grows them; one chain per curve, its points as they are."""
    return _chains(_read(obj), name or obj.name, response)


# -- sweeping a surface ---------------------------------------------------------

def guide(chains, name="Guides"):
    """A curve object with one poly spline per chain: radius and tilt per point."""
    data = bpy.data.curves.new(name, "CURVE")
    data.dimensions = "3D"
    data.twist_mode = "MINIMUM"
    for chain in chains:
        spline = data.splines.new("POLY")
        spline.points.add(len(chain.points) - 1)
        radius = chain.radius if chain.radius is not None else np.ones(len(chain.points))
        tilt = chain.tilt if chain.tilt is not None else np.zeros(len(chain.points))
        for point, position, r, t in zip(spline.points, chain.points, radius, tilt):
            point.co = (*position, 1.0)
            point.radius = float(r)
            point.tilt = float(t)
        spline.use_cyclic_u = chain.closed
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def sweep(chains, name="Swept", profile=8, radius=None, flatness=None, fill_caps=True):
    """A mesh object swept along the chains, with the binding stored on it.

    ``profile`` is the number of points around a tube. ``flatness`` squashes
    the round profile into an ellipse that thin a fraction of its width: a
    band, closed so that it shows from both sides, whose half width is the
    radius. A chain's
    ``radius`` and ``tilt`` apply per point; ``radius`` here applies to the
    chains that have none. Open tubes are capped unless ``fill_caps`` is
    false. The result is triangulated and keeps a Geometry Nodes modifier,
    which the export bakes; the guide curve it reads stays in the scene
    (``<name>.guides``) until then.
    """
    paths.check(chains, curves=True)
    if radius is not None:
        for chain in chains:
            if chain.radius is None:
                chain.radius = np.full(len(chain.points), float(radius))
    curve = guide(chains, f"{name}.guides")
    mesh = bpy.data.meshes.new(name)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)

    tree = nodes.Tree(f"rgeo_sweep_{name}")
    info = tree.node("GeometryNodeObjectInfo", {"Object": curve}, transform_space="RELATIVE")
    # The parameter is by sample index, not by length: it puts every ring
    # exactly on its sample, whatever the spacing.
    spline = tree.node("GeometryNodeSplineParameter")
    length = tree.node("GeometryNodeSplineLength")
    cyclic = tree.node("GeometryNodeInputSplineCyclic")
    divisor = tree.math("ADD", tree.math("SUBTRACT", length.outputs["Point Count"], 1.0), cyclic.outputs["Cyclic"])
    parameter = tree.math("DIVIDE", spline.outputs["Index"], tree.math("MAXIMUM", divisor, 1.0))
    owner = tree.node("GeometryNodeCurveOfPoint")
    grab = tree.node("GeometryNodeCaptureAttribute", domain="POINT")
    grab.capture_items.new("FLOAT", "Parameter")
    grab.capture_items.new("INT", "Path")
    tree.set(grab.inputs["Geometry"], info.outputs["Geometry"])
    tree.set(grab.inputs["Parameter"], parameter)
    tree.set(grab.inputs["Path"], owner.outputs["Curve Index"])
    shape = tree.node("GeometryNodeCurvePrimitiveCircle", {"Resolution": int(profile), "Radius": 1.0}) \
        .outputs["Curve"]
    if flatness is not None:
        squash = tree.node("GeometryNodeTransform", {"Scale": (1.0, float(flatness), 1.0)})
        tree.set(squash.inputs["Geometry"], shape)
        shape = squash.outputs["Geometry"]
    # Where round the profile a point is, for the UV map: 0 to 1 by profile point.
    around = tree.node("GeometryNodeCaptureAttribute", domain="POINT")
    around.capture_items.new("FLOAT", "Around")
    tree.set(around.inputs["Geometry"], shape)
    profile_index = tree.node("GeometryNodeSplineParameter").outputs["Index"]
    profile_count = tree.node("GeometryNodeSplineLength").outputs["Point Count"]
    profile_span = tree.math("ADD", tree.math("SUBTRACT", profile_count, 1.0),
                             tree.node("GeometryNodeInputSplineCyclic").outputs["Cyclic"])
    tree.set(around.inputs["Around"], tree.math("DIVIDE", profile_index, tree.math("MAXIMUM", profile_span, 1.0)))
    shape = around.outputs["Geometry"]
    swept = tree.node("GeometryNodeCurveToMesh", {"Fill Caps": bool(fill_caps)})
    tree.set(swept.inputs["Curve"], grab.outputs["Geometry"])
    tree.set(swept.inputs["Profile Curve"], shape)
    tree.set(swept.inputs["Scale"], tree.node("GeometryNodeInputRadius").outputs["Radius"])
    triangles = tree.node("GeometryNodeTriangulate")
    tree.set(triangles.inputs["Mesh"], swept.outputs["Mesh"])
    tree.geometry = triangles.outputs["Mesh"]
    tree.store(schema.blender_name("PathParameter"), grab.outputs["Parameter"])
    # Round the profile, for the UV map ``bake`` writes. No leading underscore:
    # the exporter leaves it out.
    tree.store(_AROUND, around.outputs["Around"])
    # Stored as a float, as the point ids are: the format's UInt travels as float32.
    tree.store(schema.blender_name("PathId"), grab.outputs["Path"])
    tree.attach(obj)
    return obj


def binding(obj):
    """The evaluated ``(path ids, parameters)`` of a swept object, before or after the bake."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    mesh = evaluated.to_mesh()
    try:
        ids = attributes.read(mesh, schema.blender_name("PathId")).astype(np.int64)
        parameters = attributes.read(mesh, schema.blender_name("PathParameter"))
    finally:
        evaluated.to_mesh_clear()
    return ids, parameters


# -- the carrier ----------------------------------------------------------------

def table(chains):
    """The per-path table written into the carrier's extras."""
    by_name = paths.check(chains, curves=True)
    index = {chain.name: position for position, chain in enumerate(chains)}
    rows = []
    for chain in chains:
        rows.append({
            "name": chain.name,
            "closed": bool(chain.closed),
            "parent": -1 if chain.parent is None else index[chain.parent],
            "parent_sample": -1 if chain.parent is None else int(by_name[chain.name].parent_point),
        })
    return rows


def samples(chains):
    """All samples in path order: positions (S, 3), path ids and responses (S,)."""
    positions = np.concatenate([chain.points for chain in chains])
    path_ids = np.concatenate([np.full(len(chain.points), index) for index, chain in enumerate(chains)])
    responses = np.concatenate([chain.response for chain in chains])
    return positions, path_ids, responses


def write_carrier(chains, name="Paths"):
    """The carrier object: one vertex per sample, loose edges along each path."""
    rows = table(chains)
    positions, path_ids, responses = samples(chains)
    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    verts = [work.verts.new(point.tolist()) for point in positions]
    start = 0
    for chain in chains:
        run = verts[start:start + len(chain.points)]
        for a, b in zip(run[:-1], run[1:]):
            work.edges.new((a, b))
        if chain.closed:
            work.edges.new((run[-1], run[0]))
        start += len(chain.points)
    work.to_mesh(mesh)
    work.free()
    attributes.write(mesh, SAMPLE_INDEX, np.arange(len(positions), dtype=np.float32))
    attributes.write(mesh, PATH_ID, path_ids.astype(np.float32))
    attributes.write(mesh, RESPONSE, responses.astype(np.float32))
    mesh[CARRIER_KEY] = {"paths": rows}
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def along(chains, ids, parameters):
    """Distance along its path from the path's first sample, for each bound point."""
    ids = np.asarray(ids, dtype=np.int64)
    parameters = np.asarray(parameters, dtype=np.float64)
    result = np.zeros(len(ids))
    for index, chain in enumerate(chains):
        mine = ids == index
        heads, tails = chain.segments
        cumulative = np.concatenate([[0.0], np.cumsum(np.linalg.norm(tails - heads, axis=1))])
        span = len(chain.points) - (0 if chain.closed else 1)
        result[mine] = np.interp(parameters[mine] * span, np.arange(len(cumulative)), cumulative)
    return result


def distance_from_root(chains, ids, parameters):
    """Distance along the paths from the root of each point's hierarchy."""
    starts = np.asarray(paths.root_distances(chains, curves=True))
    return starts[np.asarray(ids, dtype=np.int64)] + along(chains, ids, parameters)


def bake(obj):
    """Bake a swept object's modifiers, shade it smooth and give it a UV map (round
    the profile, along the path, with a seam where a closed profile wraps); returns
    its ``(path ids, parameters)``.

    *Curve to Mesh* marks the rim of a cap as a sharp edge, which welded import
    would report as a hard edge; a swept model is shaded smooth throughout. The
    UV map is also what makes the exporter write tangents.
    """
    from . import export
    export.bake_modifiers(obj)
    mesh = obj.data
    if _AROUND in mesh.attributes:
        attributes.write_uv(mesh, attributes.read(mesh, _AROUND),
                            attributes.read(mesh, schema.blender_name("PathParameter")))
        mesh.attributes.remove(mesh.attributes[_AROUND])
    for name in ("sharp_edge", "sharp_face"):
        if name in mesh.attributes:
            mesh.attributes.remove(mesh.attributes[name])
    mesh.shade_smooth()
    return (attributes.read(mesh, schema.blender_name("PathId")),
            attributes.read(mesh, schema.blender_name("PathParameter")))
