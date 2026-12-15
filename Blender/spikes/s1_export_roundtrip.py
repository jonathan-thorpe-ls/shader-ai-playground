"""Spike S1: what does the stock glTF exporter actually write?

Builds a small annotated, rigged, animated tentacle, exports it with the
exporter bundled in the running Blender, then reads the GLB back with a
plain-Python parser and prints a report of facts the model importer design
depends on (Docs/ModelImporter/Design.md, sections 4, 5 and 17.2; the results
are in Docs/ModelImporter/Done/Phase1-Foundation.md, entry S1).

Run headless:

    blender --background --factory-startup --python s1_export_roundtrip.py -- --out <dir>

The report is printed and written to <dir>/s1_report.json.
"""

import argparse
import json
import math
import struct
import sys
import traceback
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Quaternion

RINGS = 13          # rings of vertices along the tentacle
SIDES = 8           # vertices per ring
HEIGHT = 4.0
RADIUS = 0.35
BONES = 4

report = {"steps": {}, "facts": {}}


def step(name):
    """Decorator: run a build step, record success or the exception."""
    def wrap(fn):
        def run(*args, **kwargs):
            try:
                value = fn(*args, **kwargs)
                report["steps"][name] = "ok"
                return value
            except Exception as error:  # a spike reports, it does not stop
                report["steps"][name] = f"FAILED: {error!r}"
                traceback.print_exc()
                return None
        return run
    return wrap


# --------------------------------------------------------------------------
# Build
# --------------------------------------------------------------------------

@step("mesh")
def build_mesh():
    verts = []
    for ring in range(RINGS):
        z = HEIGHT * ring / (RINGS - 1)
        radius = RADIUS * (1.0 - 0.6 * ring / (RINGS - 1))
        for side in range(SIDES):
            angle = 2.0 * math.pi * side / SIDES
            verts.append((radius * math.cos(angle), radius * math.sin(angle), z))
    bottom = len(verts)
    verts.append((0.0, 0.0, -0.1))
    top = len(verts)
    verts.append((0.0, 0.0, HEIGHT + 0.1))

    faces = []
    for ring in range(RINGS - 1):
        for side in range(SIDES):
            a = ring * SIDES + side
            b = ring * SIDES + (side + 1) % SIDES
            faces.append((a, b, b + SIDES, a + SIDES))
    last = (RINGS - 1) * SIDES
    for side in range(SIDES):
        faces.append((bottom, (side + 1) % SIDES, side))
        faces.append((top, last + side, last + (side + 1) % SIDES))

    mesh = bpy.data.meshes.new("Tentacle")
    mesh.from_pydata(verts, [], faces)

    # Triangulate in Blender so the file's triangles are ours, not the
    # exporter's.
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.to_mesh(mesh)
    bm.free()
    mesh.shade_smooth()

    obj = bpy.data.objects.new("Tentacle", mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


@step("uv with a seam")
def add_uv(obj):
    mesh = obj.data
    layer = mesh.uv_layers.new(name="UVMap")
    positions = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
    mesh.vertices.foreach_get("co", positions)
    positions = positions.reshape(-1, 3)
    uvs = np.empty((len(mesh.loops), 2), dtype=np.float32)
    for polygon in mesh.polygons:
        loop_indices = list(polygon.loop_indices)
        us = []
        for loop_index in loop_indices:
            p = positions[mesh.loops[loop_index].vertex_index]
            us.append((math.atan2(p[1], p[0]) / (2.0 * math.pi)) % 1.0)
        # Faces that cross the wrap get u > 1 on one side: a real UV seam.
        if max(us) - min(us) > 0.5:
            us = [u + 1.0 if u < 0.5 else u for u in us]
        for loop_index, u in zip(loop_indices, us):
            p = positions[mesh.loops[loop_index].vertex_index]
            uvs[loop_index] = (u, p[2] / HEIGHT)
    layer.data.foreach_set("uv", uvs.ravel())


@step("attributes")
def add_attributes(obj):
    mesh = obj.data
    count = len(mesh.vertices)
    positions = np.empty(count * 3, dtype=np.float32)
    mesh.vertices.foreach_get("co", positions)
    positions = positions.reshape(-1, 3)
    height = np.clip(positions[:, 2] / HEIGHT, 0.0, 1.0)

    def point(name, kind, values, field="value"):
        attribute = mesh.attributes.new(name, kind, 'POINT')
        attribute.data.foreach_set(field, np.asarray(values).ravel())

    point("_point_id", 'FLOAT', np.arange(count, dtype=np.float32))
    point("_stiffness", 'FLOAT', (1.0 - height).astype(np.float32))
    point("_int_count", 'INT', np.arange(count, dtype=np.int32) * 3)
    point("_bool_tip", 'BOOLEAN', height > 0.9)
    # A direction in Blender space: +Z (up the tentacle) with a little +Y.
    flow = np.tile(np.array([0.0, 0.25, 1.0], dtype=np.float32), (count, 1))
    point("_flow", 'FLOAT_VECTOR', flow, field="vector")
    tint = np.stack([height, 1.0 - height, np.full(count, 0.5), np.ones(count)], axis=1)
    point("_tint", 'FLOAT_COLOR', tint.astype(np.float32), field="color")
    point("_bands", 'QUATERNION', np.tile(np.array([0.1, 0.2, 0.3, 0.4], dtype=np.float32), (count, 1)))
    point("_uv2", 'FLOAT2', np.stack([height, height * 2.0], axis=1).astype(np.float32), field="vector")
    # A name without the underscore must not be exported.
    point("no_prefix", 'FLOAT', height.astype(np.float32))

    # Face domain: one region per band of rings.
    centres = np.empty(len(mesh.polygons) * 3, dtype=np.float32)
    mesh.polygons.foreach_get("center", centres)
    regions = np.minimum((centres.reshape(-1, 3)[:, 2] / HEIGHT * 3.0).astype(np.int32), 2)
    regions = np.maximum(regions, 0)
    face = mesh.attributes.new("_region_id", 'INT', 'FACE')
    face.data.foreach_set("value", regions)

    # Edge and corner domains.
    edge = mesh.attributes.new("_edge_value", 'FLOAT', 'EDGE')
    edge.data.foreach_set("value", np.arange(len(mesh.edges), dtype=np.float32))
    corner = mesh.attributes.new("_corner_value", 'FLOAT', 'CORNER')
    corner.data.foreach_set("value", np.zeros(len(mesh.loops), dtype=np.float32))

    report["facts"]["blender_counts"] = {
        "points": count,
        "triangles": len(mesh.polygons),
        "edges": len(mesh.edges),
        "regions": int(regions.max()) + 1,
    }
    return positions


@step("extras")
def add_extras(obj):
    obj["object_note"] = "on the object"
    obj.data["sonosthesia_rgeo"] = {
        "profile": 1,
        "attributes": {
            "_STIFFNESS": {"id": "BranchStiffness", "format": "Float", "range": [0.0, 1.0]},
            "_FLOW": {"id": "FlowDirection", "format": "Float3", "kind": "direction"},
        },
        "manifest": dict(report["facts"].get("blender_counts", {})),
    }
    obj.data["mesh_json_string"] = json.dumps({"nested": {"deep": [1, 2, 3]}})


@step("geometry nodes attribute")
def add_geometry_nodes(obj):
    tree = bpy.data.node_groups.new("StoreHeight", "GeometryNodeTree")
    tree.interface.new_socket(name="Geometry", in_out='INPUT', socket_type='NodeSocketGeometry')
    tree.interface.new_socket(name="Geometry", in_out='OUTPUT', socket_type='NodeSocketGeometry')
    group_in = tree.nodes.new("NodeGroupInput")
    group_out = tree.nodes.new("NodeGroupOutput")
    position = tree.nodes.new("GeometryNodeInputPosition")
    separate = tree.nodes.new("ShaderNodeSeparateXYZ")
    store = tree.nodes.new("GeometryNodeStoreNamedAttribute")
    store.data_type = 'FLOAT'
    store.domain = 'POINT'
    store.inputs["Name"].default_value = "_gn_height"
    tree.links.new(group_in.outputs[0], store.inputs["Geometry"])
    tree.links.new(position.outputs[0], separate.inputs[0])
    tree.links.new(separate.outputs["Z"], store.inputs["Value"])
    tree.links.new(store.outputs["Geometry"], group_out.inputs[0])
    modifier = obj.modifiers.new("StoreHeight", 'NODES')
    modifier.node_group = tree


@step("armature")
def add_armature(obj, positions):
    armature_data = bpy.data.armatures.new("TentacleRig")
    rig = bpy.data.objects.new("TentacleRig", armature_data)
    bpy.context.scene.collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    parent = None
    segment = HEIGHT / BONES
    for index in range(BONES):
        bone = armature_data.edit_bones.new(f"seg.{index:02d}")
        bone.head = (0.0, 0.0, segment * index)
        bone.tail = (0.0, 0.0, segment * (index + 1))
        if parent is not None:
            bone.parent = parent
            bone.use_connect = True
        parent = bone
    # A non-deforming control bone must not become a joint we care about.
    control = armature_data.edit_bones.new("control")
    control.head = (1.0, 0.0, 0.0)
    control.tail = (1.0, 0.0, 0.5)
    control.use_deform = False
    bpy.ops.object.mode_set(mode='OBJECT')

    for index in range(BONES):
        data_bone = armature_data.bones[f"seg.{index:02d}"]
        data_bone["rgeo_length"] = data_bone.length
        data_bone["rgeo_response"] = 0.25 * (index + 1)
        rig.pose.bones[data_bone.name]["pose_bone_note"] = index

    # Weights: linear blend between the two nearest bones along the height.
    groups = [obj.vertex_groups.new(name=f"seg.{index:02d}") for index in range(BONES)]
    for vertex_index, p in enumerate(positions):
        t = min(max(p[2] / HEIGHT, 0.0), 1.0) * BONES - 0.5
        low = int(math.floor(t))
        blend = t - low
        for bone_index, weight in ((low, 1.0 - blend), (low + 1, blend)):
            bone_index = min(max(bone_index, 0), BONES - 1)
            if weight > 0.0:
                groups[bone_index].add([vertex_index], weight, 'ADD')

    obj.parent = rig
    modifier = obj.modifiers.new("Armature", 'ARMATURE')
    modifier.object = rig
    return rig


@step("animation")
def add_animation(rig):
    scene = bpy.context.scene
    scene.render.fps = 24
    scene.frame_start = 1
    scene.frame_end = 24

    def make_action(name, axis, amplitude):
        rig.animation_data_create()
        rig.animation_data.action = None
        for bone_index in range(1, BONES):
            pose_bone = rig.pose.bones[f"seg.{bone_index:02d}"]
            pose_bone.rotation_mode = 'QUATERNION'
            for frame, sign in ((1, 0.0), (7, 1.0), (19, -1.0), (24, 0.0)):
                pose_bone.rotation_quaternion = Quaternion(axis, sign * amplitude)
                pose_bone.keyframe_insert("rotation_quaternion", frame=frame)
        action = rig.animation_data.action
        action.name = name
        return action

    wave = make_action("Wave", (1.0, 0.0, 0.0), math.radians(20.0))
    track = rig.animation_data.nla_tracks.new()
    track.name = "Wave"
    track.strips.new("Wave", 1, wave)
    curl = make_action("Curl", (0.0, 1.0, 0.0), math.radians(35.0))
    report["facts"]["blender_actions"] = [wave.name, curl.name]
    for pose_bone in rig.pose.bones:
        pose_bone.rotation_quaternion = Quaternion()


# --------------------------------------------------------------------------
# Export
# --------------------------------------------------------------------------

def export(path, **overrides):
    options = dict(
        filepath=str(path),
        export_format='GLB',
        export_yup=True,
        export_apply=True,
        export_attributes=True,
        export_extras=True,
        export_skins=True,
        export_def_bones=True,
        export_animations=True,
        export_animation_mode='ACTIONS',
        export_force_sampling=True,
        export_morph=False,
        export_materials='NONE',
        export_draco_mesh_compression_enable=False,
    )
    options.update(overrides)
    known = bpy.ops.export_scene.gltf.get_rna_type().properties.keys()
    dropped = sorted(key for key in options if key not in known)
    for key in dropped:
        del options[key]
    result = bpy.ops.export_scene.gltf(**options)
    return {"result": sorted(result), "options_unknown_to_this_exporter": dropped}


# --------------------------------------------------------------------------
# Read back
# --------------------------------------------------------------------------

COMPONENT = {5120: ("b", 1), 5121: ("B", 1), 5122: ("h", 2), 5123: ("H", 2),
             5125: ("I", 4), 5126: ("f", 4)}
WIDTH = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


class Glb:
    def __init__(self, path):
        data = Path(path).read_bytes()
        magic, version, length = struct.unpack_from("<4sII", data, 0)
        assert magic == b"glTF" and version == 2 and length == len(data)
        offset = 12
        self.json = None
        self.bin = b""
        while offset < length:
            chunk_length, chunk_type = struct.unpack_from("<I4s", data, offset)
            body = data[offset + 8: offset + 8 + chunk_length]
            if chunk_type == b"JSON":
                self.json = json.loads(body)
            elif chunk_type == b"BIN\x00":
                self.bin = body
            offset += 8 + chunk_length

    def accessor(self, index):
        accessor = self.json["accessors"][index]
        view = self.json["bufferViews"][accessor["bufferView"]]
        code, size = COMPONENT[accessor["componentType"]]
        width = WIDTH[accessor["type"]]
        stride = view.get("byteStride", size * width)
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        dtype = np.dtype("<" + code)
        out = np.empty((accessor["count"], width), dtype=dtype)
        for row in range(accessor["count"]):
            out[row] = np.frombuffer(self.bin, dtype=dtype, count=width, offset=start + row * stride)
        return out

    def describe(self, index):
        accessor = self.json["accessors"][index]
        names = {5120: "int8", 5121: "uint8", 5122: "int16", 5123: "uint16",
                 5125: "uint32", 5126: "float32"}
        text = f'{accessor["type"]} {names[accessor["componentType"]]} x{accessor["count"]}'
        if accessor.get("normalized"):
            text += " normalized"
        if "sparse" in accessor:
            text += " SPARSE"
        return text


def analyse(path, blender_positions):
    glb = Glb(path)
    doc = glb.json
    facts = {}
    facts["generator"] = doc["asset"].get("generator")
    facts["extensions_used"] = doc.get("extensionsUsed", [])
    facts["node_names"] = [node.get("name") for node in doc["nodes"]]
    facts["mesh_count"] = len(doc.get("meshes", []))

    mesh = doc["meshes"][0]
    facts["mesh_extras_keys"] = sorted(mesh.get("extras", {}).keys())
    facts["mesh_extras_rgeo"] = mesh.get("extras", {}).get("sonosthesia_rgeo")
    facts["primitive_count"] = len(mesh["primitives"])
    primitive = mesh["primitives"][0]
    facts["primitive_mode"] = primitive.get("mode", 4)
    facts["attributes"] = {name: glb.describe(index)
                           for name, index in sorted(primitive["attributes"].items())}
    facts["indices"] = glb.describe(primitive["indices"])

    positions = glb.accessor(primitive["attributes"]["POSITION"])
    indices = glb.accessor(primitive["indices"]).ravel()
    facts["file_counts"] = {"render_vertices": len(positions), "triangles": len(indices) // 3}

    attributes = primitive["attributes"]
    if "_POINT_ID" in attributes:
        ids = glb.accessor(attributes["_POINT_ID"]).ravel()
        point_ids = ids.astype(np.int64)
        facts["point_id_is_integral"] = bool(np.all(ids == point_ids))
        facts["distinct_points_in_file"] = int(len(np.unique(point_ids)))
        facts["render_vertices_keep_blender_order"] = bool(
            len(point_ids) == len(blender_positions) and np.all(point_ids == np.arange(len(point_ids))))
        # Blender (x, y, z) -> glTF (x, z, -y).
        expected = blender_positions[point_ids][:, [0, 2, 1]] * np.array([1.0, 1.0, -1.0])
        facts["position_matches_point_after_yup_max_error"] = float(np.abs(positions - expected).max())
        # Welded topology rebuilt from the ids.
        welded = point_ids[indices].reshape(-1, 3)
        edges = set()
        for a, b, c in welded:
            for u, v in ((a, b), (b, c), (c, a)):
                edges.add((min(u, v), max(u, v)))
        facts["welded_counts"] = {"points": int(len(np.unique(welded))),
                                  "triangles": int(len(welded)), "edges": len(edges)}
        if "_REGION_ID" in attributes:
            regions = glb.accessor(attributes["_REGION_ID"]).ravel()[indices].reshape(-1, 3)
            facts["every_triangle_has_one_region"] = bool(
                np.all(regions[:, 0] == regions[:, 1]) and np.all(regions[:, 0] == regions[:, 2]))
            facts["region_values"] = sorted(float(v) for v in np.unique(regions))
        if "TEXCOORD_0" in attributes:
            uv = glb.accessor(attributes["TEXCOORD_0"])
            facts["uv_v_range"] = [float(uv[:, 1].min()), float(uv[:, 1].max())]
    for name, blender_value in (("_FLOW", [0.0, 0.25, 1.0]), ("_BANDS", [0.1, 0.2, 0.3, 0.4])):
        if name in attributes:
            facts[f"{name}_first_value"] = [round(float(v), 4) for v in glb.accessor(attributes[name])[0]]
            facts[f"{name}_blender_value"] = blender_value
    if "_INT_COUNT" in attributes and "_POINT_ID" in attributes:
        counts = glb.accessor(attributes["_INT_COUNT"]).ravel()
        facts["int_attribute_round_trips"] = bool(np.all(counts == point_ids * 3))
    if "_GN_HEIGHT" in attributes and "_POINT_ID" in attributes:
        gn = glb.accessor(attributes["_GN_HEIGHT"]).ravel()
        facts["gn_attribute_max_error"] = float(np.abs(gn - blender_positions[point_ids][:, 2]).max())
    if "NORMAL" in attributes:
        normals = glb.accessor(attributes["NORMAL"])
        facts["normal_length_range"] = [float(np.linalg.norm(normals, axis=1).min()),
                                        float(np.linalg.norm(normals, axis=1).max())]
    if "WEIGHTS_0" in attributes:
        weights = glb.accessor(attributes["WEIGHTS_0"]).astype(np.float64)
        facts["weight_sum_range"] = [float(weights.sum(axis=1).min()), float(weights.sum(axis=1).max())]
        facts["max_influences_used"] = int((weights > 0).sum(axis=1).max())
    facts["joint_weight_sets"] = sorted(n for n in attributes if n.startswith(("JOINTS_", "WEIGHTS_")))

    skins = doc.get("skins", [])
    facts["skin_count"] = len(skins)
    if skins:
        skin = skins[0]
        joints = skin["joints"]
        facts["joints"] = []
        parent_of = {}
        for node_index, node in enumerate(doc["nodes"]):
            for child in node.get("children", []):
                parent_of[child] = node_index
        for joint in joints:
            node = doc["nodes"][joint]
            facts["joints"].append({
                "name": node.get("name"),
                "parent": doc["nodes"][parent_of[joint]].get("name") if joint in parent_of else None,
                "translation": [round(v, 4) for v in node.get("translation", [0, 0, 0])],
                "rotation": [round(v, 4) for v in node.get("rotation", [0, 0, 0, 1])],
                "extras": node.get("extras"),
            })
        facts["skin_skeleton_root"] = (doc["nodes"][skin["skeleton"]].get("name")
                                       if "skeleton" in skin else None)
        inverse_bind = glb.accessor(skin["inverseBindMatrices"])
        # Column-major: translation is elements 12..14.
        facts["inverse_bind_translations"] = [[round(float(v), 4) for v in m[12:15]] for m in inverse_bind]
    facts["node_extras"] = {node.get("name"): node["extras"]
                            for node in doc["nodes"] if "extras" in node and "skin" in node}
    facts["mesh_node"] = next(({k: v for k, v in node.items() if k != "extras"}
                               for node in doc["nodes"] if "mesh" in node), None)

    facts["animations"] = []
    for animation in doc.get("animations", []):
        samplers = animation["samplers"]
        times = np.concatenate([glb.accessor(s["input"]).ravel() for s in samplers])
        keys_by_path = {}
        for channel in animation["channels"]:
            sampler = samplers[channel["sampler"]]
            count = doc["accessors"][sampler["input"]]["count"]
            entry = keys_by_path.setdefault(channel["target"]["path"], set())
            entry.add(f'{count} {sampler.get("interpolation", "LINEAR")}')
        facts["animations"].append({
            "name": animation.get("name"),
            "channels": len(animation["channels"]),
            "paths": sorted({c["target"]["path"] for c in animation["channels"]}),
            "targets": sorted({doc["nodes"][c["target"]["node"]].get("name") for c in animation["channels"]}),
            "interpolations": sorted({s.get("interpolation", "LINEAR") for s in samplers}),
            "keys_by_path": {path: sorted(v) for path, v in sorted(keys_by_path.items())},
            "time_range": [round(float(times.min()), 4), round(float(times.max()), 4)],
        })
    return facts


# --------------------------------------------------------------------------

def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", required=True)
    out = Path(parser.parse_args(arguments).out)
    out.mkdir(parents=True, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    import io_scene_gltf2
    report["facts"]["blender"] = bpy.app.version_string
    report["facts"]["exporter"] = ".".join(str(v) for v in io_scene_gltf2.bl_info["version"])

    obj = build_mesh()
    add_uv(obj)
    positions = add_attributes(obj)
    add_extras(obj)
    add_geometry_nodes(obj)
    rig = add_armature(obj, positions)
    if rig is not None:
        add_animation(rig)
    bpy.ops.wm.save_as_mainfile(filepath=str(out / "s1_tentacle.blend"))

    variants = {
        "defaults": dict(export_apply=True),
        "no_apply": dict(export_apply=False),
        "profile": dict(
            export_apply=True,
            export_tangents=True,
            export_vertex_color='NONE',
            export_all_vertex_colors=False,
            export_active_vertex_color_when_no_material=False,
            export_anim_slide_to_zero=True,
            export_optimize_animation_size=False,
        ),
    }
    for name, overrides in variants.items():
        path = out / f"s1_tentacle_{name}.glb"
        try:
            report["facts"][f"export_{name}"] = export(path, **overrides)
            report["facts"][f"file_{name}"] = analyse(path, positions)
        except Exception as error:
            report["facts"][f"file_{name}"] = f"FAILED: {error!r}"
            traceback.print_exc()

    text = json.dumps(report, indent=2, default=str)
    (out / "s1_report.json").write_text(text)
    print("==== S1 REPORT ====")
    print(text)


main()
