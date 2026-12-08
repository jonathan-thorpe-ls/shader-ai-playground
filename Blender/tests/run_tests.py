"""Headless checks of the Blender package.

    blender --background --factory-startup --python-exit-code 1 --python Blender/tests/run_tests.py
"""

import math
import sys
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))

import bmesh  # noqa: E402
import bpy  # noqa: E402
import mathutils  # noqa: E402
import numpy as np  # noqa: E402

from recipes import blob, coral, shell, tentacle  # noqa: E402
from sonosthesia_rgeo import (EXTRAS_KEY, attributes, clips, export, glb, measures, paths, regions,  # noqa: E402
                             schema, shapes, validate)


def make_object(name, build):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    mesh = bpy.data.meshes.new(name)
    work = bmesh.new()
    build(work)
    bmesh.ops.triangulate(work, faces=work.faces[:])
    work.to_mesh(mesh)
    work.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def codes(report):
    return {issue.code for issue in report.errors}


class SchemaTests(unittest.TestCase):
    def test_names(self):
        self.assertEqual(schema.blender_name("DistanceFromRoot"), "_distance_from_root")
        self.assertEqual(schema.file_name("PointId"), "_POINT_ID")

    def test_vectors_need_a_kind(self):
        with self.assertRaises(ValueError):
            schema.spec("Custom", format="Float3")
        self.assertEqual(schema.spec("Custom", format="Float3", kind="direction")["domain"], "Vertex")

    def test_unknown_id_needs_a_format(self):
        with self.assertRaises(ValueError):
            schema.spec("NeverHeardOfIt")


class PreflightTests(unittest.TestCase):
    def test_closed_cube_passes(self):
        obj = make_object("Cube", lambda work: bmesh.ops.create_cube(work, size=1.0))
        report = validate.preflight(obj)
        self.assertTrue(report.ok, str(report))
        self.assertEqual(report.counts, {"points": 8, "triangles": 12, "edges": 18, "regions": 1, "closed": True})

    def test_open_grid_is_not_closed(self):
        obj = make_object("Grid", lambda work: bmesh.ops.create_grid(work, x_segments=2, y_segments=2, size=1.0))
        report = validate.preflight(obj)
        self.assertTrue(report.ok, str(report))
        self.assertFalse(report.counts["closed"])

    def test_quads_are_rejected(self):
        obj = make_object("Cube", lambda work: bmesh.ops.create_cube(work, size=1.0))
        work = bmesh.new()
        bmesh.ops.create_cube(work, size=1.0)
        work.to_mesh(obj.data)
        work.free()
        self.assertEqual(codes(validate.preflight(obj)), {"not_triangulated"})

    def test_non_manifold_edge_is_reported_with_its_index(self):
        def build(work):
            a, b = work.verts.new((0, 0, 0)), work.verts.new((1, 0, 0))
            for tip in ((0, 1, 0), (0, -1, 0), (0, 0, 1)):
                work.faces.new((a, b, work.verts.new(tip)))
        report = validate.preflight(make_object("Fan", build))
        self.assertIn("non_manifold", codes(report))
        issue = next(issue for issue in report.errors if issue.code == "non_manifold")
        self.assertEqual((issue.domain, len(issue.elements)), ("EDGE", 1))

    def test_loose_point_and_flipped_face(self):
        def build(work):
            bmesh.ops.create_cube(work, size=1.0)
            work.verts.new((5, 5, 5))
        obj = make_object("Cube", build)
        obj.data.polygons[0].flip()
        self.assertEqual(codes(validate.preflight(obj)), {"loose_points", "inconsistent_normals"})

    def test_unapplied_transform(self):
        obj = make_object("Cube", lambda work: bmesh.ops.create_cube(work, size=1.0))
        obj.scale = (2.0, 1.0, 1.0)
        bpy.context.view_layer.update()
        self.assertEqual(codes(validate.preflight(obj)), {"transform"})

    def test_attribute_rules(self):
        obj = make_object("Cube", lambda work: bmesh.ops.create_cube(work, size=1.0))
        attributes.write(obj.data, "_stiffness", np.full(8, 1.5))
        attributes.write(obj.data, "_mass", np.full(12, 1.0), domain="Primitive")
        specs = [schema.spec("Stiffness"), schema.spec("Mass"), schema.spec("TipWeight")]
        self.assertEqual(codes(validate.preflight(obj, specs)),
                         {"attribute_range", "attribute_domain", "attribute_missing"})


class MeasureTests(unittest.TestCase):
    def test_edge_distance_and_islands(self):
        def build(work):
            previous = work.verts.new((0, 0, 0))
            for step in range(1, 4):
                current = work.verts.new((step, 0, 0))
                work.edges.new((previous, current))
                previous = current
            work.verts.new((0, 5, 0))
        obj = make_object("Line", build)
        distance = measures.edge_distance(obj.data, [0])
        self.assertEqual(distance[:4].tolist(), [0.0, 1.0, 2.0, 3.0])
        self.assertTrue(np.isinf(distance[4]))
        self.assertEqual(measures.islands(obj.data).tolist(), [0, 0, 0, 0, 1])


class ExportTests(unittest.TestCase):
    def test_blob_round_trip(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "blob.rglb"
            manifest = blob.build(path, subdivisions=3)
            self.assertEqual((manifest["points"], manifest["triangles"], manifest["edges"]), (162, 320, 480))
            self.assertEqual((manifest["regions"], manifest["closed"]), (4, True))

            document = glb.Glb(path)
            mesh = document.model_mesh(EXTRAS_KEY)
            extras = mesh["extras"][EXTRAS_KEY]
            self.assertEqual(extras["profile"], 1)
            self.assertEqual(extras["manifest"]["points"], 162)
            primitive = mesh["primitives"][0]
            custom = sorted(name for name in primitive["attributes"] if name.startswith("_"))
            self.assertEqual(custom, sorted(extras["attributes"]))
            self.assertNotIn("COLOR_0", primitive["attributes"])
            self.assertIn("TANGENT", primitive["attributes"])
            counts = glb.welded_counts(document, primitive)
            self.assertGreater(counts["render_vertices"], counts["points"])  # regions and the seam split
            self.assertEqual(extras["attributes"]["_FLOW_DIRECTION"]["kind"], "direction")

            # Every triangle carries a single region id.
            indices = document.accessor(primitive["indices"]).ravel()
            regions = document.accessor(primitive["attributes"]["_REGION_ID"]).ravel()[indices].reshape(-1, 3)
            self.assertTrue(np.all(regions == regions[:, :1]))

    def test_wrong_extension_and_failed_preflight(self):
        obj = make_object("Cube", lambda work: bmesh.ops.create_cube(work, size=1.0))
        with self.assertRaises(export.ExportError):
            export.export_model(obj, "cube.glb")
        obj.data.polygons[0].flip()
        with self.assertRaises(validate.PreflightError):
            export.export_model(obj, Path(tempfile.gettempdir()) / "never_written.rglb")

    def test_modifiers_are_baked_before_ids_are_stamped(self):
        obj = make_object("Cube", lambda work: bmesh.ops.create_cube(work, size=1.0))
        obj.modifiers.new("Subdivide", "SUBSURF").levels = 1
        obj.modifiers.new("Triangulate", "TRIANGULATE")
        with tempfile.TemporaryDirectory() as folder:
            manifest = export.export_model(obj, Path(folder) / "cube.rglb")
        self.assertEqual(len(obj.modifiers), 0)
        self.assertEqual(manifest["points"], 38)  # 8 corners + 18 edges + 12 faces
        self.assertEqual(attributes.read(obj.data, "_point_id").tolist(), list(range(38)))


def make_tube(rings=5, around=6, length=2.0, radius=0.2):
    """An open tube up the Z axis with a two-bone chain on its axis."""
    def build(work):
        grid = [[work.verts.new((radius * np.cos(a), radius * np.sin(a), length * r / (rings - 1)))
                 for a in np.arange(around) * (2.0 * np.pi / around)] for r in range(rings)]
        for r in range(rings - 1):
            for a in range(around):
                b = (a + 1) % around
                work.faces.new((grid[r][a], grid[r][b], grid[r + 1][b], grid[r + 1][a]))
    obj = make_object("Tube", build)
    chains = [paths.Chain("spine", [(0, 0, 0), (0, 0, length / 2), (0, 0, length)], response=[0.0, 0.5, 1.0])]
    return obj, chains


class PathTests(unittest.TestCase):
    def test_chain_rules(self):
        with self.assertRaises(ValueError):  # a point repeated
            paths.check([paths.Chain("a", [(0, 0, 0), (0, 0, 0)])])
        with self.assertRaises(ValueError):  # child before parent
            paths.check([paths.Chain("b", [(0, 0, 1), (1, 0, 1)], parent="a"),
                         paths.Chain("a", [(0, 0, 0), (0, 0, 1)])])
        with self.assertRaises(ValueError):  # a bone cannot hang from its parent's head
            paths.check([paths.Chain("a", [(0, 0, 0), (0, 0, 1)]),
                         paths.Chain("b", [(0, 0, 0), (1, 0, 0)], parent="a", parent_point=0)])
        with self.assertRaises(ValueError):
            paths.Chain("a", [(0, 0, 0), (0, 0, 1)], response=[0.0, 0.5, 1.0])
        chains = [paths.Chain("a", [(0, 0, 0), (0, 0, 1), (0, 0, 2)]),
                  paths.Chain("b", [(0, 0, 1), (1, 0, 1)], parent="a", parent_point=1),
                  paths.Chain("c", [(1, 0, 1), (1, 0, 2)], parent="b")]
        self.assertEqual(chains[2].parent_point, None)
        paths.check(chains)
        self.assertEqual(chains[2].parent_point, 1)  # defaults to the parent's last point
        self.assertEqual(paths.root_distances(chains), [0.0, 1.0, 2.0])
        self.assertEqual(paths.depths(chains), [0, 1, 2])
        self.assertEqual(paths.bone_names(chains), ["a.000", "a.001", "b.000", "c.000"])

    def test_armature_carries_what_the_importer_reads(self):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        chains = [paths.Chain("a", [(0, 0, 0), (0, 0, 1), (0, 0, 2)], response=[0.0, 0.5, 1.0]),
                  paths.Chain("b", [(0, 0, 1), (1, 0, 1)], parent="a", parent_point=1),
                  paths.Chain("gap", [(0, 0.5, 2), (0, 1, 2)], parent="a")]
        rig = paths.build_armature("Rig", chains)
        bones = rig.data.bones
        self.assertEqual(len(bones), 4)
        self.assertEqual(bones["b.000"].parent.name, "a.000")       # hangs from the tail at point 1
        self.assertEqual(bones["gap.000"].parent.name, "a.001")
        self.assertTrue(bones["a.001"].use_connect)
        self.assertTrue(bones["b.000"].use_connect)
        self.assertFalse(bones["gap.000"].use_connect)              # starts away from its parent
        self.assertEqual(bones["a.001"][paths.CHAIN], "a")
        self.assertAlmostEqual(bones["a.000"][paths.LENGTH], 1.0, places=6)
        self.assertEqual((bones["a.000"][paths.HEAD_RESPONSE], bones["a.000"][paths.RESPONSE]), (0.0, 0.5))
        self.assertNotIn(paths.HEAD_RESPONSE, bones["a.001"].keys())
        # Roll: the bone's Z axis, in armature space, points along the given up vector.
        self.assertGreater(bones["b.000"].matrix_local.col[2].z, 0.99)

    def test_proximity_weights_and_locate(self):
        chains = [paths.Chain("a", [(0, 0, 0), (0, 0, 1), (0, 0, 2), (0, 0, 3), (0, 0, 4), (0, 0, 5)]),
                  paths.Chain("b", [(0, 0, 2), (1, 0, 2), (2, 0, 2)], parent="a", parent_point=2)]
        points = np.array([[0.1, 0.0, 0.5], [0.0, 0.1, 1.9], [1.5, 0.1, 2.0], [0.0, 0.3, 4.9]])
        weights = paths.proximity_weights(points, chains, blend=1.0)
        self.assertEqual(weights.shape, (4, 7))
        self.assertTrue(np.allclose(weights.sum(axis=1), 1.0))
        self.assertTrue(np.all((weights > 0).sum(axis=1) <= 4))
        self.assertEqual(int(np.argmax(weights[0])), 0)
        self.assertGreater(weights[1, 5], 0.0)       # near the junction the branch has a say
        self.assertEqual(int(np.argmax(weights[2])), 6)
        # A tight blend gives a point to the bones it touches and no others.
        tight = paths.proximity_weights(points, chains, blend=1e-3)
        self.assertEqual(tight[0].tolist(), [1.0, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0])

        where = paths.locate(points, chains)
        self.assertEqual(where["chain"].tolist(), [0, 0, 1, 0])
        self.assertTrue(np.allclose(where["along"], [0.5, 1.9, 1.5, 4.9]))
        self.assertTrue(np.allclose(where["length"], [5.0, 5.0, 2.0, 5.0]))
        self.assertTrue(np.allclose(where["distance"], [0.1, 0.1, 0.1, 0.3]))

    def test_rig_preflight(self):
        obj, chains = make_tube()
        rig = paths.build_armature("Rig", chains)
        points = attributes.positions(obj.data)
        paths.bind(obj, rig, chains, paths.proximity_weights(points, chains, 0.5))
        report = validate.preflight(obj)
        self.assertTrue(report.ok, str(report))
        self.assertEqual(report.counts["joints"], 2)

        obj.vertex_groups["spine.000"].remove([0])
        obj.vertex_groups["spine.001"].remove([0])
        report = validate.preflight(obj)
        self.assertEqual(codes(report), {"unweighted_points"})
        self.assertEqual(report.errors[0].elements, [0])

        paths.bind(obj, rig, chains, paths.proximity_weights(points, chains, 0.5))
        rig.location = (0.0, 0.0, 1.0)
        bpy.context.view_layer.update()
        # Moving the armature moves the mesh parented to it as well.
        self.assertEqual(codes(validate.preflight(obj)), {"transform", "armature_transform"})
        rig.location = (0.0, 0.0, 0.0)
        bpy.context.view_layer.update()

        rig.data.bones["spine.000"].use_deform = False
        self.assertIn("bone_parent_not_deform", codes(validate.preflight(obj)))
        rig.data.bones["spine.000"].use_deform = True
        rig.data.bones["spine.001"][paths.RESPONSE] = 2.0
        self.assertEqual(codes(validate.preflight(obj)), {"bone_response"})

    def test_chain_fork_is_reported(self):
        obj, _ = make_tube()
        chains = [paths.Chain("a", [(0, 0, 0), (0, 0, 1)]),
                  paths.Chain("b", [(0, 0, 1), (0, 0, 2)], parent="a"),
                  paths.Chain("c", [(0, 0, 1), (0.5, 0, 2)], parent="a")]
        rig = paths.build_armature("Rig", chains)
        paths.bind(obj, rig, chains, paths.proximity_weights(attributes.positions(obj.data), chains, 0.5))
        self.assertTrue(validate.preflight(obj).ok)
        for name in ("b.000", "c.000"):
            rig.data.bones[name][paths.CHAIN] = "a"
        self.assertEqual(codes(validate.preflight(obj)), {"chain_fork"})


class SkinnedExportTests(unittest.TestCase):
    def _joints(self, document):
        skin = document.json["skins"][0]
        nodes = document.json["nodes"]
        parent = {child: index for index, node in enumerate(nodes) for child in node.get("children", [])}
        return {nodes[joint]["name"]: (nodes[joint], nodes[parent[joint]]["name"]) for joint in skin["joints"]}

    def test_tentacle_round_trip(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "tentacle.rglb"
            manifest = tentacle.build(path, rings=13, around=8, bones=6)
            self.assertEqual((manifest["points"], manifest["closed"], manifest["joints"]), (106, True, 6))
            document = glb.Glb(path)
            self.assertEqual(document.json["meshes"][0]["extras"][EXTRAS_KEY]["manifest"]["joints"], 6)
            joints = self._joints(document)
            self.assertEqual(sorted(joints), [f"spine.{index:03d}" for index in range(6)])
            for name, (node, parent) in joints.items():
                extras = node["extras"]
                self.assertGreater(extras[paths.LENGTH], 0.0)
                self.assertEqual(extras[paths.CHAIN], "spine")
                self.assertEqual(paths.HEAD_RESPONSE in extras, name == "spine.000")
            self.assertEqual(joints["spine.003"][1], "spine.002")
            # A connected bone sits at its parent's tail.
            self.assertAlmostEqual(joints["spine.001"][0]["translation"][1],
                                   joints["spine.000"][0]["extras"][paths.LENGTH], places=5)
            primitive = document.json["meshes"][0]["primitives"][0]
            weights = document.accessor(primitive["attributes"]["WEIGHTS_0"])
            self.assertTrue(np.allclose(weights.sum(axis=1), 1.0, atol=1e-5))
            self.assertNotIn("JOINTS_1", primitive["attributes"])

    def test_straight_tube_gives_each_ring_to_its_joint(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "tube.rglb"
            manifest = tentacle.build(path, straight=True, length=4.0, rings=5, around=6, bones=4,
                                      base_radius=0.3, blend=0.004)
            self.assertEqual((manifest["points"], manifest["closed"], manifest["joints"]), (30, False, 4))
            document = glb.Glb(path)
            primitive = document.json["meshes"][0]["primitives"][0]
            weights = np.sort(document.accessor(primitive["attributes"]["WEIGHTS_0"]), axis=1)
            # End rings touch one bone; inner rings touch two, equally.
            ends = np.isclose(weights[:, 3], 1.0, atol=1e-3)
            shared = np.isclose(weights[:, 3], 0.5, atol=1e-3) & np.isclose(weights[:, 2], 0.5, atol=1e-3)
            self.assertTrue(np.all(ends | shared))

    def test_coral_branches_hang_inside_their_parents(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "coral.rglb"
            manifest = coral.build(path, branches=2, twigs=True, voxel=0.04)
            self.assertTrue(manifest["closed"])
            self.assertEqual(manifest["regions"], 3)
            # trunk 6 bones, two branches of 4, two twigs of 3
            self.assertEqual(manifest["joints"], 6 + 2 * 4 + 2 * 3)
            joints = self._joints(glb.Glb(path))
            self.assertEqual(joints["branch0.000"][1], "trunk.001")   # leaves the trunk at its point 2
            self.assertEqual(joints["branch1.000"][1], "trunk.002")
            self.assertEqual(joints["twig0.000"][1], "branch0.001")
            self.assertEqual(joints["trunk.004"][1], "trunk.003")
            self.assertEqual(joints["twig1.002"][0]["extras"][paths.CHAIN], "twig1")


class ClipTests(unittest.TestCase):
    def _rig(self):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        return paths.build_armature("Rig", [paths.Chain("a", [(0, 0, 0), (0, 0, 1), (0, 0, 2)])])

    def _at_rest(self, rig):
        self.assertIsNone(rig.animation_data.action)
        for bone in rig.pose.bones:
            self.assertEqual(tuple(bone.rotation_quaternion), (1.0, 0.0, 0.0, 0.0))

    def test_quaternions(self):
        turn = clips.about((0, 0, 1), math.pi)
        for part, expected in zip(turn, (0.0, 0.0, 0.0, 1.0)):
            self.assertAlmostEqual(part, expected)
        both = clips.multiply(clips.about((0, 0, 1), 0.3), clips.about((0, 0, 1), 0.4))
        for part, expected in zip(both, clips.about((0, 0, 1), 0.7)):
            self.assertAlmostEqual(part, expected)
        # The second argument is applied first: a turn about X, then one about Z, carries Y to Z.
        w, x, y, z = clips.multiply(clips.about((0, 0, 1), math.pi / 2), clips.about((1, 0, 0), math.pi / 2))
        rotated = mathutils.Quaternion((w, x, y, z)) @ mathutils.Vector((0, 1, 0))
        for part, expected in zip(rotated, (0.0, 0.0, 1.0)):
            self.assertAlmostEqual(part, expected, places=5)

    def test_add_clip_rules(self):
        rig = self._rig()
        frames = clips.add_clip(
            rig, "Nod", 1.0, lambda t: {"a.001": clips.about((1, 0, 0), 0.5 * math.sin(2 * math.pi * t))})
        self.assertEqual(frames, clips.FPS + 1)
        self.assertEqual(clips.clip_names(rig), ["Nod"])
        self._at_rest(rig)
        with self.assertRaises(ValueError):  # the name is taken
            clips.add_clip(rig, "Nod", 1.0, lambda t: {})
        with self.assertRaises(ValueError):  # under two frames
            clips.add_clip(rig, "Blink", 0.001, lambda t: {})
        with self.assertRaises(ValueError):  # not a rotation
            clips.add_clip(rig, "Zero", 1.0, lambda t: {"a.000": (0.0, 0.0, 0.0, 0.0)})
        with self.assertRaises(KeyError):  # not a bone
            clips.add_clip(rig, "Lost", 1.0, lambda t: {"b.000": (1.0, 0.0, 0.0, 0.0)})
        # A clip that failed leaves nothing behind for the exporter to find.
        self.assertEqual(clips.clip_names(rig), ["Nod"])
        self.assertEqual(sorted(action.name for action in bpy.data.actions), ["Nod"])
        self._at_rest(rig)
        clips.add_clip(rig, "Turn", 0.5, lambda t: {"a.000": clips.about((0, 1, 0), t)})
        self.assertEqual(clips.clip_names(rig), ["Nod", "Turn"])

    def test_probes_record_the_pose_blender_evaluates(self):
        rig = self._rig()
        clips.add_clip(rig, "Bend", 1.0, lambda t: {"a.001": clips.about((1, 0, 0), t * math.pi / 2)})
        clips.add_clip(rig, "Still", 1.0, lambda t: {"a.000": (1.0, 0.0, 0.0, 0.0)})
        bpy.context.scene.frame_set(7)
        probes = clips.probes(rig)
        self.assertEqual(sorted(probes), ["Bend", "Still"])
        probe = probes["Bend"]
        frame = round(clips.FPS * clips.PROBE_AT)
        self.assertAlmostEqual(probe["time"], frame / clips.FPS)
        self.assertEqual(probe["bones"], ["a.000", "a.001"])
        tails = np.array(probe["tails"]).reshape(-1, 3)
        rolls = np.array(probe["rolls"]).reshape(-1, 3)
        np.testing.assert_allclose(tails[0], (0, 0, 1), atol=1e-5)  # the first bone does not move
        # The second bone leans by the keyed angle, which is linear in time.
        angle = frame / clips.FPS * math.pi / 2
        lean = tails[1] - tails[0]
        self.assertAlmostEqual(float(np.linalg.norm(lean)), 1.0, places=5)
        self.assertAlmostEqual(float(lean[2]), math.cos(angle), places=4)
        np.testing.assert_allclose(np.linalg.norm(rolls, axis=1), 1.0, atol=1e-5)
        self.assertAlmostEqual(float(np.dot(rolls[1], lean)), 0.0, places=5)
        np.testing.assert_allclose(np.array(probes["Still"]["tails"]).reshape(-1, 3), [(0, 0, 1), (0, 0, 2)], atol=1e-5)
        # Probing leaves the armature as it found it.
        self._at_rest(rig)
        self.assertEqual(bpy.context.scene.frame_current, 7)
        self.assertEqual(clips.clip_names(rig), ["Bend", "Still"])

    def test_animated_tentacle_round_trip(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "animated.rglb"
            manifest = tentacle.build(path, rings=13, around=8, bones=6, animated=True)
            self.assertEqual(manifest["clips"], ["Curl", "Swirl"])
            document = glb.Glb(path)
            stored = document.json["meshes"][0]["extras"][EXTRAS_KEY]["manifest"]
            self.assertEqual(list(stored["clips"]), ["Curl", "Swirl"])
            self.assertEqual(sorted(stored["clip_probes"]), ["Curl", "Swirl"])
            probe = stored["clip_probes"]["Swirl"]
            self.assertEqual(list(probe["bones"]), [f"spine.{index:03d}" for index in range(6)])
            self.assertEqual((len(probe["tails"]), len(probe["rolls"])), (18, 18))

            animations = {animation["name"]: animation for animation in document.json["animations"]}
            self.assertEqual(sorted(animations), ["Curl", "Swirl"])
            joints = set(document.json["skins"][0]["joints"])
            accessors = document.json["accessors"]
            for name, seconds in (("Curl", 3.0), ("Swirl", 4.0)):
                animation = animations[name]
                rotations = [channel for channel in animation["channels"] if channel["target"]["path"] == "rotation"]
                self.assertEqual({channel["target"]["node"] for channel in rotations}, joints)
                for channel in rotations:
                    sampler = animation["samplers"][channel["sampler"]]
                    self.assertEqual(sampler.get("interpolation", "LINEAR"), "LINEAR")
                    times = accessors[sampler["input"]]
                    # One key per frame, from zero.
                    self.assertEqual(times["count"], int(round(seconds * clips.FPS)) + 1)
                    self.assertAlmostEqual(times["min"][0], 0.0, places=5)
                    self.assertAlmostEqual(times["max"][0], seconds, places=4)

            # Clips change nothing else: the rest pose is the plain tentacle's.
            plain_path = Path(folder) / "plain.rglb"
            tentacle.build(plain_path, rings=13, around=8, bones=6)
            plain = glb.Glb(plain_path)
            self.assertNotIn("animations", plain.json)
            self.assertNotIn("clips", plain.json["meshes"][0]["extras"][EXTRAS_KEY]["manifest"])

            def rest(source):
                nodes = source.json["nodes"]
                return {nodes[joint]["name"]: (nodes[joint].get("translation"), nodes[joint].get("rotation"))
                        for joint in source.json["skins"][0]["joints"]}

            def extent(source):
                position = source.json["meshes"][0]["primitives"][0]["attributes"]["POSITION"]
                return source.json["accessors"][position]["min"], source.json["accessors"][position]["max"]

            animated_rest, plain_rest = rest(document), rest(plain)
            self.assertEqual(sorted(animated_rest), sorted(plain_rest))
            for name in plain_rest:
                for mine, theirs in zip(animated_rest[name], plain_rest[name]):
                    self.assertEqual(mine is None, theirs is None)
                    if mine is not None:
                        np.testing.assert_allclose(mine, theirs, atol=1e-6)
            np.testing.assert_allclose(extent(document), extent(plain), atol=1e-6)

    def test_an_action_that_is_not_a_clip_fails_the_export(self):
        with tempfile.TemporaryDirectory() as folder:
            original = tentacle.add_clips

            def stray(rig, chain):
                original(rig, chain)
                # An action left active is exported too, under a name the manifest lacks.
                action = bpy.data.actions.new("Stray")
                rig.animation_data.action = action
                bone = rig.pose.bones[0]
                bone.rotation_mode = "QUATERNION"
                for frame in (0, 10):
                    bone.rotation_quaternion = clips.about((1, 0, 0), frame * 0.01)
                    bone.keyframe_insert("rotation_quaternion", frame=frame)

            tentacle.add_clips = stray
            try:
                with self.assertRaises(export.ExportError):
                    tentacle.build(Path(folder) / "stray.rglb", rings=13, around=8, bones=6, animated=True)
            finally:
                tentacle.add_clips = original


def make_two_cubes():
    """A unit cube at the origin and a cube of side 2 at x = 5: two parts, 12 faces each."""
    def build(work):
        bmesh.ops.create_cube(work, size=1.0)
        far = bmesh.ops.create_cube(work, size=2.0)
        bmesh.ops.translate(work, verts=far["verts"], vec=(5.0, 0.0, 0.0))
    return make_object("Cubes", build)


class RegionTests(unittest.TestCase):
    def test_schema_has_a_region_domain(self):
        self.assertEqual(schema.spec("RegionOrder")["domain"], "Region")
        self.assertEqual(schema.spec("RegionAxis")["kind"], "direction")
        self.assertEqual(schema.spec("Custom", format="Float", domain="Region")["domain"], "Region")
        with self.assertRaises(ValueError):
            schema.spec("Custom", format="Float", domain="Island")

    def test_islands_become_regions_with_centres_and_areas(self):
        mesh = make_two_cubes().data
        self.assertEqual(regions.from_islands(mesh), 2)
        self.assertEqual(regions.count(mesh), 2)
        self.assertEqual(np.bincount(regions.ids(mesh)).tolist(), [12, 12])
        np.testing.assert_allclose(regions.areas(mesh), [6.0, 24.0], atol=1e-5)
        np.testing.assert_allclose(regions.centres(mesh), [[0, 0, 0], [5, 0, 0]], atol=1e-5)

    def test_region_attributes_are_constant_over_a_region(self):
        obj = make_two_cubes()
        mesh = obj.data
        regions.from_islands(mesh)
        regions.write(mesh, "RegionOrder", [0.25, 1.0])
        regions.write(mesh, "RegionAxis", [[0, 0, 1], [1, 0, 0]])
        specs = [schema.spec("RegionId"), schema.spec("RegionOrder"), schema.spec("RegionAxis")]
        report = validate.preflight(obj, specs)
        self.assertTrue(report.ok, str(report))
        self.assertEqual(report.counts["regions"], 2)
        order = attributes.read(mesh, "_region_order")
        self.assertEqual(sorted(set(np.round(order, 5).tolist())), [0.25, 1.0])
        with self.assertRaises(ValueError):
            regions.write(mesh, "RegionOrder", [0.0, 0.5, 1.0])

        # One face that disagrees with the rest of its region.
        order[3] = 0.5
        attributes.write(mesh, "_region_order", order, domain="Primitive")
        report = validate.preflight(obj, specs)
        self.assertEqual(codes(report), {"region_attribute_varies"})
        issue = next(issue for issue in report.errors if issue.code == "region_attribute_varies")
        self.assertEqual((issue.domain, list(issue.elements)), ("FACE", [3]))

    def test_region_attribute_needs_region_ids_without_gaps(self):
        obj = make_two_cubes()
        mesh = obj.data
        attributes.write(mesh, "_region_order", np.zeros(24), domain="Primitive")
        self.assertEqual(codes(validate.preflight(obj, [schema.spec("RegionOrder")])),
                         {"region_attribute_without_regions"})

        # Ids 0 and 2: region 1 has no faces.
        regions.from_islands(mesh)
        attributes.write(mesh, regions.REGION_ID, regions.ids(mesh) * 2, domain="Primitive", integer=True)
        self.assertEqual(codes(validate.preflight(obj, [schema.spec("RegionId")])), {"region_unused"})
        with self.assertRaises(ValueError):
            regions.centres(mesh)

    def test_cells_divide_a_surface_into_connected_patches(self):
        obj = make_object("Sphere", lambda work: bmesh.ops.create_icosphere(work, subdivisions=2, radius=1.0))
        mesh = obj.data
        labels = regions.cells(mesh, 7, seed=3)
        self.assertEqual(len(labels), 80)
        self.assertEqual(sorted(set(labels.tolist())), list(range(7)))
        self.assertEqual(labels.tolist(), regions.cells(mesh, 7, seed=3).tolist())

        # Every cell is one piece: all its faces can be reached from its first.
        neighbours = regions._face_neighbours(mesh)
        for cell in range(7):
            members = set(np.nonzero(labels == cell)[0].tolist())
            reached, frontier = set(), [min(members)]
            while frontier:
                face = frontier.pop()
                if face in reached:
                    continue
                reached.add(face)
                frontier.extend(other for other in neighbours[face] if other in members)
            self.assertEqual(reached, members, f"cell {cell}")

        # A border edge has a different cell on each side; inside one cell there are none.
        borders = regions.border_edges(mesh, labels)
        self.assertGreater(len(borders), 0)
        self.assertLess(len(borders), len(mesh.edges))
        self.assertEqual(len(regions.border_edges(mesh, np.zeros(80, dtype=np.int32))), 0)
        loop_edges = np.empty(len(mesh.loops), dtype=np.int32)
        mesh.loops.foreach_get("edge_index", loop_edges)
        sides = {}
        for loop, edge in enumerate(loop_edges.tolist()):
            sides.setdefault(edge, set()).add(int(labels[loop // 3]))
        self.assertEqual(sorted(borders.tolist()), sorted(edge for edge, cells in sides.items() if len(cells) == 2))

        for wrong in (0, 81):
            with self.assertRaises(ValueError):
                regions.cells(mesh, wrong)
        with self.assertRaises(ValueError):    # the far cube is out of reach of a single seed
            regions.cells(make_two_cubes().data, 1)

    def test_shell_round_trip(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "shell.rglb"
            manifest = shell.build(path, subdivisions=3, plates=6, thickness=0.1, gap=0.05, name="TestShell")
            self.assertEqual((manifest["regions"], manifest["closed"]), (6, True))

            document = glb.Glb(path)
            mesh = document.model_mesh(EXTRAS_KEY)
            extras = mesh["extras"][EXTRAS_KEY]
            primitive = mesh["primitives"][0]
            for name in ("_REGION_ID", "_REGION_AXIS", "_REGION_ORDER", "_OUTSIDE"):
                self.assertIn(name, primitive["attributes"])
            self.assertEqual(extras["attributes"]["_REGION_ORDER"]["domain"], "Region")
            self.assertEqual(extras["attributes"]["_REGION_AXIS"]["domain"], "Region")
            self.assertEqual(extras["attributes"]["_REGION_AXIS"]["kind"], "direction")
            self.assertEqual(extras["attributes"]["_OUTSIDE"]["domain"], "Vertex")
            self.assertEqual(glb.welded_counts(document, primitive)["points"], manifest["points"])

            # In the file a region value is repeated on every vertex of the region.
            region = document.accessor(primitive["attributes"]["_REGION_ID"]).ravel().astype(np.int64)
            order = document.accessor(primitive["attributes"]["_REGION_ORDER"]).ravel()
            axis = document.accessor(primitive["attributes"]["_REGION_AXIS"]).reshape(-1, 3)
            self.assertEqual(sorted(set(region.tolist())), list(range(6)))
            for plate in range(6):
                mine = region == plate
                self.assertLess(float(np.ptp(order[mine])), 1e-6)
                self.assertLess(float(np.ptp(axis[mine], axis=0).max()), 1e-6)
            np.testing.assert_allclose(np.linalg.norm(axis, axis=1), 1.0, atol=1e-5)
            self.assertGreaterEqual(float(order.min()), 0.0)
            self.assertLessEqual(float(order.max()), 1.0)
            self.assertGreater(float(np.ptp(order)), 0.3)   # the plates are spread over the order

            # Plates do not touch: no point is used by faces of two regions.
            points = document.accessor(primitive["attributes"]["_POINT_ID"]).ravel().astype(np.int64)
            owner = {}
            for point, plate in zip(points.tolist(), region.tolist()):
                self.assertEqual(owner.setdefault(point, plate), plate)

    def test_a_shell_that_cannot_be_cut_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            with self.assertRaises(ValueError):
                shell.build(Path(folder) / "shell.rglb", subdivisions=1, plates=500)


class ShapeTests(unittest.TestCase):
    def test_tube_is_closed_and_has_the_given_radii(self):
        def build(work):
            shapes.add_tube(work, [(0, 0, 0), (0, 0, 1), (0, 0, 2)], [0.5, 0.25, 0.25], around=8, flat_start=True)
            bmesh.ops.recalc_face_normals(work, faces=work.faces[:])
        obj = make_object("Tube", build)
        report = validate.preflight(obj)
        self.assertTrue(report.ok, str(report))
        self.assertTrue(report.counts["closed"])
        points = attributes.positions(obj.data)
        self.assertEqual(len(points), 3 * 8 + 2)
        radial = np.linalg.norm(points[:24, :2], axis=1).reshape(3, 8)
        self.assertTrue(np.allclose(radial, [[0.5], [0.25], [0.25]], atol=1e-6))
        self.assertAlmostEqual(float(points[:, 2].min()), 0.0, places=6)    # flat start
        self.assertAlmostEqual(float(points[:, 2].max()), 2.25, places=6)   # rounded end

    def test_resample_splits_segments(self):
        points, values = shapes.resample([(0, 0, 0), (2, 0, 0), (2, 2, 0)], [0.0, 1.0, 3.0], 2)
        self.assertEqual(points.tolist(), [[0, 0, 0], [1, 0, 0], [2, 0, 0], [2, 1, 0], [2, 2, 0]])
        self.assertEqual(values.tolist(), [0.0, 0.5, 1.0, 2.0, 3.0])

    def test_write_uv_splits_the_seam(self):
        obj = make_object("Tube", lambda work: shapes.add_tube(
            work, [(0, 0, 0), (0, 0, 1)], 0.5, around=8, capped=False))
        points = attributes.positions(obj.data)
        angle = (np.arctan2(points[:, 1], points[:, 0]) / (2.0 * np.pi)) % 1.0
        attributes.write_uv(obj.data, angle, points[:, 2])
        uv = np.empty(len(obj.data.loops) * 2, dtype=np.float32)
        obj.data.uv_layers["UVMap"].data.foreach_get("uv", uv)
        u = uv.reshape(-1, 3, 2)[:, :, 0]
        self.assertLess(float((u.max(axis=1) - u.min(axis=1)).max()), 0.2)   # no triangle runs backwards
        self.assertGreater(float(u.max()), 1.0 - 1e-6)                        # the seam column is duplicated


if True:  # run on import: Blender executes this file with --python
    suite = unittest.defaultTestLoader.loadTestsFromModule(sys.modules[__name__])
    result = unittest.TextTestRunner(verbosity=2).run(suite)
    if not result.wasSuccessful():
        sys.exit(1)
