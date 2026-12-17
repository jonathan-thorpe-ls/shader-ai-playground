"""Preflight: the framework's acceptance rules, applied before export.

The Unity side rejects non-manifold edges, degenerate triangles and
unreferenced points on the GPU, where the failure is hard to act on. These
checks report the same problems in Blender, with element indices that can
be selected (``select_issue``).
"""

from dataclasses import dataclass, field

import numpy as np

from . import attributes, paths, schema

MAX_INFLUENCES = 4            # joints per vertex in the file
MAX_POINTS = 1 << 24          # ids travel as float32
HIGH_VALENCE = 48             # the topology builder sorts neighbours per point
_EPSILON = 1e-6


@dataclass
class Issue:
    code: str
    message: str
    domain: str = ""          # "POINT", "EDGE" or "FACE" when elements are given
    elements: list = field(default_factory=list)

    def __str__(self):
        text = f"[{self.code}] {self.message}"
        if self.elements:
            shown = ", ".join(str(index) for index in self.elements[:8])
            more = "" if len(self.elements) <= 8 else f", ... ({len(self.elements)} in all)"
            text += f" {self.domain.lower()} {shown}{more}"
        return text


@dataclass
class Report:
    errors: list = field(default_factory=list)
    warnings: list = field(default_factory=list)
    counts: dict = field(default_factory=dict)

    @property
    def ok(self):
        return not self.errors

    def __str__(self):
        lines = [f"error: {issue}" for issue in self.errors]
        lines += [f"warning: {issue}" for issue in self.warnings]
        return "\n".join(lines) if lines else "preflight passed"


class PreflightError(Exception):
    def __init__(self, report):
        super().__init__(str(report))
        self.report = report


def preflight(obj, specs=(), curve_paths=None):
    """Check ``obj`` and the attributes described by ``specs`` (schema.spec dicts).

    ``curve_paths`` are the chains a profile 2 file carries as curves
    (``curves.py``); the surface's binding to them is checked too.
    """
    report = Report()
    error = lambda *args, **kwargs: report.errors.append(Issue(*args, **kwargs))
    warning = lambda *args, **kwargs: report.warnings.append(Issue(*args, **kwargs))

    if obj.type != "MESH":
        error("not_mesh", f"'{obj.name}' is a {obj.type}, not a mesh.")
        return report
    mesh = obj.data
    point_count = len(mesh.vertices)
    face_count = len(mesh.polygons)
    if point_count == 0 or face_count == 0:
        error("empty", "The mesh has no faces.")
        return report
    if point_count >= MAX_POINTS:
        error("too_many_points", f"{point_count} points; the format holds fewer than {MAX_POINTS}.")

    if not np.allclose(np.array(obj.matrix_world), np.eye(4), atol=1e-5):
        error("transform", "The object's world transform is not identity. Apply location, rotation and scale, "
                           "and keep its armature at the origin.")

    loop_totals = np.empty(face_count, dtype=np.int32)
    mesh.polygons.foreach_get("loop_total", loop_totals)
    not_triangles = np.nonzero(loop_totals != 3)[0]
    if len(not_triangles):
        error("not_triangulated", "Faces with other than three corners:", "FACE", not_triangles.tolist())
        return report

    points = attributes.positions(mesh)
    if not np.all(np.isfinite(points)):
        bad = np.nonzero(~np.all(np.isfinite(points), axis=1))[0]
        error("not_finite", "Points with non-finite coordinates:", "POINT", bad.tolist())
        return report

    triangles = attributes.triangles(mesh)
    used = np.zeros(point_count, dtype=bool)
    used[triangles.ravel()] = True
    loose_points = np.nonzero(~used)[0]
    if len(loose_points):
        error("loose_points", "Points that belong to no face:", "POINT", loose_points.tolist())

    edge_count = len(mesh.edges)
    loop_edges = np.empty(len(mesh.loops), dtype=np.int32)
    mesh.loops.foreach_get("edge_index", loop_edges)
    faces_per_edge = np.bincount(loop_edges, minlength=edge_count)
    loose_edges = np.nonzero(faces_per_edge == 0)[0]
    if len(loose_edges):
        error("loose_edges", "Edges that belong to no face:", "EDGE", loose_edges.tolist())
    non_manifold = np.nonzero(faces_per_edge > 2)[0]
    if len(non_manifold):
        error("non_manifold", "Edges shared by more than two faces:", "EDGE", non_manifold.tolist())
    boundary = int(np.count_nonzero(faces_per_edge == 1))

    # Each interior edge must be walked once in each direction, or the
    # surface is not consistently oriented.
    start = triangles.ravel()
    end = np.roll(triangles, -1, axis=1).ravel()
    forward = np.bincount(loop_edges, weights=(start < end).astype(np.float64), minlength=edge_count)
    flipped = np.nonzero((faces_per_edge == 2) & (forward != 1))[0]
    if len(flipped):
        error("inconsistent_normals", "Edges whose two faces disagree on orientation (recalculate normals):",
              "EDGE", flipped.tolist())

    a, b, c = points[triangles[:, 0]], points[triangles[:, 1]], points[triangles[:, 2]]
    areas = 0.5 * np.linalg.norm(np.cross(b - a, c - a), axis=1)
    zero_area = np.nonzero(areas <= 1e-10)[0]
    if len(zero_area):
        error("zero_area", "Faces with no area:", "FACE", zero_area.tolist())

    ordered = np.sort(triangles, axis=1)
    _, first, counts = np.unique(ordered, axis=0, return_index=True, return_counts=True)
    if np.any(counts > 1):
        duplicated = np.nonzero(np.isin(np.arange(face_count), first[counts > 1]))[0]
        error("duplicate_faces", "Faces that have a duplicate on the same three points:", "FACE", duplicated.tolist())

    valence = np.bincount(triangles.ravel(), minlength=point_count)
    high = np.nonzero(valence > HIGH_VALENCE)[0]
    if len(high):
        warning("high_valence", f"Points with more than {HIGH_VALENCE} faces (slow topology build):",
                "POINT", high.tolist())

    region_count = 1
    region_ids = None
    region_attributes = []
    for spec in specs:
        name = schema.blender_name(spec["id"])
        attribute = mesh.attributes.get(name)
        # A region attribute is a face attribute that is constant over each region.
        expected_domain = {"Vertex": "POINT", "Primitive": "FACE", "Region": "FACE"}[spec["domain"]]
        if attribute is None:
            error("attribute_missing", f"Attribute '{name}' ({spec['id']}) is not on the mesh.")
            continue
        if attribute.domain != expected_domain:
            error("attribute_domain", f"Attribute '{name}' is on {attribute.domain}, expected {expected_domain}.")
            continue
        values = attributes.read(mesh, name)
        width = 1 if values.ndim == 1 else values.shape[1]
        if width != schema.FORMATS[spec["format"]]:
            error("attribute_format", f"Attribute '{name}' has {width} components; {spec['format']} was declared.")
            continue
        finite = np.isfinite(values) if values.ndim == 1 else np.all(np.isfinite(values), axis=1)
        if not np.all(finite):
            error("attribute_not_finite", f"Attribute '{name}' has non-finite values at",
                  expected_domain, np.nonzero(~finite)[0].tolist())
            continue
        if spec["format"] == "UInt":
            integral = (values >= 0) & (values == np.floor(values)) & (values < MAX_POINTS)
            if not np.all(integral):
                error("attribute_not_integer", f"Attribute '{name}' must hold whole numbers from 0 at",
                      expected_domain, np.nonzero(~integral)[0].tolist())
                continue
        if "range" in spec:
            low, high_limit = spec["range"]
            inside = (values >= low - _EPSILON) & (values <= high_limit + _EPSILON)
            if values.ndim == 2:
                inside = np.all(inside, axis=1)
            if not np.all(inside):
                error("attribute_range", f"Attribute '{name}' leaves its range [{low}, {high_limit}] at",
                      expected_domain, np.nonzero(~inside)[0].tolist())
        if spec.get("kind") == "direction":
            lengths = np.linalg.norm(values, axis=1)
            off = np.nonzero(np.abs(lengths - 1.0) > 1e-3)[0]
            if len(off):
                warning("direction_not_unit", f"Attribute '{name}' has directions that are not unit length at",
                        expected_domain, off.tolist())
        if spec.get("role") == "region_id":
            region_count = int(values.max()) + 1
            region_ids = values.astype(np.int64)
            unused = np.nonzero(np.bincount(region_ids, minlength=region_count) == 0)[0]
            if len(unused):
                error("region_unused", f"Region ids without faces (number regions from 0 without gaps): {unused.tolist()}.")
        if spec["domain"] == "Region":
            region_attributes.append((name, values))

    for name, values in region_attributes:
        if region_ids is None:
            error("region_attribute_without_regions",
                  f"Attribute '{name}' is per region, but the model declares no RegionId attribute.")
            continue
        # Every face must hold the value of the first face of its region.
        first = np.full(region_count, -1, dtype=np.int64)
        first[region_ids[::-1]] = np.arange(face_count)[::-1]
        difference = np.abs(values - values[first[region_ids]])
        varies = difference > _EPSILON if values.ndim == 1 else np.any(difference > _EPSILON, axis=1)
        if np.any(varies):
            error("region_attribute_varies", f"Attribute '{name}' is per region but differs inside a region at",
                  "FACE", np.nonzero(varies)[0].tolist())

    report.counts = {
        "points": point_count,
        "triangles": face_count,
        "edges": edge_count,
        "regions": region_count,
        "closed": boundary == 0,
    }
    rig = obj.find_armature()
    if rig is not None:
        report.counts["joints"] = _preflight_rig(obj, rig, error, warning)
    if curve_paths is not None:
        if rig is not None:
            error("carrier_and_armature", "The model has an armature and curve paths; a file carries one or the other.")
        _preflight_curves(mesh, list(curve_paths), report, error, warning)
    return report


def _preflight_curves(mesh, chains, report, error, warning):
    """The rules of curve-carried paths: valid chains, and every point bound to one."""
    try:
        paths.check(chains, curves=True)
    except ValueError as problem:
        error("paths", str(problem))
        return
    report.counts["paths"] = len(chains)
    report.counts["samples"] = int(sum(len(chain.points) for chain in chains))
    name = schema.blender_name("PathId")
    if mesh.attributes.get(name) is None:
        return   # reported as a missing attribute
    ids = attributes.read(mesh, name)
    unknown = np.nonzero((ids < 0) | (ids >= len(chains)) | (ids != np.floor(ids)))[0]
    if len(unknown):
        error("path_id_unknown", f"Points bound to a path that does not exist (0 to {len(chains) - 1}):",
              "POINT", unknown.tolist())
        return
    unused = sorted(set(range(len(chains))) - set(ids.astype(np.int64).tolist()))
    if unused:
        warning("path_unused", f"Paths no point is bound to: {[chains[index].name for index in unused]}.")


def _preflight_rig(obj, rig, error, warning):
    """The rules a skinned model must meet. Returns the number of deform bones."""
    if not np.allclose(np.array(rig.matrix_world), np.eye(4), atol=1e-5):
        error("armature_transform", f"Armature '{rig.name}' is not at the origin with identity rotation and scale.")
    modifiers = [modifier for modifier in obj.modifiers if modifier.type == "ARMATURE"]
    if len(modifiers) != 1 or modifiers[0].object != rig:
        error("armature_modifier", "The mesh needs exactly one Armature modifier, pointing at its armature.")

    deform = [bone for bone in rig.data.bones if bone.use_deform]
    if not deform:
        error("no_deform_bones", f"Armature '{rig.name}' has no deforming bone.")
        return 0
    for bone in deform:
        if bone.length < paths.MINIMUM_BONE_LENGTH:
            error("bone_too_short", f"Bone '{bone.name}' has no length.")
        if bone.parent is not None and not bone.parent.use_deform:
            # The exporter leaves non-deforming bones out, which would silently
            # re-parent this bone and change where its path attaches.
            error("bone_parent_not_deform",
                  f"Bone '{bone.name}' deforms but its parent '{bone.parent.name}' does not.")
        chain = bone.get(paths.CHAIN)
        if chain is not None:
            same = [child.name for child in bone.children if child.use_deform and child.get(paths.CHAIN) == chain]
            if len(same) > 1:
                error("chain_fork", f"Chain '{chain}' forks after bone '{bone.name}': {', '.join(same)}. "
                                    "A chain is one line; give each branch its own chain name.")
        for key in (paths.RESPONSE, paths.HEAD_RESPONSE):
            value = bone.get(key)
            if value is not None and not 0.0 <= float(value) <= 1.0:
                error("bone_response", f"Bone '{bone.name}': {key} is {value}; it must lie in [0, 1].")

    names = {bone.name for bone in deform}
    deform_groups = {group.index for group in obj.vertex_groups if group.name in names}
    unweighted = []
    crowded = []
    for vertex in obj.data.vertices:
        influences = sum(1 for element in vertex.groups if element.group in deform_groups and element.weight > 0.0)
        if influences == 0:
            unweighted.append(vertex.index)
        elif influences > MAX_INFLUENCES:
            crowded.append(vertex.index)
    if unweighted:
        error("unweighted_points", "Points with no weight on any deforming bone:", "POINT", unweighted)
    if crowded:
        warning("too_many_influences",
                f"Points weighted to more than {MAX_INFLUENCES} bones (the smallest weights are dropped):",
                "POINT", crowded)
    return len(deform)


def select_issue(obj, issue):
    """Select an issue's elements in Edit Mode, so they can be seen and fixed."""
    import bmesh
    import bpy

    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode="EDIT")
    mesh = bmesh.from_edit_mesh(obj.data)
    for sequence in (mesh.verts, mesh.edges, mesh.faces):
        sequence.ensure_lookup_table()
        for element in sequence:
            element.select = False
    sequence = {"POINT": mesh.verts, "EDGE": mesh.edges, "FACE": mesh.faces}[issue.domain]
    for index in issue.elements:
        sequence[index].select = True
    mesh.select_flush_mode()
    bmesh.update_edit_mesh(obj.data)
