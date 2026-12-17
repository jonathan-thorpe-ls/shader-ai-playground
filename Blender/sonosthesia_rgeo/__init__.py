"""Blender-side tooling for the Sonosthesia reactive-geometry model importer.

Runs inside Blender (bpy, bmesh, numpy only). The design is in
Docs/ModelImporter/Design.md; the file format this package writes is
"profile 1": a standard GLB from Blender's stock exporter, with a
``_POINT_ID`` attribute and a schema under ``extras.sonosthesia_rgeo`` on
the mesh. Profile 2 adds a second mesh, of lines, that carries paths
drawn as curves (``curves.py``).
"""

PROFILE = 1          # every file without curve paths
PROFILE_CURVES = 2   # a file with the curve carrier (curves.py)
EXTRAS_KEY = "sonosthesia_rgeo"
