"""Blender-side tooling for the Sonosthesia reactive-geometry model importer.

Runs inside Blender (bpy, bmesh, numpy only). The design is in
Docs/ModelImporter/Overview.md; the file format this package writes is
"profile 1": a standard GLB from Blender's stock exporter, with a
``_POINT_ID`` attribute and a schema under ``extras.sonosthesia_rgeo`` on
the mesh.
"""

PROFILE = 1
EXTRAS_KEY = "sonosthesia_rgeo"
