"""Profile-conformant export.

``export_model`` is the one way a model leaves Blender: it bakes modifiers,
stamps point ids, writes shape keys as point attributes, runs the preflight,
writes the schema and manifest into the mesh extras, calls the stock glTF exporter with the profile's options,
and reads the file back to prove the welded point mesh can be recovered.
"""

import shutil
import tempfile
from pathlib import Path

import bpy
import numpy as np

from . import EXTRAS_KEY, PROFILE, PROFILE_CURVES, attributes, clips, curves, glb, paths, schema, shapekeys, validate

EXTENSION = ".rglb"

# Settled by spike S1 against exporter 5.2.42 (Blender/spikes).
EXPORT_OPTIONS = dict(
    export_format="GLB",
    use_selection=True,
    export_yup=True,
    export_apply=True,
    export_attributes=True,
    export_extras=True,
    export_tangents=True,
    export_materials="NONE",
    export_vertex_color="NONE",
    export_all_vertex_colors=False,
    export_active_vertex_color_when_no_material=False,
    export_morph=False,
    export_skins=True,
    export_def_bones=True,
    export_rest_position_armature=True,
    export_influence_nb=validate.MAX_INFLUENCES,
    export_all_influences=False,
    export_leaf_bone=False,
    export_hierarchy_flatten_bones=False,
    export_armature_object_remove=False,
    export_animations=True,
    export_animation_mode="ACTIONS",
    export_force_sampling=True,
    export_anim_slide_to_zero=True,
    export_optimize_animation_size=False,
    export_draco_mesh_compression_enable=False,
)


class ExportError(Exception):
    pass


def bake_modifiers(obj):
    """Make every modifier except armatures part of the mesh.

    Point ids are stamped on the final mesh, so nothing may change the
    points between stamping and export.
    """
    pending = [modifier for modifier in obj.modifiers if modifier.type != "ARMATURE"]
    if not pending:
        return
    armatures = [modifier for modifier in obj.modifiers if modifier.type == "ARMATURE"]
    shown = [modifier.show_viewport for modifier in armatures]
    for modifier in armatures:
        modifier.show_viewport = False
    try:
        depsgraph = bpy.context.evaluated_depsgraph_get()
        baked = bpy.data.meshes.new_from_object(
            obj.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
    finally:
        for modifier, state in zip(armatures, shown):
            modifier.show_viewport = state
    old = obj.data
    baked.name = old.name
    obj.data = baked
    for modifier in pending:
        obj.modifiers.remove(modifier)
    if old.users == 0:
        bpy.data.meshes.remove(old)


def export_model(obj, path, attribute_specs=(), name=None, curve_paths=None):
    """Export ``obj`` (and its armature, if any) to ``path``.

    ``attribute_specs`` is a list of ``schema.spec(...)`` dicts naming the
    attributes that belong to the model. ``curve_paths`` is a list of
    ``paths.Chain`` carried as curves (``curves.py``): the surface must hold
    ``_path_id`` and ``_path_parameter``, the model must have no armature,
    and the file is written in profile 2 with the carrier beside the model.
    Shape keys on ``obj`` are written as point attributes (``shapekeys.py``)
    and removed from the mesh; the export, like the bake, changes ``obj``.
    Returns the manifest written into the file. Raises
    ``validate.PreflightError`` or ``ExportError``.
    """
    path = Path(path)
    if path.suffix != EXTENSION:
        raise ExportError(f"Model files use the {EXTENSION} extension, not '{path.suffix}'.")
    mesh_users = obj.data.users
    if mesh_users > 1:
        raise ExportError(f"Mesh '{obj.data.name}' is shared by {mesh_users} objects; make it single-user.")

    # Baking drops shape keys, so they are read first and put back as attributes.
    basis, shape_deltas = shapekeys.capture(obj)
    bake_modifiers(obj)
    mesh = obj.data
    try:
        shape_specs, shape_manifest = shapekeys.attach(obj, basis, shape_deltas)
    except shapekeys.ShapeError as error:
        raise ExportError(str(error)) from error
    armature = obj.find_armature()
    if armature is not None:
        paths.stamp_lengths(armature)
    attributes.write(mesh, schema.blender_name("PointId"),
                     np.arange(len(mesh.vertices), dtype=np.float32))
    specs = [schema.spec("PointId")] + [dict(spec) for spec in attribute_specs] + shape_specs
    if curve_paths is not None:
        curve_paths = list(curve_paths)
        given = {spec["id"] for spec in specs}
        specs += [schema.spec(key) for key in ("PathId", "PathParameter") if key not in given]
    seen = set()
    for spec in specs:
        if spec["id"] in seen:
            raise ExportError(f"Attribute '{spec['id']}' is listed twice.")
        seen.add(spec["id"])

    report = validate.preflight(obj, specs, curve_paths)
    if not report.ok:
        raise validate.PreflightError(report)
    for issue in report.warnings:
        print(f"sonosthesia_rgeo warning: {issue}")

    # Anything else starting with an underscore would be exported without a
    # description, and the importer rejects undescribed attributes.
    described = {schema.blender_name(spec["id"]) for spec in specs}
    stray = [a.name for a in mesh.attributes if a.name.startswith("_") and a.name not in described]
    for attribute_name in stray:
        mesh.attributes.remove(mesh.attributes[attribute_name])

    import io_scene_gltf2
    manifest = dict(report.counts)
    clip_names = clips.clip_names(armature) if armature is not None else []
    if clip_names:
        manifest["clips"] = clip_names
        manifest["clip_probes"] = clips.probes(armature)
    if shape_manifest:
        manifest["shapes"] = shape_manifest
    mesh[EXTRAS_KEY] = {
        "profile": PROFILE if curve_paths is None else PROFILE_CURVES,
        "name": name or obj.name,
        "blender": bpy.app.version_string,
        "exporter": ".".join(str(part) for part in io_scene_gltf2.bl_info["version"]),
        "attributes": {schema.file_name(spec["id"]): spec for spec in specs},
        "manifest": manifest,
    }

    carrier = None if curve_paths is None else curves.write_carrier(curve_paths, f"{obj.name}.paths")
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    obj.select_set(True)
    if armature is not None:
        armature.select_set(True)
    options = dict(EXPORT_OPTIONS)
    if carrier is not None:
        # Loose edges and vertices are written only for the carrier: the
        # preflight has refused them on the model.
        carrier.select_set(True)
        options.update(use_mesh_edges=True, use_mesh_vertices=True)
    bpy.context.view_layer.objects.active = obj

    try:
        with tempfile.TemporaryDirectory() as folder:
            temporary = Path(folder) / "model.glb"
            result = bpy.ops.export_scene.gltf(filepath=str(temporary), **options)
            if "FINISHED" not in result or not temporary.exists():
                raise ExportError(f"The glTF exporter did not finish: {result}.")
            verify(temporary, manifest, specs, curve_paths)
            path.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(temporary, path)
    finally:
        if carrier is not None:
            carrier_mesh = carrier.data
            bpy.data.objects.remove(carrier)
            bpy.data.meshes.remove(carrier_mesh)
    return manifest


def verify(path, manifest, specs, curve_paths=None):
    """Read the written file back and compare it with what Blender holds."""
    document = glb.Glb(path)
    mesh = document.model_mesh(EXTRAS_KEY)
    _verify_carrier(document, curve_paths)
    if len(mesh["primitives"]) != 1:
        raise ExportError(f"The file has {len(mesh['primitives'])} primitives; the profile allows one.")
    primitive = mesh["primitives"][0]
    written = set(primitive["attributes"])
    for spec in specs:
        if schema.file_name(spec["id"]) not in written:
            raise ExportError(f"The exporter did not write {schema.file_name(spec['id'])}.")
    undescribed = sorted(n for n in written if n.startswith("_") and n not in
                         {schema.file_name(spec["id"]) for spec in specs})
    if undescribed:
        raise ExportError(f"The file holds attributes the schema does not describe: {undescribed}.")
    counts = glb.welded_counts(document, primitive)
    for key in ("points", "triangles", "edges"):
        if counts[key] != manifest[key]:
            raise ExportError(
                f"After welding the file has {counts[key]} {key}; Blender has {manifest[key]}.")
    _verify_skin(document, primitive, manifest)
    _verify_clips(document, manifest)
    _verify_shapes(document, primitive, manifest)
    return counts


def _verify_carrier(document, chains):
    """The carrier must come back as one line mesh holding every sample, in Unity's axes."""
    carriers = [mesh for mesh in document.json.get("meshes", []) if curves.CARRIER_KEY in mesh.get("extras", {})]
    if chains is None:
        if carriers:
            raise ExportError("The file has a path carrier, but no curve paths were given.")
        return
    if len(carriers) != 1:
        raise ExportError(f"The file has {len(carriers)} path carriers; a model with curve paths has one.")
    carrier = carriers[0]
    if carrier["extras"][curves.CARRIER_KEY].get("paths") != curves.table(chains):
        raise ExportError("The carrier's table of paths did not come back as written.")
    if len(carrier["primitives"]) != 1 or carrier["primitives"][0].get("mode", 4) != 1:
        raise ExportError("The carrier must be one primitive of lines.")
    primitive = carrier["primitives"][0]
    names = {name: name.upper() for name in (curves.SAMPLE_INDEX, curves.PATH_ID, curves.RESPONSE)}
    for name in names.values():
        if name not in primitive["attributes"]:
            raise ExportError(f"The exporter did not write the carrier's {name}.")
    order = document.accessor(primitive["attributes"][names[curves.SAMPLE_INDEX]]).ravel().astype(np.int64)
    positions, path_ids, responses = curves.samples(chains)
    if sorted(order.tolist()) != list(range(len(positions))):
        raise ExportError(f"The carrier holds {len(order)} samples, not each of the {len(positions)} once.")
    written = document.accessor(primitive["attributes"]["POSITION"])
    expected = positions[order]
    expected = np.stack([expected[:, 0], expected[:, 2], -expected[:, 1]], axis=1)
    if not np.allclose(written, expected, atol=1e-5):
        raise ExportError("The carrier's sample positions did not come back.")
    if not np.array_equal(document.accessor(primitive["attributes"][names[curves.PATH_ID]]).ravel(), path_ids[order]):
        raise ExportError("The carrier's path ids did not come back.")
    if not np.allclose(document.accessor(primitive["attributes"][names[curves.RESPONSE]]).ravel(),
                       responses[order], atol=1e-6):
        raise ExportError("The carrier's responses did not come back.")


def _verify_shapes(document, primitive, manifest):
    """Each shape must come back as one delta per point, moving the points the manifest says."""
    shapes = manifest.get("shapes", [])
    written = sorted(n for n in primitive["attributes"] if n.startswith(schema.SHAPES["file_prefix"]))
    expected = sorted(schema.file_name(schema.shape_id(shape["name"])) for shape in shapes)
    if written != expected:
        raise ExportError(f"The file has the shape attributes {written}; the model has {expected}.")
    if not shapes:
        return
    ids = document.accessor(primitive["attributes"][schema.file_name("PointId")]).ravel().astype(np.int64)
    points, first = np.unique(ids, return_index=True)
    for shape in shapes:
        values = document.accessor(primitive["attributes"][schema.file_name(schema.shape_id(shape["name"]))])
        if not np.allclose(values, values[first][np.searchsorted(points, ids)], atol=1e-6):
            raise ExportError(f"Shape '{shape['name']}' gives one point two different deltas.")
        back = shapekeys.summary(shape["name"], values[first])
        if back["moving"] != shape["moving"] or abs(back["largest"] - shape["largest"]) > 1e-6:
            raise ExportError(f"Shape '{shape['name']}' came back as {back}; Blender has {shape}.")


def _verify_skin(document, primitive, manifest):
    """A skinned model must come back with its deform bones, and nothing else, as joints."""
    expected = manifest.get("joints", 0)
    skins = document.json.get("skins", [])
    if expected == 0:
        if skins:
            raise ExportError("The file has a skin, but the model has no armature.")
        return
    if len(skins) != 1:
        raise ExportError(f"The file has {len(skins)} skins; a skinned model has one.")
    joints = skins[0]["joints"]
    if len(joints) != expected:
        raise ExportError(f"The file has {len(joints)} joints; the armature has {expected} deforming bones.")
    for name in ("JOINTS_0", "WEIGHTS_0"):
        if name not in primitive["attributes"]:
            raise ExportError(f"The exporter did not write {name}.")
    if "JOINTS_1" in primitive["attributes"]:
        raise ExportError("The exporter wrote more than four joints per vertex.")
    for joint in joints:
        node = document.json["nodes"][joint]
        if paths.LENGTH not in node.get("extras", {}):
            raise ExportError(f"Joint '{node.get('name')}' came back without its {paths.LENGTH} property.")


def _verify_clips(document, manifest):
    """Every clip must come back as one animation that moves joints and nothing else."""
    expected = manifest.get("clips", [])
    animations = document.json.get("animations", [])
    written = [animation.get("name") for animation in animations]
    if sorted(written) != sorted(expected):
        raise ExportError(f"The file has the animations {sorted(written)}; the armature has the clips {sorted(expected)}.")
    if not animations:
        return
    joints = set(document.json["skins"][0]["joints"])
    for animation in animations:
        for channel in animation["channels"]:
            target = channel["target"]
            if target.get("node") not in joints:
                raise ExportError(f"Clip '{animation['name']}' animates something that is not a deforming bone.")
            interpolation = animation["samplers"][channel["sampler"]].get("interpolation", "LINEAR")
            if interpolation not in ("LINEAR", "STEP"):
                raise ExportError(
                    f"Clip '{animation['name']}' was written with {interpolation} keys; the profile needs sampled keys.")
