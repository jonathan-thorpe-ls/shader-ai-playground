"""Build model files from recipes.

    blender --background --factory-startup --python-exit-code 1 --python Blender/build.py
    blender --background --factory-startup --python-exit-code 1 --python Blender/build.py -- --only blob

Every output is a build product of its recipe: change the recipe and rebuild
rather than editing the file.
"""

import argparse
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPOSITORY = HERE.parent
sys.path.insert(0, str(HERE))

from recipes import blob, coral, curve_fixtures, finned, horseshoe, kelp, ribbon, ring, shell, tentacle  # noqa: E402

UNITY = REPOSITORY / "Unity"
MODELS = UNITY / "Assets" / "Models"
FIXTURES = UNITY / "Packages" / "com.sonosthesia.modelimporter" / "Tests" / "EditMode" / "Fixtures"

# name -> (builder, output path, parameters)
TARGETS = {
    "blob": (blob.build, MODELS / "Blob.rglb", dict(subdivisions=5, fields=True, shapes=True)),
    "fixture_blob": (blob.build, FIXTURES / "FixtureBlob.rglb", dict(subdivisions=3, name="FixtureBlob")),
    "coral": (coral.build, MODELS / "Coral.rglb", dict(fields=True, bloom=True)),
    "fixture_coral": (coral.build, FIXTURES / "FixtureCoral.rglb",
                      dict(name="FixtureCoral", branches=2, twigs=False, voxel=0.06)),
    "tentacle": (tentacle.build, MODELS / "Tentacle.rglb", dict()),
    "fixture_tentacle": (tentacle.build, FIXTURES / "FixtureTentacle.rglb",
                         dict(name="FixtureTentacle", rings=13, around=8, bones=6)),
    # Matches the procedural line tube of the Unity parity test: 16 segments
    # along, 12 around, length 4, radius 0.3.
    "fixture_tube": (tentacle.build, FIXTURES / "FixtureTube.rglb",
                     dict(name="FixtureTube", straight=True, length=4.0, rings=17, around=12, bones=16,
                          base_radius=0.3, blend=0.004)),
    "tentacle_animated": (tentacle.build, MODELS / "AnimatedTentacle.rglb",
                          dict(name="AnimatedTentacle", animated=True, fields=True, swallow=True)),
    "fixture_animated": (tentacle.build, FIXTURES / "FixtureAnimated.rglb",
                         dict(name="FixtureAnimated", rings=13, around=8, bones=6, animated=True)),
    # The fixture tentacle with two shape keys known in closed form (phase 2, M12).
    "fixture_shapes": (tentacle.build, FIXTURES / "FixtureShapes.rglb",
                       dict(name="FixtureShapes", rings=13, around=8, bones=6, shapes=True)),
    "shell": (shell.build, MODELS / "Shell.rglb", dict()),
    # Six plates of a coarse sphere: small enough to check by hand.
    "fixture_shell": (shell.build, FIXTURES / "FixtureShell.rglb",
                      dict(name="FixtureShell", subdivisions=3, plates=6, thickness=0.1, gap=0.05)),
    # Phase 2 fields. The arch is fine enough for ripples to read; the fixture
    # is a short one, small enough to check by hand.
    "horseshoe": (horseshoe.build, MODELS / "Horseshoe.rglb",
                  dict(leg=1.2, bend=0.45, radius=0.12, leg_rings=25, arc_rings=41, around=24, straight=True)),
    "fixture_fields": (horseshoe.build, FIXTURES / "FixtureFields.rglb",
                       dict(name="FixtureFields", leg=0.6, bend=0.3, radius=0.1, leg_rings=5, arc_rings=7,
                            around=8)),
    "finned": (finned.build, MODELS / "Finned.rglb", dict()),
    # Phase 2 curves: paths carried as curves, not bones (profile 2).
    "ring": (ring.build, MODELS / "Ring.rglb", dict()),
    "ribbon": (ribbon.build, MODELS / "Ribbon.rglb", dict()),
    "kelp": (kelp.build, MODELS / "Kelp.rglb", dict()),
    "fixture_curve_tube": (curve_fixtures.tube, FIXTURES / "FixtureCurveTube.rglb", dict()),
    "fixture_ring": (ring.build, FIXTURES / "FixtureRing.rglb",
                     dict(name="FixtureRing", samples=16, knot=False, thickness=0.15, around=8)),
    "fixture_curve_branch": (curve_fixtures.branch, FIXTURES / "FixtureCurveBranch.rglb", dict()),
}


def main():
    arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--only", nargs="*", choices=sorted(TARGETS), help="Build only these targets.")
    names = parser.parse_args(arguments).only or sorted(TARGETS)
    for name in names:
        builder, path, parameters = TARGETS[name]
        manifest = builder(path, **parameters)
        print(f"built {name}: {path.relative_to(REPOSITORY)} {manifest}")


main()
